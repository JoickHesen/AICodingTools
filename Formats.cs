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
    async Task<object> ReadPane(JsonElement a,string path){
        var key=a.S("slot");
        if(jobs.TryGetValue(key,out var old))old.Cancel();
        using var job=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        jobs[key]=job;
        var ct=job.Token;
        string? dir=null;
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
                dir=Directory.CreateTempSubdirectory("NexusRead-").FullName;
                var start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Python","Python312","python.exe")){
                    WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    ArgumentList={"-I","-B",Path.Combine(AppContext.BaseDirectory,"Reader.py"),p,page.ToString(),a.S("find")}
                };
                start.Environment["TEMP"]=start.Environment["TMP"]=dir;
                using var proc=Process.Start(start)!;
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(72));
                using var watchdog=timeout.Token.Register(()=>{try{proc.Kill(true);}catch(InvalidOperationException){}});
                var output=proc.StandardOutput.ReadToEndAsync();
                var error=proc.StandardError.ReadToEndAsync();
                // Let Word release its protected view on ordinary pane changes.
                using var kill=ct.Register(()=>{
                    if(ext is ".doc" or ".docx")return;
                    try{proc.Kill(true);}catch(InvalidOperationException){}
                });
                await proc.WaitForExitAsync();
                ct.ThrowIfCancellationRequested();
                if(proc.ExitCode!=0)throw new IOException((await error).Trim().Split('\n').Last().Take(180).Aggregate("解码失败 · ",(x,c)=>x+c));
                var result=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(await output)!;
                if(result.Remove("emf",out var emf)){
                    using var ms=new MemoryStream(emf.GetBytesFromBase64());
                    using var pageImage=new System.Drawing.Imaging.Metafile(ms);
                    using var bitmap=new Bitmap(1400,Math.Clamp((int)(1400d*pageImage.Height/pageImage.Width),1,4000));
                    using(var g=Graphics.FromImage(bitmap)){g.Clear(Color.White);g.DrawImage(pageImage,0,0,bitmap.Width,bitmap.Height);}
                    using var png=new MemoryStream();
                    bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
                    result["image"]=JsonSerializer.SerializeToElement("data:image/png;base64,"+Convert.ToBase64String(png.ToArray()));
                }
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
            if(jobs.GetValueOrDefault(key)==job)jobs.Remove(key);
            if(dir!=null)for(int retry=0;retry<5;retry++){
                try{Directory.Delete(dir,true);break;}
                catch(IOException){await Task.Delay(200);}
                catch(UnauthorizedAccessException){break;}
            }
        }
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
