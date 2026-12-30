// The same list moves between the central explorer and preview rail.
const views=new Map(),picked=new Set(),sizes=new Map()
let treeFiles=new Map(),treePicking=false,pendingFolder=null
let anchor='',jobFilter='',infoPath='',cutBuffer=[],sizeTimer,refreshTimer,mutating=false
const folderEntry=path=>({path,name:base(path),isDir:true})
const protectedDir=f=>f.isDir&&roots.some(r=>under(r.path,f.path))
const dirtyPath=p=>[...mdDrafts.keys(),...noteDraft.keys()].some(k=>under(k,p))
function rememberView(){
    if(!current||active)return
    views.set(current,{category,sortBy,reverse,q:$('q').value,deep:$('recursive').checked,scroll:$('filebox').scrollTop,path:sel?.path})
}
function switchPanel(folder){
    const panel=$('filePanel')
    $('explorer').hidden=!folder;$('stage').hidden=folder;$('folderInfo').hidden=!folder
    $('inspect').hidden=folder;$('toFolder').hidden=folder
    if(folder){
        if(panel.parentElement!==$('explorer'))$('explorer').append(panel)
        $('details').hidden=true;$('tasks').hidden=false;panel.hidden=false
        $('inspect').classList.remove('on')
        renderAddress()
        $('parentDir').disabled=breadParts(current).length<2
    }else{
        if(panel.parentElement!==$('filesRail'))$('details').before(panel)
        infoPath='';clearTimeout(sizeTimer);rpc('cancelSize')
    }
    $('tiles').hidden=folder||!$('details').hidden
    $('filesRail').querySelector('h2').textContent=folder?'文件夹属性':$('details').hidden?'工作文件':'详情'
}
function folderView(){
    if(active)previousFile=active
    active=partner='';jobFilter='';endFocus();paint();drawJobs();drawPlaces()
}
function returnFolder(){
    if(!active)return
    const frame=previewFrame()
    const prev=active,scroll=views.get(current)?.scroll||0
    folderView();renderFiles()
    sel=display.find(f=>f.path===prev)||null
    resetSelection();if(sel){picked.add(sel.path);anchor=sel.path}
    markSelection();folderInfo();$('filebox').scrollTop=scroll;$('filebox').focus()
    document.querySelector('#filebox .chosen')?.scrollIntoView({block:'nearest'})
    if(frame)flyPreview(previewOrigin(prev),frame,true)
}
action('toFolder',returnFolder)
action('parentDir',()=>$('up').click())
action('viewGrid',()=>$('tiles').click())
function renderAddress(){
    const bar=$('address')
    bar.replaceChildren()
    const names=current.split('\\').filter(Boolean)
    names.forEach((name,i)=>{
        if(i)bar.append('\\')
        const target=i?names.slice(0,i+1).join('\\'):name+'\\'
        const last=i===names.length-1
        const allowed=roots.some(r=>under(target,r.path))
        const button=document.createElement('button')
        button.textContent=name+(last&&!i?'\\':'')
        button.title=target+(last?' · 点击输入路径':allowed?'':' · 添加为工作目录后打开')
        if(last)button.setAttribute('aria-current','location')
        button.onclick=()=>last?addressBar():allowed?visit(target):addressBar(true,target)
        bar.append(button)
    })
    bar.scrollLeft=bar.scrollWidth
}
function addressBar(addRoot=false,initial=''){
    const adding=addRoot===true
    modal(adding?'添加文件夹':'跳转到路径','<label class="form">'+(adding?'本机文件夹完整路径':'工作目录内的文件或文件夹')+'<input id="goPath" class="inp"></label>'+ending(adding?'添加并打开':'打开'))
    const input=$('goPath');input.value=adding?initial:current;input.focus();input.select()
    input.onkeydown=e=>{if(!e.isComposing&&e.key==='Enter')$('accept').click()}
    onAccept(async()=>{
        const p=input.value.trim().replace(/^"|"$/g,'')
        if(adding){await addDirectories('rootPath',p);closeModal();return}
        await rpc('classify',{path:p});closeModal();await openPlace(p)
    })
}
action('address',e=>{if(e.target===e.currentTarget)addressBar()})
$('address').onwheel=e=>{
    const bar=e.currentTarget
    if(!e.ctrlKey&&e.deltaY&&bar.scrollWidth>bar.clientWidth){
        e.preventDefault();bar.scrollLeft+=e.deltaY
    }
}
function showSize(path,d){
    if(infoPath!==path||!$('dirSize'))return
    $('dirSize').textContent=bytes(d.size)+(d.skipped?' · 不完整':'')
    $('dirCount').textContent=d.files+' 个文件 · '+d.dirs+' 个文件夹'+(d.skipped?' · 跳过 '+d.skipped+' 项':'')
}
async function measure(path){
    if(!path||path!==infoPath)return
    $('dirSize').textContent='计算中…'
    try{
        const d=await rpc('folderSize',{path})
        if(path!==infoPath)return
        sizes.set(path,{...d,time:Date.now()});showSize(path,d)
    }catch(e){if(path===infoPath&&$('dirSize'))$('dirSize').textContent='未完成 · 点击重算'}
}
// Keep the copy button outside the clipped, animated text.
let pathMotion
function refreshPathMotion(){
    const viewport=$('dirPath'),text=$('dirPathText')
    pathMotion?.cancel()
    pathMotion=null
    if(viewport&&text)pathMotion=scrollOverflow(viewport,text)
}
function scrollOverflow(viewport,text){
    if(!motionOK()||!viewport.clientWidth)return null
    const distance=text.offsetWidth-viewport.clientWidth
    if(distance<=0)return null
    const duration=2400+distance*32
    const animation=text.animate([
        {transform:'translateX(0)',offset:0},
        {transform:'translateX(0)',offset:1200/duration},
        {transform:'translateX(-'+distance+'px)',offset:1-1200/duration},
        {transform:'translateX(-'+distance+'px)',offset:1}
    ],{duration,iterations:Infinity,direction:'alternate',easing:'linear'})
    if(viewport.matches(':hover'))animation.pause()
    return animation
}
// Only measure names that are visible in the grid or list.
const captionMotions=new Map()
function stopCaption(clip){
    const animation=captionMotions.get(clip)
    if(!animation)return
    animation.cancel()
    clip.onmouseenter=clip.onmouseleave=null
    captionMotions.delete(clip)
}
const captionResize=new ResizeObserver(entries=>{
    for(const {target:clip} of entries){
        stopCaption(clip)
        if(!clip.isConnected)continue
        const animation=scrollOverflow(clip,clip.firstElementChild)
        if(animation){
            captionMotions.set(clip,animation)
            clip.onmouseenter=()=>animation.pause()
            clip.onmouseleave=()=>animation.play()
        }
    }
})
const captionVisibility=new IntersectionObserver(entries=>{
    for(const {target,isIntersecting} of entries){
        if(!target.isConnected||!motionOK())continue
        for(const clip of target.children){
            if(isIntersecting)captionResize.observe(clip)
            else{captionResize.unobserve(clip);stopCaption(clip)}
        }
    }
})
function resetCaptionMotion(){
    captionVisibility.disconnect()
    captionResize.disconnect()
    for(const clip of captionMotions.keys())stopCaption(clip)
    if(motionOK())all('#filebox .fname').forEach(label=>captionVisibility.observe(label))
}
window.addEventListener('motionchange',resetCaptionMotion)
const pathObserver=new ResizeObserver(refreshPathMotion)
window.addEventListener('motionchange',refreshPathMotion)
function bindPath(path){
    pathObserver.disconnect()
    pathMotion?.cancel()
    const viewport=$('dirPath'),text=$('dirPathText')
    viewport.title=path
    viewport.onmouseenter=()=>pathMotion?.pause()
    viewport.onmouseleave=()=>pathMotion?.play()
    pathObserver.observe(viewport)
    pathObserver.observe(text)
}
function previewFolderDraft(draft){
    // The pending name is not a path yet. Do not query it or expose the
    // previous folder's note, copy and task actions while naming a folder.
    clearTimeout(sizeTimer)
    if(infoPath)rpc('cancelSize')
    infoPath=''
    if(jobFilter){jobFilter='';drawJobs()}
    html('folderInfo','<div id="folderDraftPreview">'+fileGlyph('folder',true)+
        '<strong id="draftFolderName" dir="auto"></strong><small>正在新建文件夹</small></div>'+
        '<div class="propRow"><span>保存到</span><span id="dirPath" class="propValue"><span id="dirPathText">'+safe(draft.path)+'</span></span></div>')
    $('draftFolderName').textContent=draft.editor.value
    $('folderInfo').scrollTop=0
    bindPath(draft.path)
}
function folderInfo(){
    if(active||!current||!prefs)return
    const draft=pendingFolder?.path===current
    const selectedPath=!draft&&picked.size===1?picked.values().next().value:null
    const item=selectedPath&&(treePicking?treeFiles.get(selectedPath):display.find(f=>f.path===selectedPath))
    const file=item&&!item.isDir&&!item.link?item:null
    $('filesRail').querySelector('h2').textContent=file?'文件属性':'文件夹属性'
    if(draft)return previewFolderDraft(pendingFolder)
    const path=item&&!item.link?item.path:current
    if(path!==infoPath)$('folderInfo').scrollTop=0
    if(path!==infoPath&&jobFilter){jobFilter='';drawJobs()}
    clearTimeout(sizeTimer)
    if(infoPath&&infoPath!==path&&$('recount'))rpc('cancelSize')
    infoPath=path
    const date=file?file.updated:rows.find(x=>x.path===path)?.updated||treeCache.get(breadParts(path).at(-2))?.find(x=>x.path===path)?.updated
    const ext=file&&file.name.lastIndexOf('.')>0?iconExtension(file):''
    const row=(label,body,control='')=>'<div class="propRow"><span>'+label+'</span>'+body+control+'</div>'
    html('folderInfo',
        row('名称','<span class="propValue folderTitle">'+fileGlyph(file?fileView(file)[0]:'folder')+'<span>'+safe(base(path))+'</span></span>')+
        row('路径','<span id="dirPath" class="propValue"><span id="dirPathText">'+safe(path)+'</span></span>',btn('folderCopy','copy','复制完整路径'))+
        (file?
            row('大小','<span class="propValue" id="fileSize" title="'+file.size.toLocaleString()+' 字节">'+bytes(file.size)+'</span>')+
            row('格式','<span class="propValue" id="fileFormat">'+safe((ext?ext.toUpperCase():'无扩展名')+' · '+file.kind)+'</span>'):
            row('大小','<span id="dirSize">待计算</span>',btn('recount','reset','重新计算大小'))+
            row('包含','<span class="propValue" id="dirCount">—</span>'))+
        row('修改时间','<span class="propValue" id="dirTime">'+fmtDate(date,true,true)+'</span>')+
        row('工作任务','<button class="propValue" id="bound"></button>',btn('bindTask','link','关联或管理工作任务'))+
        row('关联待办','<button class="propValue" id="linkStats"></button>',btn('attachTodo','plus','新建关联待办'))+
        row('备注','<span id="folderNote" class="propValue"></span>',btn('editFolderNote','pencil','编辑备注')))
    const note=noteDraft.get(path)??prefs.notes[path]??''
    $('folderNote').textContent=noteDraft.has(path)?'（未保存）'+note:note||'暂无备注'
    if(!file&&!date&&!loadingFolder)rpc('folderDate',{path}).then(ms=>{if(infoPath===path)$('dirTime').textContent=fmtDate(ms,true,true)}).catch(()=>{})
    action('editFolderNote',()=>{
        modal(file?'文件备注':'文件夹备注','<textarea class="inp" id="fnote" maxlength="4000" rows="6"></textarea>'+ending('保存'))
        $('fnote').value=note;$('fnote').focus()
        onAccept(async()=>{
            await save('note',{path,value:$('fnote').value})
            if(noteDraft.get(path)===note)noteDraft.delete(path)
            closeModal();folderInfo()
        })
    })
    bindPath(path)
    action('folderCopy',()=>copyPath(path))
    action('attachTodo',()=>todoDlg({path}))
    if(!file)action('recount',()=>{clearTimeout(sizeTimer);measure(path)})
    action('bindTask',()=>relatedTasks(path).length?workOverview([path]):taskEditor({paths:[path]}))
    action('bound',()=>workOverview([path]))
    action('linkStats',()=>{jobFilter=jobFilter?'':path;$('jobsView').selectedIndex=0;toggleTasks(true)})
    updateLinks()
    if(file||loadingFolder)return
    const cached=sizes.get(path)
    if(cached&&Date.now()-cached.time<30000)showSize(path,cached)
    else if(path.length<=3||rows.length>500){$('dirSize').textContent='按需计算'}
    else sizeTimer=setTimeout(()=>measure(path),350)
}
function updateLinks(){
    $('jobFilter').hidden=!jobFilter
    $('jobFilter').textContent=jobFilter?'清除筛选 · '+base(jobFilter)+' ×':''
    if(!infoPath||!$('bound'))return
    const linked=relatedTasks(infoPath)
    $('bound').textContent=linked.length?linked.map(t=>t.title+' · '+taskStatus(t)).join('\n'):'未关联'
    $('bindTask').title=linked.length?'管理任务关联':'新建工作任务'
    const tasks=prefs.todos.filter(t=>workPaths(t).some(p=>under(p,infoPath))),direct=tasks.filter(t=>linkedTo(t,infoPath)).length
    const done=tasks.filter(t=>t.done).length
    $('linkStats').textContent=tasks.length?(tasks.length-done)+' 未完成 · '+done+' 已完成'+
        ($('fileFormat')?'':'\n本目录 '+direct+' · 子项 '+(tasks.length-direct)):'暂无关联待办'
}
action('jobFilter',()=>{jobFilter='';drawJobs()})
// A tree range can span expanded directories outside the current file list.
function selection(){
    return (treePicking?[...treeFiles.values()]:display).filter(f=>picked.has(f.path))
}
function resetSelection(){
    treePicking=false;picked.clear();anchor=''
}
function pruneSelection(visible,keepAnchor=''){
    for(const p of picked)if(!visible.has(p))picked.delete(p)
    if(anchor!==keepAnchor&&!visible.has(anchor))anchor=''
}
function treeSelected(path){
    return treePicking||picked.size?picked.has(path):path===active&&!selectedFolder
}
function markSelection(){
    all('#dirs [data-dir]').forEach(b=>b.classList.toggle('chosenFolder',picked.has(b.title)&&b.title!==current))
    all('[data-leaf]').forEach(b=>b.classList.toggle('selected',treeSelected(b.title)))
    all('[data-file]').forEach(b=>b.classList.toggle('chosen',treePicking||picked.size?picked.has(b.title):b.title===active))
    const items=selection()
    $('activity').textContent=pendingFolder?folderNamingHint:items.length?'选中 '+items.length+' 项'+(items.some(f=>!f.isDir)?' · 文件共 '+bytes(items.reduce((s,f)=>s+f.size,0)):''):resultText
}
function selectAllFiles(){
    clearFolderSelection()
    resetSelection();display.forEach(f=>picked.add(f.path));sel=display.at(-1)||null
    listBox.focus({preventScroll:true})
    markSelection();folderInfo()
}
function pickFile(e,path,order){
    const start=e.shiftKey&&anchor?order.findIndex(v=>v.path===anchor):-1
    if(!e.ctrlKey)picked.clear()
    if(start>=0){
        const end=order.findIndex(v=>v.path===path)
        for(const item of order.slice(Math.min(start,end),Math.max(start,end)+1))picked.add(item.path)
    }else{
        if(e.ctrlKey&&picked.has(path))picked.delete(path)
        else picked.add(path)
        anchor=path
    }
}
function chooseTreeFile(e,f){
    clearFolderSelection()
    if(!treePicking){
        pruneSelection(treeFiles)
        // Keep the current preview as the starting point for Ctrl/Shift selection.
        if(!picked.size&&anchor&&anchor===active)picked.add(anchor)
        treePicking=true
    }
    sel=null
    pickFile(e,f.path,[...treeFiles.values()])
    markSelection();folderInfo()
}
function useListSelection(){
    if(!treePicking)return
    treePicking=false
    pruneSelection(new Set(display.map(f=>f.path)))
}
function chooseFile(e,f){
    clearFolderSelection()
    useListSelection()
    pickFile(e,f.path,display)
    sel=picked.has(f.path)?f:selection().at(-1)||null
    markSelection();folderInfo()
}
async function enterFile(f){
    if(!f||f.link)return notice('请选择普通文件或目录')
    if(f.isDir)return selectFolder(f.path)
    // Tree selection may refer to a different folder or to a filtered-out file.
    // Keep the tree intact until preview is requested so it can receive a double click.
    if(!display.some(item=>item.path===f.path)){
        const parent=fileParent(f.path)
        const pending=visit(parent,true,true)
        anchor=f.path;picked.add(f.path)
        await pending
        if(current!==parent||treePicking||anchor!==f.path)return
        if(!rows.some(item=>item.path===f.path&&!item.link))return notice('文件已不可用')
    }
    preview(f.path)
}
function quickPreview(items){
    if(active&&(items.length!==1||items[0].path===active))return returnFolder()
    if(items.length!==1||items[0].isDir)return notice('请选中一个文件进行预览')
    return enterFile(items[0])
}
function bindEntry(b,f){
    for(const text of [f.kind,fmtDate(f.updated),f.isDir?'—':bytes(f.size)]){
        const cell=document.createElement('small');cell.className='fileMeta cut';cell.textContent=text;b.lastElementChild.before(cell)
    }
    b.onclick=e=>{
        if(e.target.closest('button,input'))return
        $('filebox').focus({preventScroll:true})
        chooseFile(e,f)
    }
    b.ondblclick=e=>{if(!e.target.closest('button,input'))activateEntry(e,f)}
    b.oncontextmenu=e=>{
        if(!picked.has(f.path))chooseFile({},f)
        menuFor(e,f)
    }
}
function decorateFiles(){
    paintWorkDots()
    const visible=new Set(display.map(f=>f.path))
    if(!treePicking)pruneSelection(visible,active)
    if(sel&&!visible.has(sel.path))sel=null
    $('viewGrid').classList.toggle('on',tiles)
    if(!tiles&&!active&&display.length){
        const head=document.createElement('div')
        head.className='file fh'
        head.innerHTML=['名称','类型','修改时间','大小'].map((t,i)=>'<button data-col="'+i+'">'+t+(['name','kind','updated','size'][i]===sortBy?(reverse?' ↓':' ↑'):'')+'</button>').join('')
        $('filebox').prepend(head)
        wire('col',i=>{const k=['name','kind','updated','size'][i];reverse=k===sortBy&&!reverse;sortBy=k;renderFiles()})
    }
    markSelection()
}
let rubber=null
const listBox=$('filebox')
listBox.addEventListener('pointerdown',e=>{
    if(pendingFolder||e.button!==0||e.target!==listBox||e.offsetX>=listBox.clientWidth)return
    const rect=document.createElement('div');rect.id='rubber';document.body.append(rect)
    useListSelection();anchor=''
    rubber={rect,x:e.clientX,y:e.clientY,initial:e.ctrlKey?[...picked]:[]}
    listBox.setPointerCapture(e.pointerId)
    picked.clear();sel=null;markSelection()
})
listBox.addEventListener('pointermove',e=>{
    if(!rubber)return
    const {x,y,initial,rect}=rubber,left=Math.min(x,e.clientX),top=Math.min(y,e.clientY),right=Math.max(x,e.clientX),bottom=Math.max(y,e.clientY)
    Object.assign(rect.style,{left:left+'px',top:top+'px',width:right-left+'px',height:bottom-top+'px'})
    picked.clear();initial.forEach(p=>picked.add(p))
    for(const row of all('[data-file]')){
        const r=row.getBoundingClientRect()
        if(left<r.right&&right>r.left&&top<r.bottom&&bottom>r.top)picked.add(row.title)
    }
    sel=selection().at(-1)||null;markSelection()
})
listBox.addEventListener('lostpointercapture',()=>{
    if(rubber){rubber.rect.remove();rubber=null;folderInfo()}
})

// Drafts are not filesystem entries. Keep them out of selection, drag and delete targets.
const folderNamingHint='输入文件夹名称 · Enter 创建 · Esc 取消'
// WebView paints a native selection only in the focused input. Mirror its
// range visually, leaving all typing, caret and IME handling to that input.
function syncFolderSelection(draft){
    const {editor,fields,mirror}=draft
    const start=editor.selectionStart,end=editor.selectionEnd
    if(draft!==pendingFolder||document.activeElement!==editor||draft.composing||start===end){
        mirror.remove()
        return
    }
    const other=editor===fields[0]?fields[1]:fields[0]
    const mark=document.createElement('mark'),value=editor.value
    mark.textContent=value.slice(start,end)
    mirror.replaceChildren(value.slice(0,start),mark,value.slice(end))
    if(mirror.parentNode!==other.parentNode)other.after(mirror)
    // Keep the moving end of the range in view for long or deeply nested names.
    if(mirror.scrollWidth>mirror.clientWidth){
        const edge=mark.offsetLeft+(editor.selectionDirection==='backward'?0:mark.offsetWidth)
        mirror.scrollLeft=edge-mirror.clientWidth/2
    }
}
function mountFolderDraft(inTree,restoreFocus){
    const draft=pendingFolder
    if(!draft||draft.path!==current||active)return
    if(inTree){
        const parent=$('dirs').querySelector('[data-dir].on')
        if(!parent)return
        draft.tree.style.paddingLeft=Math.min(84,parseFloat(parent.style.paddingLeft)+15)+'px'
        parent.after(draft.tree)
        draft.tree.scrollIntoView({block:'nearest'})
    }else{
        const head=listBox.querySelector('.fh'),empty=listBox.querySelector('.empty')
        if(empty)empty.hidden=true
        if(head)head.after(draft.card)
        else listBox.prepend(draft.card)
        listBox.scrollTop=0
    }
    if(restoreFocus)draft.fields[inTree?1:0].focus({preventScroll:true})
    syncFolderSelection(draft)
}
function clearFolderError(draft){
    if(draft.error&&$('toast').textContent===draft.error){
        dismissNotice()
    }
    draft.error=''
}
function closeFolderDraft(restoreInfo=true){
    if(!pendingFolder)return
    clearFolderError(pendingFolder)
    pendingFolder.card.remove();pendingFolder.tree.remove();pendingFolder=null
    const empty=listBox.querySelector('.empty')
    if(empty)empty.hidden=false
    markSelection()
    if(restoreInfo)folderInfo()
    fit()
}
let refreshingCreatedFolder=false
async function confirmFolder(draft,selectCreated=true){
    if(draft!==pendingFolder||draft.saving||draft.composing)return
    const {path,fields}=draft
    draft.saving=true
    for(const field of fields)field.readOnly=true
    let created
    try{
        created=await rpc('newDir',{path,name:draft.editor.value,suffix:''})
    }catch(error){
        if(pendingFolder===draft){
            draft.saving=false;draft.error=error.message
            for(const field of fields){field.readOnly=false;field.setAttribute('aria-invalid','true')}
            draft.editor.focus();draft.editor.select();syncFolderSelection(draft)
            $('activity').textContent=error.message
        }
        return notice(error.message)
    }
    if(draft!==pendingFolder||current!==path){
        if(opened.has(path))expand(path).then(drawTree).catch(()=>treeCache.delete(path))
        return
    }
    closeFolderDraft(false)
    if(selectCreated){
        clearTimeout(findTimer);$('q').value='';category=0
        clearFolderSelection();resetSelection();sel=null
    }
    // A watcher refresh must not supersede the listing that selects the new folder.
    refreshingCreatedFolder=true
    try{await query(true,selectCreated?created:null)}
    finally{refreshingCreatedFolder=false}
    if(!selectCreated||current!==path||active||pendingFolder||sel?.path!==created)return
    picked.add(created);anchor=created
    markSelection();folderInfo()
    listBox.focus({preventScroll:true})
    for(const b of all('#dirs [data-dir],#filebox [data-file]')){
        if(b.title===created)b.scrollIntoView({block:'nearest'})
    }
}
function showFolderEditors(){
    sides[0].closed=sides[1].closed=false
    hideDrawer()
}
function startFolderDraft(path){
    if(busy||mutating||$('renameInput'))return notice('请先完成当前操作')
    if(pendingFolder){
        // A second request from a scrolled list must reveal the existing card.
        const draft=pendingFolder
        showFolderEditors()
        if(!listBox.contains(draft.card))mountFolderDraft(false,false)
        listBox.scrollTop=0
        draft.fields[0].focus({preventScroll:true})
        syncFolderSelection(draft)
        return
    }
    if(problem)return notice('请先选择可用的目录')
    clearFolderSelection();resetSelection();sel=null
    if(active)folderView()
    choosePlace(0)
    for(const part of breadParts(path))opened.add(part)
    const names=new Set((treeCache.get(path)||rows).map(f=>f.name))
    let initial='新建文件夹'
    for(let i=2;names.has(initial);i++)initial='新建文件夹 ('+i+')'

    const tree=document.createElement('div'),card=document.createElement('div')
    tree.id='newRow';tree.className='item folderDraft'
    tree.innerHTML='<span class="toggleDir"></span>'+fileGlyph('folder')+'<span class="grow folderNameBox"><input maxlength="200" aria-label="工作目录中的新文件夹名称"></span>'
    card.className='file chosen folderDraft'
    card.innerHTML='<div class="row">'+fileIcon({kind:'文件夹'})+'<div class="grow folderNameBox"><input id="newName" maxlength="200" aria-label="新文件夹名称"></div></div><small class="fileMeta">文件夹</small>'
    const fields=[card.querySelector('input'),tree.querySelector('input')]
    const mirror=document.createElement('span')
    mirror.className='folderSelection';mirror.setAttribute('aria-hidden','true')
    const draft=pendingFolder={path,card,tree,fields,mirror,editor:fields[0],saving:false,composing:false}
    for(const [i,field] of fields.entries()){
        const container=i?tree:card
        field.value=initial;field.spellcheck=false;field.autocomplete='off'
        field.onfocus=()=>{draft.editor=field;syncFolderSelection(draft)}
        field.onblur=()=>mirror.remove()
        field.onselectionchange=field.onselect=()=>{
            if(draft.editor===field)syncFolderSelection(draft)
        }
        field.onpointerdown=e=>{
            if(e.button===0&&draft.editor!==field&&field.value===initial){
                e.preventDefault();field.focus();field.select()
            }
        }
        field.oncompositionstart=()=>{draft.composing=true;mirror.remove()}
        field.oncompositionend=()=>{draft.composing=false;syncFolderSelection(draft)}
        field.oninput=()=>{
            clearFolderError(draft)
            fields[1-i].value=field.value
            if(pendingFolder===draft&&$('draftFolderName'))$('draftFolderName').textContent=field.value
            syncFolderSelection(draft)
            for(const el of fields)el.removeAttribute('aria-invalid')
            $('activity').textContent=folderNamingHint
        }
        field.onkeydown=e=>{
            e.stopPropagation()
            if(draft.saving||e.isComposing||draft.composing||e.keyCode===229)return
            if(e.key==='Enter'){e.preventDefault();draft.editor=field;confirmFolder(draft)}
            if(e.key==='Escape'){e.preventDefault();closeFolderDraft();listBox.focus({preventScroll:true})}
        }
        container.onclick=e=>{if(e.target!==field){field.focus();field.select()}}
        container.oncontextmenu=e=>e.stopPropagation()
    }
    showFolderEditors()
    drawTree();renderFiles()
    fields[0].focus({preventScroll:true});fields[0].select();syncFolderSelection(draft)
}
document.addEventListener('pointerdown',e=>{
    if(!pendingFolder||e.button!==0||e.target.closest('.folderDraft'))return
    const box=e.target.closest('#dirs,#filebox')
    if(!box||e.target.closest('.fh,[data-toggle]'))return
    if(e.target===box&&e.offsetX>=box.clientWidth)return
    confirmFolder(pendingFolder,e.target===box)
},true)

function renameInline(f){
    if(!f||f.link||protectedDir(f))return notice('请选择可更名的文件或子目录')
    if(dirtyPath(f.path))return notice('请先保存相关草稿')
    const nodes=all('[data-file],[data-dir],[data-leaf]').filter(b=>b.title===f.path&&b.offsetWidth)
    const b=nodes.find(b=>b===document.activeElement)||nodes.find(b=>b.hasAttribute('data-file'))||nodes[0]
    const label=b?.querySelector('.fname,.grow.cut')
    if(!label||$('renameInput'))return notice('请在目录树或列表中选择要改名的项目')
    const input=document.createElement('input')
    input.className='inp';input.id='renameInput';input.value=f.name;input.maxLength=200
    const split=f.isDir?-1:f.name.lastIndexOf('.')
    label.hidden=true;label.after(input);b.draggable=false
    input.focus();input.setSelectionRange(0,split>0?split:f.name.length)
    if(f.isDir)notice('目录改名可能影响外部工程引用')
    const finish=()=>{input.remove();label.hidden=false;b.draggable=!f.isDir}
    input.onblur=()=>{if(!input.readOnly)finish()}
    input.onclick=input.ondblclick=e=>e.stopPropagation()
    input.onkeydown=async e=>{
        e.stopPropagation()
        if(e.isComposing||input.readOnly)return
        if(e.key==='Escape'){finish();return}
        if(e.key!=='Enter')return
        e.preventDefault()
        if(input.value===f.name)return finish()
        const ext=split>0?f.name.slice(split):''
        const name=ext&&input.value.endsWith(ext)?input.value.slice(0,-ext.length):input.value
        input.readOnly=true
        try{await changeEntries([f],'rename',()=>name);finish()}
        catch(err){notice(err.message);input.readOnly=false;input.focus()}
    }
}
function remapPaths(src,dest){
    const remap=p=>p&&under(p,src)?dest+p.slice(src.length):p
    current=remap(current);active=remap(active);previousFile=remap(previousFile);partner=remap(partner)
    selectedFolder=remap(selectedFolder);jobFilter=remap(jobFilter)
    historyBack=historyBack.map(remap);historyNext=historyNext.map(remap)
    opened=new Set([...opened].map(remap))
    for(const [p,v] of [...views]){views.delete(p);views.set(remap(p),{...v,path:remap(v.path)})}
}
function fileParent(p){return p.slice(0,Math.max(3,p.lastIndexOf('\\')))}
function topEntries(items){
    const folders=items.filter(f=>f.isDir)
    return items.filter(f=>!folders.some(parent=>parent!==f&&under(f.path,parent.path)))
}
function forgetEntry(path){
    const affected=p=>p&&under(p,path)
    if(affected(previousFile))previousFile=''
    if(affected(active))active=affected(partner)?'':partner
    if(affected(partner)||partner===active)partner=''
    if(affected(jobFilter))jobFilter=''
    if(affected(current)){current=fileParent(path);$('q').value='';category=0}
    historyBack=historyBack.filter(p=>!affected(p));historyNext=historyNext.filter(p=>!affected(p))
    for(const p of opened)if(affected(p))opened.delete(p)
    for(const p of views.keys())if(affected(p))views.delete(p)
}
async function refreshEntries(changes,state){
    snapshot(state)
    const refresh=new Set()
    for(const {from,to,folder} of changes){
        if(from)refresh.add(fileParent(from))
        if(to)refresh.add(fileParent(to))
        if(from&&folder){
            for(const path of treeCache.keys())if(under(path,from)){
                treeCache.delete(path)
                if(to)refresh.add(to+path.slice(from.length))
            }
        }
        if(from&&to)remapPaths(from,to)
        else if(from)forgetEntry(from)
    }
    for(const path of refresh)treeCache.delete(path)
    cutBuffer=[];sel=null;clearFolderSelection();sizes.clear();resetSelection()
    const chosen=changes.length===1?changes[0].to:''
    if(chosen)picked.add(chosen)
    await query(true,chosen)
    for(const path of refresh){
        if(opened.has(path)&&!treeCache.has(path))await expand(path).catch(()=>{})
    }
    drawTree();paint();drawJobs()
}
function reportChange(message,issues){
    if(issues.length)modal(message||'未完成操作','<div class="batch">'+issues.map(safe).join('<br>')+'</div><div class="end"><button class="primary" id="accept">知道了</button></div>')
    else return notice(message)
    action('accept',closeModal)
}
function undoHint(){
    const key=hint('undoFiles')
    return key?' · '+key+' 撤销':''
}
async function changeEntries(items,cmd,value){
    if(mutating||busy)throw Error('请等待当前操作完成')
    if(items.some(f=>dirtyPath(f.path)||f.link||protectedDir(f)))throw Error('存在草稿、链接或受保护目录，请先检查选择')
    if(cmd==='move')items=topEntries(items)
    mutating=true
    const group=Date.now()+'-'+(++seq),issues=[],changes=[]
    try{
        for(const [i,f] of items.entries()){
            try{
                const path=f.path,arg=value(i)
                const dest=await rpc(cmd,{path,name:arg,dest:arg,group})
                if(dest!==path)changes.push({from:path,to:dest,folder:f.isDir})
            }catch(e){issues.push(f.name+' · '+e.message)}
        }
        if(!changes.length){
            if(issues.length)throw Error(issues.join('\n'))
            return notice('位置或名称未变化')
        }
        await refreshEntries(changes,(await rpc('init')).snapshot)
        reportChange((cmd==='move'?'已移动 ':'已重命名 ')+changes.length+' 项'+undoHint(),issues)
    }finally{mutating=false}
}
async function undoFiles(){
    if(mutating||busy||draggedFiles)return notice('请等待当前操作完成')
    mutating=true
    try{
        const result=await rpc('undoFiles',{drafts:[...mdDrafts.keys(),...noteDraft.keys()]})
        if(result.changes.length)await refreshEntries(result.changes,result.snapshot)
        reportChange(result.changes.length?'已撤销'+result.label+' · '+result.changes.length+' 项':'无法撤销'+result.label,result.issues)
    }catch(e){notice(e.message)}
    finally{mutating=false}
}
function selectionMenu(e){
    const items=selection()
    menu(e,[...(items.some(f=>f.link)?[]:[workMenu(items.map(f=>f.path))]),['复制所选文件','copy',()=>copyItems(items)],['剪切所选项','copy',()=>cutItems(items)],['批量重命名','pencil',()=>batchRename(items)],['批量添加待办','check',()=>batchJobs(items)],['删除所选项','trash',()=>removeItems(items)]])
}
async function copyItems(items){
    if(!items.length)return
    if(items.some(f=>f.isDir||f.link))return notice('复制仅支持普通文件，请取消勾选目录或链接')
    await rpc('copyMany',{paths:items.map(f=>f.path)});cutBuffer=[];notice('已复制 '+items.length+' 个文件')
}
function cutItems(items){
    if(!items.length)return
    if(items.some(f=>protectedDir(f)||f.link))return notice('不能剪切根目录或链接')
    cutBuffer=items;notice('已剪切 '+items.length+' 项 · 在工作台内粘贴，Esc 取消')
}
function pasteHere(path){
    if(!cutBuffer.length)return addFiles('pasteFiles',path)
    const items=cutBuffer
    modal('移动 '+items.length+' 项','<p>目标目录 · '+safe(path)+'</p><p>仅支持同盘移动，外部工程引用可能受影响。</p><div class="batch">'+items.map(f=>safe(f.path)).join('<br>')+'</div>'+ending('确认移动'))
    onAccept(async()=>{closeModal();cutBuffer=[];await changeEntries(items,'move',()=>path)})
}
function batchRename(items){
    modal('批量重命名','<label class="form">名称前缀<input id="prefixName" class="inp" maxlength="160"></label><p>按列表顺序编号，保留原扩展名。请核对外部工程引用。</p><div class="batch" id="renamePlan"></div>'+ending('确认重命名'))
    const input=$('prefixName'),name=i=>input.value.trim()+'-'+String(i+1).padStart(2,'0')
    input.oninput=()=>{html('renamePlan',items.map((f,i)=>safe(f.name)+' → '+safe(name(i)+(f.isDir?'':f.name.match(/\.[^.]+$/)?.[0]||''))).join('<br>'))}
    input.oninput();input.focus()
    onAccept(async()=>{if(!input.value.trim())return notice('请输入名称前缀');const names=items.map((_,i)=>name(i));closeModal();await changeEntries(items,'rename',i=>names[i])})
}
function batchJobs(items){
    modal('添加关联待办','<p>为选中的 '+items.length+' 项分别新建待办。</p>'+ending('添加'))
    onAccept(async()=>{
        for(const f of items)await save('todo',{path:f.path,title:'处理 '+f.name})
        closeModal();drawJobs()
    })
}
function removeItems(items,mode='menu'){
    const permanent=mode==='permanent',direct=mode==='recycle'
    if(!items.length)return
    if(mutating||busy)return notice('请等待当前操作完成')
    if(items.some(protectedDir))return notice('不能删除工作根目录或其父目录')
    if(items.some(f=>f.link||dirtyPath(f.path)))return notice('请先保存相关草稿并取消选择链接')
    items=topEntries(items)
    const count=items.length,scope=items.some(f=>f.isDir)?'包含所有文件和子文件夹。':''
    const label=permanent?'永久删除':count===1?(items[0].isDir?'删除文件夹':'删除文件'):'移入回收站'
    const warning=permanent?'<strong class="danger">这些项目不会进入回收站，永久删除后无法撤销。</strong>':'将移入 Windows 回收站。若无法回收，操作会停止。'
    // Protect against replacement between selection and removal, including direct Delete.
    const keys=items.map(f=>rpc('removalKey',{path:f.path,folder:f.isDir}).catch(error=>error))
    async function runRemoval(){
        if(mutating||busy)return notice('请等待当前操作完成')
        if(items.some(f=>dirtyPath(f.path)))return notice('请先保存相关草稿')
        const changes=[],issues=[],group=Date.now()+'-'+(++seq)
        mutating=true
        try{
            let state
            for(const [i,f] of items.entries()){
                try{
                    const key=await keys[i]
                    if(key instanceof Error)throw key
                    const r=await rpc(permanent?'permanentDelete':'recycle',{path:f.path,folder:f.isDir,key,group,confirmed:true})
                    changes.push({from:f.path,to:'',folder:f.isDir});state=r.snapshot
                    if(r.warning)issues.push(r.warning)
                }catch(e){issues.push(f.name+' · '+e.message)}
            }
            if(!direct)closeModal()
            if(changes.length)await refreshEntries(changes,state)
            else if(permanent)await query(true)
            if(direct){
                if(issues.length)notice(issues[0]+(issues.length>1?'，共 '+issues.length+' 项需检查':''))
                return
            }
            const message=changes.length?(permanent?'已永久删除 ':'已移入回收站 ')+changes.length+' 项'+(permanent?'':undoHint()):'未能'+label
            reportChange(message,issues)
        }finally{mutating=false}
    }
    if(direct)return runRemoval()
    modal(label+(count>1?' '+count+' 项':'')+'？','<p>'+scope+warning+'</p><div class="batch">'+items.map(f=>safe(f.path)).join('<br>')+'</div><p>保留任务和待办，移除对应的路径关联。</p>'+ending(permanent?label:'移入回收站'))
    $('cancel').focus()
    if(permanent)$('accept').classList.add('permanent')
    onAccept(runRemoval)
}
function refreshLater(path){
    clearTimeout(refreshTimer)
    refreshTimer=setTimeout(async()=>{
        if(current!==path)return
        if(loadingFolder||refreshingCreatedFolder||busy||mutating||rubber||$('newName')||$('renameInput')||$('pop').style.display==='flex'||draggedFiles)return refreshLater(path)
        sizes.clear()
        const top=listBox.scrollTop
        await query(true,null,false)
        if(current===path)listBox.scrollTop=top
    },450)
}
chrome.webview.addEventListener('message',({data})=>{
    if(data.linkError)notice(data.linkError)
    if(data.workSnapshot){snapshot(data.workSnapshot);refreshWork()}
    if(data.changed===current)refreshLater(current)
    if(data.watchError===current)notice('无法监视此目录，请使用刷新命令')
})
function imageControls(area,img){
    img.draggable=false
    area.addEventListener('wheel',e=>{
        if(!e.ctrlKey)return
        e.preventDefault()
        const r=img.getBoundingClientRect(),x=(e.clientX-r.left)/r.width,y=(e.clientY-r.top)/r.height
        magnify(scalePct-Math.sign(e.deltaY)*10)
        const next=img.getBoundingClientRect()
        area.scrollBy(next.left+x*next.width-e.clientX,next.top+y*next.height-e.clientY)
    },{passive:false})
    img.ondblclick=()=>magnify(scalePct===100?Math.round(100*Math.max(img.naturalWidth/img.width,img.naturalHeight/img.height)):100)
    let drag
    area.onpointerdown=e=>{
        if(e.button!==1)return
        e.preventDefault();area.setPointerCapture(e.pointerId);area.style.cursor='grabbing'
        drag=[e.clientX,e.clientY,area.scrollLeft,area.scrollTop]
    }
    area.onpointermove=e=>{if(drag)area.scrollTo(drag[2]+drag[0]-e.clientX,drag[3]+drag[1]-e.clientY)}
    area.onlostpointercapture=()=>{drag=null;area.style.cursor=''}
}
