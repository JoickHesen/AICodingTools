let page=0,testMode=false,ready=false,seq=0,timer=null,findTimer,listing=0;
const rpcMap=new Map();
function rpc(cmd,args={},files=null){
    return new Promise((resolve,reject)=>{
        const id=++seq;
        rpcMap.set(id,{resolve,reject});
        try{
            if(files)chrome.webview.postMessageWithAdditionalObjects({id,cmd,args},files);
            else chrome.webview.postMessage({id,cmd,args});
        }catch(e){rpcMap.delete(id);reject(e)}
    });
}
chrome.webview.addEventListener('message',({data:r})=>{
    const a=rpcMap.get(r.id);if(!a)return;
    rpcMap.delete(r.id);
    if(r.ok)a.resolve(r.result);else a.reject(new Error(r.error));
});
/* MOTION */
window.addEventListener('unhandledrejection',e=>{notice(e.reason?.message||String(e.reason));e.preventDefault()});
window.addEventListener('error',e=>{window.lastError=e.message;notice('页面异常 · '+e.message)});
function hideMenu(){$('menu').style.display=$('workMenu').style.display='none'}
function modal(title,body){
    configGlass?.dispose();configGlass=null;
    hideMenu();dismissNotice();html('dialog','<div class="bt"><h2>'+safe(title)+'</h2>'+btn('close','close','关闭')+'</div>'+body);
    $('pop').style.display='flex';$('dialog').scrollTop=0;action('close',closeModal);
}
function closeModal(){
    configGlass?.dispose();configGlass=null;
    $('pop').style.display='none';html('dialog','');
    if(draft){draft=null;$('dialog').classList.remove('config');applyLook(prefs)}
}
action('pop',e=>{if(e.target===$('pop'))closeModal()});
function menu(e,items,commands=[]){
    e.preventDefault();e.stopPropagation();hideMenu();let m=$('menu');
    html('menu',items.map(([name,icon],i)=>'<button class="item" data-act="'+i+'">'+ic(icon)+safe(name)+'</button>').join(''));
    commands.forEach((id,i)=>{
        if(!id)return;
        const key=document.createElement('kbd');
        key.textContent=hint(id)||'未设置';
        m.children[i].append(key)
    });
    m.style.display='block';let z=Number(app.style.zoom)||1;
    m.style.left=clamp(e.clientX/z,4,app.clientWidth-m.offsetWidth-8)+'px';
    m.style.top=clamp(e.clientY/z,4,app.clientHeight-m.offsetHeight-8)+'px';
    revealMenu(m,e.clientX/z,e.clientY/z);
    all('[data-act]').forEach((b,i)=>{
        const sub=items[i][3]
        if(sub){
            b.setAttribute('aria-haspopup','menu')
            b.insertAdjacentHTML('beforeend','<span class="grow"></span>'+ic('next'))
        }
        b.onmouseenter=()=>{if(sub)openWorkMenu(b,sub);else $('workMenu').style.display='none'}
        b.onclick=()=>{if(sub)return openWorkMenu(b,sub);hideMenu();items[i][2]()}
    })
}
document.addEventListener('pointerdown',e=>{if(!e.target.closest('#menu,#workMenu'))hideMenu()});
document.addEventListener('scroll',e=>{if(e.target!==$('menu')&&e.target!==$('workMenu'))hideMenu()},true);
const ending=(t,more='')=>'<div class="end">'+more+'<button class="soft" id="cancel">取消</button><button class="primary" id="accept">'+t+'</button></div>';
function onAccept(fn){
    action('cancel',closeModal);
    action('accept',async e=>{const b=e.currentTarget;b.disabled=true;try{await fn()}finally{b.disabled=false}})
}
function empty(s,icon='folder'){return '<div class="empty">'+ic(icon)+safe(s)+'</div>'}
const fileTime=new Intl.DateTimeFormat('zh-CN',{hour:'2-digit',minute:'2-digit',hour12:false});
const fileOrder=new Intl.Collator('zh-CN',{numeric:true});
function fmtDate(ms,time=true,includeToday=false){
    if(!ms)return '—';let d=new Date(ms),now=new Date(),t=fileTime.format(d);
    if(!includeToday&&d.toDateString()===now.toDateString())return t;
    return (now.getFullYear()===d.getFullYear()?'':d.getFullYear()+'-')+String(d.getMonth()+1).padStart(2,'0')+'-'+String(d.getDate()).padStart(2,'0')+(time?' '+t:'')
}
function bytes(size){let k=0;while(size>=1024&&k<4){size/=1024;k++}return (k?size.toFixed(size>=100?0:1):size)+' '+['B','KB','MB','GB','TB'][k]}
const base=p=>p.split('\\').filter(Boolean).pop()||p, under=(p,r)=>p.toLowerCase()===r.toLowerCase()||p.toLowerCase().startsWith((r.endsWith('\\')?r:r+'\\').toLowerCase());
let prefs,roots,dataDir,current='',root='',historyBack=[],historyNext=[],opened=new Set(),treeCache=new Map(),rows=[],display=[],sel=null,category=0,sortBy='name',reverse=false,problem='',resultText='',busy=false;
const kinds=['全部','文档','视频','图片','资产','Demo','代码','其他'];
const kindView={'文件夹':['folder','#eeb879'],'文档':['file','#80b6ff'],'视频':['video','#f39ad5'],'图片':['image','#66daba'],'资产':['cube','#a998ff'],'Demo':['stack','#efb468'],'代码':['code','#7bdbe4'],'其他':['file','#a4b0c7']};
function snapshot(d){
    prefs=d.state;roots=d.roots;dataDir=d.dataDir;

    $('saveState').textContent='本地保存';
}
async function save(cmd,args){
    const v=await rpc(cmd,args);
    snapshot(v);
    if(cmd==='todo'||cmd==='deleteTodo')drawFeed()
}
function breadParts(p){
    let r=roots.filter(v=>under(p,v.path)).sort((a,b)=>b.path.length-a.path.length)[0]?.path||p;
    let parts=[r];for(let step of p.slice(r.length).split('\\').filter(Boolean)){let pr=parts.at(-1);parts.push(pr+(pr.endsWith('\\')?'':'\\')+step)}
    return parts
}
// Buttons stay in their final positions. Only labels and artwork move, so a
// second click, range selection or drag still hits the expected row.
function revealTreeBranch(node,angle){
    const arrow=node.querySelector('.toggleDir .ico'),opening=node.getAttribute('aria-expanded')==='true';
    if(!arrow)return;
    const stop=opening?'90deg':'0deg',ease='cubic-bezier(.2,.76,.24,1)';
    arrow.animate([{rotate:angle},{rotate:stop}],{duration:155,easing:ease,id:'treeDisclosure'});
    const bounds=$('dirs').getBoundingClientRect();
    if(node.getBoundingClientRect().bottom<bounds.top)return;
    // Bound the work even when a branch contains thousands of entries.
    const visible=[];
    for(let row=node.nextElementSibling;row&&visible.length<24;row=row.nextElementSibling){
        if(row.getBoundingClientRect().top>=bounds.bottom)break;
        visible.push(row)
    }
    for(const [i,row] of visible.entries()){
        const child=opening&&under(row.title,node.title);
        const options={duration:child?175:155,delay:child?Math.min(i,5)*10:0,
            fill:'backwards',easing:ease,id:'treeDisclosure'};
        const start={opacity:child ? .12 : .48,translate:'0 '+(opening?-6:6)+'px'};
        for(const el of row.querySelectorAll(':scope > .ico,:scope > .grow'))
            el.animate([start,{opacity:1,translate:'none'}],options)
    }
}
function drawTree(changedPath=''){
    const path=typeof changedPath==='string'?changedPath:'';
    const selector=path&&'[data-dir][title="'+CSS.escape(path)+'"]';
    const prior=selector&&motionOK()&&!draggedFiles&&!pendingFolder&&$('dirs').querySelector(selector);
    const arrow=prior&&prior.getAttribute('aria-expanded')!==String(opened.has(path))&&prior.querySelector('.toggleDir .ico');
    const angle=arrow&&arrow.getBoundingClientRect().width?getComputedStyle(arrow).rotate:null;
    const editingTree=pendingFolder?.fields[1]===document.activeElement;
    let nodes=[];
    function leaf(f,level){
        const i=nodes.push({f})-1,[icon,color]=fileView(f);
        return '<button class="item treeFile'+(treeSelected(f.path)?' selected':'')+'" data-leaf="'+i+'" title="'+safe(f.path)+
            '" style="padding-left:'+Math.min(105,level*15+24)+'px;--kind:'+color+'">'+fileGlyph(icon)+'<span class="grow cut">'+safe(f.name)+'</span></button>'
    }
    function row(p,label,level,rootItem){
        let i=nodes.length;nodes.push({p,rootItem});let kids=treeCache.get(p);
        return '<button class="item '+(rootItem?'root':'')+(p===current?' on':'')+'" style="padding-left:'+Math.min(84,level*15+3)+'px" title="'+safe(p)+'" data-dir="'+i+'" aria-expanded="'+opened.has(p)+'"><span class="toggleDir" data-toggle="'+i+'">'+(kids?.length===0&&!rootItem?'':ic('next'))+'</span>'+(rootItem?ic('drive'):fileGlyph('folder'))+'<span class="grow cut">'+safe(label)+'</span>'+(rootItem?'<span class="mono">'+(rootItem.available?safe(p.slice(0,2)):'离线')+'</span>':'')+'</button>'+
          (opened.has(p)&&kids?kids.map(x=>x.isDir?row(x.path,x.name,level+1,null):leaf(x,level+1)).join(''):'')
    }
    html('dirs',roots.map(x=>row(x.path,base(x.path),0,x)).join(''));
    treeFiles=new Map(nodes.filter(n=>n.f).map(({f})=>[f.path,f]));
    if(treePicking){pruneSelection(treeFiles);markSelection();folderInfo()}
    for(const b of all('[data-leaf]')){
        const {f}=nodes[b.dataset.leaf];
        b.onclick=e=>{
            if(e.target.closest('input'))return;
            chooseTreeFile(e,f)
        };
        b.ondblclick=e=>activateEntry(e,f);
        b.oncontextmenu=e=>{
            if(!picked.has(f.path))chooseTreeFile({},f);
            menuFor(e,f)
        };
        enableFileDrag(b,f)
    }
    for(const b of all('[data-dir]')){
        const f=folderEntry(b.title);
        if(!protectedDir(f))enableFileDrag(b,f)
    }
    wire('dir',i=>{selectFolder(nodes[i].p);if(sides[0].overlay||!$('details').hidden)openLibrary()});
    wire('toggle',(i,b,e)=>{e.stopPropagation();const p=nodes[i].p;return changeTree(opened.has(p)?'collapse':'expand',p)});
    all('[data-dir]').forEach(b=>b.oncontextmenu=e=>{
        let {p,rootItem}=nodes[b.dataset.dir], items=[['打开目录','folder',()=>shell(p,true)],['复制路径','copy',()=>copyPath(p)],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]];
        items.push(pasteItem(p),['新建文件夹','newdir',()=>inlineCreate('',p)],['新建文本文件','file',()=>inlineCreate('.txt',p)],['速记','pencil',()=>inlineCreate('.md',p)]);
        items.splice(1,0,workMenu([p]));
        if(!rootItem)items.push(...folderDeleteItems(p));
        if(rootItem&&!rootItem.default)items.push(['移除快捷入口','offpin',()=>removeRoot(p)]);
        menu(e,items)
    });
    mountFolderDraft(true,editingTree);
    drawPlaces();
    if(selector){
        const node=$('dirs').querySelector(selector);
        if(node&&angle)revealTreeBranch(node,angle);
        return node
    }
}
let treeRevision=0,treeExpanding=false;
function stopTreeExpansion(){
    treeRevision++;
    treeExpanding=false;
}
function folderKeyAction(mode,items,e){
    const focused=e.target.closest('[data-dir]');
    if(!focused&&items.length&&!(items.length===1&&items[0].isDir&&!items[0].link))return;
    return changeTree(mode,focused?.title||items[0]?.path||current,!!focused);
}
async function changeTree(mode,path,restoreFocus=false){
    stopTreeExpansion();
    const revision=treeRevision;
    if($('library').hidden)$('libraryToggle').click();
    function render(){
        const node=drawTree(path);
        if(restoreFocus)node?.focus({preventScroll:true});
        node?.scrollIntoView({block:'nearest'});
    }
    if(mode==='collapseAll'){
        opened.clear();drawTree();$('dirs').scrollTop=0;return;
    }
    if(!path)return;
    if(mode==='collapse'){
        opened.delete(path);render();return;
    }
    const recursive=mode==='expandAll';
    treeExpanding=recursive;
    let partial=false,lastPaint=performance.now();
    try{
        for(const parent of breadParts(path).slice(0,-1)){
            if(!treeCache.has(parent))await expand(parent);
            if(revision!==treeRevision)return;
            opened.add(parent);
        }
        const queue=[path];
        for(let i=0;i<queue.length;i++){
            const dir=queue[i];
            try{
                const result=await expand(dir);
                if(revision!==treeRevision)return;
                if(!recursive)break;
                partial ||= result.limited||result.skipped>0;
                for(const f of treeCache.get(dir))if(f.isDir)queue.push(f.path);
            }catch(error){
                if(!i)throw error;
                partial=true;
            }
            if(revision!==treeRevision)return;
            if(i===0||performance.now()-lastPaint>600){
                if(!i)render();else drawTree();
                lastPaint=performance.now();
                notice('正在展开目录 · '+(i+1)+' 个 · '+hint('escape')+' 停止');
            }
        }
        if(recursive){
            drawTree();
            notice(partial?'部分内容不可用或超出列表上限，已展开可读取的目录':'已展开当前目录及子目录');
        }else render();
    }catch(error){
        if(revision===treeRevision)notice(error.message);
    }finally{
        if(revision===treeRevision)treeExpanding=false;
    }
}
async function expand(p){
    const revision=treeRevision;
    const d=await rpc('tree',{path:p});
    if(revision===treeRevision){treeCache.set(p,d.files.filter(f=>!f.link));opened.add(p)}
    return d;
}
function drawPlaces(){
    drawRecents();
    function places(id,arr,hint,icon){
        html(id,arr.map((p,i)=>'<button class="item" title="'+safe(p)+'" data-place="'+i+'">'+ic(icon)+'<span class="grow cut">'+safe(base(p))+'</span></button>').join('')||'<p class="dim small" style="padding:12px 2px">'+hint+'</p>');
        all('#'+id+' [data-place]').forEach(b=>{
            let p=arr[b.dataset.place];
            b.onclick=()=>openPlace(p);
            b.oncontextmenu=e=>menu(e,[workMenu([p]),['在资源管理器中显示','folder',()=>shell(p,true)],['复制路径','copy',()=>copyPath(p)],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]])
        })
    }
    $('pinNumber').textContent=prefs.pins.length;
    $('pinFolder').classList.toggle('fav',prefs.pins.includes(current));
    places('pins',prefs.pins,'点击星标收藏常用路径','fav');paintWorkDots();
}
async function pin(path){if(!path)return;await save('pin',{path});drawPlaces();notice(prefs.pins.includes(path)?'已收藏':'已取消收藏')}
async function removeRoot(p){
    if(dirtyPath(p))return notice('请先保存此目录内的草稿');
    modal('移除快捷入口','<p>只移除工作台入口和对应收藏，磁盘上的文件保持原样。</p><div class="box">'+safe(p)+'</div>'+ending('移除入口'));
    onAccept(async()=>{await save('removeRoot',{path:p});if(!roots.some(r=>under(previousFile,r.path)))previousFile='';if(!roots.some(r=>under(active,r.path)))active='';if(!roots.some(r=>under(partner,r.path)))partner='';paint();closeModal();opened.delete(p);historyBack=[];historyNext=[];await visit(prefs.last,false)})
}
async function addDirectories(cmd='addRoot',path='',files=null){
    if(mutating||busy)return notice('请等待当前操作完成')
    const result=await rpc(cmd,{path},files)
    if(!result)return
    snapshot(result.snapshot);choosePlace(0);await visit(result.path)
    all('#dirs .root').find(b=>b.title===result.path)?.scrollIntoView({block:'nearest'})
    notice(result.added?'已添加 '+result.added+' 个工作目录':'已打开现有工作目录')
}
action('addRoot',()=>addDirectories())
$('dirs').oncontextmenu=e=>menu(e,[['添加文件夹','plus',()=>addDirectories()],['粘贴文件夹路径','folder',()=>addressBar(true)]])
$('addRoot').oncontextmenu=$('dirs').oncontextmenu
function droppingFolders(e){
    return !draggedFiles&&(e.target.closest('#addRoot')||e.target.closest('#library')&&
        Array.from(e.dataTransfer.items).some(item=>item.webkitGetAsEntry?.()?.isDirectory))
}
function header(){
    let parts=breadParts(current);root=parts[0];
    $('folder').textContent=base(current);$('loc').textContent=current;$('loc').title=current;
    html('crumb',parts.map((p,i)=>'<button title="'+safe(p)+'" data-trail="'+i+'"><span class="cut">'+safe(base(p))+'</span></button>').join(ic('next')));
    $('crumb').scrollLeft=$('crumb').scrollWidth;wire('trail',i=>visit(parts[i]));$('up').disabled=parts.length<2;
    $('back').disabled=!historyBack.length;$('forward').disabled=!historyNext.length;
    $('pinFolder').classList.toggle('fav',prefs.pins.includes(current))
}
// Rebuilding the tree removes the clicked button and returns focus to the body.
let selectedFolder='';
function clearFolderSelection(){selectedFolder=''}
document.addEventListener('pointerdown',e=>{if(!e.target.closest('#menu'))clearFolderSelection()},true);

function selectFolder(path){
    document.activeElement?.blur();
    const pending=visit(path);
    all('[data-leaf].selected').forEach(b=>b.classList.remove('selected'));
    selectedFolder=path;
    return pending
}
async function visit(p,remember=true,resetView=false,direction=0){
    stopTreeExpansion();
    closeFolderDraft();clearFolderSelection();
    if(!p)return;
    if(!ready||!current||current===p||resetView)direction=0;
    else if(!direction)direction=under(current,p)?-1:1;
    stopFolderArrival();
    if(remember&&current&&current!==p){historyBack.push(current);historyNext=[]}
    rememberView();
    const saved=resetView||(remember&&p!==current)?null:views.get(p);
    clearTimeout(refreshTimer);
    current=p;sel=null;rows=[];problem='';resetSelection();
    category=saved?.category||0;sortBy=saved?.sortBy||'name';reverse=!!saved?.reverse;
    $('q').value=saved?.q||'';$('recursive').checked=!!saved?.deep;clearTimeout(findTimer);
    loadingFolder=true;
    folderView();
    display=[];
    thumbObserver.disconnect();
    html('filebox',empty('正在读取目录…'));
    $('filebox').firstElementChild.classList.add('folderLoading');
    header();
    let pending=query(true,saved?.path,true,direction);
    const stamp=listing;
    // A refresh may supersede this request while rows are still empty. Keep callers
    // such as tree preview waiting for the replacement, unless we navigated away.
    while(true){
        await pending;
        if(current!==p||!loadingFolder||pending===latestListing)break;
        pending=latestListing;
    }
    if(stamp===listing&&current===p&&saved&&!active&&!treePicking){
        if(sel)picked.add(sel.path);
        markSelection();folderInfo();$('filebox').scrollTop=saved.scroll;
    }
}
let loadingFolder=false,latestListing,folderArrival;
function stopFolderArrival(){folderArrival?.cancel();folderArrival=null}
window.addEventListener('motionchange',()=>{
    stopFolderArrival();
    for(const a of $('dirs').getAnimations({subtree:true}))if(a.id==='treeDisclosure')a.cancel()
});
for(const type of ['pointerdown','keydown','dragstart'])$('filebox').addEventListener(type,stopFolderArrival,true);
function query(...args){
    latestListing=loadListing(...args);
    return latestListing;
}
async function loadListing(updateTree=false,choose=null,reveal=true,direction=0){
    const oldTop=$('filebox').scrollTop,stamp=++listing,p=current,q=$('q').value.trim();
    const missing=[],revision=treeRevision;
    $('activity').textContent='正在读取目录…';
    try {
        let list=await rpc('list',{path:p,q,deep:$('recursive').checked});if(stamp!==listing)return;
        current=list.path;rows=list.files;problem='';sel=rows.find(v=>v.path===(choose||sel?.path))||null;
        resultText=rows.length+' 个项目'+(list.limited?' · 已达单次搜索上限，请缩小范围':'')+(list.skipped?' · 跳过 '+list.skipped+' 项':'');
        $('activity').textContent=resultText;
        if(updateTree&&!q&&revision===treeRevision){
            for(let r of roots)if(under(current,r.path))r.available=true;
            treeCache.set(current,rows.filter(f=>!f.link));
            if(reveal){
                opened.add(current);
                for(const part of breadParts(current).slice(0,-1)){
                    opened.add(part);
                    if(!treeCache.has(part))missing.push(part);
                }
            }
        }
    }catch(e){if(stamp!==listing)return;problem=e.message;rows=[];sel=null;for(let r of roots)if(r.path===current)r.available=false;$('activity').textContent='目录不可用'}
    if(stamp!==listing)return;
    loadingFolder=false;
    header();
    if(!missing.length)drawTree(direction?current:'');
    renderFiles();$('filebox').scrollTop=updateTree&&!pendingFolder?oldTop:0;
    if(direction&&motionOK()&&!active&&!draggedFiles&&!pendingFolder&&!problem&&page===0){
        const box=$('filebox');
        folderArrival=box.animate([{opacity:.46,translate:direction*9+'px 0'},{opacity:1,translate:'none'}],
            {duration:175,easing:'cubic-bezier(.2,.76,.24,1)',id:'folderArrival'});
        folderArrival.onfinish=e=>{if(folderArrival===e.target)folderArrival=null}
    }
    if(!missing.length)return;
    // Ancestors are optional. A slow or inaccessible parent must not block the file view.
    for(const part of missing){
        if(stamp!==listing)return;
        if(treeCache.has(part))continue;
        try{
            const d=await rpc('tree',{path:part});
            if(stamp!==listing)return;
            if(!treeCache.has(part))treeCache.set(part,d.files.filter(f=>!f.link));
        }catch{break}
    }
    if(stamp===listing)drawTree(direction?current:'');
}
function travel(from,to){if(!from.length)return;to.push(current);visit(from.pop(),false,false,from===historyBack?-1:1)}
action('back',()=>travel(historyBack,historyNext));action('forward',()=>travel(historyNext,historyBack));
action('up',()=>{const p=breadParts(current).at(-2);if(p){historyBack.push(current);historyNext=[];visit(p,false)}});action('refresh',async()=>{treeCache.clear();await query(true);for(let r of roots)if(opened.has(r.path)&&!treeCache.has(r.path))await expand(r.path).catch(()=>{});drawTree()});
$('q').oninput=()=>{clearTimeout(findTimer);findTimer=setTimeout(()=>query(),260)};$('recursive').onchange=()=>query();
action('pinFolder',()=>pin(current));
async function shell(p,reveal=false){let v=await rpc(reveal?'explorer':'open',{path:p});snapshot(v.snapshot);drawPlaces();if(v.reveal&&!reveal)notice('此类型已在资源管理器中定位') }
action('explore',()=>shell(current,true));
async function copyPath(p){await rpc('copyPath',{path:p});notice('已复制路径')}
async function openPlace(p){
    const r=await rpc('classify',{path:p});await show(0,true);
    if(r){choosePlace(0);await visit(p);openLibrary();return}
    await locate(p)
}
const openExtensions=new Set();
function openEntry(f){
    if(f.link)return notice('链接请从资源管理器打开');
    return f.isDir?selectFolder(f.path):shell(f.path)
}
function activateEntry(e,f){
    if(e.button!==0||e.ctrlKey||e.shiftKey||e.altKey||e.metaKey||e.target.closest('input'))return;
    if(!f.isDir&&prefs.previewOnDoubleClick)return enterFile(f);
    return openEntry(f)
}
function menuFor(e,f){
    const p=f.path;
    if(picked.has(p)&&picked.size>1)return selectionMenu(e);
    const actions=[],commands=[];
    if(f.isDir)actions.push(['进入文件夹','go',()=>openEntry(f)]);
    else if(!f.link){
        actions.push([p===active?'关闭预览':'快速预览','eye',()=>quickPreview([f])]);
        commands.push('space');
        if(openExtensions.has('.'+iconExtension(f)))actions.push(['用默认应用打开','external',()=>openEntry(f)]);
        // For restricted types Enter points to the Explorer action immediately below.
        commands.push('enter')
    }
    actions.push(['在资源管理器中显示','folder',()=>shell(p,true)],['复制完整路径','copy',()=>copyPath(p)]);
    if(!f.link)actions.push(workMenu([p]));
    actions.push([prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]);
    if(!f.link){
        if(f.isDir)actions.push(pasteItem(p),...folderDeleteItems(p));
        else actions.push(['复制文件','copy',()=>copyFile(p)],['剪切文件','copy',()=>cutItems([f])],['重命名文件','pencil',()=>renameInline(f)],['删除文件','trash',()=>deleteFile(f)])
    }
    menu(e,actions,commands)
}
/* BOARD */
function renderFiles(){
    html('kinds',kinds.map(k=>'<option>'+k+'</option>').join(''));$('kinds').selectedIndex=category;
    display=rows.filter(f=>(!active||!f.isDir||f.link||$('q').value.trim()||!treeCache.has(current))&&(category===0||f.kind===kinds[category])).sort((a,b)=>{
        if(a.isDir!==b.isDir)return a.isDir?-1:1;
        let v=typeof a[sortBy]==='string'?fileOrder.compare(a[sortBy],b[sortBy]):a[sortBy]-b[sortBy];
        return v*(reverse?-1:1)
    });
    drawFiles();if(!active)folderInfo()
}
function inlineCreate(suffix='',path=current){
    if(!path)return notice('请先选择目录');
    if(path!==current)return visit(path).then(()=>{if(current===path)inlineCreate(suffix)});
    if(!suffix)return startFolderDraft(path);
    if(pendingFolder){pendingFolder.editor.focus();return}
    choosePlace(0);
    opened.add(path);drawTree();
    const parent=all('#dirs .item.on')[0];
    if(!parent)return notice('请刷新后重新选择父目录');
    const row=document.createElement('div');
    row.id='newRow';
    row.style.paddingLeft=Math.min(60,parseFloat(parent.style.paddingLeft)+16)+'px';
    row.innerHTML='<div class="row">'+ic('file')+'<input id="newName" class="inp" maxlength="200" aria-label="新建名称"><span></span></div><small role="status">Enter 创建 · Esc 取消</small>';
    parent.after(row);
    const field=$('newName'),hint=row.lastChild;
    row.querySelector('span:last-child').textContent=suffix;
    field.value=suffix==='.md'?'速记':'新建文本';
    field.focus();field.select();row.scrollIntoView({block:'nearest'});
    field.oninput=()=>{hint.className='';hint.textContent='Enter 创建 · Esc 取消'};
    field.onkeydown=async e=>{
        e.stopPropagation();
        if(e.isComposing||e.keyCode===229||field.readOnly)return;
        if(e.key==='Escape'){e.preventDefault();row.remove();parent.focus();return}
        if(e.key!=='Enter')return;
        e.preventDefault();field.readOnly=true;
        let p;
        try{
            const name=field.value.toLowerCase().endsWith(suffix)?field.value.slice(0,-suffix.length):field.value;
            p=await rpc('newDir',{path,name,suffix})
        }catch(err){
            field.readOnly=false;hint.textContent=err.message;hint.className='error';field.focus();row.scrollIntoView({block:'nearest'});return
        }
        row.remove();
        if(current!==path)return;
        $('q').value='';category=0;await query(true,p);
        if(current!==path)return;
        preview(p,suffix==='.md')
    }
}
action('mkdir',()=>inlineCreate());
action('quickNote',()=>inlineCreate('.md'));
$('mkdir').oncontextmenu=e=>menu(e,[['新建文件夹','newdir',()=>inlineCreate()],['新建文本文件','file',()=>inlineCreate('.txt')],['速记','pencil',()=>inlineCreate('.md')]]);
async function copyFile(path){
    cutBuffer=[];await rpc('copyFile',{path});notice('已复制文件，可在目标文件夹按 Ctrl+V')
}
function folderDeleteItems(path){
    if(roots.some(r=>under(r.path,path)))return [];
    return [['重命名文件夹','pencil',()=>renameInline(folderEntry(path))],['删除文件夹','trash',()=>deleteFile({path,name:base(path),isDir:true})]]
}
function deleteFile(f){removeItems([f])}
const pasteItem=path=>['粘贴文件','copy',()=>pasteHere(path)];
$('filebox').oncontextmenu=e=>menu(e,[['新建文件夹','newdir',()=>inlineCreate()],['速记','pencil',()=>inlineCreate('.md')],['新建文本文件','file',()=>inlineCreate('.txt')],pasteItem(current),['全选','check',selectAllFiles],['刷新','reset',()=>query(true)]]);
action('addFiles',()=>addFiles('import',current));
async function addFiles(cmd,path,files=null,source=''){
   if(busy||mutating)return notice('请等待当前操作完成');
   let b=$('addFiles');b.disabled=true;busy=true;let old=b.innerHTML;b.textContent='正在添加…';
   try{let r=await rpc(cmd,{path,source},files);if(!r)return;
       if(r.done.length&&current===path){$('q').value='';category=0;await query(true)}
       else if(r.done.length){
           if(opened.has(path)){await expand(path);drawTree()}
           if($('q').value&&under(path,current))await query()
       }
       if(r.issues.length)modal('已复制 '+r.done.length+' 个文件','<p>'+safe(r.issues.join('\n'))+'</p>');else notice('已复制 '+r.done.length+' 个文件到 '+path)
   }finally{busy=false;b.innerHTML=old;b.disabled=false}
}
const day=()=>{let t=new Date();return [t.getFullYear(),String(t.getMonth()+1).padStart(2,'0'),String(t.getDate()).padStart(2,'0')].join('-')};
$('jobsView').onchange=drawJobs;
function dueField(){
    return `<div class="form" id="dueField">
        <label for="due">截止日期<span>可选</span></label>
        <div class="inp dueEntry">
            <input id="due" placeholder="请选择截止日期" autocomplete="off" maxlength="16" aria-describedby="dueError" aria-keyshortcuts="ArrowDown">
            <button id="dueToggle" aria-label="截止日期日历" title="选择日期（↓）" aria-controls="duePanel" aria-expanded="false">${ic('calendar')}</button>
        </div>
        <div id="dueError" class="danger" role="alert" hidden>请输入有效日期，例如 2026-12-21</div>
        <div id="duePanel" hidden role="group" aria-label="日期选择">
            <div class="month"><button id="duePrev" aria-label="上个月">${ic('prev')}</button>
            <strong id="dueMonth" aria-live="polite"></strong><button id="dueNext" aria-label="下个月">${ic('next')}</button></div>
            <div class="week">${[...'一二三四五六日'].map(s=>'<span>'+s+'</span>').join('')}</div>
            <div id="dueDays"></div>
            <div class="shortcuts"><button id="dueClear">清空</button><button id="dueToday">今天</button></div>
        </div></div>`
}

function bindDue(initial){
    const input=$('due'),panel=$('duePanel'),toggle=$('dueToggle'),days=$('dueDays');
    // Keep civil dates as strings. UTC is used only for Gregorian calendar arithmetic.
    const date=(y,m,d)=>{
        const value=new Date(0);
        value.setUTCFullYear(y,m-1,d);
        return value
    };
    const parts=d=>[d.getUTCFullYear(),d.getUTCMonth()+1,d.getUTCDate()];
    const iso=(y,m,d)=>[String(y).padStart(4,'0'),String(m).padStart(2,'0'),String(d).padStart(2,'0')].join('-');
    function read(){
        const raw=input.value.trim();
        if(!raw)return '';
        const normalized=raw.replace(/^(\d{4})年(\d{1,2})月(\d{1,2})日?$/,'$1-$2-$3');
        const match=/^(\d{4})([-/.])(\d{1,2})\2(\d{1,2})$/.exec(normalized);
        if(!match)return null;
        const [y,,m,d]=match.slice(1).map(Number);
        return y && iso(...parts(date(y,m,d)))===iso(y,m,d)?iso(y,m,d):null
    }
    function display(value){
        input.setAttribute('aria-invalid',String(value===null));
        $('dueError').hidden=value!==null;
        if(value!==null)input.value=value?value.replace(/^(\d+)-0?(\d+)-0?(\d+)$/,'$1年$2月$3日'):''
    }
    let cursor;
    function render(focus){
        const [y,m,d]=parts(cursor),selected=read(),today=day();
        $('dueMonth').textContent=y+'年'+m+'月';
        $('duePrev').disabled=y===1&&m===1;
        $('dueNext').disabled=y===9999&&m===12;
        const offset=(date(y,m,1).getUTCDay()+6)%7;
        days.replaceChildren();
        const count=date(y,m+1,0).getUTCDate();
        for(let n=1;n<=count;n++){
            const value=iso(y,m,n),b=document.createElement('button');
            b.textContent=n;
            if(n===1)b.style.gridColumnStart=offset+1;
            b.tabIndex=n===d?0:-1;
            b.setAttribute('aria-label',y+'年'+m+'月'+n+'日');
            b.setAttribute('aria-pressed',String(value===selected));
            if(value===today)b.setAttribute('aria-current','date');
            b.onclick=()=>choose(value);
            days.append(b)
        }
        if(focus)days.children[d-1].focus()
    }
    function showPanel(open){
        panel.hidden=!open;
        toggle.setAttribute('aria-expanded',String(open));
        if(open){
            display(read());
            cursor=date(...(read()||day()).split('-').map(Number));
            render(true);
            panel.scrollIntoView({block:'nearest'})
        }else input.focus()
    }
    function choose(value){display(value);showPanel(false)}
    function move(months,delta=0,focus=false){
        const [y,m,d]=parts(cursor);
        const next=date(y,m+months,Math.min(d,date(y,m+months+1,0).getUTCDate())+delta);
        if(next.getUTCFullYear()<1||next.getUTCFullYear()>9999)return;
        cursor=next;
        render(focus)
    }
    display(initial);
    input.onblur=()=>display(read());
    input.oninput=()=>{
        $('dueError').hidden=true;
        input.removeAttribute('aria-invalid');
        if(!panel.hidden)render(false)
    };
    action('dueToggle',()=>showPanel(panel.hidden));
    action('duePrev',()=>move(-1));
    action('dueNext',()=>move(1));
    action('dueToday',()=>choose(day()));
    action('dueClear',()=>choose(''));
    $('dueField').onkeydown=e=>{
        if(e.isComposing)return;
        const steps={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7};
        if(e.key==='Escape'&&!panel.hidden)showPanel(false);
        else if(e.target===input&&e.key==='ArrowDown')showPanel(true);
        else if(e.target===input&&e.key==='Enter'){
            const value=read();
            display(value);
            if(value!==null)showPanel(false)
        }else if(days.contains(e.target)&&Object.hasOwn(steps,e.key))move(0,steps[e.key],true);
        else if(days.contains(e.target)&&['PageUp','PageDown'].includes(e.key))move(e.key==='PageUp'?-1:1,0,true);
        else return;
        e.preventDefault();e.stopPropagation()
    };
    return ()=>{const value=read();if(value===null){display(value);input.focus()}return value}
}
function todoDlg(t={}){
    const paths=workPaths(t),matches=prefs.workTasks.filter(w=>paths.length&&paths.every(p=>linkedTo(w,p)))
    const parent=t.taskId??(!t.id&&matches.length===1?matches[0].id:'')
    const taskField='<label class="form">所属工作任务<select class="inp" id="todoParent"><option value="">独立待办</option>'+
        prefs.workTasks.map(w=>'<option value="'+safe(w.id)+'">'+safe(w.title)+' · '+safe(taskStatus(w))+'</option>').join('')+
        '</select></label><div id="workPaths"></div>'

    modal(t.id?'编辑待办':'新建待办','<label class="form">事项<textarea rows="3" class="inp" id="todoTitle" maxlength="300"></textarea></label>'+dueField()+'<label class="row"><input type="checkbox" id="high">标为重要</label>'+taskField+(t.source?'<p class="small">来自协作通知，仅在本机保存。</p>':'')+ending('保存',t.id?'<button class="danger" id="delete">删除待办</button><div class="grow"></div>':''));
    $('todoTitle').value=t.title||'';$('todoTitle').focus();const readDue=bindDue(t.due||'');$('high').checked=!!t.important;
    $('todoParent').value=parent
    const links=pathEditor(paths)
    if(t.id)action('delete',()=>{modal('删除个人待办','<p>'+safe(t.title)+'</p><p class="dim small">不会删除关联文件，也不会修改 Orca 事项。</p>'+ending('确认删除'));onAccept(async()=>{await save('deleteTodo',{id:t.id});closeModal();drawJobs()})});
    onAccept(async()=>{const due=readDue();if(due===null)return;await save('todo',{...t,paths:links,taskId:$('todoParent').value,title:$('todoTitle').value,due,important:$('high').checked});closeModal();$('jobsView').selectedIndex=0;drawJobs();notice('待办已保存')})
}
action('jobNew',()=>todoDlg());
async function quickSave(){let v=$('quick').value.trim();if(!v||$('quickSave').disabled)return;$('quickSave').disabled=true;try{await save('todo',{title:v});if($('quick').value.trim()===v)$('quick').value='';$('jobsView').selectedIndex=0;drawJobs();$('joblist').scrollTop=0}finally{$('quickSave').disabled=false}}
action('quickSave',quickSave);$('quick').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)quickSave()};
let feed={items:[],errors:[],time:0},syncing=false,box=0,channel=0,selectedMail='';
const boxes=[['全部','inbox'],['未读','unread'],['待处理','flag'],['进行中','pulse'],['即将进行','clock'],['等待中','pause'],['新回复','bell'],['已完成','check'],['收藏','star'],['待验收','target'],['已验收','ok'],['已归档','stack']];
let channels=[['全部来源']];
const drafts=new Map(),sendingTo=new Set(),sentNotes=new Map();
function agentType(n){return !n.who||n.who==='Orca'?'未知':n.who}
function threadKey(n){return n.session?'session:'+n.session:n.chat?'chat:'+n.chat:'notice:'+n.id}
function taskLabel(n){return n.title?.replace(/^#\d+\s+/,'').trim()||''}
function threadView(n){
    const title=taskLabel(n),key=threadKey(n);
    // Only group explicit project prefixes visually. Never use labels for routing.
    const category=title.match(/^([^｜|]{2,40})[｜|]/)?.[1]?.trim();
    const related=category?feed.items.filter(m=>projectKey(m)===projectKey(n)&&taskLabel(m).split(/[｜|]/)[0].trim()===category&&taskLabel(m)!==title&&threadKey(m)!==key):[];
    const others=[...new Map(related.map(m=>[threadKey(m),m])).values()];
    const relatedView=others.length?`<details><summary>同项目 · ${safe(category)} · ${others.length} 个相关线程</summary>${others.map(m=>`<button class="thread" data-thread="${feed.items.indexOf(m)}">${safe(m.bot)} · ${safe(m.title)} · ${safe((m.session||m.chat||m.id).slice(0,8))}</button>`).join('')}</details>`:'';
    const group=feed.items.filter(m=>threadKey(m)===key||(title&&taskLabel(m)===title)).sort((a,b)=>a.time-b.time);
    const threads=new Map(group.map(m=>[threadKey(m),m]));
    const links=[...threads.values()].map(m=>`<button class="thread ${threadKey(m)===key?'on':''}" data-thread="${feed.items.indexOf(m)}">${safe(m.bot)} · ${safe(agentType(m))} · ${safe((m.session||m.chat||m.id).slice(0,8))}　${safe(m.title)}</button>`);
    const entries=group.filter(m=>threadKey(m)===key).map(m=>`<div class="entry ${m===n?'current':''}"><div class="byline">${safe(fmtDate(m.time))} · ${safe(m.status)} · ${safe(m.title)}</div><div class="body rich">${richText(m.body||'仅提供状态')}</div></div>`);
    const variants=links.length>1?`<details><summary>同名任务 · ${links.length} 个独立会话</summary>${links.join('')}</details>`:'';
    return relatedView+variants+(n.session?`<details id="notificationLog" open><summary>通知记录 · ${entries.length}</summary>${entries.join('')}</details><div id="messages">正在加载近期对话…</div>`:entries.join(''));
}
function composer(n,linked){
    const taskLabel=linked?'查看关联待办':'转为待办';
    const tools=`<button class="i" id="toJob" title="${taskLabel}" aria-label="${taskLabel}">${ic(linked?'check':'taskAdd')}</button>
        ${n.chat?'<button class="i" id="openChat" title="在 Orca 中打开" aria-label="在 Orca 中打开">'+ic('external')+'</button>':''}`;
    if(!n.session)return `<div class="compose"><div class="row replyTools">
        <small class="grow">无法核实原会话或此来源不支持回复，发送已停用。</small>${tools}</div></div>`;
    return `<div class="compose"><div class="byline">回复至 <span title="${safe(n.session)}">${safe(projectName(n))} · ${safe(agentType(n))}</span></div>
        <div class="replyBox">
            <textarea id="reply" rows="2" maxlength="4000" aria-label="回复内容" placeholder="输入回复，${safe(hint('reply'))} 确认发送"></textarea>
            <div class="row replyTools"><button id="attach" class="i" title="引用本机文件路径 · 支持拖入文件、粘贴截图">${ic('link')}</button><button id="quickCmd">快捷指令</button><label title="立即向正在运行的会话补充指令"><input type="checkbox" id="steer">即时</label><span class="grow"></span>${tools}<button class="primary" id="send">发送</button></div>
        </div>
        <small id="receipt" role="status">${safe(sentNotes.get(n.session)||'草稿仅在当前窗口保留')}</small></div>`;
}
function bindThread(n){
    wire('thread',i=>{
        const m=feed.items[i];
        projectFilter='';box=channel=0;$('mailQuery').value='';selectedMail=m.id;drawFeed();($('conversation')||$('reader')).scrollTop=0;
    });
    if(!n.session)return;
    const sid=n.session,id=n.id,field=$('reply'),send=$('send');
    setupReply(n,field);loadConversation(n);

    field.value=drafts.get(sid)||'';
    function update(){
        if(!proportions.replySplit){
            $('reader').style.setProperty('--composeHeight','164px');
            if(field.value)$('reader').style.setProperty('--composeHeight',Math.min(280,164+Math.max(0,field.scrollHeight-field.clientHeight))+'px')
        }
        field.disabled=sendingTo.has(sid);send.disabled=field.disabled||!field.value.trim()}
    field.oninput=()=>{drafts.set(sid,field.value);update()};update();
    send.onclick=async()=>{
        const text=field.value.trim(),steer=$('steer').checked;
        if(!text||sendingTo.has(sid))return;
        sendingTo.add(sid);update();
        try{
            if(await rpc('send',{id,sid,text,steer})){
                steering.delete(sid);drafts.delete(sid);sentNotes.set(sid,'Orca 已接收 · 等待回复');
            }
        }catch(err){sentNotes.set(sid,err.message);notice(err.message)}
        finally{
            sendingTo.delete(sid);
            const current=feed.items.find(m=>m.id===selectedMail);
            if(current?.session===sid)readMail(current);
        }
    };
}
/* INBOX */
function mailOrigin(n){
    return '<b class="cut">'+safe(projectName(n))+'</b><span class="dim">'+safe(agentType(n))+'</span>';
}
function stateLabel(n){
    const status=statusOf(n);
    const flag=({'待验收':'gold','已验收':'green','待处理':'gold','进行中':'p','已完成':'green','新回复':'green'})[status]||'dim';
    return '<span class="chip" style="--flag:var(--'+flag+')">'+safe(status)+'</span>';
}
function readMail(n){
    $('reader').dataset.notice=n?.id||'';
    if(!n){
        html('reader',empty(feed.items.length?'选择其他分类或调整搜索条件':'暂时没有可阅读的消息','inbox'));
        return;
    }
    const read=groupOf(n).every(m=>prefs.seen.includes(m.id)),linked=prefs.todos.find(t=>!t.done&&groupOf(n).some(m=>m.id===t.source));
    const title=sessionTitle(n);
    html('reader',`<div class="conversationHead"><div class="sender row">${mailOrigin(n)}${stateLabel(n)}<span class="grow"></span>
        <button id="read" class="soft">${ic('unread')}${read?'设为未读':'标为已读'}</button></div>
        <h1 title="${safe(n.title)}">${safe(title)}</h1>${reviewBar(n)}<details id="deliveries" hidden></details></div><div id="conversation">
        ${threadView(n)}</div>
        ${n.session?'<div class="split horizontal" id="replySplit"></div>':''}
        ${composer(n,linked)}`);
    if(n.session)bindSplit('replySplit','reader',()=>document.querySelector('#reader .compose'),'对话与回复',true,true);
    wire('review',i=>threadActions(n)[i][2]());deliveries();bindThread(n);
    if(n.chat)action('openChat',()=>rpc('chat',{id:n.id}));
    action('read',async e=>{
        clearTimeout(autoReadTimer);
        const btn=e.currentTarget;btn.disabled=true;
        try {await save('seen',{ids:groupOf(n).map(m=>m.id),read:!read});drawFeed()}
        finally{btn.disabled=false}
    });
    action('toJob',()=>todoDlg(linked||{title:title.slice(0,300),important:n.status==='待处理',source:n.id}));
}
function filterPopup(open){
    $('filterPopup').hidden=!open;
    $('filterMail').setAttribute('aria-expanded',String(open));
    if(open){
        const el=$('filterPopup');
        revealMenu(el,el.offsetLeft+el.offsetWidth-18,el.offsetTop)
    }
}
action('filterMail',()=>filterPopup($('filterPopup').hidden));
action('finishFilters',()=>filterPopup(false));
action('clearFilters',()=>{projectFilter='';box=channel=0;drawFeed(true)});
document.addEventListener('pointerdown',e=>{
    if(!$('filterPopup').hidden&&!e.target.closest('#filterPopup,#filterMail'))filterPopup(false)
});
function drawFeed(reset=false,keepReader=false){
    updateLinks();paintWorkDots();
    if($('replySplit')?.classList.contains('drag')){
        $('replySplit').addEventListener('lostpointercapture',()=>drawFeed(reset),{once:true});
        return
    }
    const previousType=channels[channel]?.[0];
    channels=[['全部来源'],...[...new Set(feed.items.map(agentType))].map(t=>[t])];
    channel=Math.max(0,channels.findIndex(([t])=>t===previousType));
    clearTimeout(autoReadTimer);
    const {rows,counts,sources,options,unread,pending}=getMailView();
    $('overview').title='跨项目任务总览 · 最近同步 '+fmtDate(feed.time);
    drawNavigation(options,counts,sources);
    $('inboxCount').textContent=pending>99?'99+':String(pending);
    $('inboxCount').hidden=!pending;
    $('p3').dataset.pending=pending+' 个会话待处理';
    const rail=(id,items,selected,amounts,choose)=>{
        html(id,items.map(([label,icon],i)=>`<button class="filter ${i===selected?'on':''}" data-${id}="${i}" aria-pressed="${i===selected}">${safe(label)}<b>${amounts[i]}</b></button>`).join(''));
        wire(id,i=>{choose(i);drawFeed(true)});
    };
    rail('boxes',boxes.slice(0,3),box,counts,i=>box=i);
    const filterOptions=(items,amounts,start)=>items.slice(start).map(([label],i)=>'<option value="'+(i+start)+'">'+safe(label)+' · '+amounts[i+start]+'</option>').join('');
    html('channels',filterOptions(channels,sources,0));$('channels').value=channel;
    $('channels').onchange=e=>{channel=Number(e.target.value);drawFeed(true)};
    html('moreStates',filterOptions(boxes,counts,0));
    $('moreStates').value=box;
    $('moreStates').classList.toggle('on',box>=3);
    $('moreStates').onchange=e=>{box=Number(e.target.value);drawFeed(true)};
    $('appliedFilters').hidden=box<3&&!channel&&!projectFilter;
    html('appliedFilters',[[box>=3?boxes[box][0]:'',0],[channel?channels[channel][0]:'',1],[projectFilter?options.find(o=>o[0]===projectFilter)[1]:'',2]].map(([v,i])=>v?'<button data-removefilter="'+i+'" title="清除 '+safe(v)+'"><span class="cut">'+safe(v)+'</span>'+ic('close')+'</button>':'').join(''));
    wire('removefilter',i=>{if(i===2)projectFilter='';else if(i)channel=0;else box=0;drawFeed(true)});
    $('filterMail').classList.toggle('on',!$('appliedFilters').hidden);
    $('feedTotal').textContent=rows.length+' 个';
    $('feedError').hidden=!feed.errors.length;
    if(feed.errors.length){
        html('feedError','<button id="syncErrors" class="soft">部分来源不可用 · 查看详情</button>');
        action('syncErrors',()=>modal('来源状态','<p>'+safe(feed.errors.join('\n'))+'</p>'));
    }
    const keep=reset?0:$('mail').scrollTop;
    const previous=$('reader').dataset.notice||'';
    const selection=(!reset&&rows.find(m=>groupOf(m).some(t=>t.id===selectedMail)))||rows[0];
    selectedMail=selection?.id||'';
    html('mail',rows.map((n,i)=>`<button class="letter ${n.id===selectedMail?'active':''} ${unread(n)?'':'read'}" data-msg="${i}" aria-current="${n.id===selectedMail}">
      <div class="row">${mailOrigin(n)}${stateLabel(n)}<span class="grow"></span><small>${fmtDate(n.time,false)}</small>${unread(n)?'<span class="dot"></span>':''}</div>
      <div class="subject cut">${flagsFor(n).pinned?ic('pin'):''}${flagsFor(n).favorite?ic('star'):''}${safe(sessionTitle(n))}</div><span class="snippet">${safe(summaryText(n.body).slice(0,160))}</span></button>`).join('')||
      empty(syncing?'正在读取消息…':feed.items.length?'没有匹配的消息':feed.time?'暂无消息':'点击刷新读取消息','inbox'));
    $('mail').scrollTop=keep;
    all('[data-msg]').forEach((b,i)=>b.oncontextmenu=e=>menu(e,threadActions(rows[i])));
    wire('msg',(i,b)=>{
        if(app.classList.contains('slim'))$('mailarea').classList.add('reading');
        selectedMail=rows[i].id;
        all('[data-msg]').forEach(el=>{el.classList.toggle('active',el===b);el.setAttribute('aria-current',el===b)});
        readMail(rows[i]);($('conversation')||$('reader')).scrollTop=0;
        clearTimeout(autoReadTimer);
        if(unread(rows[i])&&box!==1)autoReadTimer=setTimeout(async()=>{
            if(page!==3||selectedMail!==rows[i].id||!document.hasFocus()||document.hidden||!$('reader').offsetWidth||$('pop').style.display==='flex')return;
            const ids=groupOf(rows[i]).map(m=>m.id);
            await save('seen',{ids,read:true});
            if(selectedMail===rows[i].id)drawFeed(false,true)
        },1800)
    });
    $('markList').disabled=!rows.some(unread);
    $('markList').onclick=()=>{
        clearTimeout(autoReadTimer);
        const ids=rows.flatMap(groupOf).map(m=>m.id).filter(id=>!prefs.seen.includes(id));
        if(ids.length>600)return notice('请先按项目筛选，每次最多标记 600 条通知');
        modal('标记为已读','<p>将当前筛选结果中的 '+ids.length+' 条未读通知标记为已读。任务状态保持不变。</p>'+ending('标为已读'));
        onAccept(async()=>{await save('seen',{ids,read:true});closeModal();drawFeed()})
    };
    const oldScroll=reset||previous!==selectedMail?0:($('conversation')||$('reader')).scrollTop;
    if(keepReader&&selection&&previous===selectedMail&&$('read')){
        html('read',ic('unread')+'设为未读');
        action('read',async()=>{await save('seen',{ids:groupOf(selection).map(m=>m.id),read:false});drawFeed()})
    }else if(!selection||previous!==selectedMail||document.activeElement!==$('reply'))readMail(selection);
    ($('conversation')||$('reader')).scrollTop=oldScroll;
    $('refreshMail').dataset.status=(syncing?'正在刷新…':(feed.time?fmtDate(feed.time)+' · ':'')+(prefs.sync?'每 2 分钟刷新':'手动刷新'));
}
async function sync(manual=false){
    if(syncing||testMode||(!manual&&(!prefs.sync||document.hidden||![0,3].includes(page))))return;
    syncing=true;$('refreshMail').disabled=true;$('refreshMail').dataset.status='正在刷新…';
    try{
        const result=await rpc('sync');
        const current=feed.items.find(m=>m.id===selectedMail);
        if(current?.session&&!result.items.some(m=>m.id===selectedMail)){
            selectedMail=result.items.find(m=>m.session===current.session)?.id||'';
        }
        feed=result;
    }
    catch(e){feed.errors=[e.message]}
    finally{syncing=false;$('refreshMail').disabled=false;drawFeed()}
}
action('refreshMail',()=>sync(true));
$('mailQuery').oninput=()=>drawFeed(true);
function normalizeTheme(value){return value==='dark'||value==='light'?value:'system'}
const defaultLook={theme:'system',accent:'violet',zoom:100,compactRows:false,reduceMotion:false};
const accents={violet:['紫藤','#bba7ff','#6643c4'],blue:['湖蓝','#85bcff','#1f63c4'],jade:['松绿','#6fdac3','#087460'],amber:['琥珀','#f7ba76','#98500d'],rose:['玫瑰','#fb9db5','#b22b56']};
const osDark=matchMedia('(prefers-color-scheme:dark)');
let draft=null;
function applyLook(choice){
    applyMotion(choice);
    const theme=normalizeTheme(choice.theme);
    const dark=theme==='system'?osDark.matches:theme==='dark';
    app.style.colorScheme=dark?'dark':'light';
    if(app.dataset.tone!==(dark?'dark':'light'))rpc('titlebar',{dark}).catch(()=>{});
    const [,night,dayColor]=accents[choice.accent]||accents.violet;
    app.dataset.tone=dark?'dark':'light';
    app.dataset.density=choice.compactRows?'compact':'normal';
    app.style.setProperty('--darkAccent',night);
    app.style.setProperty('--lightAccent',dayColor);
    applyControlColors(choice);
    fit();
    if(draft){
        all('[data-theme]').forEach(b=>{
            const on=b.dataset.theme===theme;
            b.classList.toggle('on',on);b.setAttribute('aria-pressed',on)
        });
        all('[data-accent]').forEach(b=>{
            const key=b.dataset.accent,on=key===choice.accent;
            b.classList.toggle('on',on);b.setAttribute('aria-pressed',on);
            b.style.setProperty('--sw',accents[key][dark?1:2]);
        });
        $('zoom').value=choice.zoom;
        $('dense').checked=choice.compactRows;
        $('reduceMotion').checked=!!choice.reduceMotion;
        $('motionHint').textContent=systemMotion.matches?'已按 Windows 设置减少动态效果':'关闭位移、缩放和自动滚动，保留状态提示';
        $('toneName').textContent=accents[choice.accent][0];
    }
}
osDark.addEventListener('change',()=>{if(prefs)applyLook(draft||prefs)});
let updateInfo={};
function renderUpdate(info){
    updateInfo=info;
    if(!$('updateStatus'))return;
    $('updateStatus').textContent=info.status;
    $('releaseNotes').textContent=info.notes;
    $('checkNow').disabled=info.busy;
    $('downloadNow').hidden=!info.available;
    $('downloadNow').disabled=info.busy;
}
chrome.webview.addEventListener('message',({data})=>{if(data.update)renderUpdate(data.update)});
function settings(section=0){
    if(draft)return;
    modal('设置',`<div class="configNav">
        <button data-config="0">${ic('palette')}外观</button>
        <button data-config="1">${ic('sliders')}通用</button>
        <button data-config="2">${ic('inbox')}AI 协同</button>
        <button data-config="3">${ic('sliders')}软件更新</button>
        <button data-config="4">快捷键</button>
        <button data-config="5">文件图标</button>
    </div><div class="configBody">
    <div data-panel="5" id="iconPanel"></div>
    <div data-panel="4" id="keysPanel"></div>
    <div data-panel="0">
      <div id="lookOptions">
      <div class="bt"><h3>主题</h3><button id="openColors" class="soft" title="在工作台布局中选择控件，调整背景和文字颜色">${ic('palette')}自定义控件配色</button></div>
      <div class="themes">${[['dark','深色'],['light','浅色'],['system','跟随系统']].map(([key,name])=>
        '<button data-theme="'+key+'"><div class="sample '+key+'"><i></i><em></em><span></span></div>'+name+'</button>').join('')}</div>
      <div class="option"><div><b>强调色</b><small id="toneName"></small></div><div id="accents">
        ${Object.entries(accents).map(([key,[name]])=>'<button data-accent="'+key+'" aria-label="'+name+'" title="'+name+'"></button>').join('')}</div></div>
      <label class="option"><div><b>界面缩放</b><small id="scaleHint">相对于窗口自适应大小</small></div>
        <select class="inp" id="zoom">${[85,90,100,110,120,125].map(x=>'<option value="'+x+'">'+x+'%</option>').join('')}</select></label>
      <label class="option"><div><b>紧凑列表</b><small>减少目录、文件、待办和消息的行间距</small></div><input type="checkbox" id="dense"></label>
      <label class="option"><div><b>减少动态效果</b><small id="motionHint"></small></div><input type="checkbox" id="reduceMotion"></label>
      </div><div id="colorEditor" hidden></div>
    </div>
    <div data-panel="1">
      <label class="option"><b>启动时打开</b><select id="startPage" class="inp">
        <option value="desk">工作台</option><option value="inbox">AI 协同</option></select></label>
      <label class="option"><b>双击文件</b><select id="doubleClickFile" class="inp">
        <option value="system">使用系统默认应用</option><option value="preview">在 Nexus Studio 内预览</option></select></label>
      <div class="option"><div><b>本地数据目录</b><small class="mono">${safe(dataDir)}</small></div><button class="soft" id="dataDir">打开目录</button></div>
      <div class="option"><div><b>Nexus Studio</b><small>Windows x64 · 版本 ${safe(updateInfo.version)}</small></div><small>设置仅保存在本机</small></div>
    </div>
    <div data-panel="2">
      <p class="small">通过本机 Orca 汇集全部可访问角色和工作区会话，按实际智能体筛选。仅能向已核实的原聊天发送。</p>
      <label class="option"><div><b>自动刷新</b><small>工作台或 AI 协同在前台时，每两分钟刷新一次</small></div><input id="auto" type="checkbox"></label>

    </div>
    <div data-panel="3">
      <div class="option"><div><b>Nexus Studio v${safe(updateInfo.version)}</b><small>GitHub Releases · 正式版</small></div>
        <button class="soft" id="checkNow" type="button">检查更新</button></div>
      <label class="option"><b>启动时检查更新</b><input id="checkUpdates" type="checkbox"></label>
      <label class="option"><div><b>自动下载并安装</b><small>正常退出后生效，保留旧版本。不强制重启。</small></div><input id="installUpdates" type="checkbox"></label>
      <p id="updateStatus" role="status"></p>
      <button id="downloadNow" class="soft" type="button" hidden>下载并在退出时安装</button>
      <div id="releaseNotes" style="white-space:pre-wrap;overflow-wrap:anywhere"></div>
      <p class="small">私有仓库请在 Windows 凭据管理器添加普通凭据 NexusStudio/GitHub，密码填入仅有本仓库内容读取权限的令牌。</p>
    </div></div>`+ending('保存设置','<button id="restoreLook">恢复默认外观</button>'));
    const dialog=$('dialog');
    dialog.classList.add('config');
    draft={...defaultLook,theme:normalizeTheme(prefs.theme),accent:prefs.accent||'violet',zoom:prefs.zoom||100,compactRows:!!prefs.compactRows,reduceMotion:!!prefs.reduceMotion};
    draft.controlColors={...prefs.controlColors};
    setupControlColors();
    setupKeys();
    setupFileIcons();
    $('startPage').value=prefs.startInbox?'inbox':'desk';
    $('doubleClickFile').value=prefs.previewOnDoubleClick?'preview':'system';
    $('auto').checked=prefs.sync;
    renderUpdate(updateInfo);
    if(app.dataset.trial){
        dialog.querySelector('[data-config="3"]').hidden=true;
        if(section===3)section=0;
    }
    $('checkUpdates').checked=!!prefs.checkUpdates;
    $('installUpdates').checked=!!prefs.installUpdates;
    $('checkUpdates').onchange=e=>{if(!e.target.checked)$('installUpdates').checked=false};
    $('installUpdates').onchange=e=>{if(e.target.checked)$('checkUpdates').checked=true};
    action('checkNow',()=>rpc('checkUpdate'));
    action('downloadNow',()=>rpc('downloadUpdate'));
    function switchTab(i){
        all('[data-config]').forEach(b=>b.classList.toggle('on',+b.dataset.config===i));
        all('[data-panel]').forEach(el=>el.hidden=+el.dataset.panel!==i);
        $('restoreLook').hidden=i!==0;
        document.querySelector('.configBody').scrollTop=0;
        configGlass?.select(true);
    }
    wire('config',switchTab);
    switchTab(section);
    configGlass=glassTrack(dialog.querySelector('.configNav'));
    all('[data-theme]').forEach(b=>b.onclick=()=>{draft.theme=b.dataset.theme;applyLook(draft)});
    all('[data-accent]').forEach(b=>b.onclick=()=>{draft.accent=b.dataset.accent;applyLook(draft)});
    $('zoom').onchange=e=>{draft.zoom=+e.target.value;applyLook(draft)};
    $('dense').onchange=e=>{draft.compactRows=e.target.checked;applyLook(draft)};
    $('reduceMotion').onchange=e=>{draft.reduceMotion=e.target.checked;applyLook(draft)};
    action('restoreLook',()=>{Object.assign(draft,defaultLook,{controlColors:{}});applyLook(draft)});
    action('dataDir',()=>rpc('dataDir'));
    applyLook(draft);
    onAccept(async()=>{
        const next={controlColors:draft.controlColors,fileIcons:draft.fileIcons,shortcuts:draft.shortcuts,theme:draft.theme,accent:draft.accent,compactRows:draft.compactRows,zoom:draft.zoom,reduceMotion:draft.reduceMotion,
            checkUpdates:$('checkUpdates').checked,installUpdates:$('installUpdates').checked,
            previewOnDoubleClick:$('doubleClickFile').value==='preview',
            bot:prefs.bot||"全部",sync:$('auto').checked,startInbox:$('startPage').value==='inbox'};
        await save('settings',next);keyHints();
        closeModal();
        drawFiles();drawTree();drawRecents();
        drawFeed();
        if(prefs.sync&&Date.now()-feed.time>120000)sync();
        notice('设置已保存');
    });
}
action('settings',()=>settings());
action('mailBack',()=>$('mailarea').classList.remove('reading'));
action('botSettings',()=>settings(2));
action('help',()=>modal('Nexus Studio · v'+safe(updateInfo.version),'<p>目录树、文件区和预览侧栏均可单击选中文件。双击默认用系统应用打开，可在「设置 → 通用」切换为内部预览。受限类型仅在资源管理器中定位。</p><p>默认快捷键：Enter 用系统应用打开，空格预览或关闭，预览时用左右方向键切换文件，Alt + 左右方向键浏览目录历史，Esc 退出预览或取消选择。</p><p>在左侧目录树中，按住 Shift 单击可连续选择文件，Ctrl 单击可加选或取消单个文件，Ctrl + Shift 单击可追加一段。按 Esc 退出多选。</p><p>我的待办位于工作文件下方，点击标题可折叠。右键「任务与待办」可新建、批量关联或解除关联。橙点表示有未完成任务或待办。我的待办旁的叠层按钮可查看所有任务。点击「工作目录」旁的「＋」可多选本机文件夹，右键点击可粘贴路径。也可将文件夹拖到「＋」上。工作台内拖动默认同盘移动，按住 Ctrl 拖动文件可复制。外部拖入保留原件。</p><p>Ctrl + Z 可撤销本次会话的移动、重命名、复制、新建或移入回收站。Delete 直接移入回收站，Shift + Delete 确认后永久删除，无法撤销。</p><p>AI 协同提供独立的收件箱。可按状态和来源筛选，打开消息后标记已读或转为个人待办。</p><p>在设置的快捷键页可查看和修改按键。</p><p>场景工具箱可体验资产体检、批量处理、场景巡检、氛围管理和漫游辅助。关系图谱可选择 .uproject 只读分析本机 UE 工程。选中蓝图，点击「查看节点逻辑」追踪执行线，打开「数据线」检查条件来源。场景工具箱与性能分析使用示例数据，退出后重置。</p>'));
// The sandboxed graph can request a native picker, never a filesystem path.
let graphBusy=false,restoreGraph=false
async function scanGraph(args){
    if(graphBusy)return
    graphBusy=true
    postGraph({graphProgress:'准备分析工程…'})
    try{postGraph({graphResult:await rpc('graphScan',args),showCode:!!args.restore})}
    catch(error){postGraph({graphError:error.message})}
    finally{graphBusy=false}
}
function postGraph(message){$('graphFrame').contentWindow.postMessage(message,'*')}
chrome.webview.addEventListener('message',({data})=>{
    if(graphBusy&&data?.graphProgress)postGraph({graphProgress:data.graphProgress})
})
window.addEventListener('message',async e=>{
    if(e.source!==$('graphFrame').contentWindow||page!==1||!ready||$('pop').style.display==='flex')return
    const cmd=e.data?.ue
    try{
        if(cmd==='graphShown'){await rpc('graphShown',{index:e.data.index});return}
        if(cmd==='cancel'&&graphBusy)await rpc('graphCancel')
        if(cmd==='blueprint'){
            const {index,node}=e.data
            try{
                if(graphBusy)throw new Error('正在分析工程，请稍后重试')
                graphBusy=true
                try{postGraph({blueprint:await rpc('blueprint',{index,node})})}
                finally{graphBusy=false}
            }catch(error){postGraph({blueprint:{index,asset:node,error:error.message}})}
            return
        }
        if(graphBusy)return
        if(cmd==='locate')await rpc('graphLocate',{index:e.data.index,node:e.data.node})
        if(cmd==='vscode'){
            const {index,node,line}=e.data
            postGraph({codeOpened:await rpc('graphVsCode',{index,node,line})})
        }
        if(cmd==='excerpt'){
            const {index,node,line}=e.data
            postGraph({excerpt:await rpc('graphExcerpt',{index,node,line})})
        }
        if(cmd==='open'||cmd==='refresh')await scanGraph({refresh:cmd==='refresh'})
    }catch(err){postGraph({graphError:err.message})}
})
let displayedPage=0,pageRequest=0,graphLoading
function prepareGraph(){
    const graph=$('graphFrame')
    if(!graphLoading){
        graphLoading=rpc('demo',{page:'graph'}).then(source=>new Promise(resolve=>{
            graph.addEventListener('load',resolve,{once:true})
            graph.srcdoc=source
        })).finally(()=>{graphLoading=null})
    }
    return graphLoading
}
async function show(i,fade=false){
    clearFolderSelection();
    const jobs=i===5;
    if(jobs)i=0;
    if(fade&&i===page&&!jobs&&(pageTransition||graphLoading&&i===1))return;
    const request=++pageRequest;
    stopPageFade();
    page=i;hideMenu();filterPopup(false);
    for(const button of all('header nav button')){
        const active=button.id==='p'+i;
        button.classList.toggle('on',active);
        button.setAttribute('aria-current',active?'page':'false');
    }
    navGlass.select(ready);
    const graph=$('graphFrame');
    if(i===1&&(graphLoading||!graph.srcdoc)){
        try{await prepareGraph()}
        catch(error){
            if(request===pageRequest){show(displayedPage);notice(error.message)}
            return
        }
        if(request!==pageRequest)return
    }
    function render(){
        if(request!==pageRequest)return;
        displayedPage=i;
        if(jobs){openLibrary();toggleTasks(true)}
        $('mailarea').classList.remove('reading');
        const demo=i!==0&&i!==3;
        if(i!==0){endFocus();all('#stage video,#stage audio').forEach(x=>x.pause())}
        fit();
        app.classList.toggle('inDemo',demo);
        $('desk').hidden=i!==0;
        $('mailarea').hidden=i!==3;
        if(i===3&&feed.items.length)drawFeed();
        $('activity').hidden=$('fileSep').hidden=i!==0;
        keyHints();
        graph.style.display=i===1?'block':'none';
        if(i===1&&restoreGraph){
            restoreGraph=false
            scanGraph({restore:true})
        }
        $('scenePage').hidden=i!==2&&i!==4;
        if(i===2||i===4)sceneTools.open(i===4);
        if(!demo&&prefs&&Date.now()-feed.time>120000)sync();
    }
    if(fade&&ready&&displayedPage!==i)return crossfadePage(render);
    render()
}
for(const button of all('header nav button'))action(button.id,()=>show(Number(button.id.slice(1)),true));
function fit(){
    const w=innerWidth||1440,h=innerHeight||900,ratio=(draft?.zoom||prefs?.zoom||100)/100;
    const z=(page===0||page===3)&&w<980?Math.min(ratio,w/355,h/400):Math.min(ratio*Math.min(1,w/1180),w/980,h/498);
    app.style.zoom=z;app.style.width=w/z+'px';app.style.height=h/z+'px';
    app.classList.toggle('compact',w/z<1390);app.classList.toggle('narrow',w/z<1160);
    boardLayout(w/z);
    if($('scaleHint'))$('scaleHint').textContent=z+.001<ratio*Math.min(1,w/1180)?'已按当前窗口大小限制缩放':'相对于窗口自适应大小';
}
async function boot(){
    fit();let r=await rpc('init');testMode=r.test;snapshot(r.snapshot);
    if(r.trial){
        app.dataset.trial='true';
        $('local').lastChild.textContent='交互试用版';
    }
    restoreProportions(prefs.ratios);applyLook(prefs);drawJobs();drawFeed();show(!r.samples&&prefs.startInbox?3:0);
    for(const ext of r.openExtensions)openExtensions.add(ext);
    renderUpdate(r.update);
    await visit(r.samples||prefs.last,false);paint();ready=true;keyHints();
    restoreGraph=r.restoreGraph
    if(r.launchGraph)await show(1)
    if(!testMode&&!r.samples)await rpc('updateReady');
    if(r.samples&&!r.launchGraph){
        const initial=rows.find(f=>f.name==='sample.ai');
        if(initial)preview(initial.path)
    }
    if(r.snapshot.warning)modal('本地数据恢复','<p>'+safe(r.snapshot.warning)+'</p>');
    const revision=treeRevision;
    for(let pl of roots)if(revision===treeRevision&&pl.default&&pl.available&&!treeCache.has(pl.path)){await expand(pl.path).catch(()=>{});drawTree()}
    if(!testMode){
        setInterval(()=>sync(),120000);
        window.addEventListener('focus',()=>{if(Date.now()-feed.time>120000)sync()});
    }
}
window.addEventListener('resize',fit);boot().catch(e=>{window.lastError=e.message;modal('无法打开工作台','<p>'+safe(e.message)+'</p>')});
