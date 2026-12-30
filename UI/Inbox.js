let projectFilter='',threadGroups=new Map();
const groupOf=n=>threadGroups.get(threadKey(n))||[n];
const projectKey=n=>n.scope?.split('::')[0]||n.bot||'未分类';
function projectName(n){
    return n.project||n.scope?.split('::')[1]?.split(/[\\/]/).pop()||n.bot||'未分类'
}
const summaryText=s=>(s||'').replace(/!?\[([^\]\n]{1,300})\]\([^)]+\)/g,'$1').replace(/[*#\x60]+/g,'').replace(/\s+/g,' ').trim();
function sessionTitle(n){
    const title=summaryText(n.title);
    return (!title||title==='未命名会话'||/[：:]\s*\d+[。.]?$/.test(title))?
        summaryText(n.body).slice(0,46)||title||'未命名会话':title
}
function richText(source){
    // Escape message text first. Never parse supplied HTML or fetch remote resources.
    function inline(s){
        return safe(s).replace(/\x60([^\x60\n]+)\x60|\*\*([^*\n]+)\*\*|\[([^\]\n]{1,300})\]\(([^)\n]+)\)/g,
            (_,code,strong,label,url)=>code?'<code>'+code+'</code>':strong?'<strong>'+strong+'</strong>':
            /^(https?:\/\/|file:\/\/\/[a-z]:\/)/i.test(url)?'<button class="ref" data-reference="'+url+'" title="'+url+'">'+label+'</button>':
            '<span class="ref">'+label+'</span> <span class="url">'+url+'</span>')
    }
    const lines=source.replace(/\r/g,'').split('\n'),out=[];
    const cells=s=>s.trim().replace(/^\||\|$/g,'').split('|').map(c=>inline(c.trim()));
    for(let i=0;i<lines.length;i++){
        const line=lines[i],head=line.match(/^#{1,6}\s+(.+)/),bullet=line.match(/^\s*([-+*]|\d+[.)])\s+(.+)/);
        if(line.startsWith('\x60\x60\x60')){
            const block=[];
            while(++i<lines.length&&!lines[i].startsWith('\x60\x60\x60'))block.push(lines[i]);
            out.push('<pre>'+safe(block.join('\n'))+'</pre>')
        }else if(line.includes('|')&&/^[| :\-]+$/.test(lines[i+1]||'')&&lines[i+1].includes('---')){
            let table='<table><tr><th>'+cells(line).join('</th><th>')+'</th></tr>';i++;
            while(lines[i+1]?.includes('|'))table+='<tr><td>'+cells(lines[++i]).join('</td><td>')+'</td></tr>';
            out.push('<div class="tableScroll">'+table+'</table></div>')
        }else if(head)out.push('<h4>'+inline(head[1])+'</h4>');
        else if(bullet)out.push('<div class="bullet"><span>'+(bullet[1].length===1?'•':bullet[1])+'</span><div>'+inline(bullet[2])+'</div></div>');
        else if(line.trim())out.push('<div>'+inline(line)+'</div>');
        else if(out.length)out.push('<div class="gap"></div>')
    }
    return out.join('')
}
function groupedRows(){
    threadGroups=new Map();
    for(const n of [...feed.items].sort((a,b)=>b.time-a.time)){
        const key=threadKey(n);
        if(!threadGroups.has(key))threadGroups.set(key,[]);
        threadGroups.get(key).push(n)
    }
    return [...threadGroups.values()].map(g=>g.find(n=>n.status==='待处理')||g[0])
}
function getMailView(){
    const q=$('mailQuery').value.trim().toLowerCase(),seen=new Set(prefs.seen);
    const threads=groupedRows();
    const unread=n=>groupOf(n).some(m=>!seen.has(m.id));
    const matches=threads.filter(n=>!q||groupOf(n).some(m=>[m.title,m.body,m.bot,projectName(m),agentType(m)].some(v=>v?.toLowerCase().includes(q))));
    const bySource=(n,i)=>!i||agentType(n)===channels[i][0];
    const byState=(n,i)=>{
        if(i===11)return archived(n);
        if(archived(n))return false;
        if(i===1)return unread(n);
        if(i===8)return flagsFor(n).favorite;
        if(i===9)return reviewable(n)&&!accepted(n);
        if(i===10)return accepted(n);
        return !i||n.status===boxes[i][0]
    };
    const projects=new Map(threads.map(n=>[projectKey(n),n]));
    if(!projects.has(projectFilter))projectFilter='';
    const scoped=matches.filter(n=>!projectFilter||projectKey(n)===projectFilter);
    const rows=scoped.filter(n=>bySource(n,channel)&&byState(n,box)).sort((a,b)=>Number(!!flagsFor(b).pinned)-Number(!!flagsFor(a).pinned));
    const names=[...projects.values()].map(projectName);
    const options=[['','全部项目',matches.length],...[...projects].map(([key,n])=>{
        let name=projectName(n);
        if(names.indexOf(name)!==names.lastIndexOf(name))name+=' · '+(n.scope?.split('::')[1]||key.slice(-6));
        return [key,name,matches.filter(m=>projectKey(m)===key).length]
    }).sort((a,b)=>b[2]-a[2]||a[1].localeCompare(b[1]))];
    return {rows,unread,options,pending:threads.filter(n=>!archived(n)&&n.status==='待处理').length,
        counts:boxes.map((_,i)=>scoped.filter(n=>bySource(n,channel)&&byState(n,i)).length),
        sources:channels.map((_,i)=>scoped.filter(n=>byState(n,box)&&bySource(n,i)).length)}
}
function drawNavigation(options,counts,sources){
    const nav=(id,items,choose)=>{
        html(id,items.map(([label,count,on,icon],i)=>'<button data-'+id.toLowerCase()+'="'+i+'" title="'+safe(label)+'" aria-pressed="'+on+'">'+ic(icon)+'<span class="cut grow">'+safe(label)+'</span><small>'+count+'</small></button>').join(''));
        wire(id.toLowerCase(),i=>{choose(i);drawFeed(true)})
    };
    const states=[0,2,9,3,5,10,8,11];
    nav('statusNav',states.map(i=>[i?boxes[i][0]:'全部会话',counts[i],box===i,boxes[i][1]]),i=>box=states[i]);
    nav('projectNav',options.map(([key,label,count])=>[label,count,key===projectFilter,'folder']),i=>projectFilter=options[i][0]);
    nav('agentNav',channels.map(([label],i)=>[i?label:'全部智能体',sources[i],i===channel,'monitor']),i=>channel=i);
    html('projectFilter',options.map(([key,label,count])=>'<option value="'+safe(key)+'">'+safe(label)+' · '+count+'</option>').join(''));
    $('projectFilter').value=projectFilter;
    $('projectFilter').onchange=e=>{projectFilter=e.target.value;drawFeed(true)}
}
action('hideProjects',()=>$('mailarea').classList.add('noProjects'));
action('showProjects',()=>$('mailarea').classList.remove('noProjects'));
$('reader').addEventListener('click',e=>{
    const url=e.target.closest('[data-reference]')?.dataset.reference;
    if(!url)return;
    const local=/^file:/i.test(url);
    if(local)return showDelivery(url,e.target.closest('[data-reference]').textContent);
    modal('在浏览器中打开？','<p class="mono">'+safe(url)+'</p>'+ending('打开网页'));
    onAccept(async()=>{await rpc('reference',{url});closeModal()})
});
let historyTimer,autoReadTimer;
function loadConversation(n,readHistory=rpc){
    clearTimeout(historyTimer);
    const messages=$('messages'),pane=$('conversation');
    if(!messages||page!==3||testMode&&readHistory===rpc||app.classList.contains('slim')&&!$('mailarea').classList.contains('reading'))return;
    historyTimer=setTimeout(async()=>{
        if(!messages.isConnected||page!==3)return;
        try{
            const list=await readHistory('history',{id:n.id,sid:n.session});
            if(!messages.isConnected||page!==3)return;
            if(!list.length){messages.textContent='暂无可显示的历史消息';return}
            messages.innerHTML=list.map(m=>{
                const mine=m.role==='user';
                const sender=mine?'':'<b>'+safe(agentType(n))+'</b>';
                return '<div class="turn'+(mine?' mine':'')+'">'+sender+'<div class="rich">'+richText(m.text)+'</div></div>';
            }).join('');
            deliveries();
            $('notificationLog').open=n.status==='待处理';
            if(n.status!=='待处理'&&pane.scrollTop===0){
                const last=messages.lastElementChild;
                if(messages.offsetHeight<=pane.clientHeight+40){pane.scrollTop=(messages.getBoundingClientRect().top-pane.getBoundingClientRect().top)/(Number(app.style.zoom)||1);return}
                pane.scrollTop=Math.min(pane.scrollHeight-pane.clientHeight,(last.getBoundingClientRect().top-pane.getBoundingClientRect().top)/(Number(app.style.zoom)||1)-12)
            }
        }catch(err){if(messages.isConnected)messages.textContent='对话读取失败 · '+err.message}
    },220)
}
