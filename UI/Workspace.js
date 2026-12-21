let page=0,testMode=false,ready=false,seq=0,timer=null,findTimer,listing=0;
const rpcMap=new Map();
function rpc(cmd,args={}){
    return new Promise((resolve,reject)=>{
        const id=++seq;
        rpcMap.set(id,{resolve,reject});
        chrome.webview.postMessage({id,cmd,args});
    });
}
chrome.webview.addEventListener('message',({data:r})=>{
    const a=rpcMap.get(r.id);if(!a)return;
    rpcMap.delete(r.id);
    if(r.ok)a.resolve(r.result);else a.reject(new Error(r.error));
});
function notice(s){$('toast').textContent=s;$('toast').style.opacity=1;clearTimeout(timer);timer=setTimeout(()=>$('toast').style.opacity=0,3500)}
window.addEventListener('unhandledrejection',e=>{notice(e.reason?.message||String(e.reason));e.preventDefault()});
window.addEventListener('error',e=>{window.lastError=e.message;notice('页面异常 · '+e.message)});
function hideMenu(){$('menu').style.display='none'}
function modal(title,body){
    hideMenu();html('dialog','<div class="bt"><h2>'+safe(title)+'</h2>'+btn('close','close','关闭')+'</div>'+body);
    $('pop').style.display='flex';$('dialog').scrollTop=0;action('close',closeModal);
}
function closeModal(){
    $('pop').style.display='none';html('dialog','');
    if(draft){draft=null;$('dialog').classList.remove('config');applyLook(prefs)}
}
action('pop',e=>{if(e.target===$('pop'))closeModal()});
function menu(e,items){
    e.preventDefault();e.stopPropagation();let m=$('menu');
    html('menu',items.map(([name,icon],i)=>'<button class="item" data-act="'+i+'">'+ic(icon)+safe(name)+'</button>').join(''));
    m.style.display='block';let z=Number(app.style.zoom)||1;
    m.style.left=clamp(e.clientX/z,4,app.clientWidth-m.offsetWidth-8)+'px';
    m.style.top=clamp(e.clientY/z,4,app.clientHeight-m.offsetHeight-8)+'px';
    wire('act',i=>{hideMenu();items[i][2]()})
}
document.addEventListener('pointerdown',e=>{if(!e.target.closest('#menu'))hideMenu()});
document.addEventListener('scroll',hideMenu,true);
const ending=(t,more='')=>'<div class="end">'+more+'<button class="soft" id="cancel">取消</button><button class="primary" id="accept">'+t+'</button></div>';
function onAccept(fn){
    action('cancel',closeModal);
    action('accept',async e=>{const b=e.currentTarget;b.disabled=true;try{await fn()}finally{b.disabled=false}})
}
function empty(s,icon='folder'){return '<div class="empty">'+ic(icon)+safe(s)+'</div>'}
function fmtDate(ms,time=true){
    if(!ms)return '—';let d=new Date(ms),now=new Date(),t=d.toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit',hour12:false});
    return d.toDateString()===now.toDateString()?t:(now.getFullYear()===d.getFullYear()?'':d.getFullYear()+'-')+String(d.getMonth()+1).padStart(2,'0')+'-'+String(d.getDate()).padStart(2,'0')+(time?' '+t:'')
}
function bytes(size){let k=0;while(size>=1024&&k<4){size/=1024;k++}return (k?size.toFixed(size>=100?0:1):size)+' '+['B','KB','MB','GB','TB'][k]}
const base=p=>p.split('\\').filter(Boolean).pop()||p, under=(p,r)=>p.toLowerCase()===r.toLowerCase()||p.toLowerCase().startsWith((r.endsWith('\\')?r:r+'\\').toLowerCase());
let prefs,roots,dataDir,current='',root='',historyBack=[],historyNext=[],opened=new Set(),treeCache=new Map(),rows=[],display=[],sel=null,category=0,sortBy='name',reverse=false,problem='',resultText='',busy=false;
const kinds=['全部','文档','视频','图片','资产','Demo','代码','其他'];
const kindView={'文件夹':['folder','#eeb879'],'文档':['file','#80b6ff'],'视频':['video','#f39ad5'],'图片':['image','#66daba'],'资产':['cube','#a998ff'],'Demo':['stack','#efb468'],'代码':['code','#7bdbe4'],'其他':['file','#a4b0c7']};
const fileIcon=f=>badge(...(kindView[f.kind]||kindView['其他']));
function snapshot(d){
    prefs=d.state;roots=d.roots;dataDir=d.dataDir;
    $('source').textContent=prefs.bot;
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
function drawTree(){
    let nodes=[];
    function row(p,label,level,rootItem){
        let i=nodes.length;nodes.push({p,rootItem});let kids=treeCache.get(p);
        return '<button class="item '+(rootItem?'root':'')+(p===current?' on':'')+'" style="padding-left:'+Math.min(84,level*15+3)+'px" title="'+safe(p)+'" data-dir="'+i+'"><span class="toggleDir" data-toggle="'+i+'">'+(kids?.length===0&&!rootItem?'':ic(opened.has(p)?'down':'next'))+'</span>'+ic(rootItem?'drive':'folder')+'<span class="grow cut">'+safe(label)+'</span>'+(rootItem?'<span class="mono">'+(rootItem.available?safe(p.slice(0,2)):'离线')+'</span>':'')+'</button>'+
          (opened.has(p)&&kids?kids.map(x=>row(x.path,x.name,level+1,null)).join(''):'')
    }
    html('dirs',roots.map(x=>row(x.path,base(x.path),0,x)).join(''));
    wire('dir',i=>visit(nodes[i].p));
    wire('toggle',async(i,b,e)=>{e.stopPropagation();let p=nodes[i].p;if(opened.has(p))opened.delete(p);else{await expand(p)}drawTree()});
    all('[data-dir]').forEach(b=>b.oncontextmenu=e=>{
        let {p,rootItem}=nodes[b.dataset.dir], items=[['打开目录','folder',()=>shell(p,true)],['复制路径','copy',()=>copyPath(p)],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]];
        if(rootItem&&!rootItem.default)items.push(['移除快捷入口','offpin',()=>removeRoot(p)]);
        menu(e,items)
    });
    drawPlaces()
}
async function expand(p){
    const d=await rpc('tree',{path:p});treeCache.set(p,d.files);opened.add(p);
}
function drawPlaces(){
    function places(id,arr,hint,icon){
        html(id,arr.map((p,i)=>'<button class="item" title="'+safe(p)+'" data-place="'+i+'">'+ic(icon)+'<span class="grow cut">'+safe(base(p))+'</span></button>').join('')||'<p class="dim small" style="padding:12px 2px">'+hint+'</p>');
        all('#'+id+' [data-place]').forEach(b=>{
            let p=arr[b.dataset.place];
            b.onclick=()=>openPlace(p);
            b.oncontextmenu=e=>menu(e,[['在资源管理器中显示','folder',()=>shell(p,true)],['复制路径','copy',()=>copyPath(p)],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]])
        })
    }
    $('pinNumber').textContent=prefs.pins.length;
    $('pinFolder').classList.toggle('fav',prefs.pins.includes(current));
    places('pins',prefs.pins,'点击星标收藏常用路径','fav');
    places('lastOpen',prefs.recent.slice(0,7),'打开过的文件会在这里显示','clock')
}
async function pin(path){if(!path)return;await save('pin',{path});drawPlaces();notice(prefs.pins.includes(path)?'已收藏':'已取消收藏')}
async function removeRoot(p){
    modal('移除快捷入口','<p>只移除工作台入口和对应收藏，磁盘上的文件保持原样。</p><div class="box">'+safe(p)+'</div>'+ending('移除入口'));
    onAccept(async()=>{await save('removeRoot',{path:p});closeModal();opened.delete(p);historyBack=[];historyNext=[];await visit(prefs.last,false)})
}
action('addRoot',async()=>{let r=await rpc('addRoot');if(r){snapshot(r.snapshot);await visit(r.path)}});
function header(){
    let parts=breadParts(current);root=parts[0];
    $('folder').textContent=base(current);$('loc').textContent=current;$('loc').title=current;
    html('crumb',parts.map((p,i)=>'<button data-trail="'+i+'"><span class="cut">'+safe(base(p))+'</span></button>').join(ic('next')));
    wire('trail',i=>visit(parts[i]));$('up').disabled=parts.length<2;
    $('back').disabled=!historyBack.length;$('forward').disabled=!historyNext.length;
    $('pinFolder').classList.toggle('fav',prefs.pins.includes(current))
}
async function visit(p,remember=true){
    if(!p)return;
    if(remember&&current&&current!==p){historyBack.push(current);historyNext=[]}
    current=p;sel=null;rows=[];problem='';renderFiles();category=0;sortBy='name';reverse=false;$('q').value='';clearTimeout(findTimer);
    header();drawTree();await query(true)
}
async function query(updateTree=false,choose=null){
    const stamp=++listing,p=current,q=$('q').value.trim();
    $('activity').textContent='正在读取目录…';
    try {
        let list=await rpc('list',{path:p,q,deep:$('recursive').checked});if(stamp!==listing)return;
        current=list.path;rows=list.files;problem='';sel=rows.find(v=>v.path===(choose||sel?.path))||null;
        resultText=rows.length+' 个项目'+(list.limited?' · 已达单次搜索上限，请缩小范围':'')+(list.skipped?' · 跳过 '+list.skipped+' 项':'');
        $('activity').textContent=resultText;
        if(updateTree&&!q){
            for(let r of roots)if(under(current,r.path))r.available=true;
            treeCache.set(current,rows.filter(f=>f.isDir&&!f.link));opened.add(current);
            for(let part of breadParts(current).slice(0,-1)){opened.add(part);if(!treeCache.has(part))await expand(part)}
        }
    }catch(e){if(stamp!==listing)return;problem=e.message;rows=[];sel=null;for(let r of roots)if(r.path===current)r.available=false;$('activity').textContent='目录不可用'}
    if(stamp!==listing)return;
    header();drawTree();renderFiles();$('filebox').scrollTop=0;
}
function travel(from,to){if(!from.length)return;to.push(current);visit(from.pop(),false)}
action('back',()=>travel(historyBack,historyNext));action('forward',()=>travel(historyNext,historyBack));
action('up',()=>visit(breadParts(current).at(-2)));action('refresh',async()=>{treeCache.clear();await query(true);for(let r of roots)if(opened.has(r.path)&&!treeCache.has(r.path))await expand(r.path).catch(()=>{});drawTree()});
$('q').oninput=()=>{clearTimeout(findTimer);findTimer=setTimeout(()=>query(),260)};$('recursive').onchange=()=>query();
action('pinFolder',()=>pin(current));
async function shell(p,reveal=false){let v=await rpc(reveal?'explorer':'open',{path:p});snapshot(v.snapshot);drawPlaces();if(v.reveal&&!reveal)notice('此类型已在资源管理器中定位') }
action('explore',()=>shell(current,true));
async function copyPath(p){await rpc('copyPath',{path:p});notice('已复制路径')}
async function openPlace(p){
    const r=await rpc('classify',{path:p});if(r)await visit(p);else await shell(p)
}
function openEntry(f){if(f.link){notice('链接请从资源管理器打开');return}return f.isDir?visit(f.path):shell(f.path)}
function menuFor(e,f){
    const p=f.path;
    menu(e,[[f.isDir?'进入文件夹':'打开','go',()=>openEntry(f)],['在资源管理器中显示','folder',()=>shell(p,true)],['复制完整路径','copy',()=>copyPath(p)],['关联待办','check',()=>todoDlg({path:p,title:('处理 '+f.name).slice(0,300)})],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)],...(!f.isDir?[['重命名文件','pencil',()=>nameDlg(f)]]:[])])
}
function actionBar(){
    let f=sel;
    html('selection',f?'<div class="row grow"><span class="cut small">'+safe(f.name)+'</span></div><button id="linkJob">'+ic('check')+'关联待办</button><button id="copyPath">'+ic('copy')+'复制路径</button><button id="openItem">'+ic('go')+'打开</button>':'<span class="dim small">共 '+display.length+' 项</span><span class="dim small">双击打开 · 右键更多操作</span>');
    if(f){action('linkJob',()=>todoDlg({path:f.path,title:('处理 '+f.name).slice(0,300)}));action('copyPath',()=>copyPath(f.path));action('openItem',()=>openEntry(f))}
}
function renderFiles(){
    let recent=[...rows].sort((a,b)=>b.updated-a.updated).slice(0,3);
    $('recTitle').textContent=$('q').value.trim()?'匹配结果 · 最近修改':'最近修改';
    $('latestInfo').textContent=recent.length?($('recursive').checked&&$('q').value.trim()?'包含子目录':'当前目录'):'';
    html('recent',recent.map((f,i)=>'<button data-recent="'+i+'" class="recent" style="--c:'+kindView[f.kind][1]+'" title="'+safe(f.path)+'"><div class="top">'+fileIcon(f)+ic('go')+'</div><b class="cut">'+safe(f.name)+'</b><small>'+f.kind+' · '+fmtDate(f.updated)+'</small></button>').join(''));
    $('recent').style.display=recent.length?'grid':'none';$('recTitle').parentNode.style.display=recent.length?'flex':'none';
    wire('recent',i=>openEntry(recent[i]));
    let choices=kinds.filter((k,i)=>!i||i===category||i<=3||rows.some(f=>f.kind===k));
    html('kinds',tab(choices,choices.indexOf(kinds[category]),'kind'));wire('kind',i=>{category=kinds.indexOf(choices[i]);sel=null;renderFiles()});
    display=rows.filter(f=>category===0||f.kind===kinds[category]).sort((a,b)=>{
        if(a.isDir!==b.isDir)return a.isDir?-1:1;
        let v=typeof a[sortBy]==='string'?a[sortBy].localeCompare(b[sortBy],'zh-CN',{numeric:true}):a[sortBy]-b[sortBy];
        return v*(reverse?-1:1)
    });
    const fields=['name','kind','updated','size'];
    html('filebox','<div class="file fh">'+['名称','类型','修改时间','大小'].map((x,i)=>'<button data-sort="'+i+'" class="'+(fields[i]===sortBy?'sort':'')+'">'+x+(fields[i]===sortBy?(reverse?' ↓':' ↑'):'')+'</button>').join('')+'</div>'+
       (display.map((f,i)=>'<div class="file '+(sel?.path===f.path?'chosen':'')+'" data-file="'+i+'" title="'+safe(f.path)+'"><div class="row">'+fileIcon(f)+'<div class="grow"><span class="cut fname">'+safe(f.name)+'</span>'+($('recursive').checked&&$('q').value.trim()?'<small class="cut">'+safe(f.path)+'</small>':'')+'</div></div><small class="cut">'+(f.link?'链接':f.kind)+'</small><small>'+fmtDate(f.updated)+'</small><small class="cut">'+(f.isDir||f.link?'—':bytes(f.size))+'</small>'+btn('more'+i,'more','更多操作')+'</div>').join('')||empty(problem||(!rows.length&&!$('q').value?'文件夹为空，可以添加文件':'没有匹配的项目'))));
    wire('sort',i=>{if(sortBy===fields[i])reverse=!reverse;else{sortBy=fields[i];reverse=i>=2}renderFiles()});
    function select(b,i){sel=display[i];all('.file.chosen').forEach(x=>x.classList.remove('chosen'));b.classList.add('chosen');actionBar()}
    all('[data-file]').forEach(b=>{
        let i=+b.dataset.file,f=display[i];
        b.onclick=()=>select(b,i);b.ondblclick=e=>{if(!e.target.closest('button'))openEntry(f)};
        b.oncontextmenu=e=>{select(b,i);menuFor(e,f)};action('more'+i,b.oncontextmenu)
    });
    actionBar()
}
function nameDlg(f=null){
    let path=current;
    const split=f?f.name.lastIndexOf('.'):-1,stem=f&&split>=0?f.name.slice(0,split):f?.name;
    modal(f?'重命名文件':'新建文件夹','<p>'+safe(f?f.path:path)+'</p><input class="inp" maxlength="180" id="editName" placeholder="输入名称">'+(f?'<p class="small">保留原扩展名。文件更名可能影响其他软件中的引用。</p>':'')+ending(f?'确认更名':'创建'));
    $('editName').value=stem||'';$('editName').select();$('editName').focus();
    $('editName').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)$('accept').click()};
    onAccept(async()=>{let p=await rpc(f?'rename':'newDir',{path:f?f.path:path,name:$('editName').value});closeModal();
       if(f){snapshot((await rpc('init')).snapshot);drawJobs()}
       $('q').value='';category=0;await query(true,p);document.querySelector('.file.chosen')?.scrollIntoView({block:'nearest'});notice(f?'已重命名':'文件夹已创建')})
}
action('mkdir',()=>nameDlg());
action('addFiles',async()=>{
   let b=$('addFiles'),path=current;b.disabled=true;busy=true;let old=b.innerHTML;b.textContent='正在添加…';
   try{let r=await rpc('import',{path});if(!r)return;
       if(current===path){$('q').value='';category=0;await query(true)}
       if(r.issues.length)modal('已复制 '+r.done.length+' 个文件','<p>'+safe(r.issues.join('\n'))+'</p>');else notice('已复制 '+r.done.length+' 个文件到 '+path)
   }finally{busy=false;b.innerHTML=old;b.disabled=false}
});
const day=()=>{let t=new Date();return [t.getFullYear(),String(t.getMonth()+1).padStart(2,'0'),String(t.getDate()).padStart(2,'0')].join('-')};
function drawJobs(){
    const parts=prefs.todos.filter(t=>!t.done);$('jobCount').textContent=parts.length+' 待办';
    let view=$('jobsView').selectedIndex;
    const data=prefs.todos.filter(t=>[true,!t.done,!t.done&&t.due&&t.due<=day(),t.done][view])
        .sort((a,b)=>Number(a.done)-Number(b.done)||Number(b.important)-Number(a.important)||(a.due||'9999').localeCompare(b.due||'9999')||b.created-a.created);
    html('joblist',data.map((t,i)=>'<div class="job '+(t.done?'done':'')+'"><input type="checkbox" aria-label="完成待办" data-done="'+i+'" '+(t.done?'checked':'')+'><button class="grow" data-edit="'+i+'">'+(t.important?'<span class="gold">★</span>':'')+'<b>'+safe(t.title)+'</b></button>'+(t.path?'<button title="打开关联文件" class="i" data-attach="'+i+'">'+ic('link')+'</button>':'')+(t.due?'<span class="chip '+(t.due<day()&&!t.done?'over':'')+'">'+(t.due===day()?'今天':safe(t.due.slice(5)))+'</span>':'')+'</div>').join('')||'<p class="small dim" style="padding:10px 0">这里还没有待办</p>');
    wire('done',async(i,b)=>{try{await save('todo',{...data[i],done:b.checked})}finally{drawJobs()}});
    wire('edit',i=>todoDlg(data[i]));wire('attach',i=>openPlace(data[i].path))
}
$('jobsView').onchange=drawJobs;
function todoDlg(t={}){
    modal(t.id?'编辑待办':'新建待办','<label class="form">事项<textarea rows="3" class="inp" id="todoTitle" maxlength="300"></textarea></label><label class="form">截止日期（可选）<input class="inp" type="date" id="due"></label><label class="row"><input type="checkbox" id="high">标为重要</label>'+(t.path?'<div class="box"><span class="grow">'+safe(t.path)+'</span><button id="detach" class="i" title="解除关联">'+ic('close')+'</button></div>':'')+(t.source?'<p class="small">来自协作通知，仅在本机保存。</p>':'')+ending('保存',t.id?'<button class="danger" id="delete">删除待办</button><div class="grow"></div>':''));
    $('todoTitle').value=t.title||'';$('todoTitle').focus();$('due').value=t.due||'';$('high').checked=!!t.important;
    let path=t.path||'';
    if(t.path)action('detach',()=>{path='';$('detach').parentNode.remove()});
    if(t.id)action('delete',()=>{modal('删除个人待办','<p>'+safe(t.title)+'</p><p class="dim small">不会删除关联文件，也不会修改 Orca 事项。</p>'+ending('确认删除'));onAccept(async()=>{await save('deleteTodo',{id:t.id});closeModal();drawJobs()})});
    onAccept(async()=>{await save('todo',{...t,path,title:$('todoTitle').value,due:$('due').value,important:$('high').checked});closeModal();$('jobsView').selectedIndex=0;drawJobs();notice('待办已保存')})
}
action('jobNew',()=>todoDlg());
async function quickSave(){let v=$('quick').value.trim();if(!v||$('quickSave').disabled)return;$('quickSave').disabled=true;try{await save('todo',{title:v});if($('quick').value.trim()===v)$('quick').value='';$('jobsView').selectedIndex=0;drawJobs();$('joblist').scrollTop=0}finally{$('quickSave').disabled=false}}
action('quickSave',quickSave);$('quick').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)quickSave()};
let feed={items:[],errors:[],time:0},syncing=false,box=0,channel=0,selectedMail='';
const boxes=[['收件箱','inbox'],['未读','unread'],['待处理','flag'],['进行中','pulse'],['即将进行','clock'],['等待中','pause'],['新回复','bell'],['已完成','check']];
const channels=[['全部来源','grid'],['Orca','flow'],['Codex','code']];
function getMailView(){
    const q=$('mailQuery').value.trim().toLowerCase(), seen=new Set(prefs.seen);
    const bySource=(n,i)=>!i||n.who===channels[i][0];
    const byState=(n,i)=>!i||(i===1?!seen.has(n.id):n.status===boxes[i][0]);
    const matches=feed.items.filter(n=>!q||[n.title,n.body,n.bot,n.who].some(v=>v?.toLowerCase().includes(q)));
    const scoped=matches.filter(n=>bySource(n,channel));
    const filtered=matches.filter(n=>byState(n,box));
    const rows=scoped.filter(n=>byState(n,box)).sort((a,b)=>b.time-a.time);
    return {seen,rows,counts:boxes.map((_,i)=>scoped.filter(n=>byState(n,i)).length),
        sources:channels.map((_,i)=>filtered.filter(n=>bySource(n,i)).length)};
}
function mailOrigin(n){
    return badge(n.who==='Orca'?'flow':'code',n.who==='Orca'?'#b29aff':'#62d6bc')+'<b>'+safe(n.who)+'</b>';
}
function stateLabel(n){
    const flag=({'待处理':'gold','进行中':'p','已完成':'green','新回复':'green'})[n.status]||'dim';
    return '<span class="chip" style="--flag:var(--'+flag+')">'+safe(n.status)+'</span>';
}
function readMail(n){
    if(!n){
        html('reader',empty(feed.items.length?'选择其他分类或调整搜索条件':'暂时没有可阅读的消息','inbox'));
        return;
    }
    const read=prefs.seen.includes(n.id),linked=prefs.todos.find(t=>t.source===n.id&&!t.done);
    const title=n.title||'无标题消息';
    html('reader',`<div class="sender row">${mailOrigin(n)}${stateLabel(n)}<span class="grow"></span>
        <button id="read" class="soft">${ic('unread')}${read?'设为未读':'标为已读'}</button></div>
        <h1>${safe(title)}</h1>
        <div class="byline">${safe(n.bot||(n.who==='Orca'?prefs.bot:'Orca 中的 Codex'))} · ${n.time?safe(new Date(n.time).toLocaleString('zh-CN',{hour12:false})):'暂无时间'}</div>
        <div class="body">${safe(n.body||'该来源只提供了当前任务状态。')}</div>
        <div class="actions"><button class="primary" id="toJob">${ic(linked?'check':'plus')}${linked?'查看关联待办':'转为待办'}</button>
        ${n.chat?'<button class="soft" id="openChat">在 Orca 中打开'+ic('go')+'</button>':''}</div>
        <small>已读和待办只保存在本机，不会回复或关闭原任务。</small>`);
    if(n.chat)action('openChat',()=>rpc('chat',{id:n.id}));
    action('read',async e=>{
        const btn=e.currentTarget;btn.disabled=true;
        try {await save('seen',{id:n.id,read:!read});drawFeed()}
        finally{btn.disabled=false}
    });
    action('toJob',()=>todoDlg(linked||{title:title.slice(0,300),important:n.status==='待处理',source:n.id}));
}
function drawFeed(reset=false){
    const {seen,rows,counts,sources}=getMailView();
    const unread=feed.items.reduce((n,m)=>n+Number(!seen.has(m.id)),0);
    $('inboxCount').textContent=unread>99?'99+':String(unread);
    $('inboxCount').hidden=!unread;
    $('p3').title='AI 协同 · '+unread+' 条未读';
    const rail=(id,items,selected,amounts,choose)=>{
        html(id,items.map(([label,icon],i)=>`<button class="item ${i===selected?'on':''}" data-${id}="${i}" aria-pressed="${i===selected}">${ic(icon)}${label}<b>${amounts[i]}</b></button>`).join(''));
        wire(id,i=>{choose(i);drawFeed(true)});
    };
    rail('boxes',boxes,box,counts,i=>box=i);
    rail('channels',channels,channel,sources,i=>channel=i);
    $('listTitle').textContent=boxes[box][0]+(channel?' · '+channels[channel][0]:'');
    $('feedTotal').textContent=rows.length+' 条';
    $('feedError').hidden=!feed.errors.length;
    if(feed.errors.length){
        html('feedError','<button id="syncErrors" class="soft">部分来源不可用 · 查看详情</button>');
        action('syncErrors',()=>modal('来源状态','<p>'+safe(feed.errors.join('\n'))+'</p>'));
    }
    const keep=reset?0:$('mail').scrollTop;
    const previous=selectedMail;
    const selection=(!reset&&rows.find(m=>m.id===selectedMail))||rows[0];
    selectedMail=selection?.id||'';
    html('mail',rows.map((n,i)=>`<button class="letter ${n.id===selectedMail?'active':''} ${seen.has(n.id)?'read':''}" data-msg="${i}" aria-current="${n.id===selectedMail}">
      <div class="row">${mailOrigin(n)}${stateLabel(n)}<span class="grow"></span><small>${fmtDate(n.time,false)}</small>${seen.has(n.id)?'':'<span class="dot"></span>'}</div>
      <div class="subject cut">${safe(n.title)}</div><span class="snippet">${safe(n.body?.slice(0,170)||'')}</span></button>`).join('')||
      empty(syncing?'正在读取消息…':feed.items.length?'没有匹配的消息':feed.time?'暂无消息':'点击刷新读取消息','inbox'));
    $('mail').scrollTop=keep;
    wire('msg',(i,b)=>{
        selectedMail=rows[i].id;
        all('[data-msg]').forEach(el=>{el.classList.toggle('active',el===b);el.setAttribute('aria-current',el===b)});
        readMail(rows[i]);$('reader').scrollTop=0;
    });
    const oldScroll=reset||previous!==selectedMail?0:$('reader').scrollTop;
    readMail(selection);
    $('reader').scrollTop=oldScroll;
    $('syncstamp').textContent=syncing?'正在刷新…':(feed.time?fmtDate(feed.time)+' · ':'')+(prefs.sync?'每 2 分钟刷新':'手动刷新');
}
async function sync(manual=false){
    if(syncing||testMode||(!manual&&(!prefs.sync||document.hidden||![0,3].includes(page))))return;
    syncing=true;$('refreshMail').disabled=true;$('syncstamp').textContent='正在刷新…';
    const bot=prefs.bot;
    try{const result=await rpc('sync');if(prefs.bot===bot)feed=result}
    catch(e){if(prefs.bot===bot)feed.errors=[e.message]}
    finally{syncing=false;$('refreshMail').disabled=false;drawFeed();if(prefs.bot!==bot&&prefs.sync)sync()}
}
action('refreshMail',()=>sync(true));
$('mailQuery').oninput=()=>drawFeed(true);
const defaultLook={theme:'dark',accent:'violet',zoom:100,compactRows:false};
const accents={violet:['紫藤','#bba7ff','#6643c4'],blue:['湖蓝','#85bcff','#1f63c4'],jade:['松绿','#6fdac3','#087460'],amber:['琥珀','#f7ba76','#98500d'],rose:['玫瑰','#fb9db5','#b22b56']};
const osDark=matchMedia('(prefers-color-scheme:dark)');
let draft=null;
function applyLook(choice){
    const dark=choice.theme==='system'?osDark.matches:choice.theme!=='light';
    if(app.dataset.tone!==(dark?'dark':'light'))rpc('titlebar',{dark}).catch(()=>{});
    const [,night,dayColor]=accents[choice.accent]||accents.violet;
    app.dataset.tone=dark?'dark':'light';
    app.dataset.density=choice.compactRows?'compact':'normal';
    app.style.setProperty('--darkAccent',night);
    app.style.setProperty('--lightAccent',dayColor);
    fit();
    if(draft){
        all('[data-theme]').forEach(b=>{
            const on=b.dataset.theme===choice.theme;
            b.classList.toggle('on',on);b.setAttribute('aria-pressed',on)
        });
        all('[data-accent]').forEach(b=>{
            const key=b.dataset.accent,on=key===choice.accent;
            b.classList.toggle('on',on);b.setAttribute('aria-pressed',on);
            b.style.setProperty('--sw',accents[key][dark?1:2]);
        });
        $('zoom').value=choice.zoom;
        $('dense').checked=choice.compactRows;
        $('toneName').textContent=accents[choice.accent][0];
    }
}
osDark.addEventListener('change',()=>{if(prefs)applyLook(draft||prefs)});
function settings(section=0){
    if(draft)return;
    modal('设置',`<div class="configNav">
        <button data-config="0">${ic('palette')}外观</button>
        <button data-config="1">${ic('sliders')}通用</button>
        <button data-config="2">${ic('inbox')}AI 协同</button>
    </div><div class="configBody">
    <div data-panel="0">
      <h3>主题</h3>
      <div class="themes">${[['dark','深色'],['light','浅色'],['system','跟随系统']].map(([key,name])=>
        '<button data-theme="'+key+'"><div class="sample '+key+'"><i></i><em></em><span></span></div>'+name+'</button>').join('')}</div>
      <div class="option"><div><b>强调色</b><small id="toneName"></small></div><div id="accents">
        ${Object.entries(accents).map(([key,[name]])=>'<button data-accent="'+key+'" aria-label="'+name+'" title="'+name+'"></button>').join('')}</div></div>
      <label class="option"><div><b>界面缩放</b><small id="scaleHint">相对于窗口自适应大小</small></div>
        <select class="inp" id="zoom">${[85,90,100,110,120,125].map(x=>'<option value="'+x+'">'+x+'%</option>').join('')}</select></label>
      <label class="option"><div><b>紧凑列表</b><small>减少目录、文件、待办和消息的行间距</small></div><input type="checkbox" id="dense"></label>
    </div>
    <div data-panel="1">
      <label class="option"><b>启动时打开</b><select id="startPage" class="inp">
        <option value="desk">工作台</option><option value="inbox">AI 协同</option></select></label>
      <div class="option"><div><b>本地数据目录</b><small class="mono">${safe(dataDir)}</small></div><button class="soft" id="dataDir">打开目录</button></div>
      <div class="option"><div><b>Nexus Studio</b><small>Windows x64 · 版本 1.2.0</small></div><small>设置仅保存在本机</small></div>
    </div>
    <div data-panel="2">
      <label class="option"><div><b>Orca 通知来源</b><small id="botStatus">正在读取机器人列表…</small></div>
        <select class="inp" id="bot"><option>${safe(prefs.bot)}</option></select></label>
      <label class="option"><div><b>自动刷新</b><small>工作台或 AI 协同在前台时，每两分钟刷新一次</small></div><input id="auto" type="checkbox"></label>
      <p class="small">收件箱显示所选机器人的事项、最近回复和 Orca 管理的 Codex 会话。关闭自动刷新后，仍可手动刷新。</p>
    </div></div>`+ending('保存设置','<button id="restoreLook">恢复默认外观</button>'));
    const dialog=$('dialog');
    dialog.classList.add('config');
    draft={...defaultLook,theme:prefs.theme||'dark',accent:prefs.accent||'violet',zoom:prefs.zoom||100,compactRows:!!prefs.compactRows};
    $('startPage').value=prefs.startInbox?'inbox':'desk';
    $('auto').checked=prefs.sync;
    const bot=$('bot');
    let loaded=false;
    async function loadBots(){
        if(loaded)return;
        loaded=true;
        try{
            const bots=await rpc('bots');
            if(!bot.isConnected)return;
            html('bot',[...new Set([prefs.bot,...bots])].map(s=>'<option>'+safe(s)+'</option>').join(''));
            $('botStatus').textContent='本机已连接 · '+bots.length+' 个机器人';
        }catch(e){if(bot.isConnected)$('botStatus').textContent=e.message}
    }
    function switchTab(i){
        all('[data-config]').forEach(b=>b.classList.toggle('on',+b.dataset.config===i));
        all('[data-panel]').forEach(el=>el.hidden=+el.dataset.panel!==i);
        $('restoreLook').hidden=i!==0;
        document.querySelector('.configBody').scrollTop=0;
        if(i===2)loadBots();
    }
    wire('config',switchTab);
    switchTab(section);
    all('[data-theme]').forEach(b=>b.onclick=()=>{draft.theme=b.dataset.theme;applyLook(draft)});
    all('[data-accent]').forEach(b=>b.onclick=()=>{draft.accent=b.dataset.accent;applyLook(draft)});
    $('zoom').onchange=e=>{draft.zoom=+e.target.value;applyLook(draft)};
    $('dense').onchange=e=>{draft.compactRows=e.target.checked;applyLook(draft)};
    action('restoreLook',()=>{Object.assign(draft,defaultLook);applyLook(draft)});
    action('dataDir',()=>rpc('dataDir'));
    applyLook(draft);
    onAccept(async()=>{
        const changed=prefs.bot!==bot.value;
        const next={theme:draft.theme,accent:draft.accent,compactRows:draft.compactRows,zoom:draft.zoom,
            bot:bot.value,sync:$('auto').checked,startInbox:$('startPage').value==='inbox'};
        await save('settings',next);
        closeModal();
        if(changed){feed={items:[],errors:[],time:0};box=channel=0;$('mailQuery').value=''}
        drawFeed(changed);
        if(prefs.sync&&(changed||Date.now()-feed.time>120000))sync();
        notice('设置已保存');
    });
}
action('settings',()=>settings());
action('botSettings',()=>settings(2));
action('help',()=>modal('Nexus Studio · v1.2.0','<p>工作台管理文件和个人待办。双击打开内容，右键可收藏、复制路径或关联待办。添加文件会复制原件，重名时自动编号。</p><p>AI 协同提供独立的收件箱。可按状态和来源筛选，打开消息后标记已读或转为个人待办。</p><p>按 Ctrl + , 打开设置，调整外观、默认启动页和通知来源。</p><p>场景工具箱可体验资产体检、批量处理、场景巡检、氛围管理和漫游辅助。关系图谱、场景工具箱与性能分析使用示例数据，退出后重置，不写入 UE 工程。</p>'));
async function show(i){
    page=i;hideMenu();
    const demo=i!==0&&i!==3;
    app.classList.toggle('inDemo',demo);
    $('desk').hidden=i!==0;
    $('mailarea').hidden=i!==3;
    $('activity').hidden=$('fileSep').hidden=i!==0;
    $('searchHint').textContent=i===3?'Ctrl F 搜索消息':'Ctrl F 搜索';
    for(const button of all('header nav button')){
        const active=button.id==='p'+i;
        button.classList.toggle('on',active);
        button.setAttribute('aria-current',active?'page':'false');
    }
    const graph=$('graphFrame');
    graph.style.display=i===1?'block':'none';
    $('scenePage').hidden=i!==2&&i!==4;
    if(i===1&&!graph.srcdoc)graph.srcdoc=await rpc('demo',{page:'graph'});
    if(i===2||i===4)sceneTools.open(i===4);
    if(!demo&&prefs&&Date.now()-feed.time>120000)sync();
}
for(const button of all('header nav button'))action(button.id,()=>show(Number(button.id.slice(1))));
function fit(){
    const w=innerWidth||1440,h=innerHeight||900,ratio=(draft?.zoom||prefs?.zoom||100)/100;
    const z=Math.min(ratio*Math.min(1,w/1180),w/980,h/498);
    app.style.zoom=z;app.style.width=w/z+'px';app.style.height=h/z+'px';
    app.classList.toggle('compact',w/z<1390);app.classList.toggle('narrow',w/z<1160);
    if($('scaleHint'))$('scaleHint').textContent=z+.001<ratio*Math.min(1,w/1180)?'已按当前窗口大小限制缩放':'相对于窗口自适应大小';
}
document.addEventListener('keydown',e=>{
    if(e.key==='Escape'){closeModal();hideMenu();return}
    if($('pop').style.display==='flex')return;
    if(e.ctrlKey&&e.key===','){e.preventDefault();settings();return}
    if(page===2&&e.ctrlKey&&e.key.toLowerCase()==='f'&&$('assetQuery')?.offsetWidth){
        e.preventDefault();$('assetQuery').focus();$('assetQuery').select();return
    }
    if(page===3){
        if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();$('mailQuery').focus();$('mailQuery').select()}
        if(e.key==='F5'){e.preventDefault();sync(true)}
        return
    }
    if(page!==0)return;
    if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();$('q').focus();$('q').select()}
    if(e.key==='F5'){e.preventDefault();$('refresh').click()}
    if(e.target.matches('input,textarea,select,button'))return;
    if(e.key==='Enter'&&sel)openEntry(sel);
    if(e.key==='F2'&&sel&&!sel.isDir)nameDlg(sel);
    if(e.altKey&&e.key==='ArrowLeft')$('back').click();
    if(e.altKey&&e.key==='ArrowRight')$('forward').click()
});
async function boot(){
    fit();let r=await rpc('init');testMode=r.test;snapshot(r.snapshot);applyLook(prefs);drawJobs();drawFeed();show(prefs.startInbox?3:0);
    await visit(prefs.last,false);ready=true;
    if(r.snapshot.warning)modal('本地数据恢复','<p>'+safe(r.snapshot.warning)+'</p>');
    for(let pl of roots)if(pl.default&&pl.available&&!treeCache.has(pl.path)){await expand(pl.path).catch(()=>{});drawTree()}
    if(!testMode){
        setInterval(()=>sync(),120000);
        window.addEventListener('focus',()=>{if(Date.now()-feed.time>120000)sync()});
    }
}
window.addEventListener('resize',fit);boot().catch(e=>{window.lastError=e.message;modal('无法打开工作台','<p>'+safe(e.message)+'</p>')});