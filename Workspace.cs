using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NexusStudio;

internal record Todo(string Id, string Title, string Due, bool Important, string Path, string Source, bool Done, long Created,string[]? Paths=null,string TaskId="");
internal record Entry(string Name, string Path, bool IsDir, string Kind, long Size, long Updated, bool Link);
internal record FolderList(List<Entry> Files, int Skipped, bool Limited, string Path);
internal record Place(string Path, bool Available, bool Default);
internal record ThreadFlags(bool Pinned=false,bool Favorite=false,string Archived="",string Accepted="");
internal sealed class Preferences {
    public Dictionary<string,ThreadFlags> Threads {get;set;}=new();
    public Dictionary<string,string> Notes { get; set; } = new();
    public Dictionary<string,string> Shortcuts {get;set;} = new();
    public Dictionary<string,string> FileIcons {get;set;} = new();
    public Dictionary<string,string> ControlColors {get;set;} = new();
    public Dictionary<string,FolderTask> FolderTasks {get;set;} = new();
    public Dictionary<string,double> Ratios { get; set; } = new();
    public int Schema { get; set; } = 1;
    public List<string> Extra { get; set; } = [];
    public List<string> Pins { get; set; } = [];
    public List<string> Recent { get; set; } = [];
    public string Last { get; set; } = "";
    public List<WorkTask> WorkTasks {get;set;} = [];
    public List<Todo> Todos { get; set; } = [];
    public List<string> Seen { get; set; } = [];
    public string Bot { get; set; } = "技术总监";
    public bool Sync { get; set; } = true;
    public string Theme { get; set; } = "system";
    public string Accent { get; set; } = "violet";
    public int Zoom { get; set; } = 100;
    public bool CompactRows { get; set; }
    public bool ReduceMotion { get; set; }
    public bool StartInbox { get; set; } = true;
    public bool PreviewOnDoubleClick { get; set; }
    public bool CheckUpdates { get; set; }
    public bool InstallUpdates { get; set; }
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
        UpgradeLinks(p);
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
    public void AddRoot(string input)=>AddRoots([input]);
    public string[] AddRoots(IEnumerable<string> inputs){
        var paths=inputs.Select(input=>{
            if(!Path.IsPathFullyQualified(input)||input.StartsWith(@"\\")||input.IndexOf(':',2)>=0)
                throw new IOException("请指定本机文件夹的完整路径");
            var p=Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
            if(!Directory.Exists(p)||File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("请选择已存在的本机普通文件夹，不支持文件或链接");
            return Roots.FirstOrDefault(root=>Eq.Equals(root,p))??p;
        }).Distinct(Eq).ToArray();
        if(paths.Length==0)throw new IOException("请选择要添加的文件夹");
        var added=paths.Except(Roots,Eq).ToList();
        if(added.Count>0)Commit(x=>x.Extra.AddRange(added));
        return paths;
    }
    public void RemoveRoot(string path) {
        if(!State.Extra.Contains(path,Eq))throw new IOException("仅可移除自行添加的工作目录");
        Commit(x=>{x.Extra.RemoveAll(v=>Eq.Equals(v,path));
            bool Available(string p)=>defaults.Concat(x.Extra).Any(r=>Within(p,r));
            x.Pins.RemoveAll(v=>!Available(v));x.Recent.RemoveAll(v=>!Available(v));
            if(!Available(x.Last))x.Last=defaults.Concat(x.Extra).FirstOrDefault(Directory.Exists)??defaults[0];});
    }
    public void SaveLayout(JsonElement args){
        var values=new Dictionary<string,double>();
        var input=args.GetProperty("ratios");
        foreach(var id in new[]{"leftSplit","rightSplit","projectSplit","mailSplit","replySplit","jobSplit"}){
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
        if(s!=raw||s is "" or "." or ".." || s.Length>200||s.EndsWith('.')||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
           Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(\.|$)",RegexOptions.IgnoreCase))
           throw new IOException("请使用有效的 Windows 名称，不要包含路径或保留字符");
        return s;
    }
    public string NewDirectory(string input,string name,string suffix=""){
        if(suffix is not ("" or ".md" or ".txt"))throw new IOException("不支持此类型");
        string dest=Path.Combine(Check(input,true),GoodName(name)+suffix);
        if(Directory.Exists(dest)||File.Exists(dest))throw new IOException("当前目录已经有同名项目");
        if(suffix=="")Directory.CreateDirectory(dest);
        else File.Open(dest,FileMode.CreateNew,FileAccess.Write).Dispose();
        return dest;
    }
    const int MaxNote=4*1024*1024;
    static string Revision(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    public object Markdown(string path,string? value=null,string? revision=null){
        var p=Check(path);
        if(!Path.GetExtension(p).Equals(".md",StringComparison.OrdinalIgnoreCase))throw new IOException("仅支持 Markdown");
        using var source=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(source.Length>MaxNote)throw new IOException("速记仅支持 4 MB 以内的 UTF-8 文档");
        var bytes=new byte[source.Length];
        source.ReadExactly(bytes);
        var current=Revision(bytes);
        bool bom=bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble);
        var utf8=new System.Text.UTF8Encoding(false,true);
        var text=utf8.GetString(bytes.AsSpan(bom?3:0));
        if(value==null)return new{text,revision=current};
        if(revision!=current)throw new IOException("文件已被外部修改，未覆盖。请复制草稿后再重新载入");
        var newline=text.Contains("\r\n")?"\r\n":text.Contains('\r')&&!text.Contains('\n')?"\r":"\n";
        var output=utf8.GetBytes((bom?"\uFEFF":"")+value.ReplaceLineEndings(newline));
        if(output.Length>MaxNote)throw new IOException("超过 4 MB，未保存");
        var temp=Path.Combine(Path.GetDirectoryName(p)!,Path.GetRandomFileName());
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
            try{stream.Write(output);stream.Flush(true);}
            catch{stream.Dispose();File.Delete(temp);throw;}
        }
        try{
            if(Revision(File.ReadAllBytes(Check(p)))!=current)throw new IOException("文件已变化，未覆盖");
            File.Replace(temp,p,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
        return new{revision=Revision(output)};
    }
    public string RegularFile(string input){
        var path=Check(input);
        if(!File.Exists(path))throw new IOException("仅支持普通文件");
        return path;
    }
    internal string DeletionTarget(string input,bool folder){
        var path=folder?Check(input,true):RegularFile(input);
        if(folder&&(Roots.Any(r=>Within(r,path))||Within(file,path)||Within(AppContext.BaseDirectory,path)))
            throw new IOException("不能删除工作根目录、包含工作根目录的文件夹或程序所在目录");
        if(Eq.Equals(path,file)||Eq.Equals(path,file+".bak")||Within(path,Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)))
            throw new IOException("程序或数据文件受保护");
        return path;
    }
    string ForgetRemoved(string path){
        bool Removed(string p)=>Within(p,path);
        string warning="";
        try{
            Commit(x=>{
                x.Recent.RemoveAll(Removed);
                MapWorkPaths(x,p=>Removed(p)?"":p);
                x.Pins.RemoveAll(Removed);
                if(Removed(x.Last))x.Last=Path.GetDirectoryName(path)!;
            });
        }catch(Exception ex){warning="已删除，但关联记录未更新。"+ex.Message;}
        return warning;
    }
    public ImportResult Import(string input,string[] selected) {
        var dir=Check(input,true);var done=new List<string>();var issues=new List<string>();
        foreach(string source in selected){
            try{
                if(!Path.IsPathFullyQualified(source)||source.StartsWith(@"\\")||!File.Exists(source)||File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))throw new IOException("仅支持本机普通文件，不支持文件夹和链接");
                var dest=Path.Combine(dir,Path.GetFileName(source));
                int i=1;
                while(Directory.Exists(dest)||File.Exists(dest))
                    dest=Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+" ("+(i++)+")"+Path.GetExtension(source));
                File.Copy(source,dest,false);
                done.Add(Path.GetFileName(dest));
            }catch(Exception ex){issues.Add(Path.GetFileName(source)+"  "+ex.Message);}
        }
        return new(done,issues);
    }
    public void SaveTodo(JsonElement a){
        string id=a.S("id"),title=a.S("title").Trim(),due=a.S("due"),link=a.S("path"),source=a.S("source");
        if(title.Length is 0 or >300)throw new ArgumentException("待办标题长度为 1 到 300 个字");
        if(due!=""&&!DateOnly.TryParseExact(due,"yyyy-MM-dd",out _))throw new ArgumentException("请选择有效日期");
        var saved=State.Todos.Find(t=>t.Id==id);
        if(id!=""&&saved==null)throw new ArgumentException("找不到原待办，请刷新");
        var parent=a.TryGetProperty("taskId",out _)?a.S("taskId"):saved?.TaskId??"";
        if(parent!=""&&!State.WorkTasks.Any(t=>t.Id==parent))throw new IOException("所属工作任务不存在");
        string[] paths=a.TryGetProperty("paths",out _)?LinkPaths(a,saved?.Paths??[]):
            saved!=null&&Eq.Equals(saved.Path,link)?saved.Paths??[]:link==""?[]:[Check(link)];
        if(source!=""&&State.Todos.Any(t=>t.Source==source&&t.Id!=id&&!t.Done))throw new IOException("这条动态已有未完成的关联待办");
        var todo=new Todo(saved?.Id??Guid.NewGuid().ToString("N"),title,due,a.B("important"),link,source,
            a.B("done"),saved?.Created??DateTimeOffset.Now.ToUnixTimeMilliseconds(),paths,parent);
        todo=WithPaths(todo,paths);
        Commit(x=>{x.Todos.RemoveAll(t=>t.Id==todo.Id);x.Todos.Insert(0,todo);});
    }
    public void DeleteTodo(string id)=>Commit(x=>x.Todos.RemoveAll(t=>t.Id==id));
    public void Organize(string key,string version,string action){
        if(key.Length is 0 or >512||version.Length is 0 or >512)throw new IOException("会话信息无效");
        Commit(x=>{
            var flags=x.Threads.GetValueOrDefault(key)??new ThreadFlags();
            flags=action switch {
                "pin"=>flags with{Pinned=!flags.Pinned},
                "favorite"=>flags with{Favorite=!flags.Favorite},
                "archive"=>flags with{Archived=flags.Archived==version?"":version},
                "accept"=>flags with{Accepted=flags.Accepted==version?"":version},
                _=>throw new IOException("未知会话操作")
            };
            if(flags==new ThreadFlags())x.Threads.Remove(key);
            else x.Threads[key]=flags;
        });
    }
    public void MarkSeen(string[] ids,bool read) => Commit(x=>{
        var keys=ids.Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct().Take(600).ToHashSet();
        x.Seen.RemoveAll(keys.Contains);
        if(read)x.Seen.InsertRange(0,keys);
        x.Seen=x.Seen.Take(600).ToList();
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
            if(input.TryGetProperty("shortcuts",out var keys))
                p.Shortcuts=keys.Deserialize<Dictionary<string,string>>()??new();
            if(input.TryGetProperty("fileIcons",out var icons))
                p.FileIcons=icons.Deserialize<Dictionary<string,string>>()??new();
            if(input.TryGetProperty("controlColors",out var colors)){
                var palette=colors.Deserialize<Dictionary<string,string>>()??new();
                if(palette.Count>128||palette.Any(c=>!Regex.IsMatch(c.Key,@"\A(light|dark)\.[a-zA-Z]{1,32}\.(bg|ink)\z")||
                    c.Value is null||!Regex.IsMatch(c.Value,@"\A#[0-9a-fA-F]{6}\z")))
                    throw new ArgumentException("控件颜色格式无效");
                p.ControlColors=palette;
            }
            p.Bot=bot;
            p.Sync=input.B("sync");
            p.Theme=theme;
            p.Accent=accent;
            p.Zoom=zoom;
            p.CompactRows=input.B("compactRows");
            if(input.TryGetProperty("reduceMotion",out var motion) && motion.ValueKind is JsonValueKind.True or JsonValueKind.False)
                p.ReduceMotion=motion.GetBoolean();
            p.StartInbox=input.B("startInbox");
            if(input.TryGetProperty("previewOnDoubleClick",out var preview) && preview.ValueKind is JsonValueKind.True or JsonValueKind.False)
                p.PreviewOnDoubleClick=preview.GetBoolean();
            p.CheckUpdates=input.B("checkUpdates");
            p.InstallUpdates=p.CheckUpdates && input.B("installUpdates");
        });
    }
}
