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
function closeModal(){$('pop').style.display='none';html('dialog','')}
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
async function save(cmd,args){let v=await rpc(cmd,args);snapshot(v)}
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
let feed={items:[],errors:[],time:0},mailMode=0,syncing=false;
function drawFeed(){
    const modes=['全部','待处理','Orca','Codex'],statuses=['待处理','进行中','即将进行','等待中','新回复','已完成'];
    html('notifytabs',tab(modes,mailMode,'mt'));wire('mt',n=>{mailMode=n;$('msgState').selectedIndex=0;drawFeed();$('mail').scrollTop=0});
    const unread=n=>!prefs.seen.includes(n.id),needs=feed.items.filter(n=>n.status==='待处理').length;
    $('needs').textContent=needs+' 待处理';$('needs').style.color=needs?'#ffc077':'#98a2b4';
    $('bell').classList.toggle('done',!feed.items.some(n=>n.status==='待处理'&&unread(n)));
    const status=$('msgState').value;
    let data=feed.items.filter(n=>(mailMode===0||n.who===modes[mailMode]||n.status===modes[mailMode])&&(status==='所有状态'||status===n.status||status==='未读'&&unread(n)));
    data.sort((a,b)=>Number(b.status==='待处理')-Number(a.status==='待处理')||Number(unread(b))-Number(unread(a))||b.time-a.time);
    $('feedTotal').textContent=data.length+' 条';
    let list=data.map((n,i)=>{
        const c=['#ffbd80','#7dc5ff','#b5a2ff','#e2c582','#8fd8c7','#79d5af'][statuses.indexOf(n.status)]||'#b0bacb';
        return '<button data-msg="'+i+'" class="msg '+(n.status==='待处理'?'wait ':'')+(unread(n)?'':'read')+'"><div class="bt"><span class="row">'+badge(n.who==='Orca'?'flow':'code',n.who==='Orca'?'#bbabff':'#63d9be')+'<b>'+safe(n.who)+'</b><small>'+fmtDate(n.time,false)+'</small>'+(unread(n)?'<span class="dot"></span>':'')+'</span><span class="chip" style="color:'+c+'">'+safe(n.status)+'</span></div><span class="cut">'+safe(n.title)+'</span>'+(n.body?'<span class="summary">'+safe(n.body.slice(0,145))+'</span>':'')+'</button>'
    }).join('');
    let warning=feed.errors.length?'<button class="warn small" id="feedError" style="white-space:normal">部分来源不可用 · 查看详情</button>':'';
    html('mail',warning+(list||empty(!feed.time?(syncing?'读取本机 Orca…':'点击刷新读取本机动态'):feed.errors.length&&feed.items.length===0?'未连接到 Orca，工作台仍可使用':'没有匹配的通知','inbox')));
    if($('feedError'))action('feedError',()=>modal('来源状态','<p>'+safe(feed.errors.join('\n'))+'</p>'));
    wire('msg',i=>messageDlg(data[i]));
    $('syncstamp').textContent=syncing?'同步中…':feed.time?'上次刷新 '+fmtDate(feed.time)+' · '+(prefs.sync?'前台自动刷新':'手动刷新'):'本地只读来源'
}
$('msgState').onchange=drawFeed;
function messageDlg(n){
    const read=prefs.seen.includes(n.id);
    modal(n.who+' · '+n.status,'<p class="sm">'+safe(n.bot||(n.who==='Orca'?prefs.bot:'Orca 中的 Codex'))+' · '+fmtDate(n.time)+'</p><h2 style="user-select:text">'+safe(n.title)+'</h2><p class="body">'+safe(n.body||'该来源只提供了当前的任务状态。')+'</p><small>标记只在本机生效，不会回复、关闭或变更源任务。</small><div class="end">'+(n.chat?'<button id="openChat" class="soft">在 Orca 中打开</button>':'')+'<button class="soft" id="read">'+(read?'设为未读':'标为已读')+'</button><button class="primary" id="toJob">转为待办</button></div>');
    if(n.chat)action('openChat',async()=>{await rpc('chat',{id:n.id});closeModal()});
    action('read',async()=>{await save('seen',{id:n.id,read:!read});closeModal();drawFeed()});
    action('toJob',()=>{let exists=prefs.todos.find(t=>t.source===n.id&&!t.done);todoDlg(exists||{title:n.title.slice(0,300),important:n.status==='待处理',source:n.id})})
}
async function sync(manual=false){
    if(syncing||testMode||(!manual&&(!prefs.sync||document.hidden||page!==0)))return;
    syncing=true;$('refreshMail').disabled=true;drawFeed();
    const bot=prefs.bot;
    try{let result=await rpc('sync');if(prefs.bot===bot)feed=result}
    catch(e){feed.errors=[e.message]}
    finally{syncing=false;$('refreshMail').disabled=false;drawFeed();if(prefs.bot!==bot&&prefs.sync)sync()}
}
action('refreshMail',()=>sync(true));action('bell',()=>{show(0);mailMode=1;$('msgState').selectedIndex=0;drawFeed();$('mail').scrollTop=0});
action('settings',async()=>{
    modal('工作台设置','<label class="form">Orca 通知来源<select class="inp" id="bot"><option>'+safe(prefs.bot)+'</option></select></label><label class="row"><input id="auto" type="checkbox" '+(prefs.sync?'checked':'')+'>工作台显示时每两分钟刷新一次</label><p class="small">读取所选机器人的事项、最近回复和本机 Orca 管理的 Codex 会话。通知正文不保存到工作台数据文件。关闭自动刷新后，可手动刷新。</p><div class="box"><div class="grow"><b>本地记录</b><div class="mono dim">'+safe(dataDir)+'</div></div><button class="soft" id="dataDir">打开</button></div><small id="botStatus">正在读取机器人列表…</small>'+ending('保存设置'));
    action('dataDir',()=>rpc('dataDir'));
    onAccept(async()=>{let changed=prefs.bot!==$('bot').value;
        await save('settings',{bot:$('bot').value,sync:$('auto').checked});closeModal();$('source').textContent=prefs.bot;
        if(changed)feed={items:[],errors:[],time:0};drawFeed();if(prefs.sync)sync()
    });
    try{let bots=await rpc('bots');if($('bot')){html('bot',[...new Set([prefs.bot,...bots])].map(s=>'<option>'+safe(s)+'</option>').join(''));$('botStatus').textContent='本机已连接 · '+bots.length+' 个机器人'}}
    catch(e){if($('botStatus'))$('botStatus').textContent=e.message}
});
action('help',()=>modal('Nexus Studio · v1.0.1','<p>双击打开内容，右键可收藏、复制路径或关联待办。可执行程序和未列入可直接打开范围的文件只在资源管理器中定位。</p><p>“添加文件”将所选文件复制到当前目录。搜索默认在本层进行，选中“含子目录”可按名称递归查找。每次最多扫描 4 万项，显示 2 千项。隐藏项和系统项默认不显示。</p><p>工作台本地保存待办、收藏、最近打开记录和通知已读标记。通知来自本机 Orca，右上角可选择机器人。关系图谱和灯光与后期使用独立演示数据。</p>'));
async function show(i){
    page=i;app.classList.toggle('inDemo',!!i);hideMenu();
    for(let n=0;n<3;n++)$('p'+n).classList.toggle('on',i===n);
    let frames=[$('graphFrame'),$('lightFrame')];
    frames.forEach((f,j)=>f.style.display=i===j+1?'block':'none');
    if(!i){if(prefs&&Date.now()-feed.time>120000)sync();return}
    let f=frames[i-1];if(!f.srcdoc)f.srcdoc=await rpc('demo',{page:i===1?'graph':'light'})
}
for(let i=0;i<3;i++)action('p'+i,()=>show(i));
function fit(){
    let w=innerWidth||1440,z=Math.min(1,w/1180);
    app.style.zoom=z;app.style.width=(w/z)+'px';app.style.height=(innerHeight/z)+'px';app.classList.toggle('compact',w<1390)
}
document.addEventListener('keydown',e=>{
    if(e.key==='Escape'){closeModal();hideMenu();return}
    if(page!==0||$('pop').style.display==='flex')return;
    if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();$('q').focus();$('q').select()}
    if(e.key==='F5'){e.preventDefault();$('refresh').click()}
    if(e.target.matches('input,textarea,select,button'))return;
    if(e.key==='Enter'&&sel)openEntry(sel);
    if(e.key==='F2'&&sel&&!sel.isDir)nameDlg(sel);
    if(e.altKey&&e.key==='ArrowLeft')$('back').click();
    if(e.altKey&&e.key==='ArrowRight')$('forward').click()
});
async function boot(){
    fit();let r=await rpc('init');testMode=r.test;snapshot(r.snapshot);drawJobs();drawFeed();
    await visit(prefs.last,false);ready=true;
    if(r.snapshot.warning)modal('本地数据恢复','<p>'+safe(r.snapshot.warning)+'</p>');
    for(let pl of roots)if(pl.default&&pl.available&&!treeCache.has(pl.path)){await expand(pl.path).catch(()=>{});drawTree()}
    if(!testMode){
        sync();setInterval(()=>sync(),120000);
        window.addEventListener('focus',()=>{if(Date.now()-feed.time>120000)sync()});
    }
}
window.addEventListener('resize',fit);boot().catch(e=>{window.lastError=e.message;modal('无法打开工作台','<p>'+safe(e.message)+'</p>')});