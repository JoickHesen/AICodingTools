using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NexusStudio;

internal record Todo(string Id, string Title, string Due, bool Important, string Path, string Source, bool Done, long Created);
internal record Entry(string Name, string Path, bool IsDir, string Kind, long Size, long Updated, bool Link);
internal record FolderList(List<Entry> Files, int Skipped, bool Limited, string Path);
internal record Place(string Path, bool Available, bool Default);
internal sealed class Preferences {
    public Dictionary<string,string> Notes { get; set; } = new();
    public Dictionary<string,double> Ratios { get; set; } = new();
    public int Schema { get; set; } = 1;
    public List<string> Extra { get; set; } = [];
    public List<string> Pins { get; set; } = [];
    public List<string> Recent { get; set; } = [];
    public string Last { get; set; } = "";
    public List<Todo> Todos { get; set; } = [];
    public List<string> Seen { get; set; } = [];
    public string Bot { get; set; } = "技术总监";
    public bool Sync { get; set; } = true;
    public string Theme { get; set; } = "system";
    public string Accent { get; set; } = "violet";
    public int Zoom { get; set; } = 100;
    public bool CompactRows { get; set; }
    public bool StartInbox { get; set; } = true;
}

internal static class Json {
    internal static readonly JsonSerializerOptions Opt = new(JsonSerializerDefaults.Web);
    internal static string S(this JsonElement e, string key) =>
        e.TryGetProperty(key, out var a) && a.ValueKind==JsonValueKind.String ? a.GetString()??"" : "";
    internal static bool B(this JsonElement e, string key) =>
        e.TryGetProperty(key,out var a)&&a.ValueKind==JsonValueKind.True;
}

internal sealed partial class Workspace {
    readonly string file;
    readonly string[] defaults;
    static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;
    public Preferences State { get; private set; } = new();
    public string Warning { get; private set; } = "";
    public Workspace(string data, string[]? roots=null) {
        defaults=roots??[@"G:\工作文件",@"G:\项目资产"];
        Directory.CreateDirectory(data);
        file=Path.Combine(data,"workspace.json");
        if(File.Exists(file)) {
            try {State=Read(file);}
            catch {
                string recovered=file+".bak";
                if(!File.Exists(recovered))throw new InvalidDataException("本地记录无法读取，已保留原文件，请检查 "+file);
                State=Read(recovered);
                string bad=file+"."+DateTime.UtcNow.Ticks+".unreadable";
                File.Move(file,bad);
                File.Copy(recovered,file,false);
                Warning="已恢复上次的可用备份，原文件保留在 "+bad;
            }
        }
        if(State.Last==""||!Allowed(State.Last)||!Directory.Exists(State.Last))
            State.Last=Roots.FirstOrDefault(Directory.Exists)??defaults[0];
    }
    static Preferences Read(string path) {
        var root=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))?.AsObject()
            ??throw new InvalidDataException("偏好记录为空");
        // A malformed theme must not invalidate unrelated workspace records.
        foreach(var key in root.Select(kv=>kv.Key).Where(k=>k.Equals("theme",StringComparison.OrdinalIgnoreCase)).ToArray()){
            if(root[key] is not System.Text.Json.Nodes.JsonValue value ||
               !value.TryGetValue<string>(out var theme) || theme is not ("dark" or "light" or "system"))
                root[key]="system";
        }
        var p=root.Deserialize<Preferences>(Json.Opt);
        if(p==null || p.Schema!=1 || p.Pins==null || p.Recent==null || p.Todos==null || p.Extra==null || p.Seen==null)
            throw new InvalidDataException("数据格式不支持");
        return p;
    }
    void Commit(Action<Preferences> change) {
        var copy=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(State,Json.Opt),Json.Opt)!;
        change(copy);
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            JsonSerializer.Serialize(fs,copy,Json.Opt);
            fs.Flush(true);
        }
        if(File.Exists(file)) File.Replace(tmp,file,file+".bak");
        else File.Move(tmp,file);
        State=copy;
    }
    IEnumerable<string> Roots => defaults.Concat(State.Extra);
    public object Snapshot() => new {
        state=State, roots=Roots.Select(r=>new Place(r,Directory.Exists(r),defaults.Contains(r,Eq))).ToList(),
        dataDir=Path.GetDirectoryName(file), warning=Warning
    };
    static bool Within(string path,string root) =>
        Eq.Equals(path,root)||path.StartsWith(Path.TrimEndingDirectorySeparator(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    bool Allowed(string path)=>Roots.Any(r=>Within(path,r));
    public string Check(string input,bool folder=false) {
        if(string.IsNullOrWhiteSpace(input)||!Path.IsPathFullyQualified(input)||input.StartsWith(@"\\")||input.IndexOf(':',2)>=0)
            throw new IOException("请选择本机目录中的文件或文件夹");
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
        var root=Roots.Where(r=>Within(path,r)).OrderByDescending(r=>r.Length).FirstOrDefault()??throw new IOException("目标不属于已添加的工作目录");
        if(!Directory.Exists(root))throw new DirectoryNotFoundException("工作目录暂不可用，请检查磁盘连接或切换目录");
        for(string? p=path;p!=null;p=Path.GetDirectoryName(p)) {
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("为避免跨目录访问，链接和重解析点请在资源管理器中处理");
            if(Eq.Equals(p,root))break;
        }
        if(folder&&!Directory.Exists(path))throw new DirectoryNotFoundException("文件夹已移动或无权访问，请刷新");
        return path;
    }
    public void AddRoot(string input) {
        string p=Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
        if(!Directory.Exists(p)||p.StartsWith(@"\\")||File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("请选择有效的本机文件夹");
        if(!Roots.Contains(p,Eq))Commit(x=>x.Extra.Add(p));
    }
    public void RemoveRoot(string path) {
        if(!State.Extra.Contains(path,Eq))throw new IOException("仅可移除自行添加的工作目录");
        Commit(x=>{x.Extra.RemoveAll(v=>Eq.Equals(v,path));
            bool Available(string p)=>defaults.Concat(x.Extra).Any(r=>Within(p,r));
            x.Pins.RemoveAll(v=>!Available(v));x.Recent.RemoveAll(v=>!Available(v));
            if(!Available(x.Last))x.Last=defaults[0];});
    }
    public void SaveLayout(JsonElement args){
        var values=new Dictionary<string,double>();
        var input=args.GetProperty("ratios");
        foreach(var id in new[]{"leftSplit","rightSplit","mailSplit","replySplit","jobSplit"}){
            if(input.TryGetProperty(id,out var value)&&value.TryGetDouble(out var n)&&n>0&&n<1)values[id]=n;
        }
        Commit(x=>x.Ratios=values);
    }
    public void Visit(string p){if(!Eq.Equals(p,State.Last))Commit(x=>x.Last=p);}
    public void Pin(string path) {
        if(State.Pins.Contains(path,Eq))Commit(x=>x.Pins.RemoveAll(v=>Eq.Equals(v,path)));
        else {var p=Check(path);Commit(x=>x.Pins.Insert(0,p));}
    }
    public void Remember(string p) {
        Commit(x=>{x.Recent.RemoveAll(v=>Eq.Equals(v,p));x.Recent.Insert(0,p);x.Recent=x.Recent.Take(24).ToList();});
    }
    static string Kind(string path)=>Path.GetExtension(path).ToLowerInvariant() switch {
        ".doc" or ".docx" or ".ppt" or ".pptx" or ".pdf" or ".md" or ".txt" or ".xlsx" or ".xls" or ".csv" or ".rtf" => "文档",
        ".mov" or ".avi" or ".mp4" or ".wmv" or ".webm" or ".mkv" or ".m4v" => "视频",
        ".jpg" or ".jpeg" or ".gif" or ".png" or ".exr" or ".webp" or ".bmp" or ".psd" or ".ai" or ".tga" or ".tif" => "图片",
        ".uasset" or ".umap" or ".fbx" or ".obj" or ".usd" or ".glb" or ".gltf" or ".blend" or ".max" or ".dwg" or ".aac" or ".flac" or ".wav" or ".mp3" or ".abc" or ".mat" => "资产",
        ".uproject" or ".zip" or ".rar" or ".7z" or ".exe" or ".apk" or ".pak" or ".utoc" or ".ucas" => "Demo",
        ".h" or ".cpp" or ".cs" or ".py" or ".js" or ".json" or ".ts" or ".ini" or ".html" or ".css" or ".sln" => "代码",
        _=>"其他"
    };
    public FolderList List(string input,string q,bool recurse,bool dirsOnly,CancellationToken cancel) {
        var start=Check(input,true);var todo=new Queue<string>();todo.Enqueue(start);
        int skipped=0,scanned=0;bool limited=false;
        var found=new List<Entry>();
        while(todo.Count>0&&!limited){
            var dir=todo.Dequeue();
            try {
                foreach(var f in new DirectoryInfo(dir).EnumerateFileSystemInfos()) {
                    cancel.ThrowIfCancellationRequested();
                    if(++scanned>40000||found.Count>=2000){limited=true;break;}
                    try {
                        var attrs=f.Attributes;
                        if((attrs&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                        bool folder=attrs.HasFlag(FileAttributes.Directory),link=attrs.HasFlag(FileAttributes.ReparsePoint);
                        if(folder&&!link&&recurse&&q!=""&&!dirsOnly)todo.Enqueue(f.FullName);
                        if(dirsOnly&&(!folder||link))continue;
                        if(!f.Name.Contains(q,StringComparison.OrdinalIgnoreCase))continue;
                        found.Add(new(f.Name,f.FullName,folder,folder?"文件夹":Kind(f.Name),folder||link?0:((FileInfo)f).Length,
                            new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds(),link));
                    }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){skipped++;}
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                if(Eq.Equals(dir,start))throw;skipped++;
            }
        }
        return new(found.OrderByDescending(x=>x.IsDir).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList(),skipped,limited,start);
    }
    static string GoodName(string raw) {
        var s=raw.Trim();
        if(s is "" or "." or ".." || s.Length>200||s.EndsWith('.')||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
           Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase))
           throw new IOException("请使用有效的 Windows 名称，不要包含路径或保留字符");
        return s;
    }
    public string NewDirectory(string input,string name){
        string dest=Path.Combine(Check(input,true),GoodName(name));
        if(Directory.Exists(dest)||File.Exists(dest))throw new IOException("当前目录已经有同名项目");
        Directory.CreateDirectory(dest);return dest;
    }
    // Rename regular files only. Folder redirects can break UE references.
    public string Rename(string input,string stem){
        var src=Check(input);if(!File.Exists(src))throw new IOException("只能重命名普通文件");
        string dest=Path.Combine(Path.GetDirectoryName(src)!,GoodName(stem)+Path.GetExtension(src));
        if(Eq.Equals(dest,src))return src;
        if(File.Exists(dest)||Directory.Exists(dest))throw new IOException("目标已存在，不会覆盖");
        File.Move(src,dest,false);
        try{
            Commit(x=>{
                if(x.Notes.Remove(src,out var note))x.Notes[dest]=note;
                x.Pins=x.Pins.Select(v=>Eq.Equals(v,src)?dest:v).ToList();
                x.Recent=x.Recent.Select(v=>Eq.Equals(v,src)?dest:v).ToList();
                x.Todos=x.Todos.Select(t=>Eq.Equals(t.Path,src)?t with{Path=dest}:t).ToList();
            });
        }catch(Exception ex){throw new IOException("已更名，但关联记录未能更新。"+ex.Message);}
        return dest;
    }
    public object Import(string input,string[] selected) {
        var dir=Check(input,true);var done=new List<string>();var issues=new List<string>();
        foreach(string source in selected){
            try{
                if(!File.Exists(source)||File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))throw new IOException("不支持链接或无效的文件");
                var dest=Path.Combine(dir,Path.GetFileName(source));
                if(Eq.Equals(Path.GetFullPath(source),dest))throw new IOException("已经在目标目录内");
                int i=1;
                while(Directory.Exists(dest)||File.Exists(dest))
                    dest=Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+" ("+(i++)+")"+Path.GetExtension(source));
                File.Copy(source,dest,false);
                done.Add(Path.GetFileName(dest));
            }catch(Exception ex){issues.Add(Path.GetFileName(source)+"  "+ex.Message);}
        }
        return new {done,issues};
    }
    public void SaveTodo(JsonElement a){
        string id=a.S("id"),title=a.S("title").Trim(),due=a.S("due"),link=a.S("path"),source=a.S("source");
        if(title.Length is 0 or >300)throw new ArgumentException("待办标题长度为 1 到 300 个字");
        if(due!=""&&!DateOnly.TryParseExact(due,"yyyy-MM-dd",out _))throw new ArgumentException("请选择有效日期");
        var saved=State.Todos.Find(t=>t.Id==id);
        if(id!=""&&saved==null)throw new ArgumentException("找不到原待办，请刷新");
        if(link!=""&&!Eq.Equals(saved?.Path,link))Check(link);
        if(source!=""&&State.Todos.Any(t=>t.Source==source&&t.Id!=id&&!t.Done))throw new IOException("这条动态已有未完成的关联待办");
        var todo=new Todo(saved?.Id??Guid.NewGuid().ToString("N"),title,due,a.B("important"),link,source,
            a.B("done"),saved?.Created??DateTimeOffset.Now.ToUnixTimeMilliseconds());
        Commit(x=>{x.Todos.RemoveAll(t=>t.Id==todo.Id);x.Todos.Insert(0,todo);});
    }
    public void DeleteTodo(string id)=>Commit(x=>x.Todos.RemoveAll(t=>t.Id==id));
    public void MarkSeen(string id,bool read) => Commit(x=>{
        x.Seen.RemoveAll(i=>i==id);if(read)x.Seen.Insert(0,id);x.Seen=x.Seen.Take(600).ToList();
    });
    public void Settings(JsonElement input) {
        string bot=input.S("bot"), theme=input.S("theme"), accent=input.S("accent");
        if(string.IsNullOrWhiteSpace(bot)||bot.StartsWith('-')||bot.Length>80)throw new ArgumentException("请选择机器人");
        if(theme is not ("dark" or "light" or "system") ||
            accent is not ("violet" or "blue" or "jade" or "amber" or "rose") ||
            !input.TryGetProperty("zoom",out var value) || !value.TryGetInt32(out int zoom) ||
            zoom is not (85 or 90 or 100 or 110 or 120 or 125))
            throw new ArgumentException("请选择支持的主题、颜色和缩放比例");
        Commit(p=>{
            p.Bot=bot;
            p.Sync=input.B("sync");
            p.Theme=theme;
            p.Accent=accent;
            p.Zoom=zoom;
            p.CompactRows=input.B("compactRows");
            p.StartInbox=input.B("startInbox");
        });
    }
}
