// All task relationships stay in the local workspace, including references to AI sessions.
const workPaths=t=>t.paths??(t.path?[t.path]:[])
const workKey=p=>p.toLowerCase()
const linkedTo=(t,path)=>workPaths(t).some(p=>workKey(p)===workKey(path))
const relatedTasks=p=>prefs.workTasks.filter(t=>linkedTo(t,p))
const byTask=id=>prefs.workTasks.find(t=>t.id===id)
const childJobs=id=>prefs.todos.filter(t=>t.taskId===id)
const taskThread=t=>t.thread&&feed.items.find(n=>threadKey(n)===t.thread)
const taskStatus=t=>{const n=taskThread(t);return n?statusOf(n):t.status}
const taskOpen=t=>!['已完成','已验收','已取消'].includes(taskStatus(t))
const taskSummary=t=>{
    const jobs=childJobs(t.id)
    return taskStatus(t)+(jobs.length?' · 待办 '+jobs.filter(j=>j.done).length+'/'+jobs.length:'')
}
function paintWorkDots(){
    if(!prefs)return
    const count=new Map()
    for(const t of [...prefs.workTasks.filter(taskOpen),...prefs.todos.filter(t=>!t.done)]){
        for(const path of workPaths(t)){
            const k=workKey(path)
            count.set(k,(count.get(k)||0)+1)
        }
    }
    for(const b of all('[data-file],[data-dir],[data-leaf],[data-place]')){
        const n=count.get(workKey(b.title))
        b.classList.toggle('hasWork',!!n)
        if(n)b.setAttribute('aria-description',n+' 项未完成的任务或待办')
        else b.removeAttribute('aria-description')
    }
}
function refreshWork(){
    drawJobs()
}
function workMenu(paths){
    const clean=[...new Set(paths)]
    const one=clean.length===1
    return ['任务与待办','taskAdd',null,[
        ['新建工作任务','plus',()=>taskEditor({paths:clean})],
        ['关联已有工作任务','link',()=>chooseLinks(clean,'task')],
        ['新建待办','check',()=>todoDlg({paths:clean,title:one?('处理 '+base(clean[0])).slice(0,300):''})],
        ['关联已有待办','link',()=>chooseLinks(clean,'todo')],
        ['查看关联任务与待办','stack',()=>workOverview(clean)],
        ['解除关联','offpin',()=>chooseLinks(clean,'remove')]
    ]]
}
function openWorkMenu(button,items){
    const el=$('workMenu')
    // Finish the parent entrance before measuring the shared edge of the two menus.
    $('menu').getAnimations().forEach(a=>a.cancel())
    el.innerHTML=items.map(([label,icon],i)=>'<button class="item" data-subaction="'+i+'">'+ic(icon)+safe(label)+'</button>').join('')
    const z=Number(app.style.zoom)||1,r=button.getBoundingClientRect(),m=$('menu').getBoundingClientRect()
    el.style.display='block'
    const left=m.right/z+el.offsetWidth<app.clientWidth?m.right/z-2:m.left/z-el.offsetWidth+2
    el.style.left=Math.max(2,left)+'px'
    el.style.top=clamp(r.top/z,4,app.clientHeight-el.offsetHeight-6)+'px'
    revealMenu(el,left<m.left/z?m.left/z:m.right/z,(r.top+r.height/2)/z)
    wire('subaction',i=>{hideMenu();items[i][2]()})
}
function workScope(paths){
    if(!paths.length)return ''
    return '<div class="workScope" title="'+safe(paths.join('\n'))+'">'+ic('link')+'<span class="cut">'+safe(paths.length===1?paths[0]:base(paths[0])+' 等 '+paths.length+' 项')+'</span></div>'
}
function workSearch(placeholder){
    return '<input type="search" autocomplete="off" class="inp workSearch" placeholder="'+placeholder+'" id="workSearch">'
}
function filterWorkRows(){
    const input=$('workSearch')
    input.oninput=()=>{
        const q=input.value.trim().toLowerCase()
        for(const r of all('#dialog .workRow'))r.hidden=!r.textContent.toLowerCase().includes(q)
        $('noWorkResults').hidden=!!document.querySelector('#dialog .workRow:not([hidden])')
    }
    input.oninput();input.focus()
}
function workLine(t,task){
    const parent=!task&&byTask(t.taskId)
    const summary=task?taskSummary(t):(t.done?'已完成':'未完成')+(parent?' · '+parent.title:'')+(t.due?' · '+t.due:'')
    return '<span class="grow"><span>'+safe(t.title)+'</span><small>'+safe(summary)+' · '+workPaths(t).length+' 个关联项</small></span>'
}
function chooseLinks(paths,mode){
    const remove=mode==='remove',task=mode==='task'
    const selected=new Set(paths.map(workKey))
    const options=[]
    for(const [type,list] of [['task',prefs.workTasks],['todo',prefs.todos]]){
        if(!remove&&type!==mode)continue
        for(const item of list){
            const related=workPaths(item).filter(p=>selected.has(workKey(p))).length
            if(remove?!related:related===selected.size)continue
            options.push({type,item,related})
        }
    }
    const title=remove?'解除关联':task?'关联已有工作任务':'关联已有待办'
    modal(title,workScope(paths)+workSearch('搜索名称或状态')+
        '<div class="workList">'+options.map(({item,type,related},i)=>
            '<label class="workRow"><input type="checkbox" data-picklink="'+i+'"><span class="kindPill">'+(type==='task'?'任务':'待办')+'</span>'+workLine(item,type==='task')+(paths.length>1&&related?'<small>已关联 '+related+' 项</small>':'')+'</label>'
        ).join('')+'<p id="noWorkResults">'+(options.length?'无匹配结果':remove?'所选项目暂无直接关联。':'没有可添加的记录，已全部关联的项目不会重复显示。')+'</p></div>'+
        '<p class="small">'+(remove?'只解除所选文件和文件夹的对应关联，保留任务、待办及其他关联。':'勾选一项或多项，同时关联到选中的所有文件和文件夹。')+'</p>'+
        ending(remove?'解除关联':'确认关联',remove?'':'<button id="newWorkItem">新建'+(task?'任务':'待办')+'</button>'))
    filterWorkRows()
    if(!remove)action('newWorkItem',()=>task?taskEditor({paths}):todoDlg({paths}))
    const chosen=()=>all('[data-picklink]:checked').map(b=>options[+b.dataset.picklink])
    const update=()=>{$('accept').disabled=!chosen().length}
    all('[data-picklink]').forEach(b=>b.onchange=update);update()
    onAccept(async()=>{
        const pick=chosen()
        if(!pick.length)return
        const ids=type=>pick.filter(o=>o.type===type).map(o=>o.item.id)
        await save('workLinks',{paths,remove,tasks:ids('task'),todos:ids('todo')})
        closeModal();refreshWork();notice(remove?'已解除所选关联':'已关联到 '+paths.length+' 个项目')
    })
}
function jumpToWork(p){
    closeModal()
    openPlace(p).catch(e=>notice('无法定位 · '+e.message))
}
function pathEditor(initial){
    const list=[...initial]
    function render(){
        html('workPaths',list.map((p,i)=>'<div class="row workPath"><button class="cut grow" title="'+safe(p)+'" data-jumppath="'+i+'">'+safe(p)+'</button>'+btn('removePath'+i,'close','解除此项关联，保存后生效')+'</div>').join(''))
        wire('jumppath',i=>jumpToWork(list[i]))
        list.forEach((p,i)=>action('removePath'+i,()=>{list.splice(i,1);render()}))
    }
    render();return list
}
function pathListDialog(t){
    const paths=workPaths(t)
    if(paths.length===1)return jumpToWork(paths[0])
    modal('定位关联文件与文件夹','<div class="workList">'+paths.map((p,i)=>'<button class="workRow" data-jumpitem="'+i+'">'+ic('folder')+'<span>'+safe(p)+'</span></button>').join('')+'</div>')
    wire('jumpitem',i=>jumpToWork(paths[i]))
}
function taskEditor(t={}){
    const old=!!t.id,states=['待处理','进行中','待验收','已完成','已取消']
    const source=new Map()
    if(t.thread)source.set(t.thread,t.title)
    for(const n of feed.items){
        const key=threadKey(n)
        if(!source.has(key)&&!prefs.workTasks.some(v=>v.thread===key))source.set(key,taskLabel(n)||sessionTitle(n)||n.bot||'未命名会话')
    }
    modal(old?'编辑工作任务':'新建工作任务',
        '<label class="form">任务名称<input class="inp" maxlength="300" id="taskName" placeholder="输入任务名称"></label>'+
        '<label class="form">关联 AI 会话（可选）<select class="inp" id="taskThread"><option value="">独立工作任务</option>'+
        [...source].map(([k,title])=>'<option value="'+safe(k)+'">'+safe(title)+'</option>').join('')+'</select></label>'+
        '<label class="form">任务状态<select id="taskState" class="inp">'+states.map(s=>'<option>'+s+'</option>').join('')+'</select></label>'+
        '<small id="taskSourceHint">已关联的会话优先显示同步状态。这里的修改仅保存到本机。</small>'+
        '<div id="workPaths"></div>'+ending('保存',old?'<button class="danger" id="removeTask">删除任务</button>':''))
    const paths=pathEditor(workPaths(t))
    $('taskName').value=t.title||'';$('taskName').focus()
    $('taskState').value=states.includes(t.status)?t.status:'进行中'
    $('taskThread').value=t.thread||''
    $('taskThread').onchange=()=>{
        const key=$('taskThread').value
        if(key&&!$('taskName').value.trim())$('taskName').value=source.get(key).slice(0,300)
        $('taskSourceHint').hidden=!key
    }
    $('taskThread').onchange()
    if(old)action('removeTask',()=>{
        modal('删除工作任务？','<p>'+safe(t.title)+'</p><p>下属待办转为独立待办，关联的文件和原会话保留。</p>'+ending('确认删除'))
        onAccept(async()=>{await save('deleteWorkTask',{id:t.id});closeModal();refreshWork()})
    })
    onAccept(async()=>{
        await save('workTask',{id:t.id,title:$('taskName').value,status:$('taskState').value,thread:$('taskThread').value,paths})
        closeModal();refreshWork();notice('工作任务已保存')
    })
}
function taskDetail(id){
    const t=byTask(id)
    if(!t)return
    const jobs=childJobs(id),n=taskThread(t)
    modal('工作任务','<div class="workHeading"><span>'+safe(t.title)+'</span><small>'+safe(taskSummary(t))+'</small></div>'+
        '<div class="row workActions"><button class="soft" id="editWork">编辑任务</button>'+(n?'<button class="soft" id="sourceThread">查看会话</button>':'')+'<button class="primary" id="childNew">新建下属待办</button></div>'+
        '<h3>关联文件与文件夹 · '+t.paths.length+'</h3><div class="workList">'+t.paths.map((p,i)=>'<button class="workRow" data-taskpath="'+i+'">'+ic('folder')+'<span>'+safe(p)+'</span></button>').join('')+'</div>'+
        '<div class="bt"><h3>下属待办 · '+jobs.length+'</h3><button id="assignJobs" class="soft">纳入已有待办</button></div>'+
        '<div class="workList">'+jobs.map((j,i)=>'<button class="workRow" data-child="'+i+'">'+ic(j.done?'ok':'check')+workLine(j,false)+'</button>').join('')+'</div>')
    wire('taskpath',i=>jumpToWork(t.paths[i]))
    wire('child',i=>todoDlg(jobs[i]))
    action('editWork',()=>taskEditor(t))
    action('childNew',()=>todoDlg({taskId:id,paths:[...t.paths]}))
    action('assignJobs',()=>assignChild(t))
    if(n)action('sourceThread',()=>{
        closeModal();selectedMail=n.id;projectFilter='';box=channel=0;$('mailQuery').value='';show(3,true);drawFeed()
    })
}
function assignChild(t){
    const jobs=prefs.todos.filter(j=>j.taskId!==t.id)
    modal('纳入已有待办','<p>选择后确认归入「'+safe(t.title)+'」。已有上级的待办将改归此任务，原文件关联保持不变。</p>'+
        '<select class="inp" id="existingChild">'+jobs.map((j,i)=>'<option value="'+i+'">'+safe(j.title)+' · '+safe(byTask(j.taskId)?.title||'独立待办')+'</option>').join('')+'</select>'+ending('确认归入'))
    $('accept').disabled=!jobs.length
    if(!jobs.length)$('existingChild').add(new Option('没有其他待办'))
    onAccept(async()=>{await save('todo',{...jobs[+$('existingChild').value],taskId:t.id});refreshWork();taskDetail(t.id)})
}
function workOverview(paths=[]){
    const selected=new Set(paths.map(workKey))
    const include=t=>!paths.length||workPaths(t).some(p=>selected.has(workKey(p)))
    const tasks=prefs.workTasks.filter(include),jobs=prefs.todos.filter(include)
    const items=[...tasks,...jobs]
    modal(paths.length?'关联任务与待办':'工作任务与待办',workScope(paths)+
        '<div class="row workActions"><button class="primary" id="createWork">新建任务</button><button class="soft" id="createJob">新建待办</button>'+
        (paths.length?'<button id="addWork" class="soft">关联任务</button><button id="addJob" class="soft">关联待办</button><button id="unlinkWork">解除关联</button>':'')+'</div>'+
        workSearch('搜索任务、待办或状态')+'<div class="workList">'+items.map((t,i)=>{
            const task=i<tasks.length
            return '<div class="workRow"><button class="grow workOpen" data-workopen="'+i+'"><span class="kindPill">'+(task?'任务':'待办')+'</span>'+workLine(t,task)+'</button>'+
                (workPaths(t).length?btn('jumpWork'+i,'folder','定位关联文件与文件夹'):'')+'</div>'
        }).join('')+'<p id="noWorkResults">'+(items.length?'没有匹配结果':'暂无记录，可新建或关联已有项目。')+'</p></div>')
    filterWorkRows()
    wire('workopen',i=>i<tasks.length?taskDetail(items[i].id):todoDlg(items[i]))
    items.forEach((t,i)=>{if(workPaths(t).length)action('jumpWork'+i,()=>pathListDialog(t))})
    action('createWork',()=>taskEditor({paths}))
    action('createJob',()=>todoDlg({paths}))
    if(paths.length){
        action('addWork',()=>chooseLinks(paths,'task'))
        action('addJob',()=>chooseLinks(paths,'todo'))
        action('unlinkWork',()=>chooseLinks(paths,'remove'))
    }
}
action('workHome',()=>workOverview())
