using System.Diagnostics;
using System.Text.Json;
using ACadSharp.Entities;
using ACadSharp.IO;
namespace NexusStudio;

internal sealed partial class MainWindow {
    readonly Dictionary<string,CancellationTokenSource> jobs=[];
    readonly SemaphoreSlim slots=new(2);
    readonly Dictionary<string,string> proxies=[];
    void Release(string url){
        streams.Remove(url);
        if(proxies.Remove(url,out var file))try{File.Delete(file);}catch(IOException){}
    }
    void StopReaders(){
        foreach(var job in jobs.Values)job.Cancel();
        foreach(var key in streams.Keys.ToArray())Release(key);
    }
    readonly Dictionary<(string,int),Dictionary<string,JsonElement>> wordPages=[];
    readonly SemaphoreSlim wordSlot=new(1);
    long wordChars;
    // Read only the main story. Never resolve relationships, DTDs or external objects.
    static string WordExcerpt(string path){
        if(!Path.GetExtension(path).Equals(".docx",StringComparison.OrdinalIgnoreCase)||new FileInfo(path).Length>64*1024*1024)return "";
        using var zip=System.IO.Compression.ZipFile.OpenRead(path);
        var entry=zip.GetEntry("word/document.xml");
        if(entry==null||entry.Length>4000000)return "";
        var settings=new System.Xml.XmlReaderSettings{
            DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000
        };
        // Conservatively skip excerpts for documents with hidden or tracked removals,
        // including inherited styles. Word still handles the full layout.
        foreach(var part in new[]{entry,zip.GetEntry("word/styles.xml"),zip.GetEntry("word/stylesWithEffects.xml")}){
            if(part==null)continue;
            if(part.Length>4000000)return "";
            using var input=part.Open();
            using var scan=System.Xml.XmlReader.Create(input,settings);
            while(scan.Read()){
                if(scan.NodeType==System.Xml.XmlNodeType.Element&&scan.LocalName is
                    "vanish" or "webHidden" or "specVanish" or "del" or "delText" or "moveFrom" or "moveFromRangeStart" or "fldChar")return "";
            }
        }
        using var stream=entry.Open();
        using var reader=System.Xml.XmlReader.Create(stream,settings);
        var snippet=new System.Text.StringBuilder();
        bool text=false;
        while(snippet.Length<1800&&reader.Read()){
            if(reader.NodeType==System.Xml.XmlNodeType.Text&&text){
                snippet.Append(reader.Value.AsSpan(0,Math.Min(1800-snippet.Length,reader.Value.Length)));
            }else if(reader.NodeType==System.Xml.XmlNodeType.Element){
                text=reader.LocalName=="t"&&reader.NamespaceURI=="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                if(reader.LocalName=="br"&&reader.GetAttribute("w:type")=="page"&&snippet.Length>0)break;
            }else if(reader.NodeType==System.Xml.XmlNodeType.EndElement){
                text=false;
                if(reader.LocalName=="p")snippet.AppendLine();
            }
        }
        return snippet.ToString().Trim();
    }
    async Task<object> ReadPane(JsonElement a,string path){
        if(Path.GetExtension(path).ToLowerInvariant()==".md")return ws.Markdown(path);
        var first=new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var work=Decode(a.Clone(),path,first);
        if(await Task.WhenAny(work,first.Task)==work)return await work;
        _=work.ContinueWith(t=>Debug.WriteLine(t.Exception),TaskContinuationOptions.OnlyOnFaulted);
        return await first.Task;
    }
    async Task<object> Decode(JsonElement a,string path,TaskCompletionSource<object> first){
        var key=a.S("slot");
        if(jobs.TryGetValue(key,out var old))old.Cancel();
        using var job=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        jobs[key]=job;
        var ct=job.Token;
        string? dir=null;
        bool locked=false;
        try{
            await slots.WaitAsync(ct);
            try{
                var p=ws.Check(path);
                var info=new FileInfo(p);
                var ext=info.Extension.ToLowerInvariant();
                int page=int.TryParse(a.S("page"),out int n)?Math.Max(n,0):0;
                if(ext==".dwg"){
                    if(info.Length>32000000)throw new IOException("DWG 超过 32 MB");
                    return await Task.Run(()=>Drawing(p,ct));
                }
                if(ext is not (".pdf" or ".ai" or ".psd" or ".webp" or ".doc" or ".docx" or ".ppt" or ".pptx" or ".xls" or ".xlsx" or ".csv" or ".obj" or ".fbx" or ".glb" or ".gltf" or ".mp4" or ".webm" or ".mov" or ".mkv" or ".wav" or ".mp3" or ".aac" or ".flac"))
                    return await Task.Run(()=>ws.Preview(p,page,false),ct);
                var media=ext is ".mp4" or ".webm" or ".mov" or ".mkv" or ".wav" or ".mp3" or ".aac" or ".flac";
                if(info.Length>(media?2048L:64)*1024*1024)throw new IOException(media?"媒体超过 2 GB":"文件超过 64 MB");
                string? version=null;
                var modified=info.LastWriteTimeUtc;
                if(ext is ".doc" or ".docx"){
                    await using var input=File.Open(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    version=p+"|"+Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input,ct));
                    if(a.S("find")==""&&wordPages.TryGetValue((version,page),out var hit))return hit;
                    await wordSlot.WaitAsync(ct);
                    locked=true;
                    if(a.S("find")==""&&wordPages.TryGetValue((version,page),out hit))return hit;
                }
                dir=Directory.CreateTempSubdirectory("NexusRead-").FullName;
                var start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Python","Python312","python.exe")){
                    WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    ArgumentList={"-I","-B",Path.Combine(AppContext.BaseDirectory,"Reader.py"),p,page.ToString(),a.S("find")}
                };
                start.Environment["TEMP"]=start.Environment["TMP"]=dir;
                if(version!=null){start.RedirectStandardInput=true;start.ArgumentList.Add("--defer");}
                using var proc=Process.Start(start)!;
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(72));
                using var watchdog=timeout.Token.Register(()=>{try{proc.Kill(true);}catch(InvalidOperationException){}});
                var error=proc.StandardError.ReadToEndAsync();
                if(version!=null){
                    while(await proc.StandardOutput.ReadLineAsync() is string line){
                        if(ct.IsCancellationRequested){proc.StandardInput.Close();continue;}
                        var item=await Task.Run(()=>WordImage(line));
                        info.Refresh();
                        if(!info.Exists||info.LastWriteTimeUtc!=modified){proc.StandardInput.Close();continue;}
                        var id=(version,item["index"].GetInt32());
                        var size=item["image"].GetString()!.Length;
                        if(wordChars+size>24000000){wordPages.Clear();wordChars=0;}
                        if(size<=24000000&&wordPages.TryAdd(id,item))wordChars+=size;
                        if(first.TrySetResult(item)&&item["pages"].GetInt32()>1){
                            await Task.Yield();
                            await proc.StandardInput.WriteLineAsync("next");
                        }
                    }
                    await proc.WaitForExitAsync();
                    if(first.Task.IsCompleted)return await first.Task;
                    ct.ThrowIfCancellationRequested();
                    throw new IOException("Word 预览失败 · "+(await error).Trim().Split('\n').Last());
                }
                var output=proc.StandardOutput.ReadToEndAsync();
                // Let Word release its protected view on ordinary pane changes.
                using var kill=ct.Register(()=>{
                    if(ext is ".doc" or ".docx")return;
                    try{proc.Kill(true);}catch(InvalidOperationException){}
                });
                await proc.WaitForExitAsync();
                ct.ThrowIfCancellationRequested();
                if(proc.ExitCode!=0)throw new IOException((await error).Trim().Split('\n').Last().Take(180).Aggregate("解码失败 · ",(x,c)=>x+c));
                var result=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(await output)!;
                if(media){
                    var url=MediaOrigin+Guid.NewGuid().ToString("N");
                    var proxy=Path.Combine(dir,ext==".aac"?"audio.m4a":"video.mp4");
                    if(File.Exists(proxy)){
                        var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+Path.GetExtension(proxy));
                        File.Move(proxy,temp);
                        proxies[url]=temp;
                    }
                    streams[url]=p;
                    result["url"]=JsonSerializer.SerializeToElement(url);
                }
                return result;
            }finally{slots.Release();}
        }finally{
            if(locked)wordSlot.Release();
            if(jobs.GetValueOrDefault(key)==job)jobs.Remove(key);
            if(dir!=null)for(int retry=0;retry<5;retry++){
                try{Directory.Delete(dir,true);break;}
                catch(IOException){await Task.Delay(200);}
                catch(UnauthorizedAccessException){break;}
            }
        }
    }
    static Dictionary<string,JsonElement> WordImage(string line){
        var result=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(line)!;
        result.Remove("emf",out var emf);
        using var ms=new MemoryStream(emf.GetBytesFromBase64());
        using var page=new System.Drawing.Imaging.Metafile(ms);
        using var bitmap=new Bitmap(1400,Math.Clamp((int)(1400d*page.Height/page.Width),1,4000));
        using(var g=Graphics.FromImage(bitmap)){g.Clear(Color.White);g.DrawImage(page,0,0,bitmap.Width,bitmap.Height);}
        using var png=new MemoryStream();
        bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
        result["image"]=JsonSerializer.SerializeToElement("data:image/png;base64,"+Convert.ToBase64String(png.ToArray()));
        return result;
    }

    static object Drawing(string path,CancellationToken ct){
        var lines=new List<double[]>();
        var labels=new List<object>();
        int skipped=0;
        void Edge(double x,double y,double u,double v){
            if(lines.Count>=100000)throw new IOException("图元超过 10 万线段");
            lines.Add([x,-y,u,-v]);
        }
        foreach(var entity in DwgReader.Read(path).Entities){
            ct.ThrowIfCancellationRequested();
            switch(entity){
                case Line l:Edge(l.StartPoint.X,l.StartPoint.Y,l.EndPoint.X,l.EndPoint.Y);break;
                case Circle c:
                    double a=c is Arc arc?arc.StartAngle:0,b=c is Arc end?end.EndAngle:Math.Tau;
                    if(b<=a)b+=Math.Tau;
                    var o=c.Center;
                    for(int i=0;i<96;i++){
                        double t=a+(b-a)*i/96,s=a+(b-a)*(i+1)/96;
                        Edge(o.X+c.Radius*Math.Cos(t),o.Y+c.Radius*Math.Sin(t),o.X+c.Radius*Math.Cos(s),o.Y+c.Radius*Math.Sin(s));
                    }
                    break;
                case LwPolyline pl:
                    var pts=pl.Vertices;
                    for(int i=1;i<pts.Count+(pl.IsClosed?1:0);i++){
                        var p=pts[i-1].Location;var q=pts[i%pts.Count].Location;
                        Edge(p.X,p.Y,q.X,q.Y);
                    }
                    break;
                case TextEntity text:labels.Add(new{x=text.InsertPoint.X,y=-text.InsertPoint.Y,h=text.Height,text.Value});break;
                default:skipped++;break;
            }
        }
        if(lines.Count==0)throw new IOException("未发现可绘制的模型空间线段");
        return new{lines,labels,dimensions=$"模型空间 · {lines.Count} 线段 · 忽略 {skipped} 图元"};
    }
}
