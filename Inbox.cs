using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NexusStudio;

internal sealed record Notice(string Id,string Who,string Status,string Title,string Body,long Time,string Chat,string Bot,string Session="",string Scope="",string Project="");
internal sealed record Feed(List<Notice> Items,List<string> Errors,long Time);

internal sealed class Inbox {
    private static string Binary => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs","orca","resources","bin","orca.exe");
    private Feed? last;
    private bool sending;
    private readonly HashSet<string> attempted=new();
    static string TypeName(string name)=>name.Trim().ToLowerInvariant() switch{
        "" or "orca" or "unknown"=>"未知","codex"=>"Codex","deepseek"=>"DeepSeek",_=>name.Trim()
    };
    static bool LocalChat(JsonElement e)=>e.S("kind")=="chat"&&e.S("hostId")=="local"&&Guid.TryParseExact(e.S("orcaSessionId"),"D",out _);
    static string ScopeOf(JsonElement e)=>e.S("worktreeId");
    static string Role(JsonElement e)=>e.S("workspace") is {Length:>0} name?name:"未标明角色";
    private bool busy;
    public bool Busy=>busy;
    private static async Task<JsonElement> Run(params string[] args){
        if(!File.Exists(Binary))throw new IOException("未找到本机 Orca 命令行");
        var cfg=new ProcessStartInfo(Binary){CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
            WorkingDirectory=Path.GetDirectoryName(Binary)!};
        foreach(string key in cfg.Environment.Keys.ToArray())
            if(key.StartsWith("ORCA_",StringComparison.OrdinalIgnoreCase))cfg.Environment.Remove(key);
        foreach(string v in args)cfg.ArgumentList.Add(v);
        cfg.ArgumentList.Add("--environment");cfg.ArgumentList.Add("local");cfg.ArgumentList.Add("--json");
        using var proc=Process.Start(cfg)??throw new IOException("无法启动本机 Orca 查询");
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        try {await proc.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){try{proc.Kill();}catch(InvalidOperationException){}throw new IOException("Orca 响应超时");}
        var payload=await stdout;await stderr;
        if(proc.ExitCode!=0||string.IsNullOrWhiteSpace(payload))throw new IOException("未连接，请确认 Orca 正在运行并允许本机读取");
        using var parsed=JsonDocument.Parse(payload);
        if(!parsed.RootElement.B("ok")||!parsed.RootElement.TryGetProperty("result",out var data))
            throw new IOException("未取得 Orca 授权结果");
        return data.Clone();
    }
    static long At(JsonElement e,string key){
        if(!e.TryGetProperty(key,out var v)) return 0;
        if(v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out var n))return n;
        if(v.ValueKind==JsonValueKind.String&&DateTimeOffset.TryParse(v.GetString(),out var d))return d.ToUnixTimeMilliseconds();
        return 0;
    }
    static string Limit(string s,int lim=3000)=>s.Length<=lim?s:s[..lim]+"…";
    static string Fingerprint(string raw)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..24];
    public async Task<string[]> Bots(){
        var r=await Run("bot","list");
        return r.GetProperty("bots").EnumerateArray().Select(i=>i.S("name")).Where(x=>x!="").Distinct().ToArray();
    }
    public async Task<Feed> Refresh(){
        if(busy)throw new IOException("正在同步，请稍后再试");
        busy=true;
        try{
            var items=new List<Notice>();
            List<string> errors=[];
            async Task Fetch(string label,string[] args,string child,Action<JsonElement> add){
                try {
                    var o=await Run(args);
                    foreach(var e in o.GetProperty(child).EnumerateArray())add(e);
                }catch(Exception ex){errors.Add(label+" · "+(ex is IOException?ex.Message:"无法解析数据，请核对 Orca 版本"));}
            }
            var projects=new Dictionary<string,string>();
            await Fetch("项目",["repo","list"],"repos",r=>{
                var dir=new DirectoryInfo(r.S("path"));
                projects[r.S("id")]=dir.Name=="Source"?dir.Parent?.Name??dir.Name:dir.Name;
            });
            string Project(string scope){
                var id=scope.Split("::")[0];
                if(!projects.TryGetValue(id,out var name))return "";
                if(name=="ArcStudio")return "Nexus Studio";
                return name;
            }
            List<JsonElement> agents=[];
            await Fetch("本机会话",["agent","list"],"agents",e=>agents.Add(e));
            var routes=agents.Where(LocalChat).GroupBy(e=>e.S("orcaSessionId"))
                .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single());
            List<string> bots=[];
            await Fetch("角色",["bot","list"],"bots",e=>bots.Add(e.S("name")));
            foreach(var bot in bots.Distinct()){
                if(string.IsNullOrWhiteSpace(bot)||bot.StartsWith('-')||bots.Count(x=>x==bot)>1){
                    errors.Add("角色名称不可唯一识别 "+bot);continue;
                }
                await Fetch(bot+" · 最近回复",["bot","chats","--bot",bot],"chats",e=>{
                    if(e.B("closed"))return;
                    var chat=e.S("id");
                    bool connected=routes.TryGetValue(chat,out var agent);
                    var reply=e.S("lastSaid").Trim();
                    if(reply.Length==0)return;
                    var state=connected?agent.S("state"):"";
                    var status=state switch{"working"=>"进行中","blocked" or "waiting"=>"待处理","done"=>"已完成",_=>"新回复"};
                    items.Add(new("chat-"+Fingerprint(chat+reply+status),connected?TypeName(agent.S("agent")):"未知",status,
                        Limit(e.S("title"),120),Limit(reply),At(e,"lastActivityAt"),chat,bot));
                });
                await Fetch(bot+" · 事项",["bot","item","list","--bot",bot,"--limit","80"],"items",e=>{
                    string key=e.S("status"),s=key switch{"needs-you" or "needs_you"=>"待处理","waiting"=>"等待中","in-progress" or "in_progress"=>"进行中","planned"=>"即将进行",_=>"动态"};
                    string chat=e.TryGetProperty("chat",out var c)&&c.ValueKind==JsonValueKind.Object?c.S("id"):"";
                    string ques=e.TryGetProperty("question",out var q)?q.ValueKind==JsonValueKind.Object?q.S("text")+q.S("question"):q.ValueKind==JsonValueKind.String?q.ToString():"":"";
                    long at=At(e,"lastActivityAt");
                    string number=e.GetProperty("number").ToString();
                    var body=string.Join("\n\n",new[]{ques,e.S("wait"),e.S("description"),e.S("doneMeans")}.Where(v=>!string.IsNullOrWhiteSpace(v)));
                    items.Add(new("item-"+bot+"-"+number+"-"+at,routes.TryGetValue(chat,out var source)?TypeName(source.S("agent")):"未知",s,"#"+number+"  "+e.S("title"),Limit(body),at,chat,bot));
                });
                await Fetch(bot+" · 工作进度",["bot","work","list","--bot",bot],"items",e=>{
                    string status=e.S("state") switch {
                        "working" or "running"=>"进行中",
                        "blocked" or "waiting"=>"待处理",
                        "pending" or "queued" or "planned"=>"即将进行",
                        _=>""
                    };
                    string title=Limit(e.S("title"),180);
                    if(status==""||title=="")return;
                    items.Add(new("work-"+Fingerprint(bot+e.S("id")+status),TypeName(e.S("agent")),status,title,
                        "由 "+bot+" 安排的工作 · "+e.S("agent"),At(e,"startedAt"),"",bot));
                });
            }
            foreach(var e in agents){
                var sid=e.S("orcaSessionId");
                if(sid==""||items.Any(x=>x.Chat==sid&&x.Id.StartsWith("chat-")))continue;
                string key=e.S("state"),status=key switch{"working"=>"进行中","blocked" or "waiting"=>"待处理","done"=>"已完成",_=>"动态"};
                var body=e.S("lastAssistantMessage");
                var title=Limit(e.S("title"),140);
                items.Add(new("codex-"+Fingerprint(sid+"|"+key+"|"+body),TypeName(e.S("agent")),status,
                    title==""?"未命名会话":title,Limit(body),At(e,"updatedAt"),"",Role(e),
                    LocalChat(e)&&routes.ContainsKey(sid)&&ScopeOf(e)!=""?sid:"",ScopeOf(e)));
            }
            items=items.Select(n=>n.Chat!=""&&routes.TryGetValue(n.Chat,out var route)&&ScopeOf(route)!=""
                ?n with {Session=n.Chat,Scope=ScopeOf(route)}:n)
                .Select(n=>n with {Project=Project(n.Scope)})
                .DistinctBy(n=>n.Id).OrderByDescending(n=>n.Time).ToList();
            last=new(items,errors,DateTimeOffset.Now.ToUnixTimeMilliseconds());
            return last;
        }finally{busy=false;}
    }
    Notice Find(string id)=>last?.Items.SingleOrDefault(n=>n.Id==id)??throw new IOException("消息已更新，请刷新后重新选择");
    public async Task ShowChat(string id){
        var row=Find(id);
        if(!Guid.TryParseExact(row.Chat,"D",out _))throw new IOException("没有可打开的角色会话");
        await Run("bot","chats","open",row.Chat,"--bot",row.Bot,"--focus");
    }
    async Task<Notice> VerifyTarget(string id,string sid){
        var row=Find(id);
        if(sid==""||row.Session!=sid||row.Scope=="")throw new IOException("没有可核实的原会话");
        var agents=await Run("agent","list");
        var matches=agents.GetProperty("agents").EnumerateArray().Where(e=>LocalChat(e)&&e.S("orcaSessionId")==sid).ToArray();
        if(matches.Length!=1||ScopeOf(matches[0])!=row.Scope||TypeName(matches[0].S("agent"))!=row.Who)
            throw new IOException("会话已关闭或来源变化，请刷新");
        if(row.Chat!=""){
            var chats=await Run("bot","chats","--bot",row.Bot);
            if(!chats.GetProperty("chats").EnumerateArray().Any(e=>e.S("id")==sid&&!e.B("closed")))
                throw new IOException("原角色与会话不再匹配");
        }else if(Role(matches[0])!=row.Bot)throw new IOException("工作区已变化");
        return row;
    }
    public async Task<object> History(string id,string sid){
        await VerifyTarget(id,sid);
        var data=await Run("agent","read","orca_session_id:"+sid,"--limit","100");
        if(data.S("orcaSessionId")!=sid)throw new IOException("历史目标不匹配");
        return data.GetProperty("entries").EnumerateArray()
            .Where(e=>e.S("kind")=="message"&&(e.S("role") is "user" or "assistant"))
            .Select(e=>new {role=e.S("role"),text=e.S("text")}).ToArray();
    }
    public async Task<bool> Send(IWin32Window owner,string id,string sid,string text,bool steer=false){
        text=text.Trim();
        if(text.Length is 0 or >4000||text.StartsWith('-')||text.Contains('\0'))
            throw new IOException("请输入 1 至 4000 字，首字符不能是短横线");
        if(sending)throw new IOException("正在处理另一条发送请求");
        sending=true;
        try{
            var row=Find(id);
            if(row.Session!=sid||sid=="")throw new IOException("回复目标已变化");
            var key=Fingerprint(sid+"|"+text);
            if(attempted.Contains(key))throw new IOException("已尝试过相同内容，请在 Orca 核对，避免重复");
            if(MessageBox.Show(owner,$"本机 Orca · {row.Bot} · {row.Who}\n{row.Title}\n{sid}\n\n{Limit(text,600)}",
                steer?"立即向当前任务发送指令？":"确认发到此会话？",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return false;
            await VerifyTarget(id,sid);
            attempted.Add(key);
            try{
                string[] args=["agent","send","--id","orca_session_id:"+sid,"--text",text];
                await Run(steer?[..args,"--now"]:args);
            }
            catch{throw new IOException("未确认送达，草稿已保留。请先在 Orca 核对，勿重复发送");}
            return true;
        }finally{sending=false;}
    }
}
