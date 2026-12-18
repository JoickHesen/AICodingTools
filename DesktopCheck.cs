using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace NexusStudio;
internal sealed partial class MainWindow {
    static readonly string Lab=Environment.GetEnvironmentVariable("NEXUS_STUDIO_TEST_ROOT")
        ?? Path.Combine(Path.GetTempPath(),"NexusStudio","SelfCheck");
    string[] TestRoots=[];
    string PrepareTest(){
        string p=Path.Combine(Lab,"Temp","Verify-"+Guid.NewGuid().ToString("N")[..8]);
        TestRoots=[Path.Combine(p,"工作文件"),Path.Combine(p,"项目资产")];
        foreach(var r in TestRoots)Directory.CreateDirectory(r);
        foreach(var dir in new[]{"设计文档","演示 Demo","录屏","效果图"})Directory.CreateDirectory(Path.Combine(TestRoots[0],dir));
        foreach(var dir in new[]{"模型","材质","蓝图","音效"})Directory.CreateDirectory(Path.Combine(TestRoots[1],dir));
        foreach(var f in new[]{"分区灯光说明.md","交互需求清单.xlsx","展馆漫游.mp4","大厅光照参考.png","展厅迭代记录.txt","入口方案.pdf","项目演示.zip","主展厅.uasset","设计文档/说明书.txt"})
            File.WriteAllText(Path.Combine(TestRoots[0],f),"自测文件 · 测试");
        return Path.Combine(p,"Data");
    }
    void WriteResult(string value){
        Directory.CreateDirectory(Path.Combine(Lab,"Tests"));
        File.WriteAllText(Path.Combine(Lab,"Tests","LastCheck.txt"),value);
    }
    async Task Verify(){
        var lines=new List<string>();
        var view=web.CoreWebView2;
        void Ok(bool ok,string message){if(!ok)throw new InvalidOperationException(message);lines.Add("OK "+message);}
        async Task<string> Eval(string s)=>await view.ExecuteScriptAsync(s);
        async Task WaitFor(string cond){
            for(int i=0;i<80;i++){
                if(await Eval("Boolean("+cond+")")=="true")return;
                await Task.Delay(100);
            }
            throw new Exception("Timeout: "+cond+" detail "+await Eval("JSON.stringify([window.lastError,document.querySelector('#toast')?.textContent,document.title,document.body.innerText.slice(0,150)])"));
        }
        async Task Capture(string filename){
            Directory.CreateDirectory(Path.Combine(Lab,"Screenshots"));
            await Task.Delay(440);
            await using var file=File.Create(Path.Combine(Lab,"Screenshots",filename+".png"));
            await view.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        }
        try{
            await WaitFor("typeof ready!=='undefined'&&ready");
            Ok(await Eval("rows.length>=11&&page===0")=="true","workspace opened");
            Ok(Text=="Nexus Studio" && Application.ProductName==Text &&
               await Eval("document.title==='Nexus Studio' && document.querySelector('.brand').textContent.trim()==='Nexus Studio'")=="true",
               "Nexus Studio title and header");
            Ok(Resource("Graph").Contains("Nexus Studio") && Resource("Lighting").Contains("Nexus Studio"),"demo titles");
            await Eval("$('help').click()");
            Ok(await Eval("document.body.innerText.includes('Nexus Studio · v1.0.1')")=="true","help name and version");
            await Eval("closeModal()");
            await Eval("document.querySelector('#quick').value='检查主展厅灯光';document.querySelector('#quickSave').click()");
            await WaitFor("prefs.todos.length===1");
            await Eval("todoDlg({title:'整理展示资料',important:true,path:rows.find(f=>!f.isDir).path});$('accept').click()");
            await WaitFor("prefs.todos.length===2");
            await Eval("document.querySelector('[data-done]').click()");
            await WaitFor("prefs.todos.some(t=>t.done)");
            Ok(ws.State.Todos.Count==2,"todo create, link, complete");
            await Eval("document.querySelector('[data-edit]').click();$('todoTitle').value='复核展品交互设计';$('accept').click()");
            await WaitFor("prefs.todos.some(t=>t.title==='复核展品交互设计')");
            await Eval("$('pinFolder').click()");
            await WaitFor("prefs.pins.length===1");
            var restored=new Workspace(data,TestRoots);
            Ok(restored.State.Pins.Count==1&&restored.State.Todos.Count==2&&restored.State.Todos.Any(t=>t.Done)&&restored.State.Todos.Any(t=>t.Title=="复核展品交互设计"),"reload durable state");
            await Eval("$('q').value='说明书';$('recursive').checked=true;query()");
            await WaitFor("display.length===1&&display[0].name==='说明书.txt'");
            Ok(true,"deep file search");
            await Eval("visit(roots[1].path)");
            await WaitFor("current===roots[1].path&&rows.length===4");
            await Eval("$('back').click()");
            await WaitFor("rows.length>=11");
            await Eval("$('recursive').checked=false;$('mkdir').click();$('editName').value='检查新建目录';$('accept').click()");
            await WaitFor("rows.some(f=>f.name==='检查新建目录')");
            string file=Path.Combine(TestRoots[0],"展厅迭代记录.txt");
            string output=Path.Combine(TestRoots[0],"检查新建目录");
            ws.Import(output,[file,file]);
            Ok(File.Exists(Path.Combine(output,"展厅迭代记录 (1).txt"))&&File.Exists(file),"import copies and preserves same-name files");
            var renamed=ws.Rename(Path.Combine(output,"展厅迭代记录.txt"),"验证改名");
            Ok(File.Exists(renamed),"rename preserving extension");
            bool denied=false;try{ws.NewDirectory(output,@"..\outside");}catch(IOException){denied=true;}
            Ok(denied,"path validation");
            await Eval("""
              feed={time:Date.now(),errors:[],items:[
               {id:'t1',who:'Orca',title:'确认展厅的照明方案',status:'待处理',body:'主展厅暖色灯光和自然光两个方案已准备好。',time:Date.now()},
               {id:'t2',who:'Codex',title:'整理蓝图引用关系',status:'进行中',body:'正在核对入口交互和角色引用。',time:Date.now()},
               {id:'t3',who:'Orca',title:'预览图已归档',status:'新回复',body:'材料已准备好，可在工作目录查看。',time:Date.now()}
              ]};drawFeed();document.querySelector('[data-msg]').click();$('toJob').click();$('accept').click();
            """);
            await WaitFor("prefs.todos.some(t=>t.source==='t1')");
            await Eval("document.querySelector('[data-msg]').click();$('read').click()");
            await WaitFor("prefs.seen.includes('t1')");
            Ok(true,"local read marker and conversion to todo");
            await Eval("document.querySelector('[data-edit]').click();$('delete').click();$('accept').click()");
            await WaitFor("prefs.todos.length===2");
            Ok(ws.State.Todos.Count==2,"todo deletion");
            var extra=Path.Combine(data,"extra");
            Directory.CreateDirectory(extra);
            ws.AddRoot(extra);
            Ok(ws.List(extra,"",false,false,CancellationToken.None).Files.Count==0,"add folder root");
            ws.RemoveRoot(extra);
            Ok(Directory.Exists(extra),"removing shortcut preserves real folder");
            var again=new Workspace(data,TestRoots);
            Ok(again.State.Seen.Count==1 && again.State.Todos.Count==2, "read state retained");
            
            await Eval("$('source').textContent='演示通知';$('local').textContent='测试样本';sel=null;renderFiles();clearTimeout(timer);$('toast').style.opacity=0");
            await Capture("Desk");
            Ok(await Eval("document.querySelector('#mailarea .bt').offsetHeight<44&&document.querySelector('#selection').clientWidth>0&&document.querySelector('#filebox').scrollWidth<=document.querySelector('#filebox').clientWidth+1")=="true","layout");
            await Eval("document.querySelector('[data-file]').click(); document.querySelector('#linkJob').click()");
            await WaitFor("document.getElementById('todoTitle')!==null");
            await Capture("LinkTodo");
            await Eval("closeModal();document.querySelector('[data-msg]').click()");
            await WaitFor("document.getElementById('toJob')!==null");
            await Capture("Message");
            await Eval("closeModal()");
            
            await Eval("$('p1').click()");
            await WaitFor("$('graphFrame').srcdoc.length>10000");
            await Capture("Graph");
            await Eval("$('p2').click()");
            await WaitFor("$('lightFrame').srcdoc.length>10000");
            await Capture("Lighting");
            await Eval("$('p0').click()");
            Ok(await Eval("page===0&&prefs.todos.length===2&&!window.lastError")=="true","demo tab switching retains state");
            foreach(string path in new[]{@"G:\工作文件",@"G:\项目资产"}){
                var source=new Workspace(data,[@"G:\工作文件",@"G:\项目资产"]);
                var list=source.List(path,"",false,false,CancellationToken.None);
                lines.Add("READONLY "+path+" "+list.Files.Count);
            }
            var bots=await inbox.Bots();
            var feed=await inbox.Refresh("技术总监");
            lines.Add("READONLY bots="+bots.Length+" Orca="+feed.Items.Count(n=>n.Who=="Orca")+" Codex="+feed.Items.Count(n=>n.Who=="Codex")+" errors="+string.Join(" | ",feed.Errors));
            Ok(feed.Errors.Count==0,"Orca CLI local read");
            await Eval("show(0)");
            var status=await Eval("({rpc:rpcMap.size,lastError:window.lastError||null,document:document.readyState})");
            lines.Add("Status "+status);
            WriteResult("PASSED\n"+string.Join("\n",lines));
        }catch(Exception ex){
            ExitCode=1;WriteResult("FAILED\n"+string.Join("\n",lines)+"\n"+ex);
        }finally{Close();}
    }
}