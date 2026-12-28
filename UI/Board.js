const desk=$('desk'),noteDraft=new Map();
let active='',previousFile='',partner='',scalePct=100,tiles=true,folderTiles=true,railTiles=false;
const sides=[
    {id:'library',handle:'leftSplit',prop:'--lib',min:200,threshold:1020},
    {id:'filesRail',handle:'rightSplit',prop:'--info',min:245,threshold:720}
];
function boardLayout(w){
    app.classList.toggle('slim',w<980);
    sides.forEach((side,i)=>{
        const overlay=w<side.threshold&&!(i===0&&pendingFolder&&w>=640);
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
            toggle.setAttribute('aria-label',panel.hidden?'展开工作目录':'收起工作目录');
            toggle.setAttribute('aria-expanded',String(!panel.hidden))
        }
    })
}
function hideDrawer(){for(const s of sides)s.drawer=false;fit()}
function openLibrary(details=false){
    endFocus();hideDrawer();
    if(!active)details=false;
    sides[1].closed=false;sides[1].drawer=true;
    $('tasks').hidden=details;$('details').hidden=!details;$('filePanel').hidden=details;
    $('inspect').classList.toggle('on',details);
    $('tiles').hidden=details||!active;
    $('filesRail').querySelector('h2').textContent=details?'详情':active?'工作文件':'文件夹属性';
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
    ['速记','pencil',()=>$('quickNote').click()],['新建文本文件','file',()=>inlineCreate('.txt')],
    ['添加文件','upload',()=>$('addFiles').click()]
],['pinFolder','explore','newFolder','newNote','','addFiles']));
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
    all('[data-opened]').forEach(b=>b.oncontextmenu=e=>menu(e,[workMenu([b.title]),['复制路径','copy',()=>copyPath(b.title)]]));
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
    for(const id of ['projectSplit','mailSplit','replySplit','jobSplit']){
        const prop='--'+id;
        if(proportions[id])app.style.setProperty(prop,proportions[id]*100+'%');
        else app.style.removeProperty(prop)
    }
    app.classList.toggle('customFiles',!!proportions.jobSplit);
    boardLayout(app.clientWidth)
}
function restoreProportions(values){
    for(const id of ['leftSplit','rightSplit','projectSplit','mailSplit','replySplit','jobSplit']){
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
bindSplit('projectSplit','mailarea',()=>$('projects'),'项目导航');
bindSplit('mailSplit','mailarea',()=>document.querySelector('.mailList'),'收件箱');
bindSplit('jobSplit','filesRail',()=>active?$('filePanel'):$('folderInfo'),'文件与待办',true);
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
action('tiles',()=>{if(active)railTiles=!railTiles;else folderTiles=!folderTiles;drawFiles()});
function enableFileDrag(b,f){
    b.draggable=true;
    b.ondragstart=e=>{
        const items=topEntries(picked.has(f.path)?selection():[f]);
        if(busy||mutating||$('renameInput')||items.some(item=>item.link||protectedDir(item))){
            e.preventDefault();return notice('请检查所选项目，根目录和链接无法拖动')
        }
        draggedFiles=items;
        e.dataTransfer.effectAllowed=items.some(item=>item.isDir)?'move':'copyMove';
        e.dataTransfer.setData('application/x-nexus-file','file')
    }
}
function drawFiles(){
    const editingCard=pendingFolder&&(pendingFolder.fields[0]===document.activeElement||document.activeElement===$('viewGrid'));
    thumbObserver.disconnect();
    tiles=active?railTiles:folderTiles;
    $('tiles').classList.toggle('on',railTiles);
    $('viewGrid').setAttribute('aria-label',folderTiles?'切换为详细列表':'切换为缩略图网格');
    $('sorting').selectedIndex=['name','kind','updated','size'].indexOf(sortBy)*2+Number(reverse);
    $('filebox').classList.toggle('tiles',tiles);
    html('filebox',display.map((f,i)=>'<div class="file '+(f.path===active?'chosen':'')+'" title="'+safe(f.path)+'" data-file="'+i+'"><div class="row">'+fileIcon(f)+'<div class="grow"><span class="cut fname">'+safe(f.name)+'</span>'+($('recursive').checked&&$('q').value.trim()?'<small class="cut">'+safe(f.path)+'</small>':'')+'</div></div>'+btn('more'+i,'more','更多操作')+'</div>').join('')||empty(problem||(!category&&!$('q').value?'当前目录没有文件':'没有匹配的项目')));
    all('[data-file]').forEach(b=>{
        const i=+b.dataset.file,f=display[i];
        if(!f.link&&!protectedDir(f))enableFileDrag(b,f);
        bindEntry(b,f);
        action('more'+i,b.oncontextmenu)
    });
    decorateFiles();mountFolderDraft(false,editingCard);
    if(tiles)loadThumbs();
    if(sel?.path===active)document.querySelector('.file.chosen')?.scrollIntoView({block:'nearest'})
}
// Load only visible rows plus a short scroll buffer, serially.
let thumbQueue=Promise.resolve()
const thumbObserver=new IntersectionObserver(entries=>{
    for(const {target,isIntersecting} of entries){
        if(!isIntersecting)continue
        thumbObserver.unobserve(target)
        thumbQueue=thumbQueue.then(async()=>{
            if(!target.isConnected||!tiles)return
            const r=await rpc('preview',{path:target.closest('[data-file]').title,thumb:true})
            if(!target.isConnected||!r.image)return
            const slot=document.createElement('span'),img=new Image()
            slot.className='thumbSlot'
            img.className='thumb';img.alt='';img.draggable=false;img.src=r.image
            slot.append(img);target.replaceWith(slot)
        }).catch(()=>{})
    }
},{root:$('filebox'),rootMargin:'180px'})
function loadThumbs(){
    for(const row of all('[data-file]')){
        const f=display[row.dataset.file],icon=row.querySelector('.badge')
        if(icon&&!f.link&&f.kind==='图片'&&/\.(png|jpe?g|webp|gif|bmp|tiff?)$/i.test(f.name))thumbObserver.observe(icon)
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
    closeFolderDraft();clearFolderSelection();
    sel=rows.find(f=>f.path===path)||null;
    hideDrawer();
    if(partner===path)partner=active;
    if(active&&active!==path)previousFile=active;
    if(!active){rememberView();if(jobFilter){jobFilter='';drawJobs()}}
    active=path;scalePct=100;resetSelection();anchor=path;
    switchPanel(false);renderFiles();paint();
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
    all('#stage .word').forEach(a=>a.zoomAt(clamp(v,25,400)));
    scalePct=clamp(v,25,400);$('scale').textContent=scalePct+'%';
    $('stage').style.setProperty('--magnify',scalePct+'%')
}
action('moreZoom',()=>magnify(scalePct+25));action('less',()=>magnify(scalePct-25));action('scale',()=>magnify(100));
function paint(){
    all('#stage .canvas').forEach((area,i)=>{area.dispose?.();rpc('stopPane',{slot:String(i)})});
    markSelection();
    all('#stage audio,#stage video').forEach(el=>{el.pause();rpc('release',{url:el.src});el.removeAttribute('src');el.load()});
    html('stage','');$('compare').classList.toggle('on',!!partner);$('controls').hidden=!active;
    magnify(scalePct);
    if(!active){
        switchPanel(true);folderInfo();return
    }
    switchPanel(false);
    properties(active);
    for(const path of [active,partner].filter(Boolean)){
        const pane=document.createElement('div');pane.className='pane';$('stage').append(pane);loadPane(pane,path,0)
    }
}
async function loadPane(pane,path,index,find=''){
    pane.firstChild?.dispose?.();
    pane.innerHTML='<div class="canvas"><div class="message">正在读取…</div></div><div class="row caption"></div>';
    const area=pane.firstChild,cap=pane.lastChild;
    try{
        const slot=String([...$('stage').children].indexOf(pane));
        if(!index&&!find&&/\.docx$/i.test(path)){
            const loading=area.firstChild;
            rpc('wordExcerpt',{path}).then(text=>{
                if(!text||!loading.isConnected)return;
                const excerpt=document.createElement('pre');
                excerpt.className='excerpt';
                excerpt.textContent=text;
                loading.textContent='临时文字预览 · 正在加载 Word 版面…';
                loading.append(excerpt)
            }).catch(()=>{})
        }
        const r=await rpc('readPane',{path,page:String(index),slot,find}).catch(error=>{
            if(mdDrafts.has(path))return {revision:'unavailable'};
            throw error
        });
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
        area.replaceChildren();area.scrollTop=0;
        if(r.revision)markdownEditor(area,cap,path,r);
        else if(r.pages&&/\.docx?$/i.test(path))wordView(area,cap,path,r,slot);
        else if(r.cells)sheetView(area,cap,r,i=>loadPane(pane,path,i),index);
        else if(r.faces||r.lines)geometry(area,cap,r);
        else if(r.url)playView(area,cap,r);
        else if(r.image){const img=new Image();img.alt=base(path);img.src=r.image;area.append(img);imageControls(area,img)}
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
    const jobs=prefs.todos.filter(t=>linkedTo(t,active));
    const tasks=relatedTasks(active)
    html('fileWork',tasks.map((t,i)=>'<button class="joblink" data-workdetail="'+i+'">'+ic('stack')+safe(t.title+' · '+taskStatus(t))+'</button>').join('')||'<small>暂无工作任务</small>')
    wire('workdetail',i=>taskDetail(tasks[i].id))

    html('related',jobs.map((t,i)=>'<button class="joblink" data-related="'+i+'">'+ic(t.done?'ok':'check')+safe(t.title)+'</button>').join('')||'<small>暂无关联待办</small>');
    wire('related',i=>todoDlg(jobs[i]))
}
function properties(path){
    html('details','<div class="head"><h2>文件属性</h2>'+btn('favorite','fav','收藏文件')+'</div>'+
        '<div class="unit"><b>'+safe(base(path))+'</b><small id="meta"></small><span class="mono">'+safe(path)+'</span><div id="selection">'+btn('copyPath','copy','复制路径')+btn('reveal','folder','定位')+'<button id="openItem">'+ic('go')+'外部打开</button></div></div>'+
        '<div class="unit"><div class="bt"><b>备注</b><button id="saveNote" class="soft">保存</button></div><textarea id="note" class="inp" placeholder="添加本地备注…" maxlength="4000"></textarea></div>'+
        '<div class="unit"><div class="bt"><b>工作任务</b>'+btn('fileLinks','link','管理任务与待办')+'</div><div id="fileWork"></div></div>'+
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
    action('fileLinks',()=>workOverview([path]))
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

const mdDrafts=new Map();
function markdownEditor(area,cap,path,r){
    area.classList.add('markdown');
    const bar=document.createElement('div'),field=document.createElement('textarea');
    bar.className='row';field.className='inp';field.spellcheck=false;
    field.setAttribute('aria-label','Markdown 源文');
    area.append(bar,field);
    const state=mdDrafts.get(path)||{value:r.text,revision:r.revision};
    if(state.revision!==r.revision)notice('磁盘内容已变化，当前显示未保存草稿');
    field.value=state.value;
    function changed(){
        state.value=field.value;mdDrafts.set(path,state);saveButton.textContent='保存 *'
    }
    field.oninput=changed;
    function style(prefix){
        const a=field.selectionStart,b=field.selectionEnd,v=field.value;
        const start=v.slice(0,a).lastIndexOf('\n')+1;
        const last=v.indexOf('\n',b>a?b-1:b);
        const end=last<0?v.length:last;
        const next=v.slice(start,end).split('\n').map(line=>{
            if(a!==b&&!line.trim())return line;
            return prefix+line.replace(/^#{1,6}(?:[ \t]+|$)/,'')
        }).join('\n');
        field.focus();field.setRangeText(next,start,end,a===b?'end':'select');
        if(a===b){const pos=Math.max(start,a+next.length-(end-start));field.setSelectionRange(pos,pos)}
        changed()
    }
    tool(bar,'一级标题',()=>style('# '));
    tool(bar,'二级标题',()=>style('## '));
    tool(bar,'正文',()=>style(''));
    const saveButton=tool(bar,mdDrafts.has(path)?'保存 *':'已保存',async()=>{
        if(state.saving||!mdDrafts.has(path))return;
        state.saving=true;
        const text=state.value;
        try{
            const result=await rpc('saveMarkdown',{path,text,revision:state.revision});
            state.revision=result.revision;
            if(state.value===text){
                mdDrafts.delete(path);
                state.button.textContent='已保存';
                notice('已保存 '+base(path))
            }
        }catch(e){notice(e.message)}finally{state.saving=false}
    });
    state.button=saveButton;
    saveButton.className='primary';
    area.save=()=>saveButton.click();
    if(path===active&&!treePicking)field.focus()
}
function wordView(area,cap,path,r,slot){
    area.classList.add('word');
    let zoom=scalePct,loading=false,visible=new Set(),currentPage=r.index;
    const pages=[],buttons=cap.querySelectorAll('button'),counter=buttons[0]?.nextSibling;
    const paperWidth=()=>zoom+'%';
    function display(i,data){
        const img=new Image(),paper=pages[i];
        img.alt='第 '+(i+1)+' 页';
        img.onload=()=>{
            const anchor=pages[currentPage],before=anchor.offsetTop;
            paper.style.aspectRatio=img.naturalWidth+'/'+img.naturalHeight;
            area.scrollTop+=anchor.offsetTop-before
        };
        img.src=data.image;paper.replaceChildren(img)
    }
    async function load(){
        if(loading||!area.isConnected)return;
        const i=[...visible].find(n=>!pages[n].firstChild);
        if(i==null)return;
        loading=true;
        try{
            const data=await rpc('readPane',{path,page:String(i),slot:'scroll'+slot});
            if(area.isConnected&&(Math.abs(currentPage-i)<=3||visible.has(i)))display(i,data)
        }catch(e){
            tool(pages[i],'重试 · '+e.message,()=>{pages[i].replaceChildren();load()})
        }finally{loading=false;load()}
    }
    const observer=new IntersectionObserver(entries=>{
        for(const entry of entries){
            const i=+entry.target.dataset.page;
            if(entry.isIntersecting)visible.add(i);
            else{
                visible.delete(i);
                if(Math.abs(i-currentPage)>3)entry.target.replaceChildren()
            }
        }
        load()
    },{root:area,rootMargin:'160% 0px'});
    area.dispose=()=>{observer.disconnect();rpc('stopPane',{slot:'scroll'+slot})};
    for(let i=0;i<r.pages;i++){
        const paper=document.createElement('div');
        paper.className='paper';paper.dataset.page=i;
        paper.style.width=paperWidth();paper.style.aspectRatio='1 / 1.414';
        area.append(paper);pages.push(paper);observer.observe(paper)
    }
    display(r.index,r);
    function go(i){pages[i]?.scrollIntoView({block:'start',inline:'nearest'})}
    buttons.forEach((b,i)=>b.onclick=()=>go(currentPage+(i?1:-1)));
    const search=cap.querySelector('input');
    if(search)search.onkeydown=e=>{
        if(e.key==='Enter'&&search.value&&!e.isComposing)loadPane(area.parentElement,path,(currentPage+1)%r.pages,search.value)
    };
    area.onscroll=()=>{
        if(!counter)return;
        const top=area.getBoundingClientRect().top+area.getBoundingClientRect().height*.4;
        while(currentPage+1<pages.length&&pages[currentPage+1].getBoundingClientRect().top<=top)currentPage++;
        while(currentPage&&pages[currentPage].getBoundingClientRect().top>top)currentPage--;
        counter.textContent=(currentPage+1)+' / '+pages.length;
        buttons[0].disabled=!currentPage;buttons[1].disabled=currentPage===pages.length-1
    };
    if(r.index)go(r.index);
    area.zoomAt=(v,x,y)=>{
        const rect=area.getBoundingClientRect(),unit=rect.width/area.offsetWidth;
        x??=rect.left+rect.width/2;y??=rect.top+rect.height/2;
        const paper=document.elementFromPoint(x,y)?.closest('.paper')||pages[currentPage];
        const prev=paper.getBoundingClientRect();
        zoom=v;
        for(const p of pages)p.style.width=paperWidth();
        const next=paper.getBoundingClientRect();
        area.scrollTop+=(next.top+(y-prev.top)*next.height/prev.height-y)/unit;
        area.scrollLeft+=(next.left+(x-prev.left)*next.width/prev.width-x)/unit
    };
    area.addEventListener('wheel',e=>{
        if(!e.ctrlKey)return;
        e.preventDefault();e.stopPropagation();
        area.zoomAt(clamp(zoom-Math.sign(e.deltaY)*10,25,400),e.clientX,e.clientY);
        if(path===active){scalePct=zoom;$('scale').textContent=zoom+'%'}
    },{passive:false})
}
