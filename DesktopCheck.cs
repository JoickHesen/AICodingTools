using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace NexusStudio;
internal sealed partial class MainWindow {
    static readonly string Lab=Environment.GetEnvironmentVariable("NEXUS_STUDIO_TEST_ROOT")
        ?? Path.Combine(Path.GetTempPath(),"NexusStudio","SelfCheck");
    string[] TestRoots=[];
    readonly DataObject testClipboard=new();
    // Hidden desktop checks should not take keyboard focus from the user.
    protected override bool ShowWithoutActivation=>test;
    string PrepareTest(){
        string p=Path.Combine(Lab,"Temp","Verify-"+Guid.NewGuid().ToString("N")[..8]);
        TestRoots=[Path.Combine(p,"工作文件"),Path.Combine(p,"项目资产")];
        foreach(var r in TestRoots)Directory.CreateDirectory(r);
        foreach(var dir in new[]{"设计文档","演示 Demo","录屏","效果图"})Directory.CreateDirectory(Path.Combine(TestRoots[0],dir));
        foreach(var dir in new[]{"模型","材质","蓝图","音效"})Directory.CreateDirectory(Path.Combine(TestRoots[1],dir));
        foreach(var f in new[]{"分区灯光说明.md","交互需求清单.xlsx","展馆漫游.mp4","大厅光照参考.png","展厅迭代记录.txt","入口方案.pdf","项目演示.zip","主展厅.uasset","设计文档/说明书.txt"})
            File.WriteAllText(Path.Combine(TestRoots[0],f),"自测文件 · 测试");
        if(Environment.GetEnvironmentVariable("NEXUS_TREESELECT")=="1"){
            foreach(var name in new[]{"A.txt","B.txt","C.txt","D.txt","E.txt"})
                File.WriteAllText(Path.Combine(TestRoots[0],name),name);
        }
        if(Environment.GetEnvironmentVariable("NEXUS_PHASE1")=="1"){
            foreach(var (name,w,h) in new[]{("横图",2940,1260),("竖图",600,900),("方图",700,700)}){
                using var image=new Bitmap(w,h);
                using var g=Graphics.FromImage(image);
                g.Clear(Color.SteelBlue);
                g.FillEllipse(Brushes.White,(w-Math.Min(w,h))/2,(h-Math.Min(w,h))/2,Math.Min(w,h),Math.Min(w,h));
                image.Save(Path.Combine(TestRoots[0],name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        if(Environment.GetEnvironmentVariable("NEXUS_BOARD_ONLY")=="1"){
            // Single solid-colour VP8 frame, 300 × 150.
            File.WriteAllBytes(Path.Combine(TestRoots[0],"sample.webm"),Convert.FromBase64String("GkXfo59ChoEBQveBAULygQRC84EIQoKEd2VibUKHgQRChYECGFOAZ0DnFUmpZkAWKtexgw9CQE2AgU5XQYFORImERHoAABZUrmtAHa5AGteBAXPFgQGDgQGGhVZfVlA44IewggEsuoGWH0O2dUCi54EAo0CcgQAAgPANAJ0BKiwBlgA+bTaZSaQjIqEgKACADYlpbuF2sR7cB+AAABPYB77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+1YAAD+/2I2///3eb9vN+3m/4aP//z0zXmD+mgAAAAAAAAA"));
            File.WriteAllText(Path.Combine(TestRoots[0],"unsafe.html"),"<script>window.executed=true</script>"+new string('a',140000));
            using var bmp=new Bitmap(100,80);
            bmp.Save(Path.Combine(TestRoots[0],"大厅光照参考.png"),System.Drawing.Imaging.ImageFormat.Png);
            using var writer=new BinaryWriter(File.Create(Path.Combine(TestRoots[0],"tone.wav")));
            writer.Write("RIFF"u8);writer.Write(8036);writer.Write("WAVEfmt "u8);writer.Write(16);
            writer.Write(65537);writer.Write(8000);writer.Write(8000);writer.Write(524289);
            writer.Write("data"u8);writer.Write(8000);writer.Write(new byte[8000]);
            var pdf="%PDF-1.4\n";
            var offsets=new List<int>();
            foreach(var body in new[]{" /Type /Catalog /Pages 2 0 R"," /Type /Pages /Count 2 /Kids [3 0 R 4 0 R]",
                " /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Resources <<>>"," /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources <<>>"}){
                offsets.Add(pdf.Length);pdf+=$"{offsets.Count} 0 obj\n<<{body} >>\nendobj\n";
            }
            var xref=pdf.Length;
            pdf+="xref\n0 5\n0000000000 65535 f \n"+string.Concat(offsets.Select(i=>$"{i:D10} 00000 n \n"));
            File.WriteAllText(Path.Combine(TestRoots[0],"入口方案.pdf"),pdf+$"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        }
        if(Environment.GetEnvironmentVariable("NEXUS_FORMAT_TEST")=="1"){
            var samples=Path.Combine(Lab,"Tests");
            var dwg=Path.Combine(samples,"sample.dwg");
            if(!File.Exists(dwg)){
                var doc=new ACadSharp.CadDocument();
                doc.Entities.Add(new ACadSharp.Entities.Line{StartPoint=new(0,0,0),EndPoint=new(50,50,0)});
                doc.Entities.Add(new ACadSharp.Entities.Circle{Center=new(25,25,0),Radius=20});
                ACadSharp.IO.DwgWriter.Write(dwg,doc);
            }
            foreach(var file in Directory.GetFiles(samples,"sample.*"))File.Copy(file,Path.Combine(TestRoots[0],Path.GetFileName(file)));
        }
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
        async Task CheckDirectory(string name,bool expanded){
            for(var i=0;i<=4;i++){
                var open=i%2==0?expanded:!expanded;
                var state=await Eval("""
                    (()=>{
                        const toggle=$('libraryToggle'),open=!$('library').hidden;
                        const r=toggle.getBoundingClientRect(),hit=document.elementFromPoint(r.x+r.width/2,r.y+r.height/2);
                        const host=open?$('directoryHead'):document.querySelector('.boardHead');
                        return all('#libraryToggle').length===1&&host.firstElementChild===toggle&&toggle.contains(hit)
                            &&toggle.getAttribute('aria-expanded')===String(open)
                            &&$('directoryHead').nextElementSibling===$('history')&&$('history').nextElementSibling===$('places')
                            &&$('desk').previousElementSibling.tagName==='HEADER'
                            &&(!open||($('history').scrollWidth<=$('history').clientWidth+1&&$('crumb').offsetWidth>30
                                &&['back','forward','up','refresh','mkdir','quickNote','addFiles'].every(k=>$(k).offsetWidth>0)
                                &&($('overflow').offsetWidth>0||($('explore').offsetWidth>0&&$('pinFolder').offsetWidth>0))));
                    })()
                    """);
                if(state!="true"||await Eval("!$('library').hidden")!=(open?"true":"false"))throw new Exception($"{name} toggle {i} expected open={open}, layout={state}");
                if(i==1)await Capture(name+(open?"Open":"Closed"));
                if(i==4)break;
                var p=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const r=$('libraryToggle').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                foreach(var type in new[]{"mousePressed","mouseReleased"})
                    await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type,x=p[0],y=p[1],button="left",buttons=type=="mousePressed"?1:0,clickCount=1}));
                await Task.Delay(80);
            }
            Ok(true,name+" four clicks, one reachable toggle, toolbar in rail only");
        }
        async Task Drag(string id,string selector,int distance,bool vertical=false,bool checkResize=false){
            async Task<int> SizeOf()=>int.Parse(await Eval($"Math.round(document.querySelector('{selector}').getBoundingClientRect().{(vertical?"height":"width")})"));
            async Task<double[]> Point()=>JsonSerializer.Deserialize<double[]>(await Eval($"(()=>{{const r=$('{id}').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]}})()"))!;
            async Task Mouse(string type,double x,double y,int clicks=1){
                await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{
                    type,x,y,button="left",buttons=type=="mouseReleased"?0:1,clickCount=clicks
                }));
            }
            var before=await SizeOf();
            var p=await Point();
            double x=p[0]+(vertical?0:distance),y=p[1]+(vertical?distance:0);
            await Mouse("mousePressed",p[0],p[1]);
            await Mouse("mouseMoved",x,y);
            await Task.Delay(110);
            var during=await SizeOf();
            await Mouse("mouseReleased",x,y);
            await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type="mouseMoved",x=p[0],y=p[1],buttons=0}));
            await Task.Delay(120);
            int after=await SizeOf();
            Ok(Math.Abs(during-before)>=12&&Math.Abs(after-during)<=2&&await Eval($"!$('{id}').classList.contains('drag')")=="true",$"{id} mouse drag {before} -> {during} -> {after} CSS px");
            if(id=="leftSplit"){
                Ok(await Eval("$('history').scrollWidth<=$('history').clientWidth+1&&['pinFolder','explore','mkdir','addFiles'].every(k=>$(k).offsetWidth>0)&&$('libraryToggle').nextElementSibling.textContent==='工作目录'")=="true","widened directory actions");
                await Capture("Widened"+after);
            }
            if(id=="mailSplit"){
                Ok(await Eval("document.querySelector('.mailList').offsetWidth>=320&&$('reader').offsetWidth>=374&&$('mailarea').scrollWidth<=$('mailarea').clientWidth+1")=="true","mail pane minima");
            }
            if(checkResize){
                var old=ClientSize;
                var ratio=await Eval("document.querySelector('.mailList').offsetWidth/app.clientWidth");
                ClientSize=new Size(1300,840);
                await Task.Delay(300);
                var scaled=await SizeOf();
                Ok(await Eval($"Math.abs(document.querySelector('.mailList').offsetWidth/app.clientWidth-{ratio})<.01")=="true",$"mail resized {after} -> {scaled} CSS px, fraction {ratio}");
                ClientSize=old;await Task.Delay(320);
            }
            if(await Eval("typeof reviewRPC==='undefined'")=="true")
                Ok(new Workspace(data,TestRoots).State.Ratios.ContainsKey(id),id+" persisted");
            p=await Point();
            for(int n=1;n<=2;n++){
                await Mouse("mousePressed",p[0],p[1],n);
                await Mouse("mouseReleased",p[0],p[1],n);
            }
            await Task.Delay(120);
            int restored=await SizeOf();
            Ok(Math.Abs(restored-before)<=2,$"{id} double-click reset {restored} CSS px");
        }
        async Task Capture(string filename){
            Directory.CreateDirectory(Path.Combine(Lab,"Screenshots"));
            await Task.Delay(440);
            await using var file=File.Create(Path.Combine(Lab,"Screenshots",filename+".png"));
            await view.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        }
        try{
            await WaitFor("typeof ready!=='undefined'&&ready");
            if(Environment.GetEnvironmentVariable("NEXUS_TREEKEYS")=="1"){
                Directory.CreateDirectory(Path.Combine(TestRoots[0],"设计文档","子目录","下一级"));
                await Eval("""
                    show(0);
                    window.dirKey=(key,both=false,target=document.body)=>target.dispatchEvent(new KeyboardEvent('keydown',{key,bubbles:true,cancelable:true,ctrlKey:both,shiftKey:both}));
                    window.dirNamed=name=>all('[data-dir]').find(b=>base(b.title)===name);
                    window.startDir=current;
                    dirKey('ArrowLeft',true)
                    """);
                Ok(await Eval("!opened.size && all('[data-dir]').length===roots.length && current===startDir")=="true","collapse all keeps location");
                await Eval("query(true,null,false).then(()=>window.refreshedTree=true)");
                await WaitFor("window.refreshedTree");
                Ok(await Eval("!opened.size && display.length>0")=="true","background refresh preserves collapse");
                await Eval("dirKey('ArrowRight')");
                await WaitFor("dirNamed('设计文档')");
                Ok(await Eval("!dirNamed('子目录')")=="true","right opens one level");
                await Eval("dirNamed('设计文档').focus();dirKey('ArrowRight',false,document.activeElement)");
                await WaitFor("dirNamed('子目录')");
                Ok(await Eval("document.activeElement===dirNamed('设计文档') && current===startDir")=="true","focused folder keeps focus");
                await Eval("dirKey('ArrowLeft',false,document.activeElement)");
                Ok(await Eval("!dirNamed('子目录') && opened.has(current)")=="true","left folds only selected folder");
                await Eval("chooseFile({},display.find(f=>f.name==='设计文档'));dirKey('ArrowRight',false,listBox)");
                await WaitFor("dirNamed('子目录')");
                Ok(await Eval("sel.name==='设计文档' && !dirNamed('下一级')")=="true","list folder opens without navigation");
                await Eval("""
                    window.toggleHere=(target=listBox)=>target.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',altKey:true,bubbles:true,cancelable:true}));
                    window.otherBranches=[...opened].filter(p=>p!==current);
                    toggleHere()
                    """);
                Ok(await Eval("!opened.has(current) && otherBranches.every(p=>opened.has(p)) && sel.name==='设计文档' && current===startDir")=="true","Alt+Down folds current only despite child selection");
                await Eval("toggleHere()");
                await WaitFor("dirNamed('子目录')");
                Ok(await Eval("opened.size===otherBranches.length+1 && !dirNamed('下一级') && current===startDir")=="true","Alt+Down restores prior branches without recursion");
                Ok(await Eval("toggleHere($('q')) && opened.has(current)")=="true","Alt+Down passes through in text fields");
                Ok(await Eval("binding(keyCommands.find(c=>c.id==='toggleCurrent'),{rename:'Alt+ArrowDown'})===''")=="true","custom Alt+Down binding wins");
                await Eval("dirKey('ArrowLeft',true);dirKey('ArrowRight',true)");
                await WaitFor("!treeExpanding && dirNamed('下一级')");
                Ok(await Eval("opened.has(dirNamed('下一级').title) && !opened.has(roots[1].path)")=="true","recursive only under current directory");
                Ok(await Eval("dirKey('ArrowLeft',true,$('q')) && opened.has(current)")=="true","editing text ignores shortcuts");
                await Eval("""
                    window.treeRpc=rpc;
                    rpc=(cmd,...args)=>cmd==='tree'?new Promise(resolve=>window.releaseBranch=resolve):treeRpc(cmd,...args);
                    dirKey('ArrowRight',true);dirKey('ArrowLeft',true);
                    rpc=treeRpc;releaseBranch({files:[]})
                    """);
                Ok(await Eval("!opened.size && !treeExpanding && treeCache.get(current).length>0")=="true","collapse cancels late reply");
                await Eval("dirKey('ArrowRight',true);dirKey('Escape')");
                Ok(await Eval("!treeExpanding && !opened.size")=="true","escape cancels expansion");
                await Eval("window.previewSteps=[];adjacent=n=>previewSteps.push(n);preview(rows.find(f=>f.name.endsWith('.txt')).path);dirKey('ArrowLeft');dirKey('ArrowRight')");
                Ok(await Eval("previewSteps.join(',')==='-1,1' && !opened.size")=="true","preview navigation retained");
                Ok(await Eval("binding(keyCommands.find(c=>c.id==='expandAll'),{rename:'Ctrl+Shift+ArrowRight'})==='' && !sharesKeyScope('目录树','文件预览')")=="true","existing bindings take precedence");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_ADDRESS")=="1"){
                var nested=Directory.CreateDirectory(Path.Combine(TestRoots[0],"设计文档","A & B","可运行程序"));
                File.WriteAllText(Path.Combine(nested.FullName,"到达.txt"),"ok");
                await Eval("show(0);window.testPath="+JsonSerializer.Serialize(nested.FullName));
                await Eval("""
                    window.originalRpc=rpc;
                    window.treeGate=new Promise(resolve=>window.resumeTree=resolve);
                    rpc=async(cmd,...args)=>{
                        if(cmd==='tree'){window.treeWaiting=true;await treeGate}
                        return originalRpc(cmd,...args)
                    };
                    visit(testPath)
                    """);
                await WaitFor("window.treeWaiting");
                Ok(await Eval("all('[data-file]').some(b=>base(b.title)==='到达.txt')")=="true","list visible while parent tree is blocked");
                await Eval("rpc=originalRpc;resumeTree()");
                await WaitFor("treeCache.has(breadParts(testPath).at(-2))");
                Ok(await Eval("$('address').textContent===testPath && $('address').clientWidth>0")=="true","full path");
                await Eval("all('#address button').at(-3).click()");
                await WaitFor("base(current)==='设计文档' && rows.some(f=>f.name==='说明书.txt')");
                Ok(await Eval("historyBack.at(-1)===testPath")=="true","jump two levels");
                await Eval("$('back').click()");
                await WaitFor("current===testPath && rows.some(f=>f.name==='到达.txt')");
                Ok(await Eval("all('#address button').at(-2).textContent==='A & B'")=="true","back and literal names");
                await Eval("all('#address button').at(-4).click()");
                await WaitFor("current===roots[0].path && rows.length>0");
                Ok(await Eval("$('parentDir').disabled")=="true","workspace root");
                await Eval("$('address').firstElementChild.click()");
                Ok(await Eval("$('goPath').value===current.slice(0,3) && current===roots[0].path")=="true","drive requires confirmation");
                await Eval("closeModal();$('address').click()");
                Ok(await Eval("$('goPath').value===current")=="true","manual path entry");
                await Eval("""
                    closeModal();
                    treeCache.delete(breadParts(testPath).at(-2));
                    rpc=(cmd,...args)=>cmd==='tree'?Promise.reject(new Error('unavailable')):originalRpc(cmd,...args);
                    visit(testPath).finally(()=>{rpc=originalRpc;window.treeDone=true})
                    """);
                await WaitFor("window.treeDone");
                Ok(await Eval("!problem && display.some(f=>f.name==='到达.txt')")=="true","parent failure preserves list");
                await Eval("""
                    window.treeWaiting=false;
                    window.slowParent=new Promise(resolve=>window.finishParent=resolve);
                    rpc=(cmd,...args)=>{
                        if(cmd!=='tree')return originalRpc(cmd,...args);
                        window.treeWaiting=true;
                        return slowParent
                    };
                    visit(testPath).then(()=>window.slowDone=true)
                    """);
                await WaitFor("window.treeWaiting");
                await Eval("rpc=originalRpc;visit(roots[0].path).then(()=>finishParent({files:[]}))");
                await WaitFor("window.slowDone");
                Ok(await Eval("current===roots[0].path && display.length>0 && !treeCache.has(breadParts(testPath).at(-2))")=="true","late parent ignored after switching folders");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_FOLDERDRAFT")=="1"){
                async Task ClickDraftElement(string selector){
                    var xy=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const r=document.querySelector('"+selector+"').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                    foreach(var type in new[]{"mousePressed","mouseReleased"})
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type,x=xy[0],y=xy[1],button="left",buttons=type=="mousePressed"?1:0,clickCount=1}));
                }
                var rootPath=TestRoots[0];
                await Eval("""
                    show(0);openLibrary();
                    window.treeInput=()=>document.querySelector('#dirs .folderDraft input');
                    window.bothDrafts=()=>all('.folderDraft').length===2&&treeInput()?.offsetWidth>0&&$('newName')?.offsetWidth>0&&
                        !!document.querySelector('#filebox .folderDraft .badge svg')&&!!document.querySelector('#dirs .folderDraft svg');
                    window.typeFolder=(text,field=$('newName'))=>{field.focus();field.value=text;field.dispatchEvent(new Event('input',{bubbles:true}))};
                    window.folderKey=(key,opts={},el=document.activeElement)=>el.dispatchEvent(new KeyboardEvent('keydown',{key,bubbles:true,cancelable:true,...opts}));
                    window.draftShortcut=()=>folderKey('N',{ctrlKey:true,shiftKey:true},document.body);
                    window.childDir=name=>all('#dirs [data-dir]').find(b=>base(b.title)===name);
                    window.fileRow=name=>all('[data-file]').find(b=>base(b.title)===name);
                    window.mirrored=(field,selected)=>{
                        const mirror=field.nextElementSibling,mark=mirror?.querySelector('mark');
                        if(!mark||!mirror.classList.contains('folderSelection'))return false;
                        const box=mirror.getBoundingClientRect(),r=field.getBoundingClientRect();
                        return document.activeElement!==field&&mirror.textContent===field.value&&mark.textContent===selected
                            &&getComputedStyle(mark).backgroundColor===getComputedStyle(document.activeElement,'::selection').backgroundColor
                            &&getComputedStyle(mirror).pointerEvents==='none'&&mirror.getAttribute('aria-hidden')==='true'
                            &&Math.abs(box.width-r.width)<1&&Math.abs(box.height-r.height)<1&&all('.folderSelection').length===1;
                    };
                    window.beforeCount=rows.length;
                    """);
                await ClickDraftElement("#mkdir");
                await WaitFor("bothDrafts()");
                Ok(await Eval("tiles&&document.activeElement===$('newName')&&$('newName').selectionStart===0&&$('newName').selectionEnd===5&&treeInput().value==='新建文件夹'")=="true","grid and tree show same new folder with selected name");
                Ok(await Eval("!selection().length&&rows.length===beforeCount&&document.querySelectorAll('#filebox [data-file]').length===beforeCount")=="true"&&!Directory.Exists(Path.Combine(rootPath,"新建文件夹")),"draft is not a real file or action target");
                Ok(await Eval("mirrored(treeInput(),'新建文件夹')")=="true","tree has matching blue text selection on initial open");
                await Capture("FolderGrid");
                await Eval("$('newName').setSelectionRange(1,4)");
                await WaitFor("mirrored(treeInput(),'建文件')");
                Ok(await Eval("document.activeElement===$('newName')")=="true","partial selection does not steal central keyboard focus");
                await Eval("$('newName').setSelectionRange(2,2)");
                await WaitFor("!document.querySelector('.folderSelection')");
                Ok(true,"collapse removes mirror without typing");
                await Eval("$('newName').select()");
                await WaitFor("mirrored(treeInput(),'新建文件夹')");
                await ClickDraftElement("#dirs .folderDraft input");
                await WaitFor("mirrored($('newName'),'新建文件夹')");
                Ok(await Eval("document.activeElement===treeInput()&&treeInput().selectionEnd===5")=="true","clicking selected tree name switches real input focus");
                await ClickDraftElement("#filebox .folderDraft input");
                await WaitFor("mirrored(treeInput(),'新建文件夹')");
                await view.CallDevToolsProtocolMethodAsync("Input.insertText",JsonSerializer.Serialize(new{text="视觉方案"}));
                Ok(await Eval("treeInput().value==='视觉方案'&&$('newName').value==='视觉方案'")=="true","central typing mirrored to directory tree");
                Ok(await Eval("!document.querySelector('.folderSelection')")=="true","typing removes both selection highlights");
                await ClickDraftElement("#dirs .folderDraft input");
                await Eval("treeInput().select()");
                await view.CallDevToolsProtocolMethodAsync("Input.insertText",JsonSerializer.Serialize(new{text="视觉提案"}));
                await Eval("folderKey('Enter',{isComposing:true})");
                Ok(await Eval("bothDrafts()&&$('newName').value==='视觉提案'&&!pendingFolder.saving")=="true","tree edits mirrored and composing Enter ignored");
                await Eval("treeInput().setSelectionRange(1,3);drawTree();renderFiles()");
                await WaitFor("mirrored($('newName'),'觉提')");
                Ok(true,"tree selection mirrored after redraw");
                await Capture("TreeSelection");
                Ok(await Eval("bothDrafts()&&document.activeElement===treeInput()&&treeInput().value==='视觉提案'&&treeInput().selectionStart===1")=="true","redraw preserves text, selection and focus");
                await ClickDraftElement("#filebox .folderDraft input");
                await Eval("$('newName').select()");
                await view.CallDevToolsProtocolMethodAsync("Input.insertText",JsonSerializer.Serialize(new{text="品牌视觉方案"}));
                await Eval("query(true)");
                await WaitFor("rpcMap.size===0&&bothDrafts()");
                Ok(await Eval("treeInput().value==='品牌视觉方案'&&$('newName').value===treeInput().value&&document.activeElement===$('newName')")=="true","switch editors and refresh directory while typing");
                await Capture("FolderSynced");
                await Eval("folderKey('Escape')");
                Ok(await Eval("!pendingFolder&&!$('newName')&&!all('.folderDraft').length")=="true"&&!Directory.Exists(Path.Combine(rootPath,"品牌视觉方案")),"Esc cancels in both views without creating");
                await Eval("$('viewGrid').click();draftShortcut()");
                Ok(await Eval("!tiles&&bothDrafts()&&$('filebox').querySelector('.fh').nextElementSibling.classList.contains('folderDraft')")=="true","keyboard shortcut adds row below list header");
                Ok(await Eval("mirrored(treeInput(),'新建文件夹')")=="true","list view mirrors the name");
                await Eval("typeFolder('长文件名'.repeat(12)+'蓝色部分');$('newName').setSelectionRange(48,52)");
                await WaitFor("mirrored(treeInput(),'蓝色部分')");
                Ok(await Eval("(()=>{const mirror=treeInput().nextElementSibling,mark=mirror.querySelector('mark').getBoundingClientRect(),box=mirror.getBoundingClientRect();return mark.left>=box.left&&mark.right<=box.right+1})()")=="true","long name keeps end selection visible within tree field");
                await Eval("typeFolder('设计文档');folderKey('Enter')");
                await WaitFor("treeInput()?.getAttribute('aria-invalid')==='true'");
                Ok(await Eval("bothDrafts()&&document.activeElement===$('newName')&&$('newName').value==='设计文档'")=="true","duplicate name keeps both editors open");
                Ok(await Eval("mirrored(treeInput(),'设计文档')")=="true","invalid name reselected on both sides");
                await Eval("typeFolder('CON');folderKey('Enter')");
                await WaitFor("$('newName')?.getAttribute('aria-invalid')==='true'");
                Ok(await Eval("bothDrafts()&&!pendingFolder.saving")=="true","reserved name rejected without losing draft");
                await Eval("typeFolder('海报设计',treeInput())");
                Ok(await Eval("$('toast').style.opacity==='0'&&!$('newName').hasAttribute('aria-invalid')&&$('newName').value==='海报设计'")=="true","editing either field clears stale feedback in both views");
                await Eval("folderKey('Enter');folderKey('Enter')");
                await WaitFor("!pendingFolder&&childDir('海报设计')&&fileRow('海报设计')?.classList.contains('chosen')");
                Ok(Directory.Exists(Path.Combine(rootPath,"海报设计"))&&await Eval("rows.length===beforeCount+1&&childDir('海报设计').classList.contains('chosenFolder')&&sel.name==='海报设计'&&current===roots[0].path")=="true","commit once, select both actual entries, stay in parent");
                await Eval("$('toast').style.opacity='0';folderKey('Delete')");
                await WaitFor("!mutating&&!childDir('海报设计')&&!fileRow('海报设计')");
                Ok(await Eval("$('pop').style.display!=='flex'&&$('toast').style.opacity==='0'")=="true"&&!Directory.Exists(Path.Combine(rootPath,"海报设计")),"newly named folder recycles without dialog or toast");
                await Eval("folderKey('z',{ctrlKey:true})");
                await WaitFor("!mutating&&childDir('海报设计')&&fileRow('海报设计')");
                Ok(Directory.Exists(Path.Combine(rootPath,"海报设计")),"Ctrl+Z restores newly named folder in both views");
                await Eval("""
                    childDir('录屏').dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,cancelable:true}));
                    all('[data-act]').find(b=>b.textContent==='新建文件夹').click()
                    """);
                await WaitFor("base(current)==='录屏'&&bothDrafts()");
                Ok(await Eval("!tiles&&!$('filebox').querySelector('.empty')?.offsetHeight&&treeInput().closest('.folderDraft').previousElementSibling===childDir('录屏')")=="true","context menu targets empty child in list view");
                await Capture("EmptyList");
                await Eval("folderKey('Escape')");
                Ok(await Eval("$('filebox').querySelector('.empty')?.offsetHeight>0")=="true","cancel restores empty view");
                await Eval("$('viewGrid').click();$('mkdir').click()");
                await ClickDraftElement("#filebox");
                await WaitFor("!pendingFolder&&fileRow('新建文件夹')");
                Ok(Directory.Exists(Path.Combine(rootPath,"录屏","新建文件夹")),"click blank space confirms name");
                await Eval("$('mkdir').click()");
                Ok(await Eval("bothDrafts()&&treeInput().value==='新建文件夹 (2)'&&$('newName').value===treeInput().value")=="true","unique next default");
                await Eval("folderKey('Escape');visit(roots[0].path)");
                await WaitFor("rows.some(f=>f.name==='展厅迭代记录.txt')");
                await Eval("preview(rows.find(f=>f.name==='展厅迭代记录.txt').path);$('libraryToggle').click();draftShortcut()");
                Ok(await Eval("!active&&!$('explorer').hidden&&!$('library').hidden&&bothDrafts()")=="true","preview and collapsed tree switch back to folder views");
                await Eval("folderKey('Escape');$('q').value='肯定不存在的名字';query()");
                await WaitFor("!rows.length");
                await Eval("draftShortcut();typeFolder('项目初稿')");
                await ClickDraftElement("#viewGrid");
                Ok(await Eval("bothDrafts()&&!tiles&&treeInput().value==='项目初稿'&&document.activeElement===$('newName')")=="true","grid-list switch retains pending name even with filter");
                await Eval("$('newName').focus();folderKey('Enter')");
                await WaitFor("!pendingFolder&&fileRow('项目初稿')&&childDir('项目初稿')");
                Ok(await Eval("!$('q').value&&picked.has(fileRow('项目初稿').title)")=="true","created folder visible after filtering");
                await Eval("inlineCreate('.txt');folderKey('Escape');$('quickNote').click();folderKey('Escape')");
                Ok(await Eval("!$('newName')&&!pendingFolder&&!window.lastError")=="true","existing text and note creation unaffected");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_HOVERHINTS")=="1"){
                async Task MovePointer(string id){
                    var xy=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const r=$('"+id+"').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                    await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type="mouseMoved",x=xy[0],y=xy[1]}));
                }
                async Task Hover(string id,string title,string key){
                    await MovePointer(id);
                    await WaitFor("!$('actionTip').hidden&&hintOwner===$('"+id+"')");
                    var check=await Eval("tipMatches("+JsonSerializer.Serialize(title)+","+JsonSerializer.Serialize(key)+")");
                    Ok(check=="true","hover "+id+" "+title+" "+key);
                }
                await Eval("""
                    show(0);proportions.leftSplit=.225;fit();
                    window.tipMatches=(label,key)=>{
                        const box=$('actionTip').getBoundingClientRect(),owner=hintOwner.getBoundingClientRect();
                        return $('tipText').textContent===label&&$('tipKey').textContent===key&&$('tipKey').hidden===!key
                            &&hintOwner.getAttribute('aria-describedby')==='actionTip'&&!hintOwner.hasAttribute('title')
                            &&box.left>=0&&box.right<=innerWidth&&box.top>=0&&box.bottom<=innerHeight
                            &&(box.top>=owner.bottom||box.bottom<=owner.top)
                    };
                    window.pressHintKey=(el,key,flags={})=>el.dispatchEvent(new KeyboardEvent('keydown',{key,bubbles:true,cancelable:true,...flags}));
                    """);
                await WaitFor("$('explore').offsetWidth&&$('pinFolder').offsetWidth");
                await Hover("explore","在资源管理器中打开当前目录","Ctrl+Shift+E");
                await Capture("ExploreHint");
                await Hover("mkdir","新建文件夹","Ctrl+Shift+N");
                Ok(await Eval("$('tipNote').textContent.includes('右键')")=="true","secondary action still discoverable");
                await Hover("quickNote","新建速记","Ctrl+N");
                await Hover("addFiles","添加文件到当前目录","Ctrl+O");
                await Hover("pinFolder","收藏当前目录","Ctrl+D");
                await Eval("pressHintKey(document.body,'d',{ctrlKey:true})");
                await WaitFor("prefs.pins.includes(current)&&$('actionTip').hidden");
                Ok(ws.State.Pins.Count==1,"shortcut triggers folder favorite and closes tip");
                await Hover("refresh","刷新当前目录","F5");
                await Hover("pinFolder","取消收藏当前目录","Ctrl+D");
                await Hover("addDirectory","添加文件夹到工作目录","Ctrl+Shift+O");
                await Capture("BottomHint");
                await Hover("settings","打开设置","Ctrl+,");
                await MovePointer("dirs");
                await WaitFor("$('actionTip').hidden&&!$('settings').hasAttribute('aria-describedby')");
                Ok(true,"pointer leave dismisses tip");
                await Eval("""
                    window.exploreBind=()=>keyCommands.findIndex(c=>c.id==='explore');
                    settings(4);
                    const pick=all('[data-bind]')[exploreBind()];
                    pick.click();pressHintKey(pick,'F8');$('accept').click()
                    """);
                await WaitFor("!draft&&hint('explore')==='F8'");
                await Hover("explore","在资源管理器中打开当前目录","F8");
                Ok(new Workspace(data,TestRoots).State.Shortcuts["explore"]=="F8","persist new binding");
                await Eval("""
                    window.openCheck=0;
                    window.cachedOpen=$('explore').onclick;
                    $('explore').onclick=()=>openCheck++;
                    pressHintKey(document.body,'E',{ctrlKey:true,shiftKey:true});
                    pressHintKey($('q'),'F8');pressHintKey(document.body,'F8');
                    $('explore').onclick=cachedOpen;
                    """);
                Ok(await Eval("openCheck===1")=="true","new shortcut dispatches once, retired key and typing ignored");
                await Eval("settings(4);all('[data-clear]')[exploreBind()].click();$('accept').click()");
                await WaitFor("!draft&&hint('explore')===''");
                await Hover("up","上一级目录","Alt+ArrowUp");
                await Hover("explore","在资源管理器中打开当前目录","未设置快捷键");
                Ok(await Eval("!$('explore').hasAttribute('aria-keyshortcuts')&&binding(keyCommands.find(c=>c.id==='pinFolder'),{rename:'Ctrl+D'})===''")=="true","cleared key omitted from accessibility metadata and custom binding takes precedence");
                await Eval("settings(4);all('[data-default]')[exploreBind()].click();$('accept').click()");
                await WaitFor("!draft&&hint('explore')==='Ctrl+Shift+E'");
                await Eval("proportions.leftSplit=.15;fit()");
                await WaitFor("$('overflow').offsetWidth&&!$('explore').offsetWidth");
                await Hover("overflow","更多文件操作","");
                await Eval("$('overflow').click()");
                Ok(await Eval("all('#menu kbd').length===5&&$('menu').textContent.includes('Ctrl+Shift+E')&&$('menu').textContent.includes('Ctrl+O')")=="true","collapsed toolbar menu shows actual keys");
                await Eval("hideMenu();proportions.leftSplit=.29;prefs.zoom=120;applyLook(prefs);fit();if($('library').hidden)$('libraryToggle').click()");
                await WaitFor("$('explore').offsetWidth>0&&Number(app.style.zoom)>1");
                await Hover("explore","在资源管理器中打开当前目录","Ctrl+Shift+E");
                Ok(await Eval("!window.lastError")=="true","no script errors at increased scale");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_MOVEUNDO")=="1"){
                CheckFileHistory(Ok);
                var binRoot=Directory.CreateDirectory(Path.Combine(TestRoots[0],"回收还原验证")).FullName;
                var sample=Path.Combine(binRoot,"精确还原.txt");
                File.WriteAllText(sample,"原件");
                var token=RecycleBin.Send(sample);
                Ok(!File.Exists(sample)&&token.Length>0,"Windows recycle returns item identity");
                File.WriteAllText(sample,"同名新建");
                try{RecycleBin.Restore(token,sample);throw new Exception("overwrote existing item");}catch(IOException){}
                Ok(File.ReadAllText(sample)=="同名新建","restore refuses occupied path");
                var later=RecycleBin.Send(sample);
                RecycleBin.Restore(token,sample);
                Ok(File.ReadAllText(sample)=="原件","exact restore with two identically named items");
                File.Move(sample,Path.Combine(binRoot,"还原的原件.txt"));
                RecycleBin.Restore(later,sample);
                Ok(File.ReadAllText(sample)=="同名新建","restore second item independently");
                ws.Pin(binRoot);ws.Remember(sample);
                ws.SaveTodo(JsonSerializer.SerializeToElement(new{title="恢复关联",path=sample}));
                ws.RemoveEntry(binRoot,true,"dir",false,ws.RemovalKey(binRoot,true));
                Ok(!Directory.Exists(binRoot)&&!ws.State.Pins.Contains(binRoot)&&ws.State.Todos[0].Path=="","folder recycle detaches links");
                var restoredDir=ws.UndoFiles([]);
                if(restoredDir.Issues.Count!=0)throw new Exception(string.Join("\n",restoredDir.Issues));
                Ok(File.Exists(sample)&&ws.State.Pins.Contains(binRoot)&&ws.State.Todos[0].Path==sample&&ws.State.Recent.Contains(sample),"folder restore includes contents and links");
                var firstRoot=TestRoots[0];
                var documents=Path.Combine(firstRoot,"设计文档");
                var notes=Path.Combine(firstRoot,"展厅迭代记录.txt");
                var archive=Path.Combine(firstRoot,"项目演示.zip");
                var inNotes=Path.Combine(documents,Path.GetFileName(notes));
                var inArchive=Path.Combine(documents,Path.GetFileName(archive));
                await Eval("""
                    show(0);openLibrary();
                    window.leafNamed=name=>all('[data-leaf]').find(b=>base(b.title)===name);
                    window.dirNamed=name=>all('[data-dir]').find(b=>base(b.title)===name);
                    window.pressKey=(key,flags={},el=document.body)=>el.dispatchEvent(new KeyboardEvent('keydown',{bubbles:true,cancelable:true,key,...flags}));
                    window.selectPair=()=>{
                        leafNamed('展厅迭代记录.txt').click();
                        leafNamed('项目演示.zip').dispatchEvent(new MouseEvent('click',{ctrlKey:true,bubbles:true}))
                    };
                    window.dragTo=(leaf,dir)=>{
                        const transfer=new DataTransfer();
                        leaf.dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:transfer}));
                        dir.dispatchEvent(new DragEvent('drop',{bubbles:true,cancelable:true,dataTransfer:transfer}))
                    };
                    query(true)
                    """);
                await WaitFor("dirNamed('回收还原验证')&&leafNamed('项目演示.zip')");
                await Eval("dirNamed('设计文档').querySelector('[data-toggle]').click()");
                await WaitFor("leafNamed('说明书.txt')");
                await Eval("selectPair();dragTo(leafNamed('展厅迭代记录.txt'),dirNamed('设计文档'))");
                await WaitFor("!mutating&&active.includes('设计文档')&&leafNamed('项目演示.zip')?.title.includes('设计文档')");
                Ok(!File.Exists(notes)&&!File.Exists(archive)&&File.Exists(inNotes)&&File.Exists(inArchive),"plain group drag moves both originals and refreshes expanded branch");
                await Eval("pressKey('z',{ctrlKey:true},$('q'));pressKey('Delete',{shiftKey:true},$('q'))");
                Ok(await Eval("!mutating&&$('pop').style.display!=='flex'")=="true"&&File.Exists(inNotes),"input field retains text undo and delete keys");
                await Eval("pressKey('z',{ctrlKey:true})");
                await WaitFor("!mutating&&rows.some(f=>f.name==='项目演示.zip')");
                Ok(File.Exists(notes)&&File.Exists(archive)&&!File.Exists(inNotes)&&!File.Exists(inArchive),"Ctrl+Z restores multi-file move in one step");
                await Eval("selectPair();$('toast').style.opacity='0';pressKey('Delete')");
                Ok(await Eval("$('pop').style.display!=='flex'")=="true","Delete recycles without a confirmation dialog");
                await WaitFor("!mutating&&!rows.some(f=>f.name==='项目演示.zip')");
                Ok(!File.Exists(notes)&&!File.Exists(archive)&&await Eval("$('toast').style.opacity==='0'&&$('pop').style.display!=='flex'")=="true","pair recycled silently without a success popup");
                await Eval("pressKey('z',{ctrlKey:true})");
                await WaitFor("!mutating&&rows.some(f=>f.name==='项目演示.zip')");
                Ok(File.Exists(notes)&&File.Exists(archive),"Ctrl+Z restores the whole recycled group");
                var originalUnrelated=Path.Combine(firstRoot,"分区灯光说明.md");
                var unrelated=ws.EditPath(originalUnrelated,"说明校对",false,"unrelated");
                await Eval("selectPair();pressKey('Delete',{shiftKey:true})");
                Ok(await Eval("$('dialog').textContent.includes('无法撤销')&&$('accept').classList.contains('permanent')&&document.activeElement===$('cancel')")=="true","Shift+Delete explicit irreversible warning and cancel focus");
                await Capture("PermanentConfirmation");
                await Eval("$('cancel').click()");
                Ok(File.Exists(notes)&&File.Exists(archive),"cancel permanent delete keeps originals");
                await Eval("pressKey('Delete',{shiftKey:true});$('accept').click()");
                await WaitFor("!mutating&&!rows.some(f=>f.name==='项目演示.zip')");
                Ok(!File.Exists(notes)&&!File.Exists(archive)&&File.Exists(sample),"permanent removal limited to confirmed sample pair");
                await Eval("pressKey('z',{ctrlKey:true})");
                await WaitFor("!mutating&&$('toast').textContent.includes('永久删除，无法撤销')");
                Ok(!File.Exists(notes)&&!File.Exists(archive),"permanent delete not replayed by undo");
                Ok(File.Exists(unrelated),"irreversible step does not undo an earlier rename by surprise");
                await Eval("pressKey('z',{ctrlKey:true})");
                await WaitFor("!mutating&&rows.some(f=>f.name==='分区灯光说明.md')");
                Ok(File.Exists(originalUnrelated)&&!File.Exists(unrelated),"unrelated history remains available after permanent deletion");
                await Eval("pressKey('Delete',{shiftKey:true},all('[data-dir]')[0])");
                Ok(await Eval("$('pop').style.display!=='flex'")=="true"&&Directory.Exists(firstRoot),"root permanent deletion blocked");
                await Eval("dirNamed('回收还原验证').click()");
                await WaitFor("base(current)==='回收还原验证'&&rows.length===2");
                await Eval("pressKey('Delete',{shiftKey:true});$('accept').click()");
                await WaitFor("!mutating&&current===roots[0].path&&!dirNamed('回收还原验证')");
                Ok(!Directory.Exists(binRoot)&&Directory.Exists(documents),"confirmed permanent removal of nonempty isolated directory returns to parent");
                var other=Directory.CreateDirectory(Path.Combine(Directory.GetParent(data)!.FullName,"品牌设计")).FullName;
                var other2=Directory.CreateDirectory(Path.Combine(Directory.GetParent(data)!.FullName,"外部文档")).FullName;
                var other3=Directory.CreateDirectory(Path.Combine(Directory.GetParent(data)!.FullName,"视频素材")).FullName;
                File.WriteAllText(Path.Combine(other,"校对.txt"),"保留");
                await Eval("window.outsideFolder="+JsonSerializer.Serialize(other)+"; $('addDirectory').dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,cancelable:true}));all('[data-act]').find(b=>b.textContent==='粘贴文件夹路径').click();$('goPath').value=outsideFolder;$('accept').click()");
                await WaitFor("current===outsideFolder&&leafNamed('校对.txt')&&$('pop').style.display!=='flex'");
                Ok(new Workspace(data,TestRoots).State.Extra.Contains(other)&&await Eval("$('addDirectory').offsetHeight>=30")=="true","add folder by path is visible, opened and persisted");
                await Eval("addDirectories('rootPath',outsideFolder)");
                await WaitFor("rpcMap.size===0");
                Ok(ws.State.Extra.Count==1,"duplicate folder not added twice");
                var dropAt=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const r=$('addDirectory').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                foreach(string type in new[]{"dragEnter","dragOver","drop"})
                    await view.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent",JsonSerializer.Serialize(new{
                        type,x=dropAt[0],y=dropAt[1],data=new{items=Array.Empty<object>(),files=new[]{other2,other3},dragOperationsMask=1}
                    }));
                await WaitFor("roots.length===5&&dirNamed('视频素材')&&dirNamed('外部文档')");
                Ok(new Workspace(data,TestRoots).State.Extra.Count==3,"drag two external directories to add both as roots");
                await Capture("CustomFolders");
                await Eval("removeRoot(outsideFolder);$('accept').click()");
                await WaitFor("!dirNamed('品牌设计')&&roots.length===4");
                Ok(File.ReadAllText(Path.Combine(other,"校对.txt"))=="保留"&&!new Workspace(data,TestRoots).State.Extra.Contains(other),"removing shortcut keeps external files");
                Ok(await Eval("hint('undoFiles')==='Ctrl+Z'&&hint('permanentDelete')==='Shift+Delete'&&hint('delete')==='Delete'")=="true","undo and both delete commands in configurable catalogue");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_TREESELECT")=="1"){
                async Task ClickLeaf(string name,int modifiers=0){
                    var xy=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const b=testLeaf('"+name+"');b.scrollIntoView({block:'nearest'});const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                    foreach(var type in new[]{"mousePressed","mouseReleased"})
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{
                            type,x=xy[0],y=xy[1],button="left",buttons=type=="mousePressed"?1:0,clickCount=1,modifiers
                        }));
                }
                await Eval("""
                    show(0);openLibrary();
                    window.testLeaf=name=>all('[data-leaf]').find(b=>base(b.title)===name);
                    window.treeNames=()=>all('[data-leaf].selected').map(b=>base(b.title)).join(',');
                    window.treeKey=key=>document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key,bubbles:true,cancelable:true}));
                    window.treeMenu=name=>testLeaf(name).dispatchEvent(new MouseEvent('contextmenu',{clientX:250,clientY:320,bubbles:true,cancelable:true}));
                    window.testDir=()=>all('[data-dir]').find(b=>base(b.title)==='设计文档');
                    """);
                await WaitFor("testLeaf('E.txt')?.offsetWidth>0");
                await ClickLeaf("A.txt");
                Ok(await Eval("base(active)==='A.txt'&&treeNames()==='A.txt'")=="true","single click previews file");
                await ClickLeaf("D.txt",8);
                Ok(await Eval("treeNames()==='A.txt,B.txt,C.txt,D.txt'&&base(active)==='A.txt'&&$('activity').textContent.includes('4 项')")=="true","Shift selects inclusive range without changing preview");
                await WaitFor("$('stage').textContent.includes('A.txt')");
                await Capture("TreeRange");
                Ok(await Eval("treeNames()==='A.txt,B.txt,C.txt,D.txt'")=="true","preview completion preserves group");
                await ClickLeaf("B.txt",8);
                Ok(await Eval("treeNames()==='A.txt,B.txt'")=="true","Shift shrinks from fixed anchor");
                await ClickLeaf("D.txt",2);
                Ok(await Eval("treeNames()==='A.txt,B.txt,D.txt'")=="true","Ctrl adds a separate file");
                await ClickLeaf("D.txt",2);
                Ok(await Eval("treeNames()==='A.txt,B.txt'")=="true","Ctrl toggles off");
                await ClickLeaf("D.txt",2);
                await ClickLeaf("E.txt",10);
                Ok(await Eval("treeNames()==='A.txt,B.txt,D.txt,E.txt'")=="true","Ctrl+Shift adds range");
                await ClickLeaf("B.txt",8);
                Ok(await Eval("treeNames()==='B.txt,C.txt,D.txt'")=="true","reverse range");
                await Eval("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'Delete',shiftKey:true,bubbles:true,cancelable:true}))");
                Ok(await Eval("document.querySelector('.batch')?.innerText.split('\\n').map(base).join(',')==='B.txt,C.txt,D.txt'")=="true","Shift+Delete confirmation excludes preview and unrelated files");
                await Eval("closeModal();drawTree();paint();renderFiles()");
                Ok(await Eval("treeNames()==='B.txt,C.txt,D.txt'&&all('[data-file].chosen').length===3")=="true","redraw keeps tree and file list in sync");
                await Eval("treeKey('F2')");
                Ok(await Eval("$('renamePlan')?.textContent.includes('B.txt')&&$('renamePlan').textContent.includes('D.txt')")=="true","F2 batch rename on tree selection");
                await Eval("closeModal();treeMenu('C.txt');all('[data-act]').find(b=>b.textContent.includes('任务与待办')).click();all('[data-subaction]')[0].click()");
                Ok(await Eval("all('[data-jumppath]').length===3")=="true","context menu passes all paths to work task");
                await Eval("closeModal();treeMenu('E.txt');hideMenu()");
                Ok(await Eval("treeNames()==='E.txt'&&selection().length===1")=="true","right click outside group targets only that file");
                await ClickLeaf("E.txt",2);
                await Eval("treeKey('Delete')");
                Ok(await Eval("!treeNames()&&!selection().length&&$('pop').style.display!=='flex'&&base(active)==='A.txt'")=="true","empty selection never deletes focused or previewed file");
                await ClickLeaf("C.txt");
                await ClickLeaf("E.txt",2);
                Ok(await Eval("treeNames()==='C.txt,E.txt'")=="true","Ctrl retains plain-click preview selection");
                await Eval("""
                    const transfer=new DataTransfer();
                    testLeaf('C.txt').dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:transfer}));
                    testDir().dispatchEvent(new DragEvent('drop',{bubbles:true,cancelable:true,ctrlKey:true,dataTransfer:transfer}));
                    """);
                await WaitFor("!busy");
                Ok(File.Exists(Path.Combine(TestRoots[0],"设计文档","C.txt"))&&File.Exists(Path.Combine(TestRoots[0],"设计文档","E.txt"))&&!File.Exists(Path.Combine(TestRoots[0],"设计文档","D.txt")),"Ctrl drag copies only selected files");
                await Eval("testDir().querySelector('[data-toggle]').click()");
                await WaitFor("testLeaf('说明书.txt')");
                await ClickLeaf("说明书.txt",2);
                Ok(await Eval("selection().length===3&&selection().every(f=>!f.isDir)&&base(active)==='C.txt'")=="true","select across expanded directories");
                await Eval("testDir().querySelector('[data-toggle]').click()");
                Ok(await Eval("treeNames()==='C.txt,E.txt'&&selection().length===2")=="true","collapse excludes hidden files");
                await Eval("treeKey('Escape')");
                Ok(await Eval("treeNames()==='C.txt'&&!treePicking&&base(active)==='C.txt'")=="true","Esc clears group and keeps preview");
                await Eval("testDir().click()");
                await WaitFor("base(current)==='设计文档'&&!active&&!picked.size&&rows.length===3");
                Ok(await Eval("!treeNames()&&!treePicking")=="true","folder navigation resets group");
                await ClickLeaf("A.txt",8);
                Ok(await Eval("treeNames()==='A.txt'&&selection().length===1")=="true","first Shift click starts a new range");
                await Eval("""
                    testLeaf('A.txt').click();
                    testLeaf('D.txt').dispatchEvent(new MouseEvent('click',{ctrlKey:true,bubbles:true}));
                    """);
                await WaitFor("current===roots[0].path&&rows.some(f=>f.name==='D.txt')");
                Ok(await Eval("treeNames()==='A.txt,D.txt'&&selection().length===2")=="true","Ctrl during cross-directory navigation retains first file");
                await Eval("testLeaf('D.txt').dispatchEvent(new KeyboardEvent('keydown',{key:'x',ctrlKey:true,bubbles:true,cancelable:true}))");
                Ok(await Eval("cutBuffer.map(f=>f.name).join(',')==='A.txt,D.txt'")=="true","Ctrl+X targets only the group");
                await Eval("treeKey('Escape');treeKey('Escape')");
                await ClickLeaf("说明书.txt");
                await WaitFor("base(active)==='说明书.txt'");
                Ok(await Eval("treeNames()==='说明书.txt'&&!treePicking")=="true","plain click into a different folder still previews");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_WORKLINKS")=="1"){
                var a=Path.Combine(TestRoots[0],"设计文档");
                var b=Path.Combine(TestRoots[0],"展厅迭代记录.txt");
                var oldDir=Path.Combine(data,"Legacy");
                Directory.CreateDirectory(oldDir);
                File.WriteAllText(Path.Combine(oldDir,"workspace.json"),JsonSerializer.Serialize(new {
                    schema=1,folderTasks=new Dictionary<string,FolderTask>{{a,new("","历史任务","进行中")}},
                    todos=new[]{new{id="legacy",title="历史待办",due="",path=b,source="",done=false,created=0}}
                },Json.Opt));
                var legacy=new Workspace(oldDir,TestRoots);
                legacy.Pin(a);
                legacy=new Workspace(oldDir,TestRoots);
                Ok(legacy.State.WorkTasks.Single().Paths.Single()==a&&legacy.State.Todos.Single().Paths!.Single()==b,"legacy links upgraded once");
                await Eval("""
                    show(0);
                    window.rowByName=name=>all('[data-file]').find(b=>base(b.title)===name);
                    window.contextFor=el=>{
                        el.dispatchEvent(new MouseEvent('contextmenu',{clientX:460,clientY:360,bubbles:true,cancelable:true}))
                        all('[data-act]').find(b=>b.textContent.includes('任务与待办')).click()
                    };
                    window.sub=i=>all('[data-subaction]')[i].click();
                    window.chooseFirst=()=>{all('[data-picklink]')[0].click();$('accept').click()};
                    window.mix=()=>{
                        rowByName('设计文档').click();
                        rowByName('展厅迭代记录.txt').dispatchEvent(new MouseEvent('click',{ctrlKey:true,bubbles:true}));
                        contextFor(rowByName('设计文档'))
                    };
                    mix()
                    """);
                Ok(await Eval("picked.size===2&&all('[data-subaction]').length===6&&$('workMenu').offsetWidth>0")=="true","six actions on mixed selection");
                await Capture("TaskMenu");
                await Eval("sub(0);$('taskName').value='交付校对';$('accept').click()");
                await WaitFor("prefs.workTasks.length===1&&prefs.workTasks[0].paths.length===2");
                Ok(await Eval("all('[data-file].hasWork').length===2")=="true","task indicators");
                await Eval("mix();sub(2);$('todoTitle').value='检查尺寸';$('accept').click()");
                await WaitFor("prefs.todos.length===1&&prefs.todos[0].paths.length===2");
                Ok(ws.State.Todos[0].TaskId==ws.State.WorkTasks[0].Id,"todo under shared task");
                await Eval("contextFor(rowByName('录屏'));sub(1);chooseFirst()");
                await WaitFor("prefs.workTasks[0].paths.length===3");
                await Eval("contextFor(rowByName('录屏'));sub(3);chooseFirst()");
                await WaitFor("prefs.todos[0].paths.length===3");
                await Eval("contextFor(rowByName('录屏'));sub(4)");
                Ok(await Eval("all('[data-workopen]').length===2")=="true","file relationship view");
                await Capture("TaskLinks");
                await Eval("all('[data-workopen]')[0].click()");
                Ok(await Eval("all('[data-child]').length===1&&all('[data-taskpath]').length===3")=="true","task reverse lookup and child list");
                await Capture("TaskDetail");
                await Eval("closeModal();contextFor(rowByName('录屏'));sub(5);chooseFirst()");
                await WaitFor("prefs.workTasks[0].paths.length===2&&prefs.todos[0].paths.length===3");
                Ok(Directory.Exists(Path.Combine(TestRoots[0],"录屏")),"unlink keeps files and other links");
                await Eval("contextFor(rowByName('展厅迭代记录.txt'));sub(0);$('taskName').value='复审';$('accept').click()");
                await WaitFor("prefs.workTasks.length===2");
                await Eval("contextFor(rowByName('展厅迭代记录.txt'));sub(2);$('todoTitle').value='打包前检查';$('accept').click()");
                await WaitFor("prefs.todos.length===2");
                await Eval("contextFor(rowByName('展厅迭代记录.txt'));sub(4)");
                Ok(await Eval("all('[data-workopen]').length===4")=="true","multiple tasks and multiple todos on one file");
                await Eval("closeModal();document.querySelectorAll('[data-attach]')[1].click()");
                await WaitFor("all('[data-jumpitem]').length===3");
                await Eval("all('[data-jumpitem]').find(b=>b.textContent.endsWith('.txt')).click()");
                await WaitFor("active.endsWith('.txt')&&all('[data-related]').length===2&&all('[data-workdetail]').length===2");
                Ok(await Eval("!window.lastError")=="true","todo reverse navigation to file details");
                await Eval("returnFolder();rowByName('录屏').click();all('[data-done]')[1].click()");
                await WaitFor("!rowByName('录屏').classList.contains('hasWork')");
                Ok(await Eval("rowByName('设计文档').classList.contains('hasWork')")=="true","done hides only resolved dots");
                var outside=Path.Combine(TestRoots[0],"资源管理器更名.txt");
                File.Move(b,outside);
                await WaitFor("prefs.workTasks.every(t=>t.paths.some(p=>p.endsWith('资源管理器更名.txt')))");
                Ok(ws.State.Todos.All(t=>t.Paths!.Contains(outside)),"paired external rename updates all links");
                var moved=ws.Relocate(outside,a);
                var renamedFolder=ws.Rename(a,"校对完成");
                var result=new Workspace(data,TestRoots).State;
                var filePath=Path.Combine(renamedFolder,Path.GetFileName(moved));
                Ok(result.Todos.All(t=>t.Paths!.Contains(filePath))&&result.WorkTasks.All(t=>t.Paths.Contains(filePath))&&result.WorkTasks.Any(t=>t.Paths.Contains(renamedFolder)),"all links persist through move, rename, reload");
                ws.DeleteWorkTask(result.WorkTasks.Last().Id);
                Ok(ws.State.Todos.Count==2&&ws.State.Todos.All(t=>t.TaskId=="")&&File.Exists(filePath),"parent deletion preserves todos and files");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_PHASE1")=="1"){
                await Eval("""
                    show(0);
                    window.findItem=name=>all('[data-file]').find(b=>base(b.title)===name);
                    window.key=(key,extra={},el=document.activeElement)=>el.dispatchEvent(new KeyboardEvent('keydown',{key,bubbles:true,cancelable:true,...extra}));
                    findItem('设计文档').click()
                    """);
                await WaitFor("infoPath.endsWith('设计文档')&&$('dirCount').textContent.includes('1 个文件')");
                Ok(await Eval("$('explorer').offsetWidth>500&&$('folderInfo').offsetHeight>120&&$('filebox').scrollWidth<=$('filebox').clientWidth+2")=="true","folder explorer dimensions and size");
                await WaitFor("$('dirPathText').getAnimations().length===1");
                Ok(await Eval("$('dirPath').title===infoPath&&$('dirPathText').textContent===infoPath&&$('dirPath').offsetHeight<30&&$('folderCopy').offsetWidth>0")=="true","one-line path and fixed copy control");
                await Eval("$('dirPath').dispatchEvent(new MouseEvent('mouseenter'))");
                Ok(await Eval("pathMotion.playState==='paused'")=="true","hover pauses path");
                await Eval("$('dirPath').dispatchEvent(new MouseEvent('mouseleave'))");
                await WaitFor("pathMotion.playState==='running'");
                await Eval("window.longPath=$('dirPathText').textContent;$('dirPathText').textContent='C:'");
                await WaitFor("!$('dirPathText').getAnimations().length");
                await Eval("$('dirPathText').textContent=longPath");
                await WaitFor("$('dirPathText').getAnimations().length===1");
                await WaitFor("all('#explorer .thumb').filter(i=>i.naturalWidth).length===3");
                Ok(await Eval("""
                    [['横图',7/3],['竖图',2/3],['方图',1]].every(([name,ratio])=>{
                        const img=findItem(name+'.png').querySelector('.thumb'),r=img.getBoundingClientRect(),box=img.parentNode.getBoundingClientRect();
                        return r.width>0&&Math.abs(r.width/r.height-ratio)<.015&&r.width<=box.width+1&&r.height<=box.height+1
                    })
                    """)=="true","default grid renders landscape, portrait and square to scale");
                await Capture("Explorer");
                await Eval("$('viewGrid').click()");
                Ok(await Eval("!tiles&&!!document.querySelector('#filebox .fh')")=="true","manual list switch");
                await Eval("$('viewGrid').click()");
                await Eval("$('bindTask').click();$('taskName').value='空间设计';$('accept').click()");
                await WaitFor("$('bound').textContent.includes('空间设计')");
                await Eval("$('attachTodo').click();$('todoTitle').value='复核';$('accept').click()");
                await WaitFor("$('linkStats').textContent.includes('1 未完成')");
                await Eval("findItem('设计文档').click();key('F2')");
                await WaitFor("$('renameInput')");
                await Eval("$('renameInput').value='方案.中文';key('Enter')");
                await WaitFor("!mutating&&findItem('方案.中文')&&$('bound').textContent.includes('空间设计')");
                Ok(ws.State.Todos.Any(t=>t.Path.EndsWith("方案.中文")),"directory rename migrates task and todo");
                await Eval("findItem('方案.中文').click();key('Enter')");
                await WaitFor("findItem('说明书.txt')");
                await Eval("findItem('说明书.txt').click();key('F2');$('renameInput').value='中文.txt';key('Enter')");
                await WaitFor("!mutating&&findItem('中文.txt')");
                await Eval("findItem('中文.txt').click();key('Enter')");
                await WaitFor("active.endsWith('中文.txt')&&$('stage').innerText.includes('自测文件')");
                Ok(await Eval("$('filePanel').parentElement.id==='filesRail'")=="true","preview and rail");
                await Eval("returnFolder();$('up').click()");
                await WaitFor("findItem('方案.中文')");
                File.WriteAllText(Path.Combine(TestRoots[0],"新增.txt"),"test");
                await WaitFor("findItem('新增.txt')");
                await Eval("findItem('新增.txt').click();findItem('展厅迭代记录.txt').dispatchEvent(new MouseEvent('click',{ctrlKey:true,bubbles:true}))");
                Ok(await Eval("picked.size===2")=="true","watch and ctrl selection");
                await Eval("key('F2');$('prefixName').value='批次';$('accept').click()");
                await WaitFor("!mutating&&findItem('批次-01.txt')&&findItem('批次-02.txt')");
                await Eval("settings(4)");
                await Capture("Keys");
                await Eval("window.recordKey=()=>all('[data-bind]')[keyCommands.findIndex(c=>c.id==='rename')];recordKey().click();key('F5',{},recordKey())");
                Ok(await Eval("$('keyTip').textContent.includes('冲突')")=="true","shortcut conflict");
                await Eval("key('F8',{},recordKey());$('accept').click()");
                await WaitFor("!draft&&hint('rename')==='F8'");
                Ok(new Workspace(data,TestRoots).State.Shortcuts["rename"]=="F8","persist shortcut");
                await Eval("findItem('批次-01.txt').click();key('F2')");
                Ok(await Eval("!$('renameInput')")=="true","old binding retired");
                await Eval("key('F8')");
                await WaitFor("$('renameInput')");
                await Eval("key('Escape');$('q').focus();key('a',{ctrlKey:true})");
                Ok(await Eval("picked.size===1&&!window.lastError")=="true","cancel and editable focus guard");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_FILE_TEST")=="1"){
                await Eval("show(0);openLibrary();window.sample=display.findIndex(f=>f.name.endsWith('.txt'));all('[data-file]')[sample].dispatchEvent(new MouseEvent('dblclick'))");
                await WaitFor("active.endsWith('.txt')");
                await Eval("document.body.dispatchEvent(new KeyboardEvent('keydown',{key:'Delete',shiftKey:true,bubbles:true}))");
                Ok(await Eval("$('dialog').textContent.includes(active)&&$('accept').classList.contains('permanent')")=="true","permanent delete confirmation identifies file");
                await Eval("$('cancel').click()");
                string sourceFile=Path.Combine(TestRoots[0],"展厅迭代记录.txt");
                Ok(File.Exists(sourceFile),"cancel preserves file");
                try{ws.RegularFile(TestRoots[0]);throw new Exception("directory accepted");}catch(IOException){}
                testClipboard.SetFileDropList(new System.Collections.Specialized.StringCollection{sourceFile,Path.Combine(TestRoots[0],"入口方案.pdf")});
                await Eval("""
                    window.pasteKey=el=>el.dispatchEvent(new KeyboardEvent('keydown',{key:'v',ctrlKey:true,bubbles:true}));
                    pasteKey($('q'))
                    """);
                Ok(await Eval("!busy")=="true","text input guard");
                await Eval("pasteKey(document.body)");
                await WaitFor("!busy&&rows.some(f=>f.name==='入口方案 (1).pdf')&&rows.some(f=>f.name==='展厅迭代记录 (1).txt')");
                Ok(File.Exists(sourceFile),"multi-file paste in current directory");
                await Eval("$('toast').textContent='';window.dest=all('[data-dir]').find(b=>b.title.endsWith('设计文档'));dest.scrollIntoView()");
                var point=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{let b=dest.getBoundingClientRect();return [b.x+b.width/2,b.y+b.height/2]})()"))!;
                foreach(string type in new[]{"dragEnter","dragOver","drop"})
                    await view.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent",JsonSerializer.Serialize(new{
                        type,x=point[0],y=point[1],data=new{items=Array.Empty<object>(),files=new[]{sourceFile},dragOperationsMask=1}
                    }));
                await WaitFor("!busy&&$('toast').textContent.includes('已复制')");
                var folder=Path.Combine(TestRoots[0],"设计文档");
                Ok(File.ReadAllText(Path.Combine(folder,Path.GetFileName(sourceFile)))==File.ReadAllText(sourceFile),"WebView2 file drop");
                await Eval("""
                    window.transfer=new DataTransfer();
                    all('[data-file]')[display.findIndex(f=>f.path===active)].dispatchEvent(new DragEvent('dragstart',{dataTransfer:transfer,bubbles:true}));
                    dest.dispatchEvent(new DragEvent('drop',{dataTransfer:transfer,bubbles:true,ctrlKey:true}))
                    """);
                await WaitFor("!busy");
                Ok(File.ReadAllText(Path.Combine(folder,"展厅迭代记录 (1).txt"))==File.ReadAllText(sourceFile),"Ctrl drag preserves both copies");
                try{ws.DeletionTarget(TestRoots[0],true);throw new Exception("root accepted");}catch(IOException){}
                var nested=Directory.CreateDirectory(Path.Combine(folder,"子目录")).FullName;
                ws.AddRoot(nested);
                try{ws.DeletionTarget(folder,true);throw new Exception("nested root accepted");}catch(IOException){}
                ws.RemoveRoot(nested);
                Ok(Directory.Exists(folder),"protect root and parent of nested root");
                await Eval("""
                    window.deleteFolderFromTree=()=>{
                        all('[data-dir]').find(b=>b.title===dest.title).dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}));
                        all('[data-act]').find(b=>b.textContent==='删除文件夹').click()
                    };
                    window.child=dest.title+'\\说明书.txt';
                    mdDrafts.set(child,{});deleteFolderFromTree();mdDrafts.delete(child)
                    """);
                Ok(await Eval("$('toast').textContent.includes('请先保存')&&$('pop').style.display!=='flex'")=="true","block nested unsaved draft");
                await Eval("deleteFolderFromTree()");
                Ok(await Eval("$('dialog').textContent.includes(dest.title)&&$('dialog').textContent.includes('所有文件和子文件夹')")=="true","tree confirmation with full path and scope");
                async Task PressDelete(){
                    foreach(var type in new[]{"rawKeyDown","keyUp"})
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",JsonSerializer.Serialize(new{type,key="Delete",code="Delete",windowsVirtualKeyCode=46}));
                }
                await Eval("$('cancel').click();$('q').focus()");
                await PressDelete();
                Ok(await Eval("$('pop').style.display!=='flex'")=="true","Delete in search field stays in editor");
                await Eval("all('[data-dir]')[0].focus()");
                await PressDelete();
                Ok(await Eval("$('pop').style.display!=='flex'&&$('toast').textContent.includes('工作根目录')")=="true","Delete protects tree root");
                await Eval("$('q').value='设计文档';query()");
                await WaitFor("display.length===1&&display[0].path===dest.title");
                await Eval("all('[data-file]')[0].click()");
                await WaitFor("current===dest.title&&rows.some(f=>f.path===child)");
                await PressDelete();
                await WaitFor("!mutating&&current===roots[0].path&&!rows.some(f=>f.path===dest.title)");
                Ok(!Directory.Exists(folder)&&await Eval("$('pop').style.display!=='flex'")=="true","Delete after opening search result recycles directory directly");
                await Eval("undoFiles()");
                await WaitFor("!mutating&&rows.some(f=>f.path===dest.title)");
                Ok(File.Exists(Path.Combine(folder,"说明书.txt")),"restored nonempty search target");
                async Task ClickTree(string element){
                    var xy=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{const b="+element+";b.scrollIntoView({block:'nearest'});const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
                    foreach(var type in new[]{"mousePressed","mouseReleased"})
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type,x=xy[0],y=xy[1],button="left",buttons=type=="mousePressed"?1:0,clickCount=1}));
                }
                await ClickTree("all('[data-dir]').find(b=>b.title===dest.title)");
                await WaitFor("current===dest.title&&rows.some(f=>f.path===child)");
                await PressDelete();
                await WaitFor("!mutating&&current===roots[0].path&&!rows.some(f=>f.path===dest.title)");
                Ok(!Directory.Exists(folder)&&await Eval("$('pop').style.display!=='flex'")=="true","Delete after tree redraw recycles only the selected directory");
                await Eval("undoFiles()");
                await WaitFor("!mutating&&rows.some(f=>f.path===dest.title)");
                await ClickTree("all('[data-dir]').find(b=>b.title===dest.title)");
                await WaitFor("current===dest.title&&rows.some(f=>f.path===child)");
                Ok(File.Exists(Path.Combine(folder,"说明书.txt")),"undo preserves folder contents");
                await WaitFor("all('[data-leaf]').some(b=>b.title===child)");
                Ok(await Eval("all('[data-leaf]').filter(b=>b.title.startsWith(dest.title)).length===3")=="true","expanded tree shows three child files");
                await ClickTree("all('[data-leaf]').find(b=>b.title===child)");
                await WaitFor("active===child&&sel?.path===child&&all('[data-leaf].selected').some(b=>b.title===child)");
                await PressDelete();
                await WaitFor("!mutating&&!rows.some(f=>f.path===child)");
                Ok(Directory.Exists(folder)&&!File.Exists(Path.Combine(folder,"说明书.txt"))&&await Eval("$('pop').style.display!=='flex'&&current===dest.title")=="true","click tree file then Delete silently recycles only that file");
                await Eval("undoFiles()");
                await WaitFor("!mutating&&rows.some(f=>f.path===child)");
                await Eval("all('[data-dir]').find(b=>b.title===dest.title).querySelector('[data-toggle]').click()");
                Ok(await Eval("!all('[data-leaf]').some(b=>b.title===child)")=="true","collapse hides child files");
                await Eval("all('[data-dir]').find(b=>b.title===dest.title).querySelector('[data-toggle]').click()");
                await WaitFor("all('[data-leaf]').some(b=>b.title===child)");
                await Eval("$('toast').style.display='none'");
                await Capture("FileTree");
                ws.Pin(folder);ws.Remember(Path.Combine(folder,"说明书.txt"));
                if(!Path.GetFullPath(folder).Equals(Path.Combine(TestRoots[0],"设计文档"))||!Directory.GetParent(data)!.Name.StartsWith("Verify-"))
                    throw new Exception("unexpected test directory");
                await Eval("deleteFolderFromTree();$('accept').click()");
                await WaitFor("current===roots[0].path&&rows.length>0&&!rows.some(f=>f.path===dest.title)&&!all('[data-dir]').some(b=>b.title===dest.title)");
                Ok(!Directory.Exists(folder)&&File.Exists(sourceFile)&&!ws.State.Pins.Contains(folder)&&!ws.State.Recent.Contains(Path.Combine(folder,"说明书.txt")),"nonempty folder recycle and metadata cleanup");
                Ok(true,"return to parent and update directory tree");
                await Eval("undoFiles()");
                await WaitFor("!mutating&&rows.some(f=>f.path===dest.title)");
                Ok(File.Exists(Path.Combine(folder,"说明书.txt")),"restore recycled test directory");
                WriteResult("PASSED\n"+string.Join("\n",lines));
                return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_WORD_TEST") is "Candidate" or "Final"){
                await Eval("show(0)");
                foreach(var ext in new[]{"doc","docx"}){
                    var name="sample."+ext;
                    var wordFile=Path.Combine(TestRoots[0],name);
                    File.Copy(Path.Combine(Lab,"Tests",name),wordFile);
                    await Eval("query(true)");
                    await WaitFor($"rows.some(f=>f.name==='{name}')");
                    foreach(var pass in new[]{"cold","warm"}){
                        await Eval($"window.started=performance.now();preview({JsonSerializer.Serialize(wordFile)});window.elapsed=0;function watch(){{if(document.querySelector('#stage img')?.naturalWidth)window.elapsed=performance.now()-started;else requestAnimationFrame(watch)}}watch()");
                        if(ext=="docx"&&pass=="cold"){
                            await Eval("window.firstText=0;function glimpse(){if(all('.excerpt')[0]?.textContent.includes('Nexus'))firstText=performance.now()-started;else if(!elapsed)requestAnimationFrame(glimpse)}glimpse()");
                            await WaitFor("firstText>0||elapsed>0");
                            Ok(await Eval("firstText>0")=="true","docx first text ms "+await Eval("firstText"));

                        }
                        await WaitFor("window.elapsed>0||document.querySelector('#stage .message button')");
                        Ok(await Eval("elapsed>0")=="true",name+" "+pass+" ms "+await Eval("elapsed")+" "+await Eval("document.querySelector('#stage .caption').innerText"));
                        if(pass=="cold")await Capture("New-"+ext);
                        await Task.Delay(800);
                    }
                }
                // Keep wheel input and zoom out of the timed open/reopen sequence.
                foreach(var tag in new[]{"vanish","del","moveFrom"}){
                    var hiddenDoc=Path.Combine(TestRoots[0],tag+".docx");
                    using(var zip=System.IO.Compression.ZipFile.Open(hiddenDoc,System.IO.Compression.ZipArchiveMode.Create)){
                        using var writer=new StreamWriter(zip.CreateEntry("word/document.xml").Open());
                        writer.Write($"<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:{tag}/><w:t>hidden</w:t></w:document>");
                    }
                    Ok(WordExcerpt(hiddenDoc)=="","no excerpt for "+tag);
                }
                foreach(var ext in new[]{"doc","docx"}){
                    var name="sample."+ext;
                    var wordFile=Path.Combine(TestRoots[0],name);
                    await Eval($"preview({JsonSerializer.Serialize(wordFile)})");
                    await WaitFor("all('.paper img').length===2&&all('.paper img').every(i=>i.naturalWidth===1400)");
                    Ok(await Eval("all('.paper img')[0].src!==all('.paper img')[1].src")=="true",name+" distinct pages");
                    await Eval("window.paper=all('.word')[0];paper.scrollTop=300;window.anchor=all('.paper')[0];window.fraction=()=>{let b=anchor.getBoundingClientRect();return (paper.getBoundingClientRect().top+200-b.top)/b.height};window.beforeY=fraction();paper.dispatchEvent(new WheelEvent('wheel',{ctrlKey:true,deltaY:-100,clientY:paper.getBoundingClientRect().top+200,clientX:paper.getBoundingClientRect().left+100,cancelable:true}))");
                    Ok(await Eval("scalePct===110&&Math.abs(fraction()-beforeY)<.01")=="true",name+" zoom anchor");
                    var point=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{let b=paper.getBoundingClientRect();return [b.x+120,b.y+100]})()"))!;
                    foreach(int dy in new[]{1500,-1800}){
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type="mouseWheel",x=point[0],y=point[1],deltaX=0,deltaY=dy}));
                        await WaitFor($"all('.caption')[0].innerText.includes('{(dy>0?2:1)} / 2')");
                    }
                    Ok(true,name+" wheel both directions");
                    if(ext=="docx"){
                        await Eval("window.orig=anchor.firstChild.src");
                        using(var z=System.IO.Compression.ZipFile.Open(wordFile,System.IO.Compression.ZipArchiveMode.Update)){
                            var entry=z.GetEntry("word/document.xml")!;
                            var xml=new System.Xml.XmlDocument();
                            using(var stream=entry.Open())xml.Load(stream);
                            xml.GetElementsByTagName("w:t")[0]!.InnerText="Changed first page";
                            entry.Delete();
                            using var xmlOutput=z.CreateEntry("word/document.xml").Open();
                            xml.Save(xmlOutput);
                        }
                        await Eval("preview(active)");
                        await Capture("FirstText");
                        await WaitFor("all('.paper img')[0]?.naturalWidth&&all('.paper img')[0].src!==orig");
                        Ok(true,"changed DOCX invalidated");
                    }
                }
                await Eval("window.key=(k,ime=false)=>$('newName').dispatchEvent(new KeyboardEvent('keydown',{key:k,isComposing:ime,bubbles:true}));$('mkdir').click();key('Enter',true)");
                Ok(await Eval("document.activeElement===$('newName')&&$('newName').selectionEnd===5")=="true","IME and selection");
                await Eval("key('Escape');inlineCreate('.txt');key('Escape')");
                Ok(!Directory.Exists(Path.Combine(TestRoots[0],"新建文件夹"))&&!File.Exists(Path.Combine(TestRoots[0],"新建文本.txt")),"cancel");
                await Eval("$('mkdir').click();$('newName').value='笔记目录';key('Enter')");
                await WaitFor("rows.some(x=>x.name==='笔记目录')");
                await Eval("visit(rows.find(x=>x.name==='笔记目录').path)");
                await WaitFor("current.endsWith('笔记目录')&&all('#dirs .on').length===1&&rows.length===0&&rpcMap.size===0");
                await Eval("$('quickNote').click();$('newName').value='CON';key('Enter')");
                await WaitFor("document.querySelector('#newRow .error')");
                await Eval("$('newName').value='会议纪要';$('newName').oninput()");
                await Capture("Inline");
                await Eval("key('Enter')");
                await WaitFor("document.querySelector('.markdown textarea')");
                await Eval("""
                    window.editor=()=>document.querySelector('.markdown textarea');
                    window.button=i=>all('.markdown button')[i].click();
                    editor().value='会议纪要\n**重点**\n[链接](url)\n<script>window.bad=true</script>';
                    editor().setSelectionRange(1,1);button(0);editor().setSelectionRange(7,21);button(1);
                    """);
                Ok(await Eval("editor().value.startsWith('# 会议纪要\\n## **重点**\\n## [链接]')&&!window.bad")=="true","heading, selection and inert Markdown");
                await Eval("editor().setSelectionRange(10,10);button(2);window.contents=editor().value;window.memo=active;preview(rows[0].path)");
                await WaitFor("editor()?.value===contents");
                await Eval("editor().dispatchEvent(new KeyboardEvent('keydown',{key:'s',ctrlKey:true,bubbles:true}))");
                await WaitFor("!mdDrafts.size");
                var notePath=Path.Combine(TestRoots[0],"笔记目录","会议纪要.md");
                Ok(File.ReadAllText(notePath).Contains("\n**重点**\n## [链接](url)"),"Ctrl+S UTF8");
                await Eval("preview(memo)");
                await WaitFor("editor()?.value===contents");
                await Eval("editor().value+='续写';editor().oninput();button(3)");
                await WaitFor("!mdDrafts.size");
                Ok(File.ReadAllText(notePath).EndsWith("续写"),"save button and reopen");
                await Capture("Markdown");
                await Eval("$('quickNote').click();$('newName').value='会议纪要.md';key('Enter')");
                await WaitFor("document.querySelector('#newRow .error')");
                Ok(File.ReadAllText(notePath).EndsWith("续写"),"duplicate preserved");
                File.WriteAllText(notePath,"external");
                await Eval("key('Escape');editor().value+='草稿';editor().oninput();button(3)");
                await WaitFor("mdDrafts.size&&!mdDrafts.get(active).saving");
                Ok(File.ReadAllText(notePath)=="external","external conflict preserved");
                WriteResult("PASSED\n"+string.Join("\n",lines));
                return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_SETTINGS_SMOKE")=="1"){
                await Eval("show(0)");
                await Capture("Home");
                await Eval("$('settings').click();all('[data-config]')[3].click()");
                Ok(await Eval("!window.lastError && $('checkNow').offsetWidth>0 && !$('checkUpdates').checked && !$('installUpdates').checked && $('dialog').innerText.includes(updateInfo.version)")=="true","update panel visible, defaults off");
                await Capture("Updates");
                await Eval("$('installUpdates').click();$('accept').click()");
                await WaitFor("draft===null");
                Ok(ws.State.CheckUpdates&&ws.State.InstallUpdates,"isolated preferences saved");
                await Eval("settings(3);$('checkUpdates').click();$('accept').click()");
                await WaitFor("draft===null");
                Ok(!ws.State.CheckUpdates&&!ws.State.InstallUpdates,"both disabled");
                WriteResult("PASSED\n"+string.Join("\n",lines)+"\n"+LocalData());
                return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_FORMAT_TEST")=="1"){
                await Eval("show(0)");
                foreach(var sample in Directory.GetFiles(TestRoots[0],"sample.*")){
                    var ext=Path.GetExtension(sample);
                    var p=JsonSerializer.Serialize(sample);
                    try{
                        await Eval($"preview({p})");
                        await WaitFor("document.querySelector('#stage img,#stage pre,#stage table,#stage canvas[data-drawn],#stage video,#stage audio,#stage .message button')");
                        var state=await Eval("""
                        (()=>{
                            const q=s=>document.querySelector('#stage '+s),m=q('video,audio');
                            if(m){m.muted=true;m.play().catch(e=>window.lastError=e.message);return 'media'}
                            if(q('img'))return 'image';
                            if(q('table'))return q('table').textContent.slice(0,40);
                            if(q('canvas'))return 'vertices '+q('canvas').dataset.drawn;
                            return (q('pre')||q('.message')).textContent.slice(0,150)
                        })()
                        """);
                        if(state=="\"media\""){
                            await WaitFor("document.querySelector('#stage :is(audio,video)').currentTime>0.1");
                            state=await Eval("(()=>{const m=document.querySelector('#stage :is(audio,video)');m.pause();m.currentTime=1;return [m.duration,m.videoWidth||document.querySelector('#stage canvas')?.width]})()");
                            await WaitFor("!document.querySelector('#stage :is(audio,video)').seeking");
                        }
                        if(state=="\"image\""){
                            await WaitFor("document.querySelector('#stage img').naturalWidth>0");
                            state=await Eval("(()=>{const m=document.querySelector('#stage img');return [m.naturalWidth,m.naturalHeight]})()");
                        }
                        if(ext is ".xls" or ".xlsx"){
                            await Eval("(()=>{let s=document.querySelector('#stage select');s.selectedIndex=1;s.onchange()})()");
                            await WaitFor("document.querySelector('#stage table')?.textContent.includes('Two')");
                            state+=" sheet2";
                        }
                        if(ext is ".pdf" or ".doc" or ".docx" or ".ppt" or ".pptx"){
                            await Eval("(()=>{let q=document.querySelector('#stage input');q.value='Nexus';q.onkeydown({key:'Enter'})})()");
                            await WaitFor("document.querySelector('#stage img')?.naturalWidth>0 && document.querySelector('#stage .caption').innerText.includes('2 / 2')");
                            state+=" search2";
                        }
                        if(await Eval("!!document.querySelector('#stage img,#stage canvas')")=="true"){
                            state+=" pixels="+await Eval("""
                            (()=>{
                                const m=document.querySelector('#stage img,#stage canvas'),c=document.createElement('canvas');
                                c.width=360;c.height=240;const g=c.getContext('2d');
                                g.drawImage(m,0,0,360,240);
                                return new Set(new Uint32Array(g.getImageData(0,0,360,240).data.buffer)).size
                            })()
                            """);
                        }
                        if(await Eval("!!document.querySelector('#stage video')")=="true"){
                            await Eval("document.querySelectorAll('#stage .caption button')[2].click()");
                            await WaitFor("document.querySelector('#stage video').currentTime>1.01&&!document.querySelector('#stage video').seeking");
                            state+=" frame="+await Eval("(()=>{let v=document.querySelector('#stage video'),c=document.createElement('canvas');c.getContext('2d').drawImage(v,0,0);return [v.currentTime,c.toDataURL().length]})()");
                        }
                        lines.Add(ext+" "+state);
                    }catch(Exception e){lines.Add(ext+" "+e.Message+" "+await Eval("[$('stage').innerText,document.querySelector('#stage :is(video,audio)')?.error?.message]"));}
                    WriteResult(string.Join("\n",lines));
                }
                return;
            }
            Ok(await Eval("page===3&&prefs.theme==='system'&&app.dataset.tone===(osDark.matches?'dark':'light')")=="true","system theme and inbox on first launch");
            if(Environment.GetEnvironmentVariable("NEXUS_BOARD_ONLY")=="1"){
                await Eval("show(0);window.pick=ext=>all('[data-file]')[display.findIndex(f=>f.name.endsWith(ext))].dispatchEvent(new MouseEvent(active?'click':'dblclick'));pick('.txt')");
                await WaitFor("$('stage').querySelector('pre')?.textContent.includes('自测')");
                await Eval("$('inspect').click()");
                await Eval("$('note').value='sample';$('note').oninput({target:$('note')});$('saveNote').click()");
                await WaitFor("prefs.notes[active]==='sample'");
                await Eval("$('linkJob').click();$('accept').click()");
                await WaitFor("$('pending').textContent==='1'");
                await Eval("$('infoToggle').click();document.querySelector('[data-attach]').click()");
                await WaitFor("page===0&&$('note')?.value==='sample'&&sel?.path===active");
                Ok(true,"text, note and task roundtrip");
                await Eval("pick('.png')");
                await WaitFor("document.querySelector('#stage img')?.naturalWidth===100");
                await Eval("$('compare').click();$('moreZoom').click()");
                await WaitFor("all('.pane').length===2&&scalePct===125&&document.querySelector('#stage pre')");
                await Eval("$('compare').click();pick('.pdf')");
                await WaitFor("document.querySelector('#stage img')?.naturalWidth>0&&all('.caption button').length===2");
                await Eval("all('.caption button')[1].click()");
                await WaitFor("document.querySelector('.caption').innerText.includes('2 / 2')");
                Ok(true,"image, compare, zoom and PDF paging");
                await Eval("pick('.wav')");
                await WaitFor("document.querySelector('audio')?.duration>0");
                Ok(true,"audio metadata");
                await Eval("pick('.webm')");
                await WaitFor("document.querySelector('video')?.videoWidth===300");
                Ok(true,"local WebM metadata");
                await Eval("pick('.html')");
                await WaitFor("document.querySelector('#stage pre')?.textContent.length===131072&&!window.executed");
                Ok(true,"inert source and preview limit");
                await Eval("pick('.xlsx')");
                await WaitFor("$('stage').innerText.includes('解码失败') && !!document.querySelector('#stage .message button')");
                await Eval("openLibrary();pick('.png');$('tiles').click();applyLook({...prefs,theme:'dark'})");
                await WaitFor("document.querySelector('.thumb')?.naturalWidth>0");
                Ok(await Eval("['#library','#filesRail','#viewer','header'].every(q=>{let x=document.querySelector(q);return x.scrollWidth<=x.clientWidth+1})&&!window.lastError")=="true","wide dark");
                await Capture("Wide");
                await CheckDirectory("Desktop",true);
                await Eval("$('overflow').click()");
                Ok(await Eval("$('overflow').offsetWidth>0&&all('[data-act]').length===6")=="true","compact directory menu");
                await Eval("hideMenu()");
                await Drag("leftSplit","#library",65);
                await Drag("rightSplit","#filesRail",-62);
                await Drag("jobSplit","#filePanel",-56,true);
                await Eval("show(3);feed={time:Date.now(),errors:[],items:[{id:'demo',bot:'设计',who:'Codex',session:'demo',chat:'demo',body:'测试',title:'任务',time:123,status:'待处理'}]};drawFeed()");
                await Drag("mailSplit",".mailList",94,false,true);
                await Drag("mailSplit",".mailList",-300);
                await Drag("mailSplit",".mailList",700);
                await Drag("replySplit","#reader .compose",-64,true);
                await Eval("show(0)");
                MinimumSize=new Size(300,420);ClientSize=new Size(395,720);
                await Eval("applyLook({...prefs,theme:'light'})");
                await WaitFor("app.classList.contains('slim')&&$('viewer').clientWidth>=app.clientWidth-12&&$('library').hidden&&$('filesRail').hidden");
                await Eval("$('libraryToggle').click()");
                Ok(await Eval("!$('library').hidden&&app.dataset.tone==='light'")=="true","narrow light drawer");
                await Eval("hideDrawer()");
                await Capture("Narrow");
                if(Environment.GetEnvironmentVariable("NEXUS_BOARD_REVIEW") is string review){
                    view.WebMessageReceived-=OnMessage;
                    view.Settings.IsWebMessageEnabled=false;
                    view.NavigateToString(File.ReadAllText(review));
                    await WaitFor("typeof reviewRPC!=='undefined'&&ready&&document.querySelector('#stage img')?.naturalWidth>0");
                    await Eval("applyLook({...prefs,theme:'light'})");
                    await Capture("ReviewNarrow");
                    await CheckDirectory("Drawer",false);
                    Ok(await Eval("!$('allRecent').hidden&&all('[data-opened]')[0].getAttribute('aria-current')==='true'&&document.querySelector('.boardHead').scrollWidth<=document.querySelector('.boardHead').clientWidth+1")=="true","compact recent selection and overflow");
                    await Eval("$('allRecent').click()");
                    Ok(await Eval("all('[data-historyitem]').length===prefs.recent.length&&document.activeElement===all('[data-historyitem]')[0]")=="true","recent list keyboard focus");
                    await Capture("RecentList");
                    await Eval("all('[data-historyitem]')[1].click()");
                    await WaitFor("active.includes('暮色')");
                    await Eval("$('allRecent').click();all('[data-historyitem]')[1].click()");
                    await WaitFor("active.includes('效果图')");
                    await Eval("$('infoToggle').click()");
                    Ok(await Eval("!$('filesRail').hidden&&$('filesRail').contains($('filebox'))&&!document.querySelector('.tabs')")=="true","right file drawer");
                    await Eval("$('taskToggle').click()");
                    Ok(await Eval("$('jobarea').hidden&&$('filesRail').contains($('tasks'))")=="true","tasks collapsed");
                    await Eval("$('taskToggle').click()");
                    Ok(await Eval("!$('jobarea').hidden&&$('tasks').getBoundingClientRect().top>=$('filebox').getBoundingClientRect().bottom-1")=="true","tasks below files");
                    await Capture("Tasks");
                    await Drag("jobSplit","#filePanel",-40,true);
                    Ok(await Eval("$('filebox').scrollHeight>$('filebox').clientHeight&&$('joblist').scrollHeight>$('joblist').clientHeight")=="true","independent scroll regions");
                    await Eval("visit(roots[1].path+String.fromCharCode(92)+'音效')");
                    await WaitFor("display.length===1&&display[0].name==='Atrium.wav'");
                    Ok(await Eval("$('filebox').clientHeight<90&&$('tasks').clientHeight>$('filePanel').clientHeight")=="true","single-file rail fits content");
                    await Capture("AudioFolder");
                    await Eval("hideDrawer();$('libraryToggle').click();$('back').click()");
                    await WaitFor("display.length>3");
                    await Eval("$('forward').click()");
                    await WaitFor("display.length===1&&display[0].name==='Atrium.wav'");
                    await Eval("$('up').click()");
                    await WaitFor("current===roots[1].path&&rows.length===4");
                    await Eval("$('back').click()");
                    await WaitFor("display.length===1&&display[0].name==='Atrium.wav'");
                    await Eval("$('back').click()");
                    await WaitFor("display.length>3");
                    Ok(true,"drawer back forward and parent");
                    await Eval("openLibrary()");
                    await Eval("$('quick').value='快速测试';$('quickSave').click()");
                    await WaitFor("prefs.todos.length===5&&all('.jobGroup').length>=3");
                    await Eval("hideDrawer();$('libraryToggle').click()");
                    Ok(await Eval("!$('library').hidden&&$('explore').offsetWidth>0&&$('history').scrollWidth<=$('history').clientWidth+1")=="true","drawer toolbar");
                    await Eval("hideDrawer()");
                    await Eval("hideMenu();$('p3').click();sync(true)");
                    await WaitFor("all('[data-msg]').length>0");
                    Ok(await Eval("['header nav','.mailTools','.mailSearch','.mailStates','#boxes'].every(q=>{const el=document.querySelector(q);return el.scrollWidth<=el.clientWidth+1})")=="true","compact header and filters fit");
                    Ok(await Eval("!!document.querySelector('.letter.active .chip')&&!!document.querySelector('.letter .snippet')&&getComputedStyle(all('[data-msg]')[0]).borderRadius==='9px'")=="true","R2 card structure");
                    await Capture("InboxNarrow");
                    await Eval("all('[data-msg]')[0].click()");
                    Ok(await Eval("$('reader').offsetWidth>0&&$('mailBack').offsetWidth>0")=="true","narrow mail detail");
                    await Eval("$('reply').value='窄屏多行草稿测试，文字不会被操作按钮遮住。'.repeat(4);$('reply').oninput();$('toJob').focus();$('reader').scrollTop=$('reader').scrollHeight");
                    Ok(await Eval("document.activeElement===$('toJob')&&$('toJob').closest('.replyBox')===$('send').closest('.replyBox')&&$('openChat').getAttribute('aria-label').includes('Orca')&&$('reply').getBoundingClientRect().bottom<=$('toJob').getBoundingClientRect().top&&$('reader').scrollWidth<=$('reader').clientWidth+1")=="true","narrow draft, icons and keyboard focus");
                    await Capture("ReplyNarrow");
                    await Drag("replySplit","#reader .compose",-42,true);
                    await Eval("$('reply').value='';$('reply').oninput();$('mailBack').click();$('p0').click()");
                    ClientSize=new Size(1480,930);
                    await Eval("applyLook({...prefs,theme:'dark'})");
                    await Capture("ReviewWide");
                    await CheckDirectory("Review",true);
                    await Drag("leftSplit","#library",52);
                    await Drag("rightSplit","#filesRail",-47);
                    await Eval("$('compare').click()");
                    await WaitFor("all('#stage img').length===2&&all('#stage img').every(i=>i.naturalWidth>0)");
                    await Eval("$('compare').click();all('[data-file]')[display.findIndex(x=>x.name.endsWith('.md'))].click()");
                    await WaitFor("document.querySelector('.markdown textarea')?.value.includes('降低远景')");
                    await Eval("all('[data-opened]')[1].click()");
                    await WaitFor("active.endsWith('.png')&&all('[data-opened]')[0].title===active");
                    Ok(await Eval("new Set(prefs.recent).size===prefs.recent.length")=="true","recent reorder");
                    await Eval("$('p3').click();sync(true)");
                    await Capture("InboxWide");
                    await Drag("mailSplit",".mailList",70,false,true);
                    await Eval("$('filterMail').click();$('moreStates').value=3;$('moreStates').dispatchEvent(new Event('change'))");
                    Ok(await Eval("box===3&&all('[data-msg]').length===1")=="true","more states");
                    await Capture("Filters");
                    await Eval("$('finishFilters').click();all('[data-removefilter]')[0].click()");
                    Ok(await Eval("box===0&&$('appliedFilters').hidden")=="true","clear filter");
                    await WaitFor("all('[data-msg]').length>0&&$('toJob')");
                    await Eval("$('toJob').click();$('accept').click()");
                    await WaitFor("prefs.todos.length===6&&$('pending').textContent==='5'");
                    Ok(await Eval("!window.lastError")=="true","review demo, comparison, Markdown and AI task");
                }
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            if(Environment.GetEnvironmentVariable("NEXUS_INBOX_ONLY")=="1"){
                var probe=Path.Combine(data,"theme-probe");
                Directory.CreateDirectory(probe);
                foreach(string raw in new[]{"null","123","{}","\"invalid\"","\"light\"","\"dark\"","\"system\""}){
                    File.WriteAllText(Path.Combine(probe,"workspace.json"),"{\"theme\":"+raw+",\"startInbox\":false,\"pins\":[\"keep\"]}");
                    var loaded=new Workspace(probe,TestRoots).State;
                    Ok(loaded.Theme==(raw is "\"light\"" or "\"dark\""?raw.Trim('"'):"system")&&!loaded.StartInbox&&loaded.Pins.Contains("keep"),"theme fallback "+raw);
                }
                await Eval("""
                    window.simulateTone=dark=>{
                        Object.defineProperty(osDark,'matches',{configurable:true,value:dark});
                        osDark.dispatchEvent(new Event('change'));
                    };
                    simulateTone(false);
                    """);
                Ok(await Eval("app.dataset.tone==='light'")=="true","follow light");
                await Eval("simulateTone(true)");
                Ok(await Eval("app.dataset.tone==='dark'")=="true","follow dark");
                foreach(string tone in new[]{"light","dark"}){
                    await Eval($"$('settings').click();all('[data-theme]').find(b=>b.dataset.theme==='{tone}').click();$('accept').click()");
                    await WaitFor($"draft===null&&prefs.theme==='{tone}'");
                    await Eval(tone=="light"?"simulateTone(true)":"simulateTone(false)");
                    Ok(await Eval($"app.dataset.tone==='{tone}'")=="true"&&new Workspace(data,TestRoots).State.Theme==tone,"manual "+tone);
                }
                await Eval("$('settings').click();$('restoreLook').click();$('accept').click()");
                await WaitFor("draft===null&&prefs.theme==='system'&&app.dataset.tone==='light'");
                await Eval("simulateTone(true)");
                Ok(await Eval("app.dataset.tone==='dark'")=="true"&&new Workspace(data,TestRoots).State.Theme=="system","restore live system theme");
                await Eval("""
                    show(3);
                    feed={time:Date.now(),errors:[],items:[
                      {id:'a',bot:'设计',who:'DeepSeek',session:'demo-a',title:'方案',body:'最新',time:300,status:'待处理'},
                      {id:'b',bot:'开发',who:'Codex',session:'demo-b',title:'方案',body:'另一线程',time:200,status:'进行中'},
                      {id:'c',bot:'设计',who:'DeepSeek',session:'demo-a',title:'方案',body:'早期',time:100,status:'新回复'},
                      {id:'d',bot:'测试',who:'未知',title:'离线',body:'无目标',time:80,status:'动态'}]};
                    drawFeed();
                    """);
                Ok(await Eval("all('[data-msg]').length===3&&$('inboxCount').textContent==='1'&&all('[data-projectnav]').length===4")=="true","group by session with pending count");
                Ok(await Eval("all('[data-thread]').length===2&&all('.entry')[0].innerText.includes('早期')&&!$('reader').innerText.includes('另一线程')&&$('mailarea').scrollWidth<=$('mailarea').clientWidth")=="true","threads, chronology and layout");
                await Eval("$('read').click()");
                await WaitFor("prefs.seen.includes('a')&&prefs.seen.includes('c')");
                Ok(await Eval("!prefs.seen.includes('b')&&$('inboxCount').textContent==='1'")=="true","mark merged notices without affecting other sessions or pending count");
                await Eval("$('markList').click();$('accept').click()");
                await WaitFor("prefs.seen.includes('b')&&prefs.seen.includes('d')&&$('pop').style.display!=='flex'");
                Ok(new Workspace(data,TestRoots).State.Seen.Contains("d"),"batch read persisted");
                await Eval("$('reply').value='draft';$('reply').oninput();all('[data-thread]')[1].click()");
                Ok(await Eval("selectedMail==='b'&&!$('reply').value")=="true","isolated draft");
                await Eval("all('[data-msg]')[0].click();$('send').click()");
                await WaitFor("$('receipt').innerText.includes('自测')");
                Ok(await Eval("$('reply').value==='draft'")=="true","blocked send preserves draft");
                await Eval("window.calls=[];window.normalRpc=rpc;rpc=async(cmd,v)=>{calls.push(v.sid);return true};$('reply').dispatchEvent(new KeyboardEvent('keydown',{ctrlKey:true,key:'Enter'}));$('send').click()");
                Ok(await Eval("calls.join()==='demo-a'&&!$('reply').value")=="true","single simulated send");
                await Eval("$('channels').value=2;$('channels').dispatchEvent(new Event('change'))");
                Ok(await Eval("selectedMail==='b'&&all('[data-msg]').length===1")=="true","type filter");
                await Eval("$('channels').value=3;$('channels').dispatchEvent(new Event('change'))");
                Ok(await Eval("!$('send')&&selectedMail==='d'")=="true","unroutable");
                ClientSize=new Size(1480,920);
                await Eval("""
                    rpc=normalRpc;simulateTone(false);channel=0;box=0;$('toast').style.display='none';
                    feed.items=[
                        ['Nexus Studio','文件管理与目录树优化','已完成','已支持从左侧目录树选择文件并预览。'],
                        ['展厅项目','移动端打包配置','待处理','请确认本次需要验证的设备和版本。'],
                        ['Decennia','官网交互与滚轮行为','进行中','正在检查浏览器缩放与滚动体验。'],
                        ['展厅项目','展厅材质整理','等待中','等待最新材质清单。'],
                        ['设计工具','批量整理命名规则','已完成','已生成命名对照表。'],
                        ['Nexus Studio','消息列表布局','已完成','已更新紧凑模式。']
                    ].map(([project,title,status,body],i)=>({project,scope:project+'::main',title,status,body,bot:'main',who:i===3?'DeepSeek':'Codex',id:'row'+i,session:'s'+i,time:Date.now()-i*2770000}));
                    drawFeed(true);
                    window.sampleHistory=async()=>[
                        {role:'user',text:'希望点开目录就能看到里面的文件，也能按 Delete 删除。'},
                        {role:'assistant',text:'已完成 **文件管理与目录树优化**，可以开始试用。\n\n### 操作方式\n- 单击文件夹，展开子目录和文件。\n- 单击文件，在中间区域预览。\n- 按 `Delete` 直接移入回收站。\n\n| 检查项 | 结果 |\n| --- | --- |\n| 目录展开与收起 | 通过 |\n| 根目录保护 | 通过 |'}
                    ];loadConversation(feed.items[0],sampleHistory);
                    """);
                await WaitFor("$('messages').querySelector('table')");
                Ok(await Eval("all('#messages .turn').length===2&&all('#messages strong').length===1&&all('#messages code').length===1&&!richText('<img src=x>').includes('<img')")=="true","history markdown and escaping");
                Ok(await Eval("richText('[网页](https://example.com)').includes('data-reference')&&!richText('[危险](javascript:alert)').includes('data-reference')")=="true","only explicit web and file references");
                await Capture("Collab");
                await Eval("$('overview').click()");
                Ok(await Eval("all('[data-overview]').length===6")=="true","cross-project board");
                await Capture("Overview");
                await Eval("$('close').click();all('[data-review]')[0].click()");
                await WaitFor("flagsFor(feed.items[0]).pinned");
                await Eval("all('[data-review]')[1].click()");
                await WaitFor("flagsFor(feed.items[0]).favorite");
                await Eval("all('[data-review]')[2].click()");
                await WaitFor("accepted(feed.items[0])");
                await Eval("all('[data-review]')[2].click()");
                await WaitFor("!accepted(feed.items[0])");
                Ok(await Eval("statusOf(feed.items[0])==='待验收'")=="true","undo local acceptance");
                await Eval("all('[data-review]')[2].click()");
                await WaitFor("accepted(feed.items[0])");
                Ok(new Workspace(data,TestRoots).State.Threads["session:s0"] is {Favorite:true,Pinned:true,Accepted:"row0"},"favorite pin and review persisted");
                await Eval("all('[data-review]')[3].click()");
                await WaitFor("archived(feed.items[0])&&all('[data-msg]').length===5");
                await Eval("box=11;drawFeed(true)");
                Ok(await Eval("all('[data-msg]').length===1&&selectedMail==='row0'")=="true","archive view");
                await Eval("all('[data-review]')[3].click()");
                await WaitFor("!archived(feed.items[0])");
                await Eval("box=0;drawFeed(true);all('[data-review]')[3].click()");
                await WaitFor("archived(feed.items[0])");
                await Eval("feed.items[0].id='fresh';drawFeed(true)");
                Ok(await Eval("!archived(feed.items[0])&&!accepted(feed.items[0])&&selectedMail==='fresh'")=="true","new delivery reopens local review");
                await Eval("$('quickCmd').click();all('[data-act]')[4].click()");
                Ok(await Eval("$('steer').checked&&$('reply').value.includes('暂停')&&calls.length===1")=="true","pause only prepares immediate draft");
                await Eval("window.mockSends=[];rpc=async(cmd,args)=>{if(cmd==='send'){mockSends.push(args);return false}return normalRpc(cmd,args)};$('send').click()");
                await WaitFor("!sendingTo.size");
                Ok(await Eval("mockSends.length===1&&mockSends[0].sid==='s0'&&mockSends[0].steer&&$('reply').value.includes('暂停')")=="true","simulated immediate request and cancel preserves draft");
                await Eval("rpc=normalRpc;$('reply').value='';$('reply').oninput();$('steer').click();$('revise').click()");
                Ok(await Eval("$('reply').value.includes('继续修改')")=="true","revision draft");
                var attachment=Path.Combine(TestRoots[0],"展厅迭代记录.txt");
                var dropPoint=JsonSerializer.Deserialize<double[]>(await Eval("(()=>{let b=$('reply').getBoundingClientRect();return [b.x+b.width/2,b.y+b.height/2]})()"))!;
                foreach(string type in new[]{"dragEnter","dragOver","drop"})
                    await view.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent",JsonSerializer.Serialize(new{
                        type,x=dropPoint[0],y=dropPoint[1],data=new{items=Array.Empty<object>(),files=new[]{attachment},dragOperationsMask=1}
                    }));
                await WaitFor("$('reply').value.includes('展厅迭代记录.txt')");
                Ok(File.Exists(attachment)&&await Eval("$('reply').value.includes('继续修改')")=="true","WebView file drop preserves source and reply draft");
                await Eval("window.testUrl="+JsonSerializer.Serialize(new Uri(attachment).AbsoluteUri)+";showDelivery(testUrl,'交付样本');$('previewDelivery').click()");
                await WaitFor("$('deliveryPreview').textContent.includes('自测文件')");
                Ok(ReplyPaths([attachment]).Single()==attachment,"local file reference and text preview");
                await Eval("""
                    $('close').click();
                    const canvas=document.createElement('canvas');canvas.width=40;canvas.height=20;
                    canvas.toBlob(blob=>{
                        const transfer=new DataTransfer();transfer.items.add(new File([blob],'capture.png',{type:'image/png'}));
                        $('reply').dispatchEvent(new ClipboardEvent('paste',{clipboardData:transfer,bubbles:true,cancelable:true}))
                    })
                    """);
                await WaitFor("$('reply').value.includes('Screenshot-')");
                var capture=Directory.GetFiles(Path.Combine(data,"Attachments"),"*.png").Single();
                await Eval("showDelivery("+JsonSerializer.Serialize(new Uri(capture).AbsoluteUri)+",'截图');$('previewDelivery').click()");
                await WaitFor("$('deliveryPreview').querySelector('img')?.naturalWidth===40");
                Ok(true,"paste image to isolated storage and preview");
                await Eval("$('close').click();$('reply').value='';$('reply').oninput();$('messages').innerHTML='<div class=turn>'+richText('[报告]('+testUrl+')')+'</div>';deliveries()");
                Ok(await Eval("all('[data-delivery]').length===1")=="true","delivery discovery");
                await Drag("projectSplit","#projects",30);
                await Eval("all('[data-projectnav]').find(b=>b.title==='Nexus Studio').click()");
                Ok(await Eval("all('[data-msg]').length===2&&$('mailarea').scrollWidth<=$('mailarea').clientWidth")=="true","project filter");
                await Eval("$('hideProjects').click()");
                Ok(await Eval("!$('projects').offsetWidth&&$('showProjects').offsetWidth>0")=="true","collapse projects");
                await Eval("$('showProjects').click();$('clearFilters').click();simulateTone(true)");
                ClientSize=new Size(660,725);
                await Task.Delay(180);
                await Eval("all('[data-msg]')[0].click()");
                Ok(await Eval("$('mailBack').offsetWidth>0&&$('reader').scrollWidth<=$('reader').clientWidth&&!$('projects').offsetWidth")=="true","slim conversation");
                await Eval("loadConversation(feed.items[0],sampleHistory)");
                await Capture("Slim");
                WriteResult("PASSED\n"+string.Join("\n",lines));return;
            }
            await Eval("show(0)");
            Ok(await Eval("rows.length>=11&&page===0")=="true","workspace opened");
            Ok(Text=="Nexus Studio" && Application.ProductName==Text &&
               await Eval("document.title==='Nexus Studio' && document.querySelector('.brand').textContent.trim()==='Nexus Studio'")=="true",
               "Nexus Studio title and header");
            Ok(Icon!=null && await Eval("document.querySelector('.brand svg').viewBox.baseVal.width===96 && document.querySelectorAll('.brand linearGradient').length===3 && document.querySelectorAll('.brand path').length===3")=="true","window and header icon loaded");
            Ok(Resource("Graph").Contains("Nexus Studio") && Resource("Lighting").Contains("Nexus Studio"),"demo titles");
            await Eval("$('help').click()");
            Ok(await Eval("document.body.innerText.includes('Nexus Studio · v1.3.0')")=="true","help name and version");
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
            await Eval("$('recursive').checked=false;$('mkdir').click();$('newName').value='检查新建目录';$('newName').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}))");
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
               {id:'t1',who:'DeepSeek',title:'确认展厅的照明方案',status:'待处理',body:'主展厅暖色灯光和自然光两个方案已准备好。',time:Date.now()},
               {id:'t2',who:'Codex',title:'整理蓝图引用关系',status:'进行中',body:'正在核对入口交互和角色引用。',time:Date.now()-50000},
               {id:'t3',who:'DeepSeek',title:'预览图已归档',status:'新回复',body:'材料已准备好，可在工作目录查看。',time:Date.now()-120000}
              ]};drawFeed();
            """);
            Ok(await Eval("$('mailarea').hidden&&!$('desk').contains($('mailarea'))&&$('inboxCount').textContent==='1'")=="true","separate inbox and pending badge");
            await Eval("$('p3').click();all('[data-boxes]')[2].click()");
            Ok(await Eval("page===3&&$('desk').hidden&&$('reader').innerText.includes('照明方案')&&all('[data-msg]').length===1")=="true","pending inbox");
            await Eval("all('[data-boxes]')[0].click();$('channels').value=2;$('channels').dispatchEvent(new Event('change'));$('mailQuery').value='蓝图';$('mailQuery').oninput()");
            Ok(await Eval("all('[data-msg]').length===1&&selectedMail==='t2'")=="true","source and search");
            await Eval("$('mailQuery').value='';$('mailQuery').oninput();$('channels').value=0;$('channels').dispatchEvent(new Event('change'));all('[data-msg]')[0].click();$('toJob').click();$('accept').click()");
            await WaitFor("prefs.todos.some(t=>t.source==='t1')");
            await Eval("document.querySelector('[data-msg]').click();$('read').click()");
            await WaitFor("prefs.seen.includes('t1')");
            Ok(await Eval("$('inboxCount').textContent==='1'&&$('toJob').getAttribute('aria-label').includes('关联待办')")=="true","local read marker and conversion to todo");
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
            
            await Eval("$('local').textContent='测试样本';sel=null;renderFiles();clearTimeout(timer);$('toast').style.opacity=0");
            await Capture("Desk");
            Ok(await Eval("$('mailarea').hidden&&!$('tasks').hidden&&$('viewer').clientWidth>$('desk').clientWidth*.5&&document.querySelector('#filebox').scrollWidth<=document.querySelector('#filebox').clientWidth+1")=="true","layout");
            await Eval("all('[data-file]')[display.findIndex(f=>!f.isDir)].dispatchEvent(new MouseEvent(active?'click':'dblclick')); document.querySelector('#linkJob').click()");
            await WaitFor("document.getElementById('todoTitle')!==null");
            await Capture("LinkTodo");
            await Eval("closeModal();$('p3').click();all('[data-msg]')[0].click()");
            await Capture("Inbox");
            await Eval("$('settings').click()");
            await Capture("Settings");
            await Eval("all('[data-theme]')[1].click();all('[data-accent]')[1].click();$('zoom').value='110';$('zoom').dispatchEvent(new Event('change'));$('dense').click()");
            Ok(await Eval("app.dataset.tone==='light'&&app.dataset.density==='compact'&&draft.accent==='blue'&&draft.zoom===110&&Math.abs(Number(app.style.zoom)-Math.min(1.1*Math.min(1,innerWidth/1180),innerWidth/980,innerHeight/498))<0.01")=="true","live appearance preview");
            await Eval("$('cancel').click()");
            Ok(await Eval("app.dataset.tone===(osDark.matches?'dark':'light')&&app.dataset.density==='normal'&&prefs.accent==='violet'&&draft===null")=="true","settings cancelled");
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
            await WaitFor("draft===null&&prefs.theme==='system'&&prefs.startInbox");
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
            await WaitFor("draft===null&&prefs.theme==='system'");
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
            Ok(migrated.Theme=="system"&&migrated.Zoom==100&&migrated.Bot=="Test"&&!migrated.Sync&&migrated.Pins.Contains("keep")&&migrated.Seen.Contains("old"),"1.0 workspace compatible");
            var bots=await inbox.Bots();
            var feed=await inbox.Refresh();
            lines.Add("READONLY bots="+bots.Length+" Total="+feed.Items.Count+" Codex="+feed.Items.Count(n=>n.Who=="Codex")+" errors="+string.Join(" | ",feed.Errors));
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
