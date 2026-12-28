using System.Text.Json;
namespace NexusStudio;

internal record WorkTask(string Id,string Title,string Status,string Thread,string[] Paths);

internal sealed partial class Workspace {
    // Old profiles stored one task per folder and one path per todo.
    static void UpgradeLinks(Preferences state){
        foreach(var (path,legacy) in state.FolderTasks){
            var task=state.WorkTasks.Find(t=>legacy.Id!=""&&t.Thread==legacy.Id);
            if(task==null)state.WorkTasks.Add(new(Guid.NewGuid().ToString("N"),legacy.Title,legacy.Status,legacy.Id,[path]));
            else state.WorkTasks[state.WorkTasks.IndexOf(task)]=task with{Paths=task.Paths.Append(path).Distinct(Eq).ToArray()};
        }
        state.FolderTasks.Clear();
        state.Todos=state.Todos.Select(t=>WithPaths(t,t.Paths??(t.Path.Length==0?[]:[t.Path]))).ToList();
    }
    static Todo WithPaths(Todo t,IEnumerable<string> values){
        var paths=values.Distinct(Eq).ToArray();
        return t with{Paths=paths,Path=paths.FirstOrDefault()??""};
    }
    static void MapWorkPaths(Preferences x,Func<string,string> map){
        string[] MapAll(string[] paths)=>paths.Select(map).Where(p=>p.Length>0).Distinct(Eq).ToArray();
        x.WorkTasks=x.WorkTasks.Select(t=>t with{Paths=MapAll(t.Paths)}).ToList();
        x.Todos=x.Todos.Select(t=>WithPaths(t,MapAll(t.Paths??[]))).ToList();
    }
    public bool FollowObservedRename(string before,string after){
        // Only consume paired rename events. Never guess by name on unrelated create/delete.
        bool Affected(string p)=>Within(p,before);
        if(!State.WorkTasks.Any(t=>t.Paths.Any(Affected))&&!State.Todos.Any(t=>t.Paths?.Any(Affected)==true))return false;
        if(!Allowed(before)||!Allowed(after)||!Path.Exists(after))return false;
        if(before==after||(!Eq.Equals(before,after)&&Path.Exists(before)))return false;
        Check(after);
        Commit(x=>MapWorkPaths(x,p=>Affected(p)?after+p[before.Length..]:p));
        return true;
    }
    string[] LinkPaths(JsonElement a,string[] existing,bool unlink=false){
        var paths=a.GetProperty("paths").Deserialize<string[]>()??[];
        var known=new HashSet<string>(existing,Eq);
        return paths.Select(p=>unlink||known.Contains(p)?p:Check(p)).Distinct(Eq).ToArray();
    }
    public void SaveWorkTask(JsonElement a){
        string id=a.S("id"),title=a.S("title").Trim(),status=a.S("status"),thread=a.S("thread");
        if(title.Length is 0 or >300 || thread.Length>512)throw new IOException("请填写有效的任务名称");
        if(status is not ("待处理" or "进行中" or "待验收" or "已完成" or "已取消"))throw new IOException("请选择任务状态");
        var saved=State.WorkTasks.Find(t=>t.Id==id);
        if(id!=""&&saved==null)throw new IOException("工作任务不存在");
        if(thread!=""&&State.WorkTasks.Any(t=>t.Thread==thread&&t.Id!=id))throw new IOException("该会话已有任务，请选择关联已有任务");
        var task=new WorkTask(saved?.Id??Guid.NewGuid().ToString("N"),title,status,thread,LinkPaths(a,saved?.Paths??[]));
        Commit(x=>{x.WorkTasks.RemoveAll(t=>t.Id==task.Id);x.WorkTasks.Insert(0,task);});
    }
    public void DeleteWorkTask(string id){
        Commit(x=>{
            x.WorkTasks.RemoveAll(t=>t.Id==id);
            x.Todos=x.Todos.Select(t=>t.TaskId==id?t with{TaskId=""}:t).ToList();
        });
    }
    public void EditWorkLinks(JsonElement a){
        bool remove=a.B("remove");
        var paths=LinkPaths(a,[],remove);
        var tasks=(a.GetProperty("tasks").Deserialize<string[]>()??[]).ToHashSet();
        var todos=(a.GetProperty("todos").Deserialize<string[]>()??[]).ToHashSet();
        if(!tasks.IsSubsetOf(State.WorkTasks.Select(t=>t.Id))||!todos.IsSubsetOf(State.Todos.Select(t=>t.Id)))
            throw new IOException("任务或待办已变更，请重新选择");
        string[] Edit(string[] old)=>remove?old.Except(paths,Eq).ToArray():old.Union(paths,Eq).ToArray();
        Commit(x=>{
            x.WorkTasks=x.WorkTasks.Select(t=>tasks.Contains(t.Id)?t with{Paths=Edit(t.Paths)}:t).ToList();
            x.Todos=x.Todos.Select(t=>todos.Contains(t.Id)?WithPaths(t,Edit(t.Paths??[])):t).ToList();
        });
    }
}
