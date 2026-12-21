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
            Ok(Icon!=null && await Eval("document.querySelector('.brand svg').viewBox.baseVal.width===96 && document.querySelectorAll('.brand linearGradient').length===3 && document.querySelectorAll('.brand path').length===3")=="true","window and header icon loaded");
            Ok(Resource("Graph").Contains("Nexus Studio") && Resource("Lighting").Contains("Nexus Studio"),"demo titles");
            await Eval("$('help').click()");
            Ok(await Eval("document.body.innerText.includes('Nexus Studio · v1.2.0')")=="true","help name and version");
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
               {id:'t2',who:'Codex',title:'整理蓝图引用关系',status:'进行中',body:'正在核对入口交互和角色引用。',time:Date.now()-50000},
               {id:'t3',who:'Orca',title:'预览图已归档',status:'新回复',body:'材料已准备好，可在工作目录查看。',time:Date.now()-120000}
              ]};drawFeed();
            """);
            Ok(await Eval("$('mailarea').hidden&&!$('desk').contains($('mailarea'))&&$('inboxCount').textContent==='3'")=="true","separate inbox and unread badge");
            await Eval("$('p3').click();all('[data-boxes]')[2].click()");
            Ok(await Eval("page===3&&$('desk').hidden&&$('reader').innerText.includes('照明方案')&&all('[data-msg]').length===1")=="true","pending inbox");
            await Eval("all('[data-boxes]')[0].click();all('[data-channels]')[2].click();$('mailQuery').value='蓝图';$('mailQuery').oninput()");
            Ok(await Eval("all('[data-msg]').length===1&&selectedMail==='t2'")=="true","source and search");
            await Eval("$('mailQuery').value='';$('mailQuery').oninput();all('[data-channels]')[0].click();all('[data-msg]')[0].click();$('toJob').click();$('accept').click()");
            await WaitFor("prefs.todos.some(t=>t.source==='t1')");
            await Eval("document.querySelector('[data-msg]').click();$('read').click()");
            await WaitFor("prefs.seen.includes('t1')");
            Ok(await Eval("$('inboxCount').textContent==='2'&&$('toJob').textContent.includes('关联待办')")=="true","local read marker and conversion to todo");
            await Eval("$('p0').click()");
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
            Ok(await Eval("$('mailarea').hidden&&$('jobarea').clientHeight>$('desk').clientHeight*.9&&document.querySelector('#selection').clientWidth>0&&document.querySelector('#filebox').scrollWidth<=document.querySelector('#filebox').clientWidth+1")=="true","layout");
            await Eval("document.querySelector('[data-file]').click(); document.querySelector('#linkJob').click()");
            await WaitFor("document.getElementById('todoTitle')!==null");
            await Capture("LinkTodo");
            await Eval("closeModal();$('p3').click();all('[data-msg]')[0].click()");
            await Capture("Inbox");
            await Eval("$('settings').click()");
            await Capture("Settings");
            await Eval("all('[data-theme]')[1].click();all('[data-accent]')[1].click();$('zoom').value='110';$('zoom').dispatchEvent(new Event('change'));$('dense').click()");
            Ok(await Eval("app.dataset.tone==='light'&&app.dataset.density==='compact'&&draft.accent==='blue'&&draft.zoom===110&&Math.abs(Number(app.style.zoom)-Math.min(1.1*Math.min(1,innerWidth/1180),innerWidth/980,innerHeight/498))<0.01")=="true","live appearance preview");
            await Eval("$('cancel').click()");
            Ok(await Eval("app.dataset.tone==='dark'&&app.dataset.density==='normal'&&prefs.accent==='violet'&&draft===null")=="true","settings cancelled");
            await Eval("$('settings').click();all('[data-theme]')[1].click();all('[data-accent]')[2].click();$('dense').click();all('[data-config]')[1].click();$('startPage').value='inbox';$('accept').click()");
            await WaitFor("draft===null&&prefs.startInbox&&prefs.theme==='light'");
            var persisted=new Workspace(data,TestRoots).State;
            Ok(persisted.Theme=="light"&&persisted.Accent=="jade"&&persisted.CompactRows&&persisted.StartInbox&&persisted.Todos.Count==2&&persisted.Seen.Count==1,"appearance, startup and previous records persist");
            await Eval("clearTimeout(timer);$('toast').style.opacity=0");
            await Capture("LightInbox");
            await Eval("$('p0').click()");
            await Capture("LightDesk");
            await Eval("$('settings').click();$('zoom').value='125';$('zoom').dispatchEvent(new Event('change'));");
            Ok(await Eval("document.querySelector('header').scrollWidth<=document.querySelector('header').clientWidth+1&&$('app').scrollWidth<=$('app').clientWidth+1&&$('dialog').scrollWidth<=$('dialog').clientWidth+1")=="true","zoomed settings fit");
            await Eval("all('[data-theme]')[2].click();all('[data-accent]')[4].click();$('cancel').click()");
            Ok(await Eval("app.dataset.tone==='light'&&prefs.accent==='jade'&&draft===null")=="true","cancel system preview");
            await Eval("$('p3').click();all('[data-boxes]')[1].click()");
            Ok(await Eval("all('[data-msg]').length===2&&selectedMail!=='t1'")=="true","unread filter excludes local read");
            await Eval("$('mailQuery').value='not-found-test-string';$('mailQuery').oninput()");
            Ok(await Eval("!$('toJob')&&all('[data-msg]').length===0")=="true","empty filter clears message details");
            await Eval("$('mailQuery').value='';$('mailQuery').oninput();$('p0').click()");
            await Eval("$('settings').click();$('restoreLook').click();$('accept').click()");
            await WaitFor("draft===null&&prefs.theme==='dark'&&prefs.startInbox");
            Ok(ws.State.Accent=="violet"&&!ws.State.CompactRows&&ws.State.StartInbox,"appearance reset preserves other settings");
            await Eval("clearTimeout(timer);$('toast').style.opacity=0");
            await Eval("$('p1').click()");
            await WaitFor("$('graphFrame').srcdoc.length>10000");
            await Capture("Graph");
            await Eval("$('p2').click()");
            await WaitFor("!!$('assetRows')");
            Ok(await Eval("page===2 && all('[data-tool]').length===5 && all('[data-asset]').length===10 && !$('lightFrame').srcdoc && $('p2').innerText.includes('场景工具箱') && !$('graphFrame').offsetWidth && $('toBatch').disabled")=="true","toolbox default and lazy lighting");
            await Capture("Assets");
            await Eval("$('assetQuery').value='orbit';$('assetQuery').dispatchEvent(new Event('input'));$('allAssets').click()");
            Ok(await Eval("all('[data-pick]').length===1 && all('[data-pick]')[0].checked")=="true","asset search and select filtered");
            await Eval("$('assetQuery').value='';$('assetQuery').dispatchEvent(new Event('input'));$('ruleFilter').value='large';$('ruleFilter').dispatchEvent(new Event('change'));$('roomFilter').value='0';$('roomFilter').dispatchEvent(new Event('change'))");
            Ok(await Eval("all('[data-asset]').length===1 && $('auditCount').textContent.includes('1 项已隐藏') && $('assetDetail').textContent.includes('Terrazzo')")=="true","room filter, selected count and inspector");
            await Eval("$('pickDetail').click();$('toBatch').click()");
            Ok(await Eval("all('[data-drop]').length===2 && $('toolView').textContent.includes('4096 px')")=="true","two-item batch preview");
            await Capture("Batch");
            await Eval("$('applyBatch').click()");
            Ok(await Eval("all('[data-pick]:disabled').length===1 && $('toBatch').disabled && $('toolView').textContent.includes('已处理 2 项')")=="true","sample changes reflected in asset list");
            await Eval("$('undoAudit').click();$('toBatch').click();all('[data-drop]')[0].click()");
            Ok(await Eval("all('[data-drop]').length===1 && $('undoBatch').disabled")=="true","undo and remove from batch");
            await Eval("$('backAudit').click();$('clearPick').click();$('roomFilter').value='';$('roomFilter').dispatchEvent(new Event('change'));$('ruleFilter').value='';$('ruleFilter').dispatchEvent(new Event('change'));$('assetQuery').value='none_x';$('assetQuery').dispatchEvent(new Event('input'))");
            Ok(await Eval("!all('[data-asset]').length && $('allAssets').disabled && !$('pickDetail')")=="true","empty asset filter");
            await Eval("$('assetQuery').value='';$('assetQuery').dispatchEvent(new Event('input'));clearTimeout(timer);$('toast').style.opacity=0;all('[data-tool]')[2].click();all('[data-stop]')[2].click()");
            await Capture("Inspection");
            await Eval("$('jumpTool').click()");
            Ok(await Eval("all('[data-tool]')[4].getAttribute('aria-pressed')==='true' && $('toolView').textContent.includes('展墙转角 · 复核要点')")=="true","inspection opens matching viewpoint");
            await Eval("$('nextStop').click();$('jumpTool').click()");
            Ok(await Eval("document.querySelector('.scenePlan [aria-pressed=true]').dataset.stop==='3'")=="true","round trip retains changed viewpoint");
            await Eval("all('[data-tool]')[3].click()");
            await WaitFor("$('lightFrame').srcdoc.length>10000 && $('lightFrame').offsetWidth>0");
            await Capture("Lighting");
            await Eval("window.lightingFrame=$('lightFrame').contentWindow;window.lightReloads=0;$('lightFrame').onload=()=>window.lightReloads++;$('p4').click()");
            await Capture("Performance");
            await Eval("$('fpsTarget').value='30';$('fpsTarget').dispatchEvent(new Event('change'));$('showBaseline').click();document.querySelector('[data-zoneid=\"2\"]').click()");
            Ok(await Eval("page===4 && $('toolView').textContent.includes('临水回廊') && $('toolView').textContent.includes('0 / 20') && !$('showBaseline').checked && !$('lightFrame').offsetWidth")=="true","area samples, frame budget and chart options");
            await Eval("$('p2').click()");
            await Task.Delay(300);
            Ok(await Eval("window.lightReloads===0 && window.lightingFrame===$('lightFrame').contentWindow && $('lightFrame').offsetWidth>0")=="true","atmosphere page retained across tabs");
            await Eval("all('[data-tool]')[0].click();$('settings').click();all('[data-theme]')[1].click();all('[data-accent]')[2].click();$('accept').click()");
            await WaitFor("draft===null&&prefs.theme==='light'");
            await Eval("clearTimeout(timer);$('toast').style.opacity=0");
            await Capture("LightAssets");
            await Eval("app.style.zoom=1;app.style.width='980px';app.style.height='498px';app.classList.add('compact','narrow')");
            Ok(await Eval("['header','#assetRows','#scenePage','#toolStrip','.sceneMain','.sceneSide'].every(q=>{const e=document.querySelector(q);return e.scrollWidth<=e.clientWidth+1})")=="true","toolbox narrow layout");
            await Eval("$('p4').click()");
            Ok(await Eval("document.querySelector('.perfBody').scrollWidth<=document.querySelector('.perfBody').clientWidth+1 && $('fpsTarget').value==='30'")=="true","performance narrow layout and filters retained");
            await Eval("fit();$('settings').click();$('restoreLook').click();$('accept').click()");
            await WaitFor("draft===null&&prefs.theme==='dark'");
            await Eval("$('p0').click()");
            Ok(await Eval("page===0&&prefs.todos.length===2&&!window.lastError")=="true","demo tab switching retains state");
            foreach(string path in new[]{@"G:\工作文件",@"G:\项目资产"}){
                var source=new Workspace(data,[@"G:\工作文件",@"G:\项目资产"]);
                var list=source.List(path,"",false,false,CancellationToken.None);
                lines.Add("READONLY "+path+" "+list.Files.Count);
            }
            var oldData=Path.Combine(data,"legacy");
            Directory.CreateDirectory(oldData);
            File.WriteAllText(Path.Combine(oldData,"workspace.json"),"""{"schema":1,"bot":"Test","sync":false,"pins":["keep"],"seen":["old"]}""");
            var migrated=new Workspace(oldData,TestRoots).State;
            Ok(migrated.Theme=="dark"&&migrated.Zoom==100&&migrated.Bot=="Test"&&!migrated.Sync&&migrated.Pins.Contains("keep")&&migrated.Seen.Contains("old"),"1.0 workspace compatible");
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