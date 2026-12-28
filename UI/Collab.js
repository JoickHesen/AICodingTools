const flagsFor=n=>prefs.threads?.[threadKey(n)]||{};
const versionOf=n=>groupOf(n)[0].id;
const archived=n=>flagsFor(n).archived===versionOf(n);
const accepted=n=>flagsFor(n).accepted===versionOf(n);
const reviewable=n=>n.status==='已完成';
const statusOf=n=>accepted(n)?'已验收':reviewable(n)?'待验收':n.status;
async function organize(n,action){
    clearTimeout(autoReadTimer);
    await save('organize',{key:threadKey(n),version:versionOf(n),action});
    drawFeed();
    if(action==='archive')notice(archived(n)?'已在本地归档，新消息将重新显示':'已恢复会话')
}
function threadActions(n){
    const f=flagsFor(n);
    return [
        [f.pinned?'取消置顶':'置顶','pin',()=>organize(n,'pin')],
        [f.favorite?'取消收藏':'收藏','star',()=>organize(n,'favorite')],
        ...(reviewable(n)?[[accepted(n)?'撤销验收':'验收通过','check',()=>organize(n,'accept')]]:[]),
        [archived(n)?'恢复会话':'本地归档','stack',()=>organize(n,'archive')]
    ]
}
function reviewBar(n){
    return '<div class="row reviewBar">'+threadActions(n).map(([name,icon],i)=>'<button data-review="'+i+'">'+ic(icon)+name+'</button>').join('')+
        (n.session?'<button id="revise">'+ic('pencil')+'继续修改</button>':'')+'</div>'
}
function projectBoard(){
    const threads=groupedRows().filter(n=>!archived(n));
    const categories=[['待处理'],['待验收'],['进行中','即将进行','等待中'],['已验收'],['动态','新回复']];
    modal('跨项目任务 · '+threads.length+' 个会话','<div class="boardSummary">按最近一次同步显示 · '+safe(fmtDate(feed.time))+'</div>'+categories.map(states=>{
        const list=threads.filter(n=>states.includes(statusOf(n)));
        if(!list.length)return '';
        return '<h3>'+states.join(' / ')+' · '+list.length+'</h3>'+list.map(n=>'<button class="taskLink" data-overview="'+threads.indexOf(n)+'"><span class="cut">'+safe(projectName(n))+'</span><b class="cut">'+safe(sessionTitle(n))+'</b>'+stateLabel(n)+'</button>').join('')
    }).join('')+(!threads.length?empty('暂无活动会话'):''));
    wire('overview',i=>{
        closeModal();box=channel=0;projectFilter='';$('mailQuery').value='';selectedMail=threads[i].id;
        if(app.classList.contains('slim'))$('mailarea').classList.add('reading');
        drawFeed();document.querySelector('.letter.active')?.scrollIntoView({block:'nearest'})
    })
}
action('overview',projectBoard);
const commands=[
    ['继续执行','请继续执行当前任务，完成后汇报验证结果。'],
    ['汇报进度','请汇报当前进度、已完成内容、阻塞点和下一步。'],
    ['检查问题','请检查可能的问题，按影响程度列出证据和修复建议。'],
    ['生成报告','请整理本次任务的完成情况、测试结果、交付路径及剩余风险。'],
    ['请求暂停','请在安全位置暂停当前任务，保留进度，汇报后等待我的明确恢复指令。']
];
function setupReply(n,field){
    const sid=n.session;
    function insert(text){
        if(!field.isConnected||field.disabled||!text)return false;
        const value=[field.value.trimEnd(),text].filter(Boolean).join('\n');
        if(value.length>field.maxLength)return notice('加入后超过 4000 字，请缩短草稿');
        field.value=value;field.oninput();field.focus();field.scrollTop=field.scrollHeight;return true
    }
    action('revise',()=>{if(insert('请继续修改，具体要求如下：\n')){$('steer').checked=false;rememberMode()}});
    action('quickCmd',e=>menu(e,commands.map(([label,text],i)=>[label,i===4?'pause':'go',()=>{
        if(!insert(text))return;$('steer').checked=i===4;
        rememberMode()
    }])));
    function rememberMode(){
        if($('steer').checked)steering.add(sid);else steering.delete(sid);
        $('send').textContent=$('steer').checked?'即时发送':'发送'
    }
    $('steer').checked=steering.has(sid);$('steer').onchange=rememberMode;rememberMode();
    const attach=async (cmd,files)=>{
        const paths=await rpc(cmd,{},files);
        if(paths.length)insert('本机文件（路径引用）\n'+paths.join('\n'))
    };
    action('attach',()=>attach('replyPick'));
    const area=field.closest('.replyBox');
    area.ondragover=e=>{
        if(!e.dataTransfer.types.includes('Files'))return;
        e.stopPropagation();e.preventDefault();e.dataTransfer.dropEffect='copy';highlightDrop(area)
    };
    area.ondrop=e=>{
        if(!e.dataTransfer.types.includes('Files'))return;
        e.stopPropagation();e.preventDefault();highlightDrop(null);attach('replyDrop',Array.from(e.dataTransfer.files))
    };
    field.onpaste=async e=>{
        const image=Array.from(e.clipboardData.items).find(i=>i.type==='image/png')?.getAsFile();
        if(!image)return;
        e.preventDefault();
        if(image.size>12*1024*1024)return notice('截图超过 12 MB');
        const reader=new FileReader();
        reader.onload=async()=>{
            const path=await rpc('replyImage',{png:reader.result.split(',')[1]});
            if(field.isConnected)insert('本机截图（路径引用）\n'+path);
            notice('截图已保存至 '+path)
        };
        reader.readAsDataURL(image)
    }
}
const steering=new Set();
function deliveries(){
    const refs=new Map();
    for(const b of all('#notificationLog [data-reference],#messages .turn:not(.mine) [data-reference],#conversation>.entry [data-reference]')){
        const url=b.dataset.reference;
        if(/^file:/i.test(url))refs.set(url,b.textContent)
    }
    for(const code of all('#conversation .turn:not(.mine) code,#notificationLog code')){
        const path=code.textContent.trim();
        if(!/^[a-z]:[\\/][^\n<>|"?*]+$/i.test(path))continue;
        const parts=path.replaceAll('\\','/').split('/');
        const url='file:///'+parts.shift()+'/'+parts.map(encodeURIComponent).join('/');
        if(!refs.has(url))refs.set(url,parts.at(-1))
    }
    const panel=$('deliveries');
    if(!panel)return;
    panel.hidden=!refs.size;
    const links=[...refs].reverse();
    panel.innerHTML='<summary>交付文件 · '+refs.size+'</summary>'+links.map(([url,label],i)=>'<button class="delivery" data-delivery="'+i+'" title="'+safe(url)+'">'+ic('file')+safe(label)+'</button>').join('');
    wire('delivery',i=>showDelivery(...links[i]))
}
function showDelivery(url,label){
    modal('交付文件','<h3>'+safe(label)+'</h3><p class="mono">'+safe(url)+'</p><div id="deliveryPreview"></div>'+ending('定位文件','<button id="previewDelivery" class="soft">本机预览</button>'));
    const host=$('deliveryPreview');
    action('previewDelivery',async()=>{
        const r=await rpc('delivery',{url});
        host.innerHTML='<small>'+bytes(r.size)+'</small>'+(r.image?'<img alt="预览" style="max-width:100%;display:block" src="'+r.image+'">':r.text!=null?'<div class="rich">'+(r.markdown?richText(r.text):'<pre>'+safe(r.text)+'</pre>')+'</div>'+(r.limited?'仅显示前 64000 字':''):' · 该类型仅支持定位')
    });
    onAccept(async()=>{await rpc('reference',{url});closeModal()})
}
action('smallOverview',()=>{filterPopup(false);projectBoard()});
