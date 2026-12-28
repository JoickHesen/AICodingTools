using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace NexusStudio;

internal sealed partial class Workspace {
    // Session-local. A failed item remains in the top group so a conflict can be resolved and retried.
    sealed record DeletedLinks(string[] Pins,string[] Recent,Dictionary<string,string[]> Tasks,Dictionary<string,string[]> Todos);
    sealed record Step(string Before,string After,bool Folder,Identity Identity,string? Token=null,DeletedLinks? Links=null);
    sealed record Edit(string Group,string Label,List<Step> Steps);
    readonly List<Edit> history=[];
    string undoNotice="";
    internal record PathChange(string From,string To,bool Folder);
    internal record UndoResult(string Label,List<PathChange> Changes,List<string> Issues,object Snapshot);
    internal record ImportResult(List<string> Done,List<string> Issues);

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string fileName,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfoNative info);
    readonly record struct Identity(string Key,long Size,long Written,bool Folder);
    static Identity ReadIdentity(string path){
        // Attribute-only access, sharing read/write/delete. Open directories without following links.
        using var handle=CreateFileW(path,0,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
        if(handle.IsInvalid||!GetFileInformationByHandle(handle,out var info))
            throw new IOException("无法确认文件身份。"+new Win32Exception(Marshal.GetLastWin32Error()).Message);
        if(((FileAttributes)info.Attributes).HasFlag(FileAttributes.ReparsePoint))throw new IOException("不能操作链接或重解析点");
        var key=$"{info.Volume:X8}-{info.IndexHigh:X8}{info.IndexLow:X8}-{info.Created.dwHighDateTime:X8}{info.Created.dwLowDateTime:X8}";
        return new(key,((long)info.SizeHigh<<32)|info.SizeLow,((long)info.Written.dwHighDateTime<<32)|(uint)info.Written.dwLowDateTime,
            ((FileAttributes)info.Attributes).HasFlag(FileAttributes.Directory));
    }
    void Record(string group,string label,Step step){
        undoNotice="";
        if(history.Count==0||group==""||history[^1].Group!=group||history[^1].Label!=label){
            history.Add(new(group,label,[]));
            if(history.Count>30)history.RemoveAt(0);
        }
        history[^1].Steps.Add(step);
    }
    internal string EditPath(string path,string value,bool move,string group){
        string src=Check(path);
        var id=ReadIdentity(src);
        string dest=move?Relocate(src,value):Rename(src,value);
        if(src!=dest)Record(group,move?"移动":"重命名",new(src,dest,id.Folder,id));
        return dest;
    }
    internal void RecordAdded(IEnumerable<string> paths,string label){
        var group=Guid.NewGuid().ToString("N");
        foreach(var path in paths){
            try{
                var id=ReadIdentity(Check(path));
                Record(group,label,new("",path,id.Folder,id));
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                // Never undo an older operation if this one cannot be tracked safely.
                undoNotice="上一步未能登记撤销";
                throw new IOException("已"+label+"，但无法登记撤销。"+ex.Message);
            }
        }
    }

    DeletedLinks CaptureLinks(string path){
        string[] Related(IEnumerable<string> paths)=>paths.Where(p=>Within(p,path)).ToArray();
        return new(Related(State.Pins),Related(State.Recent),
            State.WorkTasks.Where(t=>t.Paths.Any(p=>Within(p,path))).ToDictionary(t=>t.Id,t=>Related(t.Paths)),
            State.Todos.Where(t=>t.Paths?.Any(p=>Within(p,path))==true).ToDictionary(t=>t.Id,t=>Related(t.Paths!)));
    }
    void RestoreLinks(DeletedLinks saved){
        if(saved.Pins.Length+saved.Recent.Length+saved.Tasks.Count+saved.Todos.Count==0)return;
        Commit(x=>{
            x.Pins=x.Pins.Concat(saved.Pins).Distinct(Eq).ToList();
            x.Recent=x.Recent.Concat(saved.Recent).Distinct(Eq).Take(24).ToList();
            x.WorkTasks=x.WorkTasks.Select(t=>saved.Tasks.TryGetValue(t.Id,out var links)
                ?t with{Paths=t.Paths.Concat(links).Distinct(Eq).ToArray()}:t).ToList();
            x.Todos=x.Todos.Select(t=>saved.Todos.TryGetValue(t.Id,out var links)
                ?WithPaths(t,(t.Paths??[]).Concat(links)):t).ToList();
        });
    }
    internal string RemovalKey(string path,bool folder)=>ReadIdentity(DeletionTarget(path,folder)).Key;
    internal object RemoveEntry(string input,bool folder,string group,bool permanent,string key){
        var path=DeletionTarget(input,folder);
        var id=ReadIdentity(path);
        if(id.Folder!=folder||key!=id.Key)throw new IOException("项目已变化，请刷新后重新确认");
        if(permanent){
            if(folder){
                // Validate the complete scope before removing the first item.
                foreach(var entry in Directory.EnumerateFileSystemEntries(path,"*",new EnumerationOptions{
                    RecurseSubdirectories=true,IgnoreInaccessible=false,AttributesToSkip=0
                })){
                    if(File.GetAttributes(entry).HasFlag(FileAttributes.ReparsePoint))
                        throw new IOException("目录内含链接或重解析点，已停止永久删除");
                }
                Directory.Delete(path,true);
            }else File.Delete(path);
            // Report the irreversible step once without undoing a different file by surprise.
            foreach(var edit in history)edit.Steps.RemoveAll(s=>s.Identity.Key==id.Key||
                folder&&s.After!=""&&Within(s.After,path));
            history.RemoveAll(e=>e.Steps.Count==0);
            undoNotice="上一步为永久删除，无法撤销";
        }else{
            var links=CaptureLinks(path);
            var token=RecycleBin.Send(path);
            if(token.Length==0){
                undoNotice="此项需从 Windows 回收站手动还原";
                var extra=ForgetRemoved(path);
                return new{snapshot=Snapshot(),warning=undoNotice+" "+extra};
            }
            Record(group,"移入回收站",new(path,"",folder,id,token,links));
        }
        var warning=ForgetRemoved(path);
        return new{snapshot=Snapshot(),warning};
    }
    internal UndoResult UndoFiles(string[] drafts){
        if(undoNotice!=""){
            var message=undoNotice;undoNotice="";
            throw new IOException(message);
        }
        if(history.Count==0)throw new IOException("没有可撤销的文件操作");
        var edit=history[^1];
        var changes=new List<PathChange>();
        var issues=new List<string>();
        for(int i=edit.Steps.Count-1;i>=0;i--){
            var step=edit.Steps[i];
            string src=step.After,dest=step.Before;
            try{
                if(drafts.Any(p=>src!=""&&Within(p,src)||dest!=""&&Within(p,dest)))throw new IOException("请先保存相关草稿");
                if(dest!=""){
                    Check(Path.GetDirectoryName(dest)!,true);
                    if(!Allowed(dest))throw new IOException("原位置已不属于工作目录");
                    if(!Eq.Equals(src,dest)&&Path.Exists(dest))throw new IOException("原位置有同名项目，未覆盖");
                }
                string warning="";
                if(src==""){
                    RecycleBin.Restore(step.Token!,dest);
                    try{RestoreLinks(step.Links!);}catch(Exception ex){warning="已还原，关联未能全部更新。"+ex.Message;}
                }else{
                    DeletionTarget(src,step.Folder);
                    var now=ReadIdentity(src);
                    if(step.Identity.Key!=now.Key||step.Folder!=now.Folder)throw new IOException("项目已被替换，已停止撤销");
                    if(dest==""){
                        if(step.Folder?Directory.EnumerateFileSystemEntries(src).Any():step.Identity!=now)
                            throw new IOException("新建或复制的项目已修改，已保留");
                        RecycleBin.Send(src);
                        warning=ForgetRemoved(src);
                    }else ChangePath(src,dest);
                }
                edit.Steps.RemoveAt(i);
                changes.Add(new(src,dest,step.Folder));
                if(warning!="")issues.Add(warning);
            }catch(Exception ex){issues.Add(Path.GetFileName(src==""?dest:src)+" · "+ex.Message);}
        }
        if(edit.Steps.Count==0)history.RemoveAt(history.Count-1);
        return new(edit.Label,changes,issues,Snapshot());
    }
}
