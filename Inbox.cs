using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NexusStudio;

internal sealed record Notice(string Id,string Who,string Status,string Title,string Body,long Time,string Chat,string Bot);
internal sealed record Feed(List<Notice> Items,List<string> Errors,long Time);

internal sealed class Inbox {
    private static string Binary => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs","orca","resources","bin","orca.exe");
    private Feed? last;
    private string lastBot="";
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
    public async Task<Feed> Refresh(string bot){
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
            await Fetch("Orca 事项",["bot","item","list","--bot",bot,"--limit","80"],"items",e=>{
                string key=e.S("status"),s=key switch{"needs-you" or "needs_you"=>"待处理","waiting"=>"等待中","in-progress" or "in_progress"=>"进行中","planned"=>"即将进行",_=>"动态"};
                string chat=e.TryGetProperty("chat",out var c)&&c.ValueKind==JsonValueKind.Object?c.S("id"):"";
                string ques=e.TryGetProperty("question",out var q)?q.ValueKind==JsonValueKind.Object?q.S("text")+q.S("question"):q.ValueKind==JsonValueKind.String?q.ToString():"":"";
                long at=At(e,"lastActivityAt");
                string number=e.GetProperty("number").ToString();
                var body=string.Join("\n\n",new[]{ques,e.S("wait"),e.S("description"),e.S("doneMeans")}.Where(v=>!string.IsNullOrWhiteSpace(v)));
                items.Add(new("item-"+bot+"-"+number+"-"+at,"Orca",s,"#"+number+"  "+e.S("title"),Limit(body),at,chat,bot));
            });
            await Fetch("Orca 工作进度",["bot","work","list","--bot",bot],"items",e=>{
                string status=e.S("state") switch {
                    "working" or "running"=>"进行中",
                    "blocked" or "waiting"=>"待处理",
                    "pending" or "queued" or "planned"=>"即将进行",
                    _=>""
                };
                string title=Limit(e.S("title"),180);
                if(status==""||title==""||items.Any(n=>n.Title.EndsWith(title,StringComparison.Ordinal)&&n.Status==status))return;
                items.Add(new("work-"+Fingerprint(e.S("id")+status),"Orca",status,title,
                    "由 "+bot+" 安排的工作 · "+e.S("agent"),At(e,"startedAt"),"",bot));
            });
            await Fetch("机器人回复",["bot","chats","--bot",bot],"chats",e=>{
                var reply=e.S("lastSaid").Trim();
                if(reply.Length==0||e.B("closed"))return;
                var chat=e.S("id");long at=At(e,"lastActivityAt");
                items.Add(new("chat-"+Fingerprint(chat+reply),"Orca","新回复",Limit(e.S("title"),120),Limit(reply),at,chat,bot));
            });
            await Fetch("Codex 会话",["agent","list"],"agents",e=>{
                if(!e.S("agent").Equals("codex",StringComparison.OrdinalIgnoreCase))return;
                string key=e.S("state"),s=key switch{"working"=>"进行中","blocked" or "waiting"=>"待处理","done"=>"已完成",_=>"动态"};
                var title=Limit(e.S("title"),140);
                if(title=="")title="Codex · "+e.S("kind");
                var body=e.S("lastAssistantMessage");
                string id=Fingerprint(e.S("orcaSessionId")+"|"+key+"|"+body);
                items.Add(new("codex-"+id,"Codex",s,title,Limit(body),At(e,"updatedAt"),"",""));
            });
            items=items.DistinctBy(n=>n.Id).OrderByDescending(n=>n.Time).ToList();
            lastBot=bot;
            last=new(items,errors,DateTimeOffset.Now.ToUnixTimeMilliseconds());
            return last;
        }finally{busy=false;}
    }
    public async Task ShowChat(string notice,string bot){
        var row=last?.Items.FirstOrDefault(x=>x.Id==notice&&x.Chat.Length>0&&x.Bot==bot);
        if(row==null||lastBot!=bot||row.Chat.StartsWith('-'))throw new InvalidOperationException("请先刷新消息");
        await Run("bot","chats","open",row.Chat,"--bot",bot,"--focus");
    }
}