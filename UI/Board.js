const desk=$('desk'),noteDraft=new Map();
let active='',previousFile='',partner='',scalePct=100,tiles=false;
const sides=[
    {id:'library',handle:'leftSplit',prop:'--lib',min:200,threshold:1020},
    {id:'filesRail',handle:'rightSplit',prop:'--info',min:245,threshold:720}
];
function boardLayout(w){
    app.classList.toggle('slim',w<980);
    sides.forEach((side,i)=>{
        const overlay=w<side.threshold;
        if(side.overlay!==overlay)side.drawer=false;
        side.overlay=overlay;
        const panel=$(side.id),split=$(side.handle);
        panel.hidden=overlay?!side.drawer:!!side.closed;
        split.style.visibility=panel.hidden||overlay?'hidden':'visible';
        panel.classList.toggle('drawer',overlay&&side.drawer);
        const size=clamp(w*(proportions[side.handle]||(i?.23:.17)),side.min,Math.max(side.min,w*(i?.34:.29)));
        desk.style.setProperty(side.prop,panel.hidden||overlay?'0px':size+'px');
        const toggle=$(i?'infoToggle':'libraryToggle');
        toggle.classList.toggle('on',!panel.hidden);
        if(!i){
            const host=panel.hidden?desk.querySelector('.boardHead'):$('directoryHead');
            if(toggle.parentElement!==host){
                const focused=document.activeElement===toggle;
                host.prepend(toggle);
                if(focused)toggle.focus({preventScroll:true})
            }
            toggle.title=panel.hidden?'展开工作目录':'收起工作目录';
            toggle.setAttribute('aria-label',toggle.title);
            toggle.setAttribute('aria-expanded',String(!panel.hidden))
        }
    })
}
function hideDrawer(){for(const s of sides)s.drawer=false;fit()}
function openLibrary(details=false){
    endFocus();hideDrawer();
    sides[1].closed=false;sides[1].drawer=true;
    $('tasks').hidden=details;$('details').hidden=!details;$('filePanel').hidden=details;
    $('inspect').classList.toggle('on',details);
    $('tiles').hidden=details;
    $('filesRail').querySelector('h2').textContent=details?'详情':'工作文件';
    fit()
}
function toggleTasks(open){
    $('jobarea').hidden=$('jobsView').hidden=!open;
    $('tasks').classList.toggle('collapsed',!open);
    $('taskToggle').setAttribute('aria-expanded',String(open));
    if(open)drawJobs()
}
action('taskToggle',()=>toggleTasks($('jobarea').hidden));
new ResizeObserver(()=>{$('crumb').scrollLeft=$('crumb').scrollWidth}).observe($('crumb'));
$('crumb').onwheel=e=>{if(e.deltaY)$('crumb').scrollLeft+=e.deltaY};
action('overflow',e=>menu(e,[
    [prefs.pins.includes(current)?'取消收藏':'收藏目录','fav',()=>$('pinFolder').click()],
    ['打开目录','folder',()=>$('explore').click()],
    ['新建文件夹','newdir',()=>$('mkdir').click()],
    ['添加文件','upload',()=>$('addFiles').click()]
]));
action('inspect',()=>openLibrary($('details').hidden||$('filesRail').hidden));
action('railClose',()=>{sides[1].closed=true;hideDrawer()});
function recentIcon(path){
    const ext=base(path).split('.').pop().toLowerCase();
    const kind=rows.find(f=>f.path===path)?.kind;
    const icon=/^(png|jpe?g|bmp|webp|gif|tiff?|exr|psd)$/.test(ext)?'image':
        /^(webm|mov|mp4|avi|m4v|mkv)$/.test(ext)?'video':
        /^(mp3|wav|ogg|flac|m4a)$/.test(ext)?'music':
        /^(cpp|cs|js|ts|py|html|css|h|json)$/.test(ext)?'code':
        kindView[kind]?.[0]||'file';
    return '<span class="fileGlyph '+icon+'">'+ic(icon)+'</span>'
}
function recentOverflow(){
    const list=$('openedFiles'),more=$('allRecent');
    if(!list.clientWidth)return;
    const buttons=Array.from(list.children);
    buttons.forEach(b=>b.hidden=false);
    more.hidden=true;
    list.scrollLeft=0;
    if(list.scrollWidth<=list.clientWidth+1)return;
    more.hidden=false;
    const end=list.getBoundingClientRect().right;
    const overflow=buttons.filter((b,i)=>i>0&&b.getBoundingClientRect().right>end+.5);
    overflow.forEach(b=>b.hidden=true)
}
new ResizeObserver(recentOverflow).observe(document.querySelector('.boardHead'));
function drawRecents(){
    const items=prefs.recent.filter((p,i,all)=>all.findIndex(v=>v.toLowerCase()===p.toLowerCase())===i);
    const list=$('openedFiles'),key=JSON.stringify([active,items]);
    if(list.dataset.history===key)return;
    list.dataset.history=key;
    const isCurrent=p=>p.toLowerCase()===active.toLowerCase();
    const item=(p,i,expanded)=>'<button data-'+(expanded?'historyitem':'opened')+'="'+i+'" title="'+safe(p)+'" aria-label="'+safe(p)+'" aria-current="'+isCurrent(p)+'">'+recentIcon(p)+'<span class="grow cut">'+safe(base(p))+(expanded?'<small class="cut">'+safe(p)+'</small>':'')+'</span></button>';
    html('openedFiles',items.map((p,i)=>item(p,i,false)).join('')||'<small>暂无记录</small>');
    wire('opened',i=>openPlace(items[i]));
    list.scrollLeft=0;
    recentOverflow();
    action('allRecent',()=>{
        modal('最近打开','<div id="recentList">'+items.map((p,i)=>item(p,i,true)).join('')+'</div>');
        wire('historyitem',i=>{closeModal();openPlace(items[i])});
        $('recentList').querySelector('button')?.focus()
    })
}
$('openedFiles').onwheel=e=>{if(e.deltaY)$('openedFiles').scrollLeft+=e.deltaY};
sides.forEach((s,i)=>{
    action(i?'infoToggle':'libraryToggle',()=>{
        if(i&&(!$('details').hidden||$('filesRail').hidden))return openLibrary();
        if(s.overlay){let open=!s.drawer;hideDrawer();s.drawer=open}
        else s.closed=!s.closed;
        fit()
    });
});
const proportions={};
function applyProportions(){
    for(const id of ['mailSplit','replySplit','jobSplit']){
        const prop='--'+id;
        if(proportions[id])app.style.setProperty(prop,proportions[id]*100+'%');
        else app.style.removeProperty(prop)
    }
    app.classList.toggle('customFiles',!!proportions.jobSplit);
    boardLayout(app.clientWidth)
}
function restoreProportions(values){
    for(const id of ['leftSplit','rightSplit','mailSplit','replySplit','jobSplit']){
        if(values?.[id]>0&&values[id]<1)proportions[id]=Number(values[id])
    }
    applyProportions()
}
function rememberProportions(){
    rpc('layout',{ratios:{...proportions}}).catch(()=>notice('未能记住分栏比例'))
}
function bindSplit(id,container,pane,label,horizontal=false,invert=false){
    const grip=$(id),axis=horizontal?'clientY':'clientX',size=horizontal?'height':'width';
    grip.title='拖动调整'+label+' · 双击复位';
    grip.setAttribute('role','separator');
    grip.setAttribute('aria-label',label);
    grip.setAttribute('aria-orientation',horizontal?'horizontal':'vertical');
    let drag=null;
    grip.onpointerdown=e=>{
        if(e.button!==0||drag)return;
        const rect=$(container).getBoundingClientRect();
        drag={pointer:e.pointerId,start:e[axis],original:pane().getBoundingClientRect()[size],total:rect[size]};
        grip.setPointerCapture(e.pointerId);
        grip.classList.add('drag');
        app.classList.add('resizing')
    };
    grip.onpointermove=e=>{
        if(!drag||e.pointerId!==drag.pointer)return;
        const delta=e[axis]-drag.start;
        if(!drag.moved&&Math.abs(delta)<2)return;
        drag.moved=true;
        proportions[id]=clamp((drag.original+(invert?-delta:delta))/drag.total,.01,.99);
        applyProportions()
    };
    function release(e){
        if(!drag||drag.pointer!==e.pointerId)return;
        const moved=drag.moved;
        drag=null;
        grip.classList.remove('drag');app.classList.remove('resizing');
        if(moved){
            proportions[id]=pane().getBoundingClientRect()[size]/$(container).getBoundingClientRect()[size];
            applyProportions();rememberProportions()
        }
    }
    grip.onlostpointercapture=grip.onpointercancel=grip.onpointerup=release;
    grip.ondblclick=()=>{delete proportions[id];applyProportions();rememberProportions()}
}
bindSplit('leftSplit','desk',()=>$('library'),'工作目录');
bindSplit('rightSplit','desk',()=>$('filesRail'),'工作文件',false,true);
bindSplit('mailSplit','mailarea',()=>document.querySelector('.mailList'),'收件箱');
bindSplit('jobSplit','filesRail',()=>$('filePanel'),'文件与待办',true);
desk.addEventListener('click',e=>{
    if(!e.target.closest('.boardHead,#history')&&sides.some(s=>s.overlay&&s.drawer&&!$(s.id).contains(e.target))){
        e.stopPropagation();hideDrawer()
    }
},true);
function choosePlace(i){
    ['browserFiles','pins'].forEach((id,k)=>$(id).hidden=k!==i);
    all('[data-placeview]').forEach((b,k)=>b.classList.toggle('on',k===i))
}
wire('placeview',choosePlace);
$('kinds').onchange=e=>{category=e.target.selectedIndex;renderFiles()};
html('sorting',['名称','类型','修改时间','大小'].flatMap(k=>[' ↑',' ↓'].map(d=>'<option>'+k+d+'</option>')).join(''));
$('sorting').onchange=e=>{
    const i=e.target.selectedIndex;sortBy=['name','kind','updated','size'][i>>1];reverse=!!(i%2);renderFiles()
};
action('tiles',()=>{tiles=!tiles;choosePlace(0);$('tiles').classList.toggle('on',tiles);drawFiles()});
function drawFiles(){
    $('sorting').selectedIndex=['name','kind','updated','size'].indexOf(sortBy)*2+Number(reverse);
    $('filebox').classList.toggle('tiles',tiles);
    html('filebox',display.map((f,i)=>'<div class="file '+(f.path===active?'chosen':'')+'" title="'+safe(f.path)+'" data-file="'+i+'"><div class="row">'+fileIcon(f)+'<div class="grow"><span class="cut fname">'+safe(f.name)+'</span>'+($('recursive').checked&&$('q').value.trim()?'<small class="cut">'+safe(f.path)+'</small>':'')+'</div></div>'+btn('more'+i,'more','更多操作')+'</div>').join('')||empty(problem||(!category&&!$('q').value?'当前目录没有文件':'没有匹配的项目')));
    all('[data-file]').forEach(b=>{
        const i=+b.dataset.file,f=display[i];
        b.onclick=e=>{
            if(e.target.closest('button'))return;
            sel=f;
            if(f.link)return notice('链接请从资源管理器打开');
            if(f.isDir)return visit(f.path);
            preview(f.path)
        };
        b.oncontextmenu=e=>{sel=f;menuFor(e,f)};
        action('more'+i,b.oncontextmenu)
    });
    if(tiles)loadThumbs();
    if(sel?.path===active)document.querySelector('.file.chosen')?.scrollIntoView({block:'nearest'})
}
async function loadThumbs(){
    const list=display;
    let count=0;
    for(const [i,f] of list.entries()){
        if(list!==display||!tiles||count>=24)return;
        if(f.link||f.kind!=='图片'||!f.name.match(/\.(png|jpe?g|webp|gif|bmp|tiff?)$/i))continue;
        count++;
        const badge=document.querySelector('[data-file="'+i+'"] .badge');
        try{
            const r=await rpc('preview',{path:f.path,thumb:true});
            if(r.image&&badge?.isConnected){
                let img=new Image();img.className='thumb';img.src=r.image;badge.replaceWith(img)
            }
        }catch{}
    }
}
async function locate(p){
    choosePlace(0);
    const parent=p.slice(0,Math.max(3,p.lastIndexOf('\\')));
    await visit(parent);
    sel=rows.find(x=>x.path===p);
    preview(p);
    document.querySelector('.file.chosen')?.scrollIntoView({block:'nearest'})
}
function renamePreview(old,p){
    if(previousFile===old)previousFile=p;
    if(active===old)active=p;if(partner===old)partner=p;
    if(noteDraft.has(old)){noteDraft.set(p,noteDraft.get(old));noteDraft.delete(old)}
    paint()
}
function preview(path){
    sel=rows.find(f=>f.path===path)||null;
    hideDrawer();
    if(partner===path)partner=active;
    if(active&&active!==path)previousFile=active;
    active=path;scalePct=100;paint();
    save('remember',{path}).then(drawPlaces)
}
function endFocus(){
    desk.classList.remove('focused');
    $('focusView').innerHTML=ic('expand')+'全屏';
    if(document.fullscreenElement===app)document.exitFullscreen().catch(()=>{})
}
action('focusView',()=>{
    if(desk.classList.contains('focused'))return endFocus();
    desk.classList.add('focused');$('focusView').innerHTML=ic('expand')+'退出';
    app.requestFullscreen?.().catch(()=>{})
});
document.addEventListener('fullscreenchange',()=>{if(!document.fullscreenElement)endFocus()});
action('compare',()=>{
    if(partner)partner='';
    else{
        partner=previousFile||prefs.recent.find(p=>p!==active&&rows.some(f=>f.path===p&&!f.isDir&&!f.link))||'';
        if(!partner){
            const f=display.find(f=>!f.isDir&&!f.link&&f.path!==active&&f.kind==='图片');
            if(!f)return notice('请先打开另一个文件，再点击对比');
            partner=f.path
        }
    }
    paint()
});
function magnify(v){
    scalePct=clamp(v,25,400);$('scale').textContent=scalePct+'%';
    $('stage').style.setProperty('--magnify',scalePct+'%')
}
action('moreZoom',()=>magnify(scalePct+25));action('less',()=>magnify(scalePct-25));action('scale',()=>magnify(100));
function paint(){
    all('#stage .canvas').forEach((area,i)=>{area.dispose?.();rpc('stopPane',{slot:String(i)})});
    all('[data-file]').forEach(b=>b.classList.toggle('chosen',display[b.dataset.file]?.path===active));
    all('#stage audio,#stage video').forEach(el=>{el.pause();rpc('release',{url:el.src});el.removeAttribute('src');el.load()});
    html('stage','');$('compare').classList.toggle('on',!!partner);$('controls').hidden=!active;
    magnify(scalePct);
    if(!active){
        html('details','<div class="head">文件属性</div>'+empty('选择文件查看详情','file'));
        html('stage','<div class="pane pad">'+empty('选择文件开始预览','eye')+'<button id="browse" class="soft">浏览文件</button></div>');
        action('browse',()=>openLibrary());return
    }
    properties(active);
    for(const path of [active,partner].filter(Boolean)){
        const pane=document.createElement('div');pane.className='pane';$('stage').append(pane);loadPane(pane,path,0)
    }
}
async function loadPane(pane,path,index,find=''){
    pane.innerHTML='<div class="canvas"><div class="message">正在读取…</div></div><div class="row caption"></div>';
    const area=pane.firstChild,cap=pane.lastChild;
    try{
        const slot=String([...$('stage').children].indexOf(pane));
        const r=await rpc('readPane',{path,page:String(index),slot,find});
        if(!area.isConnected){if(r.url)rpc('release',{url:r.url});return}
        index=r.index??index;
        r.f??=rows.find(x=>x.path===path)||{kind:path.split('.').pop(),size:0,updated:0};
        if(path===active)$('meta').textContent=[r.f.kind,bytes(r.f.size),fmtDate(r.f.updated),r.dimensions].filter(Boolean).join(' · ');
        cap.innerHTML='<span class="cut">'+safe(base(path))+'</span>'+(r.truncated?' · 仅显示前 128K 字符':'');
        pane.pageCount=r.pages;
        if(r.pages>1){
            cap.insertAdjacentHTML('beforeend','<button class="i">'+ic('prev')+'</button>'+(index+1)+' / '+r.pages+'<button class="i">'+ic('next')+'</button>');
            cap.querySelectorAll('button').forEach((b,i)=>{
                b.disabled=i?index+1>=r.pages:index===0;
                b.onclick=()=>loadPane(pane,path,index+(i?1:-1))
            })
        }
        if(r.pages && /\.(pdf|ai|docx?|pptx?)$/i.test(path)){
            const input=document.createElement('input');input.placeholder='\u641c\u7d22';input.value=find;input.maxLength=100;
            input.onkeydown=e=>{if(e.key==='Enter'&&input.value)loadPane(pane,path,(index+1)%r.pages,input.value)};
            cap.append(input)
        }
        if(r.message)throw Error(r.message);
        area.replaceChildren();
        if(r.cells)sheetView(area,cap,r,i=>loadPane(pane,path,i),index);
        else if(r.faces||r.lines)geometry(area,cap,r);
        else if(r.url)playView(area,cap,r);
        else if(r.image){const img=new Image();img.alt=base(path);img.src=r.image;area.append(img)}
        else if(r.media){
            const url=await rpc('stream',{path});
            if(!area.isConnected)return rpc('release',{url});
            const player=document.createElement(r.f.kind==='视频'?'video':'audio');
            player.controls=true;player.preload='metadata';player.disableRemotePlayback=true;
            player.onerror=()=>{if(area.isConnected)notice('无法播放该编码，请外部打开')};
            player.src=url;area.append(player)
        }else area.appendChild(document.createElement('pre')).textContent=r.text
    }catch(e){
        if(find){
            notice(e.message);
            return loadPane(pane,path,(index-1+(pane.pageCount||1))%(pane.pageCount||1))
        }
        area.innerHTML='<div class="message">'+safe(e.message)+'<br><button class="soft">外部打开 / 定位</button></div>';
        area.querySelector('button').onclick=()=>shell(path)
    }
}
function linkedJobs(){
    if(!$('related'))return;
    const jobs=prefs.todos.filter(t=>t.path===active);
    html('related',jobs.map((t,i)=>'<button class="joblink" data-related="'+i+'">'+ic(t.done?'ok':'check')+safe(t.title)+'</button>').join('')||'<small>暂无关联待办</small>');
    wire('related',i=>todoDlg(jobs[i]))
}
function properties(path){
    html('details','<div class="head"><h2>文件属性</h2>'+btn('favorite','fav','收藏文件')+'</div>'+
        '<div class="unit"><b>'+safe(base(path))+'</b><small id="meta"></small><span class="mono">'+safe(path)+'</span><div id="selection">'+btn('copyPath','copy','复制路径')+btn('reveal','folder','定位')+'<button id="openItem">'+ic('go')+'外部打开</button></div></div>'+
        '<div class="unit"><div class="bt"><b>备注</b><button id="saveNote" class="soft">保存</button></div><textarea id="note" class="inp" placeholder="添加本地备注…" maxlength="4000"></textarea></div>'+
        '<div class="unit"><div class="bt"><b>关联待办</b>'+btn('linkJob','plus','添加关联待办')+'</div><div id="related"></div></div>'+
        '<div class="unit"><button class="soft" id="analysis">'+ic('fx')+'AI 分析</button><small>暂未接入分析接口 · 文件仅在本机查看</small></div>');
    $('note').value=noteDraft.get(path)??prefs.notes?.[path]??'';
    $('note').oninput=e=>{noteDraft.set(path,e.target.value);$('saveNote').textContent='保存 *'};
    action('saveNote',async()=>{
        const value=$('note').value;
        await save('note',{path,value});
        if(noteDraft.get(path)===value)noteDraft.delete(path);
        if(active===path&&!noteDraft.has(path))$('saveNote').textContent='已保存';
        notice('备注已在本机保存')
    });
    linkedJobs();
    $('favorite').classList.toggle('gold',prefs.pins.includes(path));
    action('favorite',async()=>{await pin(path);if(path===active)$('favorite').classList.toggle('gold',prefs.pins.includes(path))});
    action('analysis',()=>notice('分析接口尚未接入，未发送任何文件或备注'));
    action('copyPath',()=>copyPath(path));action('reveal',()=>shell(path,true));action('openItem',()=>shell(path));
    action('linkJob',()=>todoDlg({path,title:('处理 '+base(path)).slice(0,300)}))
}
function adjacent(step){
    const files=display.filter(f=>!f.isDir&&!f.link);
    if(!files.length)return notice('当前筛选没有可切换的文件');
    const i=files.findIndex(f=>f.path===active);
    preview(files[i<0?0:(i+step+files.length)%files.length].path);
    document.querySelector('.file.chosen')?.scrollIntoView({block:'nearest'})
}
action('prevFile',()=>adjacent(-1));action('nextFile',()=>adjacent(1));
