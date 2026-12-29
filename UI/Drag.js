// Keep the native WebView2 drag session (including external files and the Ctrl cursor).
let draggedFiles=null,dropTarget=null,fileLift=null
const dropHint=document.createElement('div')
dropHint.className='dropHint cut'
dropHint.hidden=true
app.append(dropHint)
function highlightDrop(el,blocked=false){
    // The AI reply box handles its own drops and calls this same highlighter.
    if(!el||el.classList.contains('replyBox'))dropHint.hidden=true
    if(dropTarget!==el)dropTarget?.classList.remove('dropTarget','dropBlocked')
    dropTarget=el
    el?.classList.toggle('dropBlocked',blocked)
    el?.classList.toggle('dropTarget',!blocked)
}
function finishFileDrag(cancelled=false){
    const lift=fileLift
    draggedFiles=fileLift=null
    highlightDrop(null)
    if(!lift)return
    const {row,card,x,y}=lift
    row.removeEventListener('dragend',cancelFileDrag)
    row.classList.remove('fileLifted')
    card.remove()
    if(!cancelled||!row.isConnected||!motionOK()||x==null)return
    const rect=row.getBoundingClientRect(),z=Number(app.style.zoom)||1
    if(!rect.width||rect.bottom<=0||rect.top>=innerHeight)return
    const dx=(rect.left+Math.min(36,rect.width/2)-x)/z
    const dy=(rect.top+rect.height/2-y)/z
    Object.assign(card.style,{left:(x/z-10)+'px',top:(y/z-10)+'px'})
    app.append(card)
    const a=card.animate([{opacity:.82},{transform:'translate('+dx+'px,'+dy+'px) scale(.35)',opacity:0}],
        {duration:180,easing:'cubic-bezier(.2,.75,.25,1)'})
    a.onfinish=a.oncancel=()=>card.remove()
}
function cancelFileDrag(){finishFileDrag(true)}
// enableFileDrag has already collected and checked the selection at the source.
document.addEventListener('dragstart',e=>{
    if(!draggedFiles||e.defaultPrevented)return
    const row=e.target.closest('[data-file],[data-leaf],[data-dir]')
    if(!row)return
    const f=draggedFiles.find(item=>item.path===row.title)||draggedFiles[0]
    const card=document.createElement('div'),count=draggedFiles.length
    card.className='fileLift'
    card.setAttribute('aria-hidden','true')
    const glyph=f.isDir?'folder':fileView(f)[0]
    card.innerHTML='<div>'+fileGlyph(glyph,true)+'<span class="cut">'+safe(f.name)+'</span>'+
        (count>1?'<b>'+count+'</b>':'')+'</div>'
    const lift=fileLift={row,card}
    // Listen on the source too. A tree refresh may detach it before dragend.
    row.addEventListener('dragend',cancelFileDrag,{once:true})
    const z=Number(app.style.zoom)||1
    card.style.left=clamp(e.clientX/z-10,0,app.clientWidth-255)+'px'
    card.style.top=clamp(e.clientY/z-10,0,app.clientHeight-74)+'px'
    app.append(card)
    e.dataTransfer.setDragImage?.(card,10,10)
    // Chromium captures the drag image after dragstart returns.
    requestAnimationFrame(()=>{
        if(fileLift!==lift)return
        card.remove()
        row.classList.add('fileLifted')
    })
})
function destination(e){
    if(droppingFolders(e))return {el:$('addRoot'),roots:true}
    const dir=e.target.closest('[data-dir],[data-trail]')
    if(dir)return {el:dir,path:dir.title}
    const row=e.target.closest('[data-file]'),entry=display[row?.dataset.file]
    if(entry?.isDir)return {el:row,path:entry.path,link:entry.link}
    if(e.target.closest('#filebox,#filePanel')&&!e.target.closest('input,textarea,select'))return {el:$('filebox'),path:current}
    return null
}
function fileDropPlan(e){
    const blocked=(text,el)=>({effect:'none',text,el})
    if(page!==0||$('pop').style.display==='flex')return blocked('')
    if(busy||mutating)return blocked('请等待当前操作完成')
    if($('newName')||$('renameInput'))return blocked('请先完成命名')
    const dest=destination(e)
    if(!dest)return blocked('请拖到目标目录或文件列表')
    const {el,path}=dest
    if(dest.link)return blocked('不能拖入链接目录',el)
    if(!draggedFiles){
        // Entry metadata can be unavailable until drop. The host always checks real paths.
        const entries=Array.from(e.dataTransfer.items).filter(i=>i.kind==='file').map(i=>i.webkitGetAsEntry?.())
        if(dest.roots){
            if(entries.some(i=>i?.isFile))return blocked('工作目录只接受文件夹',el)
            return {...dest,effect:'copy',text:'添加工作目录 · 保留原位置'}
        }
        if(entries.length&&entries.every(i=>i?.isDirectory))return blocked('请将文件夹拖到工作目录的 ＋',el)
    }
    if(!path)return blocked('请先选择工作目录',el)
    const label='「'+base(path)+'」'
    if(!draggedFiles||e.ctrlKey){
        if(draggedFiles?.some(f=>f.isDir))return blocked('复制仅支持普通文件',el)
        return {...dest,effect:'copy',text:'复制到 '+label+' · 重名自动编号'}
    }
    // Match changeEntries. Keep partial batches so the host can report individual failures.
    const target=path.toLowerCase()
    const items=draggedFiles.filter(f=>fileParent(f.path).toLowerCase()!==target)
    if(!items.length)return blocked('已在此目录中',el)
    if(items.some(f=>dirtyPath(f.path)))return blocked('请先保存草稿再移动',el)
    const local=items.filter(f=>f.path.slice(0,2).toLowerCase()===target.slice(0,2))
    if(!local.length)return blocked(items.some(f=>f.isDir)?'文件夹仅支持同盘移动':'跨盘请按住 Ctrl 复制',el)
    const allowed=local.filter(f=>!f.isDir||!under(path,f.path))
    if(!allowed.length)return blocked('不能移入自身或子目录',el)
    const note=allowed.length<draggedFiles.length?' · 部分项目将跳过':' · 重名跳过'
    return {...dest,effect:'move',items,text:'移动到 '+label+note}
}
document.addEventListener('dragover',e=>{
    if(!draggedFiles&&!e.dataTransfer.types.includes('Files'))return
    e.preventDefault()
    const plan=fileDropPlan(e),blocked=plan.effect==='none'
    e.dataTransfer.dropEffect=plan.effect
    highlightDrop(plan.el,blocked)
    if(fileLift){fileLift.x=e.clientX;fileLift.y=e.clientY}
    if(!plan.text)return
    dropHint.classList.toggle('blocked',blocked)
    if(dropHint.textContent!==plan.text)dropHint.textContent=plan.text
    dropHint.hidden=false
    const z=Number(app.style.zoom)||1,x=e.clientX/z,y=e.clientY/z
    const width=dropHint.offsetWidth,height=dropHint.offsetHeight
    dropHint.style.left=clamp(x-18,6,app.clientWidth-width-6)+'px'
    dropHint.style.top=clamp(y>height+20?y-height-15:y+74,6,app.clientHeight-height-6)+'px'
})
document.addEventListener('dragleave',e=>{if(!e.relatedTarget)highlightDrop(null)})
document.addEventListener('dragend',cancelFileDrag)
document.addEventListener('drop',e=>{
    if(!draggedFiles&&!e.dataTransfer.types.includes('Files'))return
    e.preventDefault()
    const source=draggedFiles,plan=fileDropPlan(e)
    finishFileDrag(plan.effect==='none')
    if(plan.effect==='none'){if(plan.text)notice(plan.text);return}
    if(plan.roots)return addDirectories('dropRoots','',Array.from(e.dataTransfer.files))
    if(!source)return addFiles('dropFiles',plan.path,Array.from(e.dataTransfer.files))
    if(plan.effect==='copy')return addFiles('copyInto',plan.path,null,source.map(f=>f.path))
    changeEntries(plan.items,'move',()=>plan.path).catch(err=>notice(err.message))
})
