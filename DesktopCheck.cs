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
                                &&['back','forward','up','refresh','mkdir','addFiles'].every(k=>$(k).offsetWidth>0)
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
                await Eval("show(0);window.pick=ext=>all('[data-file]')[display.findIndex(f=>f.name.endsWith(ext))].click();pick('.txt')");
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
                await WaitFor("$('stage').innerText.includes('暂不支持')");
                await Eval("openLibrary();pick('.png');$('tiles').click();applyLook({...prefs,theme:'dark'})");
                await WaitFor("document.querySelector('.thumb')?.naturalWidth>0");
                Ok(await Eval("['#library','#filesRail','#viewer','header'].every(q=>{let x=document.querySelector(q);return x.scrollWidth<=x.clientWidth+1})&&!window.lastError")=="true","wide dark");
                await Capture("Wide");
                await CheckDirectory("Desktop",true);
                await Eval("$('overflow').click()");
                Ok(await Eval("$('overflow').offsetWidth>0&&all('[data-act]').length===4")=="true","compact directory menu");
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
                    await WaitFor("$('stage').innerText.includes('降低远景')");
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
                Ok(await Eval("all('[data-thread]').length===2&&all('.entry')[0].innerText.includes('早期')&&!$('reader').innerText.includes('另一线程')&&$('mailarea').scrollWidth<=$('mailarea').clientWidth")=="true","threads, chronology and layout");
                await Eval("$('reply').value='draft';$('reply').oninput();all('[data-thread]')[1].click()");
                Ok(await Eval("selectedMail==='b'&&!$('reply').value")=="true","isolated draft");
                await Eval("all('[data-msg]')[0].click();$('send').click()");
                await WaitFor("$('receipt').innerText.includes('自测')");
                Ok(await Eval("$('reply').value==='draft'")=="true","blocked send preserves draft");
                await Eval("window.calls=[];rpc=async(cmd,v)=>{calls.push(v.sid);return true};$('send').click();$('send').click()");
                Ok(await Eval("calls.join()==='demo-a'&&!$('reply').value")=="true","single simulated send");
                await Eval("$('channels').value=2;$('channels').dispatchEvent(new Event('change'))");
                Ok(await Eval("selectedMail==='b'&&all('[data-msg]').length===1")=="true","type filter");
                await Eval("$('channels').value=3;$('channels').dispatchEvent(new Event('change'))");
                Ok(await Eval("!$('send')&&selectedMail==='d'")=="true","unroutable");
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
               {id:'t1',who:'DeepSeek',title:'确认展厅的照明方案',status:'待处理',body:'主展厅暖色灯光和自然光两个方案已准备好。',time:Date.now()},
               {id:'t2',who:'Codex',title:'整理蓝图引用关系',status:'进行中',body:'正在核对入口交互和角色引用。',time:Date.now()-50000},
               {id:'t3',who:'DeepSeek',title:'预览图已归档',status:'新回复',body:'材料已准备好，可在工作目录查看。',time:Date.now()-120000}
              ]};drawFeed();
            """);
            Ok(await Eval("$('mailarea').hidden&&!$('desk').contains($('mailarea'))&&$('inboxCount').textContent==='3'")=="true","separate inbox and unread badge");
            await Eval("$('p3').click();all('[data-boxes]')[2].click()");
            Ok(await Eval("page===3&&$('desk').hidden&&$('reader').innerText.includes('照明方案')&&all('[data-msg]').length===1")=="true","pending inbox");
            await Eval("all('[data-boxes]')[0].click();$('channels').value=2;$('channels').dispatchEvent(new Event('change'));$('mailQuery').value='蓝图';$('mailQuery').oninput()");
            Ok(await Eval("all('[data-msg]').length===1&&selectedMail==='t2'")=="true","source and search");
            await Eval("$('mailQuery').value='';$('mailQuery').oninput();$('channels').value=0;$('channels').dispatchEvent(new Event('change'));all('[data-msg]')[0].click();$('toJob').click();$('accept').click()");
            await WaitFor("prefs.todos.some(t=>t.source==='t1')");
            await Eval("document.querySelector('[data-msg]').click();$('read').click()");
            await WaitFor("prefs.seen.includes('t1')");
            Ok(await Eval("$('inboxCount').textContent==='2'&&$('toJob').getAttribute('aria-label').includes('关联待办')")=="true","local read marker and conversion to todo");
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
            await Eval("all('[data-file]')[display.findIndex(f=>!f.isDir)].click(); document.querySelector('#linkJob').click()");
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