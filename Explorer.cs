using System.Text.Json;
namespace NexusStudio;

internal record FolderTask(string Id,string Title,string Status);

internal sealed partial class Workspace {
    public static object Measure(string path,CancellationToken token){
        long size=0,files=0,dirs=0,skipped=0;
        var stack=new Stack<DirectoryInfo>();
        stack.Push(new(path));
        while(stack.TryPop(out var dir)){
            token.ThrowIfCancellationRequested();
            try{
                if(File.GetAttributes(dir.FullName).HasFlag(FileAttributes.ReparsePoint)){skipped++;continue;}
                foreach(var entry in dir.EnumerateFileSystemInfos()){
                    token.ThrowIfCancellationRequested();
                    try{
                        if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint)){skipped++;continue;}
                        if(entry is DirectoryInfo child){stack.Push(child);dirs++;}
                        else{size+=((FileInfo)entry).Length;files++;}
                        if((files+dirs)%256==0)Thread.Sleep(5);
                    }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){skipped++;}
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){skipped++;}
        }
        return new{size,files,dirs,skipped};
    }

    public string Rename(string input,string stem){
        var src=Check(input);
        var ext=Directory.Exists(src)||Path.GetFileName(src).LastIndexOf('.')<=0?"":Path.GetExtension(src);
        return ChangePath(src,Path.Combine(Path.GetDirectoryName(src)??throw new IOException("根目录受保护"),GoodName(stem)+ext));
    }
    public string Relocate(string input,string target){
        var src=Check(input);
        var dest=Path.Combine(Check(target,true),Path.GetFileName(src));
        if(!Eq.Equals(Path.GetPathRoot(src),Path.GetPathRoot(dest)))throw new IOException("跨盘请使用复制，核对后再处理原件");
        return ChangePath(src,dest);
    }
    string ChangePath(string src,string dest){
        var folder=Directory.Exists(src);
        DeletionTarget(src,folder);
        if(Eq.Equals(src,file)||Within(src,Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)))
            throw new IOException("程序或数据文件受保护");
        if(src==dest)return src;
        if(!Eq.Equals(dest,src)&&Path.Exists(dest))throw new IOException("同名目标已存在，不会覆盖");
        if(folder&&!Eq.Equals(src,dest)&&Within(dest,src))throw new IOException("不能移入自身的子目录");
        string Map(string p)=>Within(p,src)?dest+p[src.Length..]:p;
        void Move(string from,string to){
            if(folder)Directory.Move(from,to);else File.Move(from,to,false);
        }
        Move(src,dest);
        try{
            Commit(x=>{
                x.Notes=x.Notes.ToDictionary(k=>Map(k.Key),v=>v.Value,Eq);
                MapWorkPaths(x,Map);
                x.Last=Map(x.Last);
                x.Pins=x.Pins.Select(Map).Distinct(Eq).ToList();
                x.Recent=x.Recent.Select(Map).Distinct(Eq).ToList();
            });
        }catch(Exception ex){
            try{Move(dest,src);}catch{throw new IOException($"关联更新和回退失败，请核对 {dest}");}
            throw new IOException("关联未能保存，已恢复原路径。"+ex.Message);
        }
        return dest;
    }
}

internal sealed partial class MainWindow {
    FileSystemWatcher? watch;
    CancellationTokenSource? sizeJob;
    void WatchFolder(string path,bool deep){
        if(watch?.Path==path&&watch.IncludeSubdirectories==deep)return;
        watch?.Dispose();watch=null;
        try{
            var w=new FileSystemWatcher(path){IncludeSubdirectories=deep,SynchronizingObject=this,
                NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
            watch=w;
            void Changed(object sender,EventArgs e){
                if(watch!=sender||IsDisposed)return;
                if(e is RenamedEventArgs rename){
                    try{
                        if(ws.FollowObservedRename(rename.OldFullPath,rename.FullPath)){
                            Reply(new{changed=path,workSnapshot=ws.Snapshot()});
                            return;
                        }
                    }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
                        Reply(new{linkError="外部改名后未能更新关联，请检查原路径和新路径"});
                    }
                }
                Reply(new{changed=path});
            }
            w.Created+=Changed;w.Deleted+=Changed;w.Renamed+=Changed;w.Changed+=Changed;w.Error+=Changed;
            w.EnableRaisingEvents=true;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            watch?.Dispose();watch=null;Reply(new{watchError=path});
        }
    }
}
