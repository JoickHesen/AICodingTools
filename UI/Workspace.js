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
    wire('dir',i=>{visit(nodes[i].p);if(sides[0].overlay||!$('details').hidden)openLibrary()});
    wire('toggle',async(i,b,e)=>{e.stopPropagation();let p=nodes[i].p;if(opened.has(p))opened.delete(p);else{await expand(p)}drawTree()});
    all('[data-dir]').forEach(b=>b.oncontextmenu=e=>{
        let {p,rootItem}=nodes[b.dataset.dir], items=[['打开目录','folder',()=>shell(p,true)],['复制路径','copy',()=>copyPath(p)],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)]];
        items.push(['关联待办','check',()=>todoDlg({path:p,title:('处理 '+base(p)).slice(0,300)})]);
        if(rootItem&&!rootItem.default)items.push(['移除快捷入口','offpin',()=>removeRoot(p)]);
        menu(e,items)
    });
    drawPlaces()
}
async function expand(p){
    const d=await rpc('tree',{path:p});treeCache.set(p,d.files);opened.add(p);
}
function drawPlaces(){
    drawRecents();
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
}
async function pin(path){if(!path)return;await save('pin',{path});drawPlaces();notice(prefs.pins.includes(path)?'已收藏':'已取消收藏')}
async function removeRoot(p){
    modal('移除快捷入口','<p>只移除工作台入口和对应收藏，磁盘上的文件保持原样。</p><div class="box">'+safe(p)+'</div>'+ending('移除入口'));
    onAccept(async()=>{await save('removeRoot',{path:p});if(!roots.some(r=>under(previousFile,r.path)))previousFile='';if(!roots.some(r=>under(active,r.path)))active='';if(!roots.some(r=>under(partner,r.path)))partner='';paint();closeModal();opened.delete(p);historyBack=[];historyNext=[];await visit(prefs.last,false)})
}
action('addRoot',async()=>{let r=await rpc('addRoot');if(r){snapshot(r.snapshot);choosePlace(0);await visit(r.path)}});
function header(){
    let parts=breadParts(current);root=parts[0];
    $('folder').textContent=base(current);$('loc').textContent=current;$('loc').title=current;
    html('crumb',parts.map((p,i)=>'<button title="'+safe(p)+'" data-trail="'+i+'"><span class="cut">'+safe(base(p))+'</span></button>').join(ic('next')));
    $('crumb').scrollLeft=$('crumb').scrollWidth;wire('trail',i=>visit(parts[i]));$('up').disabled=parts.length<2;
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
    const r=await rpc('classify',{path:p});show(0);
    if(r){choosePlace(0);await visit(p);openLibrary();return}
    await locate(p)
}
function openEntry(f){if(f.link){notice('链接请从资源管理器打开');return}return f.isDir?visit(f.path):shell(f.path)}
function menuFor(e,f){
    const p=f.path;
    menu(e,[[f.isDir?'进入文件夹':'打开','go',()=>openEntry(f)],['在资源管理器中显示','folder',()=>shell(p,true)],['复制完整路径','copy',()=>copyPath(p)],['关联待办','check',()=>todoDlg({path:p,title:('处理 '+f.name).slice(0,300)})],[prefs.pins.includes(p)?'取消收藏':'收藏','fav',()=>pin(p)],...(!f.isDir?[['重命名文件','pencil',()=>nameDlg(f)]]:[])])
}
/* BOARD */
function renderFiles(){
    html('kinds',kinds.map(k=>'<option>'+k+'</option>').join(''));$('kinds').selectedIndex=category;
    display=rows.filter(f=>(!f.isDir||f.link||$('q').value.trim()||!treeCache.has(current))&&(category===0||f.kind===kinds[category])).sort((a,b)=>{
        if(a.isDir!==b.isDir)return a.isDir?-1:1;
        let v=typeof a[sortBy]==='string'?a[sortBy].localeCompare(b[sortBy],'zh-CN',{numeric:true}):a[sortBy]-b[sortBy];
        return v*(reverse?-1:1)
    });
    drawFiles()
}
function nameDlg(f=null){
    let path=current;
    const split=f?f.name.lastIndexOf('.'):-1,stem=f&&split>=0?f.name.slice(0,split):f?.name;
    modal(f?'重命名文件':'新建文件夹','<p>'+safe(f?f.path:path)+'</p><input class="inp" maxlength="180" id="editName" placeholder="输入名称">'+(f?'<p class="small">保留原扩展名。文件更名可能影响其他软件中的引用。</p>':'')+ending(f?'确认更名':'创建'));
    $('editName').value=stem||'';$('editName').select();$('editName').focus();
    $('editName').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)$('accept').click()};
    onAccept(async()=>{let p=await rpc(f?'rename':'newDir',{path:f?f.path:path,name:$('editName').value});closeModal();
       if(f){snapshot((await rpc('init')).snapshot);renamePreview(f.path,p);drawJobs()}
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
    $('pending').textContent=prefs.todos.filter(t=>!t.done).length;linkedJobs();
    let view=$('jobsView').selectedIndex;
    const today=day(),labels=['已逾期','今天','待处理','已完成'];
    const group=t=>t.done?3:!t.due||t.due>today?2:t.due===today?1:0;
    const data=prefs.todos.filter(t=>[true,!t.done,!t.done&&t.due&&t.due<=day(),t.done][view])
        .sort((a,b)=>group(a)-group(b)||Number(b.important)-Number(a.important)||(a.due||'9999').localeCompare(b.due||'9999')||b.created-a.created);
    html('joblist',data.map((t,i)=>(i&&group(data[i-1])===group(t)?'':'<h3 class="jobGroup">'+labels[group(t)]+'</h3>')+'<div class="job '+(t.done?'done':'')+'"><input type="checkbox" aria-label="完成待办" data-done="'+i+'" '+(t.done?'checked':'')+'><button class="grow" data-edit="'+i+'">'+(t.important?'<span class="gold">★</span>':'')+'<b>'+safe(t.title)+'</b></button>'+(t.path?'<button title="打开关联文件" class="i" data-attach="'+i+'">'+ic('link')+'</button>':'')+(t.due?'<span class="chip '+(t.due<day()&&!t.done?'over':'')+'">'+(t.due===day()?'今天':safe(t.due.slice(5)))+'</span>':'')+'</div>').join('')||'<p class="small dim" style="padding:10px 0">这里还没有待办</p>');
    wire('done',async(i,b)=>{try{await save('todo',{...data[i],done:b.checked})}finally{drawJobs()}});
    wire('edit',i=>todoDlg(data[i]));wire('attach',i=>openPlace(data[i].path))
}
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
    modal(t.id?'编辑待办':'新建待办','<label class="form">事项<textarea rows="3" class="inp" id="todoTitle" maxlength="300"></textarea></label>'+dueField()+'<label class="row"><input type="checkbox" id="high">标为重要</label>'+(t.path?'<div class="box"><span class="grow">'+safe(t.path)+'</span><button id="detach" class="i" title="解除关联">'+ic('close')+'</button></div>':'')+(t.source?'<p class="small">来自协作通知，仅在本机保存。</p>':'')+ending('保存',t.id?'<button class="danger" id="delete">删除待办</button><div class="grow"></div>':''));
    $('todoTitle').value=t.title||'';$('todoTitle').focus();const readDue=bindDue(t.due||'');$('high').checked=!!t.important;
    let path=t.path||'';
    if(t.path)action('detach',()=>{path='';$('detach').parentNode.remove()});
    if(t.id)action('delete',()=>{modal('删除个人待办','<p>'+safe(t.title)+'</p><p class="dim small">不会删除关联文件，也不会修改 Orca 事项。</p>'+ending('确认删除'));onAccept(async()=>{await save('deleteTodo',{id:t.id});closeModal();drawJobs()})});
    onAccept(async()=>{const due=readDue();if(due===null)return;await save('todo',{...t,path,title:$('todoTitle').value,due,important:$('high').checked});closeModal();$('jobsView').selectedIndex=0;drawJobs();notice('待办已保存')})
}
action('jobNew',()=>todoDlg());
async function quickSave(){let v=$('quick').value.trim();if(!v||$('quickSave').disabled)return;$('quickSave').disabled=true;try{await save('todo',{title:v});if($('quick').value.trim()===v)$('quick').value='';$('jobsView').selectedIndex=0;drawJobs();$('joblist').scrollTop=0}finally{$('quickSave').disabled=false}}
action('quickSave',quickSave);$('quick').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)quickSave()};
let feed={items:[],errors:[],time:0},syncing=false,box=0,channel=0,selectedMail='';
const boxes=[['全部','inbox'],['未读','unread'],['待处理','flag'],['进行中','pulse'],['即将进行','clock'],['等待中','pause'],['新回复','bell'],['已完成','check']];
let channels=[['全部来源']];
const drafts=new Map(),sendingTo=new Set(),sentNotes=new Map();
function agentType(n){return !n.who||n.who==='Orca'?'未知':n.who}
function threadKey(n){return n.session||n.chat||n.id}
function taskLabel(n){return n.title?.replace(/^#\d+\s+/,'').trim()||''}
function threadView(n){
    const title=taskLabel(n),key=threadKey(n);
    // Only group explicit project prefixes visually. Never use labels for routing.
    const category=title.match(/^([^｜|]{2,40})[｜|]/)?.[1]?.trim();
    const related=category?feed.items.filter(m=>taskLabel(m).split(/[｜|]/)[0].trim()===category&&taskLabel(m)!==title&&threadKey(m)!==key):[];
    const others=[...new Map(related.map(m=>[threadKey(m),m])).values()];
    const relatedView=others.length?`<details><summary>同项目 · ${safe(category)} · ${others.length} 个相关线程</summary>${others.map(m=>`<button class="thread" data-thread="${feed.items.indexOf(m)}">${safe(m.bot)} · ${safe(m.title)} · ${safe(threadKey(m).slice(0,8))}</button>`).join('')}</details>`:'';
    const group=feed.items.filter(m=>threadKey(m)===key||(title&&taskLabel(m)===title)).sort((a,b)=>a.time-b.time);
    const threads=new Map(group.map(m=>[threadKey(m),m]));
    const links=[...threads.values()].map(m=>`<button class="thread ${threadKey(m)===key?'on':''}" data-thread="${feed.items.indexOf(m)}">${safe(m.bot)} · ${safe(agentType(m))} · ${safe(threadKey(m).slice(0,8))}　${safe(m.title)}</button>`);
    const entries=group.filter(m=>threadKey(m)===key).map(m=>`<div class="entry ${m===n?'current':''}"><div class="byline">${safe(fmtDate(m.time))} · ${safe(m.status)} · ${safe(m.title)}</div><div class="body">${safe(m.body||'仅提供状态')}</div></div>`);
    return relatedView+(links.length>1?`<details open><summary>同名任务 · ${links.length} 个独立线程</summary>${links.join('')}</details>`:'')+entries.join('')+
        (n.session?'<details id="mailHistory"><summary>查看原会话最近对话</summary><div id="messages"></div></details>':'');
}
function composer(n,linked){
    const taskLabel=linked?'查看关联待办':'转为待办';
    const tools=`<button class="i" id="toJob" title="${taskLabel}" aria-label="${taskLabel}">${ic(linked?'check':'taskAdd')}</button>
        ${n.chat?'<button class="i" id="openChat" title="在 Orca 中打开" aria-label="在 Orca 中打开">'+ic('external')+'</button>':''}`;
    if(!n.session)return `<div class="compose"><div class="row replyTools">
        <small class="grow">无法核实原会话或此来源不支持回复，发送已停用。</small>${tools}</div></div>`;
    return `<div class="compose"><div class="byline">回复至 ${safe(n.bot)} · ${safe(agentType(n))} · ${safe(n.session)}</div>
        <div class="replyBox">
            <textarea id="reply" rows="3" maxlength="4000" aria-label="回复内容" placeholder="输入回复，点击发送后确认目标"></textarea>
            <div class="row replyTools">${tools}<button class="primary" id="send">发送</button></div>
        </div>
        <small id="receipt" role="status">${safe(sentNotes.get(n.session)||'草稿仅在当前窗口保留')}</small></div>`;
}
function bindThread(n){
    wire('thread',i=>{
        const m=feed.items[i];
        box=channel=0;$('mailQuery').value='';selectedMail=m.id;drawFeed();($('conversation')||$('reader')).scrollTop=0;
    });
    if(!n.session)return;
    const sid=n.session,id=n.id,field=$('reply'),send=$('send'),messages=$('messages');
    $('mailHistory').ontoggle=async e=>{
        if(!e.target.open||messages.textContent)return;
        messages.textContent='读取中…';
        try{
            const list=await rpc('history',{id,sid});
            messages.innerHTML=list.map(m=>`<div class="entry"><small>${safe(m.role==='user'?'提问':n.bot)}</small><div class="body">${safe(m.text)}</div></div>`).join('')||'没有可显示的消息';
        }catch(err){messages.textContent=err.message}
    };
    field.value=drafts.get(sid)||'';
    function update(){field.disabled=sendingTo.has(sid);send.disabled=field.disabled||!field.value.trim()}
    field.oninput=()=>{drafts.set(sid,field.value);update()};update();
    send.onclick=async()=>{
        const text=field.value.trim();
        if(!text||sendingTo.has(sid))return;
        sendingTo.add(sid);update();
        try{
            if(await rpc('send',{id,sid,text})){
                drafts.delete(sid);sentNotes.set(sid,'Orca 已接收 · 等待回复');
            }
        }catch(err){sentNotes.set(sid,err.message);notice(err.message)}
        finally{
            sendingTo.delete(sid);
            const current=feed.items.find(m=>m.id===selectedMail);
            if(current?.session===sid)readMail(current);
        }
    };
}
function getMailView(){
    const q=$('mailQuery').value.trim().toLowerCase(), seen=new Set(prefs.seen);
    const bySource=(n,i)=>!i||agentType(n)===channels[i][0];
    const byState=(n,i)=>!i||(i===1?!seen.has(n.id):n.status===boxes[i][0]);
    const matches=feed.items.filter(n=>!q||[n.title,n.body,n.bot,agentType(n)].some(v=>v?.toLowerCase().includes(q)));
    const scoped=matches.filter(n=>bySource(n,channel));
    const filtered=matches.filter(n=>byState(n,box));
    const rows=scoped.filter(n=>byState(n,box)).sort((a,b)=>b.time-a.time);
    return {seen,rows,counts:boxes.map((_,i)=>scoped.filter(n=>byState(n,i)).length),
        sources:channels.map((_,i)=>filtered.filter(n=>bySource(n,i)).length)};
}
function mailOrigin(n){
    return '<b class="cut">'+safe(n.bot||'未标明角色')+'</b><span class="dim">'+safe(agentType(n))+'</span>';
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
    html('reader',`<div id="conversation"><div class="sender row">${mailOrigin(n)}${stateLabel(n)}<span class="grow"></span>
        <button id="read" class="soft">${ic('unread')}${read?'设为未读':'标为已读'}</button></div>
        <h1>${safe(title)}</h1>
        ${threadView(n)}</div>
        ${n.session?'<div class="split horizontal" id="replySplit"></div>':''}
        ${composer(n,linked)}`);
    if(n.session)bindSplit('replySplit','reader',()=>document.querySelector('#reader .compose'),'对话与回复',true,true);
    bindThread(n);
    if(n.chat)action('openChat',()=>rpc('chat',{id:n.id}));
    action('read',async e=>{
        const btn=e.currentTarget;btn.disabled=true;
        try {await save('seen',{id:n.id,read:!read});drawFeed()}
        finally{btn.disabled=false}
    });
    action('toJob',()=>todoDlg(linked||{title:title.slice(0,300),important:n.status==='待处理',source:n.id}));
}
function filterPopup(open){
    $('filterPopup').hidden=!open;
    $('filterMail').setAttribute('aria-expanded',String(open));
}
action('filterMail',()=>filterPopup($('filterPopup').hidden));
action('finishFilters',()=>filterPopup(false));
action('clearFilters',()=>{box=channel=0;drawFeed(true)});
document.addEventListener('pointerdown',e=>{
    if(!$('filterPopup').hidden&&!e.target.closest('#filterPopup,#filterMail'))filterPopup(false)
});
function drawFeed(reset=false){
    if($('replySplit')?.classList.contains('drag')){
        $('replySplit').addEventListener('lostpointercapture',()=>drawFeed(reset),{once:true});
        return
    }
    const previousType=channels[channel]?.[0];
    channels=[['全部来源'],...[...new Set(feed.items.map(agentType))].map(t=>[t])];
    channel=Math.max(0,channels.findIndex(([t])=>t===previousType));
    const {seen,rows,counts,sources}=getMailView();
    const unread=feed.items.reduce((n,m)=>n+Number(!seen.has(m.id)),0);
    $('inboxCount').textContent=unread>99?'99+':String(unread);
    $('inboxCount').hidden=!unread;
    $('p3').title='AI 协同 · '+unread+' 条未读';
    const rail=(id,items,selected,amounts,choose)=>{
        html(id,items.map(([label,icon],i)=>`<button class="filter ${i===selected?'on':''}" data-${id}="${i}" aria-pressed="${i===selected}">${safe(label)}<b>${amounts[i]}</b></button>`).join(''));
        wire(id,i=>{choose(i);drawFeed(true)});
    };
    rail('boxes',boxes.slice(0,3),box,counts,i=>box=i);
    const options=(items,amounts,start)=>items.slice(start).map(([label],i)=>'<option value="'+(i+start)+'">'+safe(label)+' · '+amounts[i+start]+'</option>').join('');
    html('channels',options(channels,sources,0));$('channels').value=channel;
    $('channels').onchange=e=>{channel=Number(e.target.value);drawFeed(true)};
    html('moreStates',options(boxes,counts,0));
    $('moreStates').value=box;
    $('moreStates').classList.toggle('on',box>=3);
    $('moreStates').onchange=e=>{box=Number(e.target.value);drawFeed(true)};
    $('appliedFilters').hidden=box<3&&!channel;
    html('appliedFilters',[[box>=3?boxes[box][0]:'',0],[channel?channels[channel][0]:'',1]].map(([v,i])=>v?'<button data-removefilter="'+i+'" title="清除 '+safe(v)+'"><span class="cut">'+safe(v)+'</span>'+ic('close')+'</button>':'').join(''));
    wire('removefilter',i=>{if(i)channel=0;else box=0;drawFeed(true)});
    $('filterMail').classList.toggle('on',!$('appliedFilters').hidden);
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
      <div class="subject cut">${safe(n.body||n.title)}</div><span class="snippet">${safe(n.body?n.title:'')}</span></button>`).join('')||
      empty(syncing?'正在读取消息…':feed.items.length?'没有匹配的消息':feed.time?'暂无消息':'点击刷新读取消息','inbox'));
    $('mail').scrollTop=keep;
    wire('msg',(i,b)=>{
        if(app.classList.contains('slim'))$('mailarea').classList.add('reading');
        selectedMail=rows[i].id;
        all('[data-msg]').forEach(el=>{el.classList.toggle('active',el===b);el.setAttribute('aria-current',el===b)});
        readMail(rows[i]);($('conversation')||$('reader')).scrollTop=0;
    });
    const oldScroll=reset||previous!==selectedMail?0:($('conversation')||$('reader')).scrollTop;
    readMail(selection);
    ($('conversation')||$('reader')).scrollTop=oldScroll;
    $('refreshMail').title='刷新 (F5) · '+(syncing?'正在刷新…':(feed.time?fmtDate(feed.time)+' · ':'')+(prefs.sync?'每 2 分钟刷新':'手动刷新'));
}
async function sync(manual=false){
    if(syncing||testMode||(!manual&&(!prefs.sync||document.hidden||![0,3].includes(page))))return;
    syncing=true;$('refreshMail').disabled=true;$('refreshMail').title='正在刷新…';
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
const defaultLook={theme:'system',accent:'violet',zoom:100,compactRows:false};
const accents={violet:['紫藤','#bba7ff','#6643c4'],blue:['湖蓝','#85bcff','#1f63c4'],jade:['松绿','#6fdac3','#087460'],amber:['琥珀','#f7ba76','#98500d'],rose:['玫瑰','#fb9db5','#b22b56']};
const osDark=matchMedia('(prefers-color-scheme:dark)');
let draft=null;
function applyLook(choice){
    const theme=normalizeTheme(choice.theme);
    const dark=theme==='system'?osDark.matches:theme==='dark';
    app.style.colorScheme=dark?'dark':'light';
    if(app.dataset.tone!==(dark?'dark':'light'))rpc('titlebar',{dark}).catch(()=>{});
    const [,night,dayColor]=accents[choice.accent]||accents.violet;
    app.dataset.tone=dark?'dark':'light';
    app.dataset.density=choice.compactRows?'compact':'normal';
    app.style.setProperty('--darkAccent',night);
    app.style.setProperty('--lightAccent',dayColor);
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
      <div class="option"><div><b>Nexus Studio</b><small>Windows x64 · 版本 1.3.0</small></div><small>设置仅保存在本机</small></div>
    </div>
    <div data-panel="2">
      <p class="small">通过本机 Orca 汇集全部可访问角色和工作区会话，按实际智能体筛选。仅能向已核实的原聊天发送。</p>
      <label class="option"><div><b>自动刷新</b><small>工作台或 AI 协同在前台时，每两分钟刷新一次</small></div><input id="auto" type="checkbox"></label>

    </div></div>`+ending('保存设置','<button id="restoreLook">恢复默认外观</button>'));
    const dialog=$('dialog');
    dialog.classList.add('config');
    draft={...defaultLook,theme:normalizeTheme(prefs.theme),accent:prefs.accent||'violet',zoom:prefs.zoom||100,compactRows:!!prefs.compactRows};
    $('startPage').value=prefs.startInbox?'inbox':'desk';
    $('auto').checked=prefs.sync;
    function switchTab(i){
        all('[data-config]').forEach(b=>b.classList.toggle('on',+b.dataset.config===i));
        all('[data-panel]').forEach(el=>el.hidden=+el.dataset.panel!==i);
        $('restoreLook').hidden=i!==0;
        document.querySelector('.configBody').scrollTop=0;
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
        const next={theme:draft.theme,accent:draft.accent,compactRows:draft.compactRows,zoom:draft.zoom,
            bot:prefs.bot||"全部",sync:$('auto').checked,startInbox:$('startPage').value==='inbox'};
        await save('settings',next);
        closeModal();
        drawFeed();
        if(prefs.sync&&Date.now()-feed.time>120000)sync();
        notice('设置已保存');
    });
}
action('settings',()=>settings());
action('mailBack',()=>$('mailarea').classList.remove('reading'));
action('botSettings',()=>settings(2));
action('help',()=>modal('Nexus Studio · v1.3.0','<p>工作台单击预览，使用属性栏外部打开。我的待办位于工作文件下方，点击标题可折叠。右键可收藏、复制路径或关联待办。添加文件会复制原件，重名时自动编号。</p><p>AI 协同提供独立的收件箱。可按状态和来源筛选，打开消息后标记已读或转为个人待办。</p><p>按 Ctrl + , 打开设置，调整外观、默认启动页和通知来源。</p><p>场景工具箱可体验资产体检、批量处理、场景巡检、氛围管理和漫游辅助。关系图谱、场景工具箱与性能分析使用示例数据，退出后重置，不写入 UE 工程。</p>'));
async function show(i){
    const jobs=i===5;
    if(jobs)i=0;
    page=i;hideMenu();filterPopup(false);
    if(jobs){openLibrary();toggleTasks(true)}
    $('mailarea').classList.remove('reading');
    const demo=i!==0&&i!==3;
    if(i!==0){endFocus();all('#stage video,#stage audio').forEach(x=>x.pause())}
    fit();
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
    const z=(page===0||page===3)&&w<980?Math.min(ratio,w/355,h/400):Math.min(ratio*Math.min(1,w/1180),w/980,h/498);
    app.style.zoom=z;app.style.width=w/z+'px';app.style.height=h/z+'px';
    app.classList.toggle('compact',w/z<1390);app.classList.toggle('narrow',w/z<1160);
    boardLayout(w/z);
    if($('scaleHint'))$('scaleHint').textContent=z+.001<ratio*Math.min(1,w/1180)?'已按当前窗口大小限制缩放':'相对于窗口自适应大小';
}
document.addEventListener('keydown',e=>{
    if(e.key==='Escape'){if($('pop').style.display!=='flex'){filterPopup(false);endFocus();hideDrawer();$('mailarea').classList.remove('reading')}closeModal();hideMenu();return}
    if($('pop').style.display==='flex')return;
    if(e.ctrlKey&&e.key===','){e.preventDefault();settings();return}
    if(page===2&&e.ctrlKey&&e.key.toLowerCase()==='f'&&$('assetQuery')?.offsetWidth){
        e.preventDefault();$('assetQuery').focus();$('assetQuery').select();return
    }
    if(page===3){
        if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();$('mailarea').classList.remove('reading');$('mailQuery').focus();$('mailQuery').select()}
        if(e.key==='F5'){e.preventDefault();sync(true)}
        return
    }
    if(page!==0)return;
    if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();openLibrary();$('q').focus();$('q').select()}
    if(e.key==='F5'){e.preventDefault();$('refresh').click()}
    if(e.target.matches('input,textarea,select,button'))return;
    if(e.key==='Enter'&&sel)openEntry(sel);
    if(e.key==='F2'&&sel&&!sel.isDir)nameDlg(sel);
    if(e.altKey&&e.key==='ArrowLeft')$('back').click();
    if(e.altKey&&e.key==='ArrowRight')$('forward').click()
});
async function boot(){
    fit();let r=await rpc('init');testMode=r.test;snapshot(r.snapshot);restoreProportions(prefs.ratios);applyLook(prefs);drawJobs();drawFeed();show(!r.samples&&prefs.startInbox?3:0);
    await visit(r.samples||prefs.last,false);paint();ready=true;
    if(r.samples){
        const initial=rows.find(f=>f.name==='sample.ai');
        if(initial)preview(initial.path)
    }
    if(r.snapshot.warning)modal('本地数据恢复','<p>'+safe(r.snapshot.warning)+'</p>');
    for(let pl of roots)if(pl.default&&pl.available&&!treeCache.has(pl.path)){await expand(pl.path).catch(()=>{});drawTree()}
    if(!testMode){
        setInterval(()=>sync(),120000);
        window.addEventListener('focus',()=>{if(Date.now()-feed.time>120000)sync()});
    }
}
window.addEventListener('resize',fit);boot().catch(e=>{window.lastError=e.message;modal('无法打开工作台','<p>'+safe(e.message)+'</p>')});
