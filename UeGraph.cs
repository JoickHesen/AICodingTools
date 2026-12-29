using System.Text.Json;

namespace NexusStudio;

// One read-only snapshot. Paths supplied by the renderer are never used to open files.
internal sealed class UeGraph {
    internal record Declaration(string Name,int Line);
    internal record Node(string Name,string Type,string Path,string Detail,int Lines=0,int PreferredLine=1,
        List<Declaration>? Declarations=null);
    internal record Edge(int From,int To,string Kind,int Line,string Why,int DeclarationLine);
    internal record Missing(int From,string Kind,string Target);
    public string Id {get;}=Guid.NewGuid().ToString("N");
    public string Name {get;}
    public string Engine {get;}
    public List<Node> Nodes {get;}=[];
    public List<Edge> Links {get;}=[];
    public List<string> Warnings {get;}=[];
    public int WarningCount {get;private set;}
    public int Packages {get;private set;}
    public int Parsed {get;private set;}
    public int Unresolved {get;private set;}
    public List<Missing> MissingLinks {get;}=[];
    public string ProjectPath {get;}
    readonly string root;
    const int MaxFiles=30000,MaxEdges=100000;
    static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;

    UeGraph(string project) {
        ProjectPath=PlainPath(project);
        if(!Eq.Equals(Path.GetExtension(ProjectPath),".uproject"))throw new IOException("请选择 .uproject 文件");
        root=Path.GetDirectoryName(ProjectPath)!;
        Name=Path.GetFileNameWithoutExtension(ProjectPath);
        using var file=File.OpenRead(ProjectPath);
        if(file.Length>4*1024*1024)throw new InvalidDataException("工程描述文件过大");
        using var json=JsonDocument.Parse(file,new(){AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
        var descriptor=json.RootElement;
        if(descriptor.ValueKind!=JsonValueKind.Object||!descriptor.TryGetProperty("FileVersion",out var version)||version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out _))
            throw new InvalidDataException("无效的 UE 工程描述文件");
        Engine=descriptor.S("EngineAssociation");
    }
    static string PlainPath(string input) {
        if(!Path.IsPathFullyQualified(input)||input.StartsWith(@"\\")||input.IndexOf(':',2)>=0)
            throw new IOException("请选择本机工程文件");
        var path=Path.GetFullPath(input);
        if(path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)!).DriveType==DriveType.Network)
            throw new IOException("暂不支持网络工程");
        for(string? p=path;p!=null;p=Path.GetDirectoryName(p)){
            if(File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))throw new IOException("不读取链接或重解析点");
        }
        return path;
    }
    internal string Locate(int index) {
        if((uint)index>=Nodes.Count)throw new IOException("图谱节点已失效");
        string path=PlainPath(Path.Combine(root,Nodes[index].Path));
        if(!File.Exists(path))throw new IOException("文件已移走，请重新分析");
        return path;
    }
    internal (string Folder,string File,int Line,int Column) CodeLocation(int index,int line) {
        if((uint)index>=Nodes.Count||Nodes[index].Type!="code")throw new IOException("请选择本次分析中的源码文件");
        var node=Nodes[index];
        if(line==0)line=node.PreferredLine;
        if(line<1||line>Math.Max(1,node.Lines)||
            (line!=node.PreferredLine&&node.Declarations?.Any(d=>d.Line==line)!=true&&
             !Links.Any(e=>(e.From==index&&e.Line==line)||(e.To==index&&e.DeclarationLine==line))))
            throw new IOException("行号不在本次索引的源码位置中");
        string path=Locate(index);
        using var file=File.OpenRead(path);
        if(file.Length>4*1024*1024)throw new IOException("文件超过 4 MiB，无法定位");
        using var reader=new StreamReader(file);
        for(int i=1;i<=line;i++){
            string? value=reader.ReadLine();
            if(value==null){
                if(i==1&&node.Lines==0&&file.Length==0)return (root,path,1,1);
                break;
            }
            if(i!=line)continue;
            int column=0;
            while(column<value.Length&&char.IsWhiteSpace(value[column]))column++;
            if(column<value.Length)return (root,path,line,column+1);
            if(line==1&&node.PreferredLine==1)return (root,path,1,1);
        }
        throw new IOException("源码位置已变化，请重新分析");
    }
    internal object Excerpt(int index,int line) {
        string path=Locate(index);
        if(Nodes[index].Type!="code"||line<1)throw new IOException("请选择源码文件");
        using var file=File.OpenRead(path);
        if(file.Length>4*1024*1024)throw new IOException("文件超过 4 MiB，无法预览");
        using var reader=new StreamReader(file);
        int first=Math.Max(1,line-7);
        var lines=new List<string>();
        for(int i=1;i<=line+20&&reader.ReadLine() is string value;i++){
            if(i>=first)lines.Add(value.Length>400?value[..400]+"…":value);
        }
        if(lines.Count<=line-first)throw new IOException("文件内容已变化，请重新分析");
        return new{first,lines,line,node=index,name=Nodes[index].Path,index=Id};
    }
    void Warn(string message) {
        WarningCount++;
        if(Warnings.Count<30)Warnings.Add(message.Length>320?message[..320]+"…":message);
    }
    static bool Recoverable(Exception ex)=>ex is IOException or UnauthorizedAccessException or InvalidDataException;

    // Descend explicitly so links, junctions and inaccessible subtrees are reported and skipped.
    void Enumerate(string folder,HashSet<string> extensions,List<string> files,CancellationToken ct,bool findPlugins=false) {
        var start=Path.Combine(root,folder);
        if(!Directory.Exists(start))return;
        var pending=new Stack<(string Path,bool Discover)>();
        pending.Push((start,findPlugins));
        int visited=0;
        while(pending.TryPop(out var current)){
            var (dir,discover)=current;
            ct.ThrowIfCancellationRequested();
            if(++visited>50000)throw new IOException("目录数量超出分析上限");
            try{
                if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)){
                    Warn("已跳过链接目录 "+Path.GetRelativePath(root,dir));continue;
                }
                bool plugin=false;
                List<DirectoryInfo>? children=discover?[]:null;
                foreach(var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
                    ct.ThrowIfCancellationRequested();
                    if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                        Warn("已跳过链接 "+Path.GetRelativePath(root,entry.FullName));continue;
                    }
                    if(entry is DirectoryInfo child){
                        if(Eq.Equals(entry.Name,"Intermediate")||Eq.Equals(entry.Name,"Binaries")||Eq.Equals(entry.Name,".git"))continue;
                        if(discover)children!.Add(child);
                        else pending.Push((child.FullName,false));
                    }else if(discover){
                        if(Eq.Equals(entry.Extension,".uplugin"))plugin=true;
                    }else if(extensions.Contains(entry.Extension)){
                        files.Add(entry.FullName);
                        if(files.Count>MaxFiles)throw new InvalidOperationException($"单次最多分析 {MaxFiles} 个文件");
                    }
                }
                // Group directories may be nested. A descriptor activates its own
                // Source once, regardless of how many descriptors are present.
                if(children!=null)foreach(var child in children){
                    if(!plugin||Eq.Equals(child.Name,"Plugins"))pending.Push((child.FullName,true));
                    else if(Eq.Equals(child.Name,"Source"))pending.Push((child.FullName,false));
                }
            }catch(Exception e)when(Recoverable(e)){Warn(Path.GetRelativePath(root,dir)+" · "+e.Message);}
        }
        files.Sort(Eq);
    }
    static string PackageName(string path) {
        // Tag values can include an export class prefix, an object name and a subobject.
        int quote=path.IndexOf('\'');
        if(quote>=0)path=path[(quote+1)..].TrimEnd('\'');
        int dot=path.IndexOf('.');
        return dot<0?path:path[..dot];
    }
    internal static UeGraph Scan(string project,CancellationToken ct,IProgress<string>? progress=null) {
        var graph=new UeGraph(project);
        graph.Build(ct,progress);
        return graph;
    }
    void Build(CancellationToken ct,IProgress<string>? progress) {
        var source=new List<string>();
        var content=new List<string>();
        progress?.Report("正在列出 Source、插件源码和 Content 中的文件");
        var codeExtensions=new HashSet<string>(Eq){".h",".hpp",".hxx",".hh",".cpp",".inl",".ipp",".cc",".cxx",".c",".mm"};
        Enumerate("Source",codeExtensions,source,ct);
        Enumerate("Plugins",codeExtensions,source,ct,findPlugins:true);
        Enumerate("Content",new(Eq){".uasset",".umap"},content,ct);
        if(source.Count+content.Count>MaxFiles)throw new IOException($"单次最多分析 {MaxFiles} 个文件");
        if(source.Count+content.Count==0)throw new IOException("未在 Source、插件源码或 Content 中找到可分析的工程文件");
        Packages=content.Count;
        var lookup=new Dictionary<string,int>(Eq);
        var types=new Dictionary<string,(int Index,int Line)>(Eq);
        foreach(var path in source.Concat(content)){
            string relative=Path.GetRelativePath(root,path).Replace('\\','/');
            int index=Nodes.Count;
            bool code=index<source.Count;
            lookup.Add(path,index);
            if(!code){
                var key="/Game/"+Path.ChangeExtension(relative["Content/".Length..],null);
                if(!lookup.TryAdd(key,index)){lookup[key]=-1;Warn("包名重复 "+key);}
            }
            Nodes.Add(new(Path.GetFileName(path),code?"code":Eq.Equals(Path.GetExtension(path),".umap")?"map":"asset",relative,
                code?(Path.GetExtension(path).ToLowerInvariant() is ".cpp" or ".cc" or ".cxx" or ".c" or ".mm"?"实现文件":"头文件"):"未能解析包元数据"));
        }
        var seen=new HashSet<(int,int,string)>();
        void MissingTarget(int from,string kind,string target) {
            Unresolved++;
            if(MissingLinks.Count<100)MissingLinks.Add(new(from,kind,target));
        }
        void Link(int from,int to,string kind,int line,string why,int declarationLine=0) {
            if(to<0){MissingTarget(from,kind,why);return;}
            if(from==to||!seen.Add((from,to,kind)))return;
            if(Links.Count>=MaxEdges)throw new InvalidOperationException($"关系超过 {MaxEdges} 条，已停止分析");
            Links.Add(new(from,to,kind,line,why.Length>240?why[..240]+"…":why,declarationLine));
        }
        progress?.Report($"正在分析 {source.Count} 个 C++ 文件");
        UeSource.Index(source,root,(name,file,type,line)=>{
            int id=lookup[file];
            types.Add(name,(id,line));
            var node=Nodes[id];
            if(node.Detail.Length<4096)Nodes[id]=node with {Detail=node.Detail+$"\n{type} · 第 {line} 行"};
        },(from,to,kind,line,evidence)=>{
            if(lookup.TryGetValue(to,out var id))Link(lookup[from],id,kind,line,evidence);
            else if(to.StartsWith("/Game/",StringComparison.OrdinalIgnoreCase))MissingTarget(lookup[from],kind,to);
        },Warn,ct,(path,lines,preferred)=>{
            int id=lookup[path];
            Nodes[id]=Nodes[id] with {Lines=lines,PreferredLine=preferred};
        },(path,name,line)=>{
            int id=lookup[path];
            var node=Nodes[id];
            if(node.Declarations is { } list)list.Add(new(name,line));
            else Nodes[id]=node with {Declarations=[new(name,line)]};
        });
        foreach(var (path,i) in content.Select((p,i)=>(p,i))){
            ct.ThrowIfCancellationRequested();
            if(i%100==0)progress?.Report($"读取资产包元数据  {i+1} / {Packages}");
            int from=lookup[path];
            var node=Nodes[from];
            UePackage package;
            try{package=UePackage.Read(path);}
            catch(Exception e)when(Recoverable(e)){Warn(node.Path+" · "+e.Message);continue;}
            Parsed++;
            string type=package.ClassName.EndsWith("Blueprint",StringComparison.OrdinalIgnoreCase)?"bp":node.Type;
            string detail=package.ClassName.Length>0?package.ClassName:"未标注资产类型";
            if(package.ParentClass.Length>0)detail+="\n父类  "+package.ParentClass;
            if(package.NativeParentClass.Length>0&&package.NativeParentClass!=package.ParentClass)detail+="\n原生基类  "+package.NativeParentClass;
            Nodes[from]=node with {Type=type,Detail=detail};
            void Reference(string target,string kind){
                var key=PackageName(target);
                if(!key.StartsWith("/Game/",StringComparison.OrdinalIgnoreCase))return;
                if(lookup.TryGetValue(key,out var to))Link(from,to,kind,0,target);
                else MissingTarget(from,kind,key);
            }
            void Parent(string value,string kind) {
                if(string.IsNullOrEmpty(value))return;
                int quote=value.IndexOf('\'');
                var key=(quote<0?value:value[(quote+1)..]).TrimEnd('\'');
                if(types.TryGetValue(key,out var to))Link(from,to.Index,kind,0,key,to.Line);
                else Reference(key,kind);
            }
            Parent(package.ParentClass,"parent");
            if(package.NativeParentClass!=package.ParentClass)Parent(package.NativeParentClass,"native");
            if(types.TryGetValue(package.ClassPath,out var declaration))
                Link(from,declaration.Index,"class",0,package.ClassPath,declaration.Line);
            foreach(string name in package.Imports)Reference(name,"import");
            foreach(string name in package.SoftReferences)Reference(name,"soft");
        }
        ct.ThrowIfCancellationRequested();
    }
}
