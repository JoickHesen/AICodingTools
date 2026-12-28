using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NexusStudio;

internal record UpdateAsset(Version Version,long Id,long Size,string Digest,string Notes);

internal sealed class Updater {
    internal static readonly Version Current=new(typeof(Updater).Assembly.GetName().Version!.ToString(3));
    const string Api="https://api.github.com/repos/JoickHesen/AICodingTools/releases";
    const int Limit=256*1024*1024;
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
    internal static Version? Parse(string tag) =>
        Regex.IsMatch(tag,@"\Av(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z")
        && Version.TryParse(tag[1..],out var v)?v:null;

    [StructLayout(LayoutKind.Sequential)]
    struct Credential {
        public uint Flags,Type;
        public IntPtr Target,Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public uint Size;
        public IntPtr Blob;
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CredRead(string target,int type,int flags,out IntPtr value);
    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr value);
    static string? Token(){
        if(!CredRead("NexusStudio/GitHub",1,0,out var p))return null;
        try{
            var c=Marshal.PtrToStructure<Credential>(p);
            var s=Marshal.PtrToStringUni(c.Blob,(int)c.Size/2);
            if(s==null||!Regex.IsMatch(s,@"\A[A-Za-z0-9_]{10,255}\z"))throw new InvalidDataException("请检查 Windows 普通凭据格式");
            return s;
        }finally{CredFree(p);}
    }
    internal static async Task<byte[]> Fetch(HttpClient client,string path,string? token,long size,Action<int>? progress,CancellationToken ct){
        bool binary=size>0;
        var uri=new Uri(Api+path);
        for(int i=0;i<2;i++){
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("NexusStudio/"+Current);
            request.Headers.Accept.ParseAdd(binary?"application/octet-stream":"application/vnd.github+json");
            if(i==0&&token!=null)request.Headers.Authorization=new("Bearer",token);
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            int code=(int)response.StatusCode;
            if(i==0&&binary&&code==302&&response.Headers.Location is {IsAbsoluteUri:true} link
                &&link.Scheme=="https"&&link.IsDefaultPort&&link.UserInfo==""
                &&link.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"){
                uri=link;continue;
            }
            if(code!=200)throw new InvalidDataException(code is 401 or 403 or 404?
                $"GitHub {code}，请检查仓库权限、凭据或请求限额":$"GitHub 请求被拒绝 ({code})");
            await using var stream=await response.Content.ReadAsStreamAsync(ct);
            using var data=new MemoryStream((int)size);
            byte[] buffer=new byte[81920];
            int n,last=-1;
            while((n=await stream.ReadAsync(buffer,ct))>0){
                if(data.Length+n>(binary?size:8*1024*1024))throw new InvalidDataException("响应过大");
                data.Write(buffer,0,n);
                if(binary&&last!=data.Length*100/size)progress?.Invoke(last=(int)(data.Length*100/size));
            }
            if(binary&&data.Length!=size)throw new InvalidDataException("下载不完整");
            return data.ToArray();
        }
        throw new InvalidDataException("不可信跳转");
    }
    internal static async Task<UpdateAsset?> Latest(HttpClient client,string? token,CancellationToken ct){
        Version best=Current;
        JsonElement chosen=default;
        for(int page=1;;page++){
            if(page>100)throw new InvalidDataException("发布记录超出检查范围");
            using var doc=JsonDocument.Parse(await Fetch(client,"?per_page=100&page="+page,token,0,null,ct));
            foreach(var r in doc.RootElement.EnumerateArray()){
                if(r.GetProperty("draft").GetBoolean()||r.GetProperty("prerelease").GetBoolean()
                    ||Parse(r.S("tag_name")) is not Version v||v<=best)continue;
                best=v;chosen=r.Clone();
            }
            if(doc.RootElement.GetArrayLength()<100)break;
        }
        if(best==Current)return null;
        var assets=chosen.GetProperty("assets").EnumerateArray().Where(a=>a.S("name")==$"NexusStudio-{best}-Portable.zip").ToArray();
        if(assets.Length!=1||assets[0].S("state")!="uploaded"||
            !Regex.IsMatch(assets[0].S("digest"),@"\Asha256:[0-9a-f]{64}\z")||
            assets[0].GetProperty("size").GetInt64() is <=0 or >Limit||assets[0].GetProperty("id").GetInt64()<=0)
            throw new InvalidDataException($"v{best} 缺少唯一、可验证的便携包");
        var a=assets[0];
        return new(best,a.GetProperty("id").GetInt64(),a.GetProperty("size").GetInt64(),a.S("digest")[7..],chosen.S("body"));
    }

    internal static string Home {
        get {
            var dir=new DirectoryInfo(AppContext.BaseDirectory);
            return dir.Parent?.Name==".nexus-updates" ? dir.Parent.Parent!.FullName:dir.FullName;
        }
    }
    internal static string Store=>Path.Combine(Home,".nexus-updates");
    internal static void Plain(string path){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException("拒绝链接路径");
    }
    internal static void Extract(byte[] bytes,UpdateAsset asset,string dir){
        if(asset.Version<=Current||Convert.ToHexStringLower(SHA256.HashData(bytes))!=asset.Digest)
            throw new InvalidDataException("版本或 SHA-256 校验失败");
        using var zip=new ZipArchive(new MemoryStream(bytes));
        if(zip.Entries.Count>4096)throw new InvalidDataException("文件数超限");
        long total=0;
        foreach(var entry in zip.Entries){
            var name=entry.FullName.Replace('\\','/');
            if(name.TrimEnd('/').Split('/').Any(p=>!Regex.IsMatch(p,@"\A[A-Za-z0-9_-][A-Za-z0-9._ -]*\z")
                ||p.EndsWith('.')||p.EndsWith(' ')||Regex.IsMatch(p,@"^(data|con|aux|prn|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase))
                ||((entry.ExternalAttributes>>16)&0xf000)==0xa000||(entry.ExternalAttributes&1024)!=0
                ||entry.Length>Limit-total)throw new InvalidDataException("包内路径或大小非法");
            total+=entry.Length;
            if(name.EndsWith('/'))continue;
            string dest=Path.GetFullPath(name,dir);
            if(!dest.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var output=new FileStream(dest,FileMode.CreateNew);
            using var input=entry.Open();
            input.CopyTo(output);
            if(output.Length!=entry.Length)throw new InvalidDataException("解压不完整");
        }
        if(!File.Exists(Path.Combine(dir,"NexusStudio.exe"))||
            AssemblyName.GetAssemblyName(Path.Combine(dir,"NexusStudio.dll")).Version?.ToString(3)!=asset.Version.ToString())
            throw new InvalidDataException("应用版本不匹配");
    }

    internal static void Write(string root,string key,string value){
        var tmp=Path.Combine(root,Guid.NewGuid().ToString("N"));
        File.WriteAllText(tmp,value);
        File.Move(tmp,Path.Combine(root,key),true);
    }
    internal static string? Read(string root,string key){
        var path=Path.Combine(root,key);
        if(!File.Exists(path))return null;
        Plain(root);Plain(path);
        var id=File.ReadAllText(path);
        if(!Regex.IsMatch(id,@"\Av[0-9.]+-[a-f0-9]{32}\z")||Parse(id.Split('-')[0])<=Current)
            throw new InvalidDataException("更新记录异常");
        return id;
    }
    internal static string? TakeTrial(string root){
        var trial=Read(root,"pending");
        if(trial!=null)File.Move(Path.Combine(root,"pending"),Path.Combine(root,"trying"),true);
        return trial;
    }
    internal static bool Redirect(){
        if(!Path.TrimEndingDirectorySeparator(Home).Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase))return false;
        try{
            var id=TakeTrial(Store)??Read(Store,"active");
            if(id==null)return false;
            var dir=Path.Combine(Store,id);
            Plain(dir);
            var exe=Path.Combine(dir,"NexusStudio.exe");
            Plain(exe);
            Process.Start(new ProcessStartInfo(exe){WorkingDirectory=dir,UseShellExecute=false})!.Dispose();
            return true;
        }catch{MessageBox.Show("无法启动更新，已退回原版。","Nexus Studio");return false;}
    }
    internal static void Confirm(){
        var dir=new DirectoryInfo(AppContext.BaseDirectory);
        if(dir.Parent?.Name!=".nexus-updates")return;
        var trying=Path.Combine(Store,"trying");
        if(File.Exists(trying)&&File.ReadAllText(trying)==dir.Name&&dir.Name.StartsWith($"v{Current}-",StringComparison.Ordinal)){
            Write(Store,"active",dir.Name);
            File.Delete(trying);
        }
    }

    internal string? Staged;
    internal bool Automatic;
    UpdateAsset? asset;
    bool busy;
    string status="尚未检查";
    internal object Info=>new{version=Current.ToString(),status,busy,available=asset!=null&&Staged==null,notes=asset?.Notes??""};
    internal async Task Run(bool download,bool automatic,Action notify){
        if(busy||Staged!=null)return;
        busy=true;
        status="正在检查…";notify();
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var token=Token();
            if(!download)asset=null;
            asset??=await Latest(Client,token,timeout.Token);
            if(asset==null){status="已是最新正式版";return;}
            status=$"发现新版本 v{asset.Version}";
            if(!download&&!automatic)return;
            Automatic=automatic;
            var a=asset;
            var bytes=await Fetch(Client,"/assets/"+a.Id,token,a.Size,p=>{status=$"正在下载 v{a.Version} · {p}%";notify();},timeout.Token);
            status="正在校验并解压…";notify();
            var id=$"v{a.Version}-{Guid.NewGuid():N}";
            await Task.Run(()=>{
                Directory.CreateDirectory(Store);Plain(Store);
                var dir=Path.Combine(Store,id);
                if(Directory.Exists(dir))throw new IOException();
                Directory.CreateDirectory(dir);Plain(dir);
                try{Extract(bytes,a,dir);}
                catch{Directory.Delete(dir,true);throw;}
            });
            Staged=id;status=$"v{a.Version} 已验证，正常退出后下次启动生效";
        }catch(InvalidDataException e){status=e.Message;}
        catch(HttpRequestException){status="无法连接 GitHub，请检查网络";}
        catch(OperationCanceledException){status="检查或下载超时";}
        catch{status="更新失败，请检查发布格式、磁盘空间及目录权限";}
        finally{busy=false;notify();}
    }
}
