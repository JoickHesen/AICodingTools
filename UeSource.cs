namespace NexusStudio;

// A lexical index, not a preprocessor. Only read files selected by the project
// enumerator. In particular, an #include never causes another file to be opened.
internal static class UeSource {
    const int MaxBytes=4*1024*1024, MaxTokens=250_000, MaxNames=250_000;
    static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
    readonly record struct Token(string Value,int Line);
    readonly record struct Reference(string File,string Target,string Kind,int Line,string Evidence);

    // A null entry means more than one header can satisfy the name.
    static void Register(Dictionary<string,string?> map,string name,string path){
        if(!map.TryAdd(name,path)&&!Paths.Equals(map[name],path))map[name]=null;
    }

    internal static void Index(IReadOnlyList<string> files,string projectRoot,
        Action<string,string,string,int> declare,Action<string,string,string,int,string> link,Action<string> warn,CancellationToken ct,
        Action<string,int,int>? fileInfo=null,Action<string,string,int>? symbol=null){
        var sources=new Dictionary<string,(string Module,bool Header)>(Paths);
        var headers=new Dictionary<string,string?>(Paths);
        var types=new Dictionary<string,string?>(StringComparer.Ordinal);
        var reflected=new Dictionary<string,string?>(Paths);
        var declarations=new Dictionary<string,(string Name,int Line)>(Paths);
        var references=new List<Reference>();
        foreach(var path in files){
            ct.ThrowIfCancellationRequested();
            var ext=Path.GetExtension(path).ToLowerInvariant();
            bool header=ext is ".h" or ".hpp" or ".hxx" or ".hh" or ".inl" or ".ipp";
            if(!header&&ext is not (".cpp" or ".cc" or ".cxx" or ".c" or ".mm"))continue;
            var parts=Path.GetRelativePath(projectRoot,path).Replace('\\','/').Split('/');
            int start=Array.FindIndex(parts,p=>Paths.Equals(p,"Source"))+1;
            string module=start<parts.Length-1?parts[start]:"";
            if(!sources.TryAdd(path,(module,header))||!header)continue;
            // UE includes can be module-qualified or relative to a public subdirectory.
            for(int i=Math.Max(start,parts.Length-24);i<parts.Length;i++)
                Register(headers,string.Join('/',parts,i,parts.Length-i),path);
            if(parts.Length>start+2&&Paths.Equals(parts[start+1],"Public"))
                Register(headers,module+"/"+string.Join('/',parts,start+2,parts.Length-start-2),path);
        }

        int ambiguous=0;
        void Resolve(Reference r){
            if(!types.TryGetValue(r.Target,out var target))return;
            if(target==null){ambiguous++;return;}
            if(!Paths.Equals(r.File,target))link(r.File,target,r.Kind,r.Line,r.Evidence);
        }
        // Keep bounded navigation labels separate from the deduplicated graph edges.
        int labelsLeft=100000;
        foreach(var (path,info) in sources.OrderByDescending(p=>p.Value.Header)){
            ct.ThrowIfCancellationRequested();
            string code;
            try{
                using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                long size=file.Length;
                if(size>MaxBytes){warn($"源码超过 4 MiB，已跳过 {Path.GetFileName(path)}");continue;}
                var bytes=new byte[(int)size];
                file.ReadExactly(bytes);
                using var reader=new StreamReader(new MemoryStream(bytes));
                code=reader.ReadToEnd();
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                warn($"无法读取源码 {Path.GetFileName(path)}");continue;
            }
            // Match ReadLine for CRLF, LF, CR and a final unterminated line.
            if(code.Contains('\r'))code=code.Replace("\r\n","\n").Replace('\r','\n');
            int lines=code.AsSpan().Count('\n')+(code.Length>0&&code[^1]!='\n'?1:0);
            void Include(string include,int line,bool quoted){
                string name=include.Replace('\\','/');
                string? target=null;
                if(quoted){
                    try{
                        string local=Path.GetFullPath(name,Path.GetDirectoryName(path)!);
                        if(sources.ContainsKey(local))target=local;
                    }catch(Exception ex) when(ex is ArgumentException or NotSupportedException or IOException){return;}
                }
                if(target==null&&headers.TryGetValue(name,out target)&&target==null)ambiguous++;
                if(target!=null&&!Paths.Equals(path,target))
                    link(path,target,"include",line,quoted?$"#include \"{include}\"":$"#include <{include}>");
            }
            void Literal(string value,int line){
                int pos=value.IndexOf("/Game/",StringComparison.OrdinalIgnoreCase);
                if(pos<0||(pos>0&&value[pos-1]!='\''))return;
                var package=value[(pos+6)..].Split(['.',':','\''],2)[0];
                if(package.Length==0||package.StartsWith('/')||package.EndsWith('/')||package.Contains("//")||
                    package.Any(c=>!char.IsLetterOrDigit(c)&&c is not ('/' or '_' or '-')))return;
                link(path,"/Game/"+package,"literal",line,value[pos..]);
            }
            var seen=new HashSet<(string,string)>();
            void Relation(string target,string kind,int line,string evidence){
                if(!seen.Add((target,kind)))return;
                var r=new Reference(path,target,kind,line,evidence);
                if(!info.Header)Resolve(r);
                else if(references.Count<MaxNames)references.Add(r);
                else throw new InvalidOperationException("C++ 继承声明数量超出分析上限");
            }
            var tokens=Lex(code,Include,Literal,ct);
            if(tokens.Count>=MaxTokens)warn($"源码过长，仅索引前 {MaxTokens} 个词法单元 {Path.GetFileName(path)}");
            string At(int i)=>i>=0&&i<tokens.Count?tokens[i].Value:"";
            // Bound the work for unbalanced parentheses in incomplete source.
            int Pair(int index,int step){
                int depth=0;
                for(int i=index;i>=0&&i<tokens.Count&&Math.Abs(i-index)<1024;i+=step){
                    if(At(i)=="(")depth++;
                    if(At(i)==")")depth--;
                    if(depth==0)return i;
                }
                return -1;
            }
            int preferred=0,fallback=0,directive=0;
            int lastLabel=0,fileLabels=0;
            void Location(string name,int line){
                if(line==directive)return;
                if(preferred==0)preferred=line;
                if(line==lastLabel||fileLabels>=1024||labelsLeft==0||symbol==null)return;
                lastLabel=line;
                fileLabels++;
                labelsLeft--;
                symbol(path,name.Length<=160?name:name[..159]+"…",line);
            }
            for(int i=0;i<tokens.Count;i++){
                if((i&1023)==0)ct.ThrowIfCancellationRequested();
                int current=tokens[i].Line;
                if(At(i)=="#")directive=current;
                if(current!=directive&&fallback==0&&Identifier(At(i)))fallback=current;
                if(current!=directive&&info.Header&&At(i)=="enum"){
                    int j=i+1;
                    if(At(j) is "class" or "struct")j++;
                    if(At(j).EndsWith("_API",StringComparison.Ordinal))j++;
                    if(Identifier(At(j++))){
                        string enumName=At(j-1);
                        if(At(j)==":")while(j<i+16&&At(j) is not ("{" or ";" or ""))j++;
                        if(At(j)=="{")Location(enumName,current);
                    }
                }
                // A free function needs both a preceding return type and a body.
                // Qualified methods and constructors are checked below.
                if(current!=directive&&!info.Header&&At(i+1)=="("&&Identifier(At(i))&&
                    At(i) is not ("if" or "while" or "for" or "switch" or "catch" or "requires" or "noexcept")&&
                    (Identifier(At(i-1))||At(i-1) is ">" or "*" or "&")){
                    int close=Pair(i+1,1);
                    if(close>0&&(At(close+1)=="{"||(At(close+1)=="noexcept"&&At(close+2)=="{")))Location(At(i)+"()",current);
                }
                if((At(i) is "class" or "struct")&&At(i-1)!="enum"){
                    int j=i+1;
                    string module=info.Module;
                    if(At(j).EndsWith("_API",StringComparison.Ordinal)){
                        string api=At(j++)[..^4];
                        if(api!=""&&!Paths.Equals(api,module)){
                            var parts=Path.GetRelativePath(projectRoot,path).Split(Path.DirectorySeparatorChar);
                            module=parts.FirstOrDefault(p=>Paths.Equals(p,api))??module;
                        }
                    }
                    string type=At(j++);
                    if(!Identifier(type))continue;
                    if(At(j)=="final")j++;
                    if(At(j) is not ("{" or ":"))continue; // also excludes forward declarations
                    if(info.Header){
                        Location(type,current);
                        Register(types,type,path);
                        if(types.Count>MaxNames)throw new InvalidOperationException("C++ 类型数量超出分析上限");
                        string macro=At(i-1)==")"?At(Pair(i-1,-1)-1):"";
                        if(module!=""&&type.Length>1&&(macro is "UCLASS" or "USTRUCT" or "UINTERFACE")){
                            string name=type[0] is 'A' or 'U' or 'F' or 'T'?type[1..]:type;
                            string key=$"/Script/{module}.{name}";
                            Register(reflected,key,path);
                            declarations.TryAdd(key,(type,tokens[i].Line));
                        }
                    }
                    if(At(j)!=":")continue;
                    // Look only at outer base names, never template arguments.
                    int depth=0;
                    for(int k=j;k<tokens.Count&&k-j<256&&At(k) is not ("{" or ";");k++){
                        if(At(k)=="<")depth++;
                        if(At(k)==">")depth--;
                        if(depth!=0||At(k) is not (":" or ","))continue;
                        int b=k+1;
                        while(At(b) is "public" or "private" or "protected" or "virtual")b++;
                        if(At(b)=="::")b++;
                        while(At(b+1)=="::")b+=2;
                        if(Identifier(At(b)))Relation(At(b),"inherits",tokens[b].Line,type+" : "+At(b));
                    }
                }
                if(info.Header||At(i+1)!="::"||!Identifier(At(i)))continue;
                int method=i+2;
                if(At(method)=="~")method++;
                if(!Identifier(At(method))||At(method+1)!="(")continue;
                int end=Pair(method+1,1);
                if(end<0)continue;
                int after=end+1;
                while(At(after) is "const" or "volatile" or "noexcept" or "&")after++;
                // Requiring a body, initializer or defaulting excludes calls like Type::Get().
                if(At(after)=="{"||(At(after)==":"&&At(i)==At(method))||(At(after)=="="&&At(after+1)=="default")){
                    var label=At(i)+"::"+(method==i+3?"~":"")+At(method)+"()";
                    Location(label,current);
                    Relation(At(i),"defines",current,label);
                }
            }
            fileInfo?.Invoke(path,lines,preferred>0?preferred:fallback>0?fallback:tokens.Count>0?tokens[0].Line:1);
        }
        foreach(var (name,path) in reflected){
            ct.ThrowIfCancellationRequested();
            if(path!=null)declare(name,path,declarations[name].Name,declarations[name].Line);
            else ambiguous++;
        }
        foreach(var r in references){
            ct.ThrowIfCancellationRequested();
            Resolve(r);
        }
        if(ambiguous>0)warn($"有 {ambiguous} 处头文件或类型存在多个候选，已跳过不确定的关联。");
    }

    static bool Identifier(string value)=>value.Length>0&&(char.IsLetter(value[0])||value[0]=='_');

    // Keep line numbers through comments and multi-line literals. Text inside
    // quotes must never turn into declarations, #includes or method definitions.
    static List<Token> Lex(string code,Action<string,int,bool> include,Action<string,int> literal,CancellationToken ct){
        var tokens=new List<Token>();
        int i=0,line=1;
        while(i<code.Length&&tokens.Count<MaxTokens){
            if((i&4095)==0)ct.ThrowIfCancellationRequested();
            int start=i;
            char c=code[i++];
            if(c=='\n'){line++;continue;}
            if(char.IsWhiteSpace(c))continue;
            if(c=='/'&&i<code.Length&&code[i]=='/'){
                while(i<code.Length&&code[i]!='\n')i++;
                continue;
            }
            if(c=='/'&&i<code.Length&&code[i]=='*'){
                int end=code.IndexOf("*/",i+1,StringComparison.Ordinal);
                if(end<0)break;
                line+=code.AsSpan(i,end-i).Count('\n');
                i=end+2;continue;
            }
            if((c is '"' or '<')&&tokens.Count>=2&&tokens[^2].Value=="#"&&tokens[^1].Value=="include"&&tokens[^1].Line==line){
                char terminator=c=='"'?'"':'>';
                while(i<code.Length&&code[i]!=terminator&&code[i]!='\n')i++;
                if(i<code.Length&&code[i]==terminator){
                    if(i-start is >1 and <=1025)include(code[(start+1)..i],line,c=='"');
                    i++;
                }
                continue;
            }
            if(c=='"'&&start>0&&code[start-1]=='R'){
                int paren=code.IndexOf('(',i,Math.Min(17,code.Length-i));
                if(paren>=0){
                    string close=")"+code[i..paren]+"\"";
                    int end=code.IndexOf(close,paren+1,StringComparison.Ordinal);
                    if(end<0)break;
                    if(end-paren<=1025)literal(code[(paren+1)..end],line);
                    line+=code.AsSpan(i,end-i).Count('\n');
                    i=end+close.Length;continue;
                }
            }
            if(c=='\''&&start>0&&char.IsDigit(code[start-1])&&i<code.Length&&char.IsDigit(code[i]))continue;
            if(c is '"' or '\''){
                int first=line;
                while(i<code.Length&&code[i]!=c&&code[i]!='\n'){
                    if(code[i]=='\\'&&i+1<code.Length){
                        i++;
                        if(code[i]=='\n')line++;
                    }
                    i++;
                }
                if(i<code.Length&&code[i]==c){
                    if(c=='"'&&i-start is >6 and <=1025)literal(code[(start+1)..i],first);
                    i++;
                }
                continue;
            }
            if(char.IsLetterOrDigit(c)||c=='_'){
                while(i<code.Length&&(char.IsLetterOrDigit(code[i])||code[i]=='_'))i++;
            }else if(c==':'&&i<code.Length&&code[i]==':')i++;
            tokens.Add(new(i-start<=256?code[start..i]:"?",line));
        }
        return tokens;
    }
}
