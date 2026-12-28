using System.Text.Json;

namespace NexusStudio;

internal sealed partial class MainWindow {
    void CheckFileHistory(Action<bool,string> ok){
        var lab=Path.Combine(Lab,"Temp","History-"+Guid.NewGuid().ToString("N"));
        var data=Path.Combine(lab,"Data");
        var root=Path.Combine(lab,"Root");
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var left=Folder("资料一");
        var right=Folder("资料二");
        var target=Folder("交付");
        var first=Path.Combine(left,"设计.v1.txt");
        var second=Path.Combine(right,"说明.txt");
        File.WriteAllText(first,"first");
        File.WriteAllText(second,"second");
        var files=new Workspace(data,[root]);
        files.SaveWorkTask(JsonSerializer.SerializeToElement(new{
            title="交付检查",status="进行中",paths=new[]{first,second}
        }));
        var taskId=files.State.WorkTasks.Single().Id;
        files.SaveTodo(JsonSerializer.SerializeToElement(new{
            title="核对附件",taskId,paths=new[]{first,second}
        }));
        files.Pin(first);
        files.Remember(first);
        bool Linked(Preferences state,string a,string b){
            var task=state.WorkTasks.Single();
            var todo=state.Todos.Single();
            return task.Id==taskId&&todo.TaskId==taskId&&todo.Path==a&&
                task.Paths.SequenceEqual(new[]{a,b})&&todo.Paths!.SequenceEqual(task.Paths)&&
                state.Pins.Single()==a&&state.Recent.Single()==a;
        }
        static bool Blocked(Workspace.UndoResult result)=>result.Changes.Count==0&&result.Issues.Count==1;
        static bool Restored(Workspace.UndoResult result,string from,string to)=>
            result.Issues.Count==0&&result.Changes.Count==1&&result.Changes[0].From==from&&
            result.Changes[0].To==to&&!Path.Exists(from)&&Path.Exists(to);

        var placedA=files.EditPath(first,target,true,"both");
        var placedB=files.EditPath(second,target,true,"both");
        ok(!File.Exists(first)&&!File.Exists(second)&&Linked(files.State,placedA,placedB),
            "multi-source move updates task, todo, pin and recent paths");
        var moved=files.EditPath(placedA,right,true,"next");
        var renamed=files.EditPath(moved,"定稿",false,"rename");
        ok(Path.GetFileName(renamed)=="定稿.txt"&&Linked(files.State,renamed,placedB),
            "rename after second move preserves extension and links");
        ok(Blocked(files.UndoFiles([renamed]))&&File.Exists(renamed)&&!File.Exists(moved),
            "open draft blocks undo without losing the pending step");
        ok(Restored(files.UndoFiles([]),renamed,moved)&&Linked(files.State,moved,placedB),
            "retry restores exact multi-dot name and associations");
        ok(Restored(files.UndoFiles([]),moved,placedA)&&Linked(files.State,placedA,placedB),
            "undo walks back one operation at a time");

        File.WriteAllText(second,"unrelated");
        var partial=files.UndoFiles([]);
        ok(partial.Changes.Count==1&&partial.Issues.Count==1&&File.ReadAllText(second)=="unrelated"&&
            File.ReadAllText(placedB)=="second"&&File.ReadAllText(first)=="first"&&!File.Exists(placedA)&&
            Linked(files.State,first,placedB),"batch undo preserves conflicting file and restores other source");
        File.Move(second,Path.Combine(right,"保留.txt"));
        ok(Restored(files.UndoFiles([]),placedB,second)&&File.ReadAllText(second)=="second"&&
            Linked(new Workspace(data,[root]).State,first,second),
            "retry restores only blocked item and persists original links across reload");

        var movedFolder=files.EditPath(left,target,true,"folder");
        var nested=Path.Combine(movedFolder,Path.GetFileName(first));
        ok(Linked(files.State,nested,second)&&Blocked(files.UndoFiles([nested]))&&File.Exists(nested),
            "nested draft protects containing folder during undo");
        ok(Restored(files.UndoFiles([]),movedFolder,left)&&Linked(files.State,first,second),
            "folder undo restores descendant links");

        var current=files.EditPath(first,target,true,"replace");
        var original=Path.Combine(target,"原件.txt");
        File.Move(current,original);
        File.WriteAllText(current,"other");
        File.SetLastWriteTimeUtc(current,File.GetLastWriteTimeUtc(original));
        ok(Blocked(files.UndoFiles([]))&&!File.Exists(first)&&File.ReadAllText(current)=="other"&&
            File.ReadAllText(original)=="first","same-size replacement with matching modification time stays untouched");
        File.Move(current,Path.Combine(target,"替换件.txt"));
        File.Move(original,current);
        ok(Restored(files.UndoFiles([]),current,first)&&File.ReadAllText(first)=="first",
            "retry after restoring original identity");

        var copy=Path.Combine(target,"副本.txt");
        File.Copy(first,copy);
        files.RecordAdded([copy],"复制");
        File.AppendAllText(copy," edited");
        ok(Blocked(files.UndoFiles([]))&&File.ReadAllText(copy)=="first edited"&&File.ReadAllText(first)=="first",
            "modified copy cannot be removed by undo");
    }
}
