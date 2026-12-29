// One command catalogue drives both settings and keyboard dispatch.
const keyGroups={
    '通用':[
        ['settings','打开设置','Ctrl+,',()=>settings()],
        ['keys','快捷键设置','Ctrl+Shift+K',()=>settings(4)],
        ['find','搜索文件、消息或资产','Ctrl+F',focusSearch],
        ['findAlt','搜索（备用）','F3',focusSearch],
        ['refresh','刷新目录或消息','F5',()=>page===3?sync(true):page===0&&$('refresh').click()],
        ['escape','退出当前操作','Escape',escapeAction],
        ...[0,3,1,2,4].map((p,i)=>['page'+p,['工作台','AI 协同','关系图谱','场景工具箱','性能分析'][i],'Ctrl+'+(i+1),()=>show(p,true)])
    ],
    '文件管理':[
        ['rename','重命名','F2',items=>items.length>1?batchRename(items):renameInline(items[0])],
        ['all','全选','Ctrl+A',selectAllFiles],
        ['copy','复制文件','Ctrl+C',copyItems],
        ['cut','剪切（工作台内）','Ctrl+X',cutItems],
        ['paste','粘贴到当前目录','Ctrl+V',()=>pasteHere(current)],
        ['path','复制路径','Ctrl+Shift+C',items=>copyPath(items[0]?.path||current)],
        ['undoFiles','撤销上一步文件操作','Ctrl+Z',undoFiles],
        ['delete','直接移入回收站','Delete',items=>removeItems(items,'recycle')],
        ['permanentDelete','永久删除（需确认）','Shift+Delete',items=>removeItems(items,'permanent')],
        ['explore','在资源管理器中打开当前目录','Ctrl+Shift+E',()=>$('explore').click()],
        ['pinFolder','收藏 / 取消收藏当前目录','Ctrl+D',()=>$('pinFolder').click()],
        ['addFiles','添加文件到当前目录','Ctrl+O',()=>$('addFiles').click()],
        ['addRoot','添加工作目录','Ctrl+Shift+O',()=>$('addRoot').click()],
        ['newFolder','新建文件夹','Ctrl+Shift+N',()=>inlineCreate()],
        ['newNote','新建速记','Ctrl+N',()=>inlineCreate('.md')],
        ['address','跳转到路径','Ctrl+L',addressBar],
        ['enter','打开文件或进入目录','Enter',items=>items.length===1&&openEntry(items[0])],
        ['space','快速预览 / 返回目录','Space',quickPreview],
        ['up','上一级','Alt+ArrowUp',()=>$('up').click()],
        ['back','后退','Alt+ArrowLeft',()=>$('back').click()],
        ['forward','前进','Alt+ArrowRight',()=>$('forward').click()],
        ['tree','工作目录','Ctrl+B',()=>$('libraryToggle').click()],
        ['toggleCurrent','展开 / 折叠当前目录','Alt+ArrowDown',()=>changeTree(breadParts(current).every(p=>opened.has(p))?'collapse':'expand',current)],
        ['collapseAll','折叠全部目录','Ctrl+Shift+ArrowLeft',()=>changeTree('collapseAll')],
        ['expandAll','展开当前目录及所有子目录','Ctrl+Shift+ArrowRight',()=>changeTree('expandAll',current)],
        ['jobs','展开 / 收起待办','Ctrl+J',()=>{const open=$('jobarea').hidden||$('tasks').hidden||$('filesRail').hidden;openLibrary();toggleTasks(open)}],
        ['todo','新建待办','Ctrl+Shift+J',()=>todoDlg()],
        ['details','查看属性','Alt+Enter',items=>{if(!active&&items.length===1&&!items[0].isDir)enterFile(items[0]);openLibrary(!!active)}],
        ['grid','列表 / 缩略图','Ctrl+G',()=>$('tiles').click()],
        ['prevRow','上移选择','ArrowUp',()=>stepRow(-1)],
        ['nextRow','下移选择','ArrowDown',()=>stepRow(1)]
    ],
    '目录树':[
        ['expandFolder','展开选中的文件夹','ArrowRight',(items,e)=>folderKeyAction('expand',items,e)],
        ['collapseFolder','折叠选中的文件夹','ArrowLeft',(items,e)=>folderKeyAction('collapse',items,e)]
    ],
    '文件预览':[
        ['prev','上一个文件','ArrowLeft',()=>adjacent(-1)],
        ['next','下一个文件','ArrowRight',()=>adjacent(1)],
        ['first','第一个文件','Home',()=>enterFile(display.find(f=>!f.isDir&&!f.link))],
        ['last','最后一个文件','End',()=>enterFile(display.findLast(f=>!f.isDir&&!f.link))],
        ['compare','文件对比','Ctrl+Shift+D',()=>$('compare').click()],
        ['fit','适应窗口','Ctrl+0',()=>magnify(100)],
        ['larger','放大','Ctrl+=',()=>magnify(scalePct+25)],
        ['smaller','缩小','Ctrl+-',()=>magnify(scalePct-25)],
        ['full','全屏','F11',()=>$('focusView').click()],
        ['save','保存 Markdown','Ctrl+S',(_,e)=>(e.target.closest('.markdown')||document.querySelector('#stage .markdown'))?.save()]
    ],
    '关系图谱':[
        ['graphFind','搜索图谱','Ctrl+K',()=>graphCommand('graphFind')],
        ['graphAlt','搜索图谱（备用）','/',()=>graphCommand('graphFind')],
        ['graphFull','专注画布','F',()=>graphCommand('graphFull')],
        ['graphReset','复位图谱','0',()=>graphCommand('graphReset')]
    ],
    'AI 协同':[
        ['mailPrev','上一会话','ArrowUp',()=>stepMail(-1)],
        ['mailNext','下一会话','ArrowDown',()=>stepMail(1)],
        ['reply','确认回复','Ctrl+Enter',()=>$('send')?.click()]
    ]
}
const keyCommands=Object.entries(keyGroups).flatMap(([group,rows])=>rows.map(([id,label,key,run])=>({group,id,label,key,run})))
// Existing custom bindings take precedence over newly introduced defaults.
const newDirectoryKeys=new Set(['explore','pinFolder','addFiles','addRoot','toggleCurrent','collapseAll','expandAll','expandFolder','collapseFolder'])
function sharesKeyScope(a,b){
    if(a===b||a==='通用'||b==='通用')return true
    return (a==='文件管理'&&['目录树','文件预览'].includes(b))||(b==='文件管理'&&['目录树','文件预览'].includes(a))
}
function binding(c,map=prefs.shortcuts){
    if(map?.[c.id]!=null)return map[c.id]
    if(newDirectoryKeys.has(c.id)&&keyCommands.some(other=>sharesKeyScope(c.group,other.group)&&map?.[other.id]===c.key))return ''
    return c.key
}
const hint=id=>binding(keyCommands.find(c=>c.id===id))
function graphCommand(action){$('graphFrame').contentWindow.postMessage({action},'*')}
function sendGraphKeys(){
    const frame=$('graphFrame')
    if(frame.srcdoc)frame.contentWindow.postMessage({graphKeys:Object.fromEntries(keyCommands.filter(c=>['关系图谱','通用'].includes(c.group)).map(c=>[c.id,binding(c)]))},'*')
}
$('graphFrame').addEventListener('load',sendGraphKeys)
window.addEventListener('message',e=>{
    if(e.source!==$('graphFrame').contentWindow||page!==1||!ready||$('pop').style.display==='flex')return
    const c=keyCommands.find(c=>c.id===e.data?.graphGlobal&&c.group==='通用')
    if(c&&/^(settings|keys|page[0-4])$/.test(c.id))c.run()
})
// Keep paths in title attributes on tree, file and breadcrumb entries intact.
const toolbarHints={
    libraryToggle:['tree',()=>$('library').hidden?'展开工作目录':'收起工作目录'],
    addRoot:['addRoot','添加工作目录','可多选或拖入文件夹，右键可粘贴路径'],
    back:[()=>active?'':'back','后退到上个目录'],
    forward:['forward','前进到下个目录'],
    up:['up','上一级目录'],parentDir:['up','上一级目录'],
    refresh:['refresh','刷新当前目录'],
    pinFolder:['pinFolder',()=>prefs.pins.includes(current)?'取消收藏当前目录':'收藏当前目录'],
    explore:['explore','在资源管理器中打开当前目录'],
    mkdir:['newFolder','新建文件夹','右键可选择文件类型'],
    quickNote:['newNote','新建速记','在当前目录创建 Markdown 文件'],
    addFiles:['addFiles','添加文件到当前目录','选择文件并复制到这里，保留原件'],
    overflow:['','更多文件操作'],
    allRecent:['','查看全部最近文件'],
    toFolder:['space','返回目录'],
    inspect:[()=>$('details').hidden||$('filesRail').hidden?'details':'',()=>$('details').hidden||$('filesRail').hidden?'查看文件属性':'返回工作文件'],
    infoToggle:['',()=>$('filesRail').hidden||!$('details').hidden?'展开工作文件与待办':'收起右侧栏'],
    viewGrid:['grid',()=>folderTiles?'切换为详细列表':'切换为缩略图网格'],
    tiles:['grid',()=>railTiles?'切换为列表':'切换为缩略图'],
    railClose:['','收起右侧栏'],
    prevFile:['prev','上一个文件'],nextFile:['next','下一个文件'],
    less:['smaller','缩小'],scale:['fit','适应窗口'],moreZoom:['larger','放大'],
    compare:['compare',()=>partner?'退出文件对比':'对比文件'],
    focusView:['full',()=>desk.classList.contains('focused')?'退出全屏':'全屏预览'],
    taskToggle:['jobs',()=>$('jobarea').hidden?'展开我的待办':'收起我的待办'],
    workHome:['','工作任务与待办'],jobNew:['todo','新建待办'],
    settings:['settings','打开设置'],
    p0:['page0','工作台'],p3:['page3','AI 协同',()=>$('p3').dataset.pending],
    p1:['page1','关系图谱'],p2:['page2','场景工具箱'],p4:['page4','性能分析'],
    refreshMail:['refresh','刷新消息',()=>$('refreshMail').dataset.status]
}
const actionTip=$('actionTip')
let hintOwner=null,hintTimer
function hideActionTip(){
    clearTimeout(hintTimer)
    hintOwner?.removeAttribute('aria-describedby')
    hintOwner=null;actionTip.hidden=true
}
function actionDescription(b){
    const [id,label,note]=toolbarHints[b.id].map(v=>typeof v==='function'?v():v)
    const key=id?hint(id):''
    if(key)b.setAttribute('aria-keyshortcuts',key.replace(/^Ctrl\+/,'Control+'))
    else b.removeAttribute('aria-keyshortcuts')
    if(!b.textContent.trim()||b.id==='explore')b.setAttribute('aria-label',label)
    return {label,key:id?(key||'未设置快捷键'):'',note}
}
function queueActionTip(b){
    if(!ready||draggedFiles||$('pop').style.display==='flex')return
    hideActionTip();hintOwner=b
    hintTimer=setTimeout(()=>{
        if(!b.isConnected||!b.offsetWidth||$('pop').style.display==='flex')return hideActionTip()
        const {label,key,note}=actionDescription(b)
        $('tipText').textContent=label
        $('tipKey').textContent=key;$('tipKey').hidden=!key
        $('tipNote').textContent=note||'';$('tipNote').hidden=!note
        actionTip.hidden=false
        b.setAttribute('aria-describedby',actionTip.id)
        // DOM rectangles are viewport pixels, but app children inherit CSS zoom.
        const rect=b.getBoundingClientRect(),bounds=app.getBoundingClientRect()
        const zoom=Number(app.style.zoom)||1,pad=7
        const x=(rect.left+rect.width/2-bounds.left)/zoom-actionTip.offsetWidth/2
        const below=(rect.bottom-bounds.top)/zoom+pad
        const above=(rect.top-bounds.top)/zoom-pad-actionTip.offsetHeight
        const bottom=app.clientHeight-actionTip.offsetHeight-pad
        actionTip.style.left=clamp(x,pad,app.clientWidth-actionTip.offsetWidth-pad)+'px'
        actionTip.style.top=clamp(below<=bottom?below:above,pad,bottom)+'px'
    },320)
}
for(const id of Object.keys(toolbarHints)){
    const b=$(id)
    b.removeAttribute('title');b.dataset.actionHint=''
    b.addEventListener('pointerenter',e=>{if(!e.buttons&&e.pointerType!=='touch')queueActionTip(b)})
    b.addEventListener('focus',()=>{if(b.matches(':focus-visible'))queueActionTip(b)})
    for(const event of ['pointerleave','blur'])b.addEventListener(event,()=>{if(hintOwner===b)hideActionTip()})
}
for(const event of ['pointerdown','keydown','scroll','dragstart','contextmenu','pointercancel'])
    document.addEventListener(event,hideActionTip,true)
window.addEventListener('blur',hideActionTip)
window.addEventListener('resize',hideActionTip)
function keyHints(){
    sendGraphKeys();hideActionTip()
    $('searchHint').textContent=(hint('find')?hint('find')+' ':'')+'搜索'+(page===3?'消息':'')
    for(const id of Object.keys(toolbarHints))actionDescription($(id))
}
function keyOf(e){
    if(e.metaKey||['Control','Shift','Alt','Meta','Process','Dead','Unidentified'].includes(e.key))return ''
    const key=e.key===' '?'Space':e.key.length===1?e.key.toUpperCase():e.key
    return (e.ctrlKey?'Ctrl+':'')+(e.altKey?'Alt+':'')+(e.shiftKey?'Shift+':'')+key
}
function setupKeys(){
    draft.shortcuts={...prefs.shortcuts}
    html('keysPanel','<div class="bt keyTop"><input class="inp" placeholder="搜索功能或快捷键" id="keySearch"><button class="soft" id="resetKeys">恢复全部默认</button></div><p class="small" id="keyTip">点击按键后输入新组合，Esc 取消录制。保存设置后生效。</p><div id="keyRows"></div><p class="small">固定操作 · 输入框 Enter 确认，Esc 取消。单击选中文件，双击方式可在通用设置中选择。Ctrl / Shift + 单击多选，工作台内拖动移动文件，Ctrl + 拖动复制文件，鼠标侧键前进后退，图片 Ctrl + 滚轮缩放、中键平移。输入时保留系统编辑键。日期选择器使用方向键切换日期、PageUp / PageDown 翻月。</p>')
    function assign(c,key){
        const other=keyCommands.find(k=>k!==c&&key&&binding(k,draft.shortcuts)===key&&
            sharesKeyScope(c.group,k.group))
        if(other){$('keyTip').textContent='快捷键冲突 · '+key+' 已用于「'+other.label+'」';return false}
        draft.shortcuts[c.id]=key
        $('keyTip').textContent=c.label+' · '+(key||'未绑定')+'，保存后生效'
        render();return true
    }
    function render(){
        const q=$('keySearch').value.toLowerCase().trim()
        let group='',rows=''
        for(const [i,c] of keyCommands.entries()){
            const key=binding(c,draft.shortcuts)
            if(!(c.label+key+c.group).toLowerCase().includes(q))continue
            if(group!==c.group){group=c.group;rows+='<h3>'+group+'</h3>'}
            rows+='<div class="row keyRow"><span class="grow">'+c.label+'</span><button class="soft" data-bind="'+i+'">'+safe(key||'未绑定')+'</button><button data-clear="'+i+'">清除</button><button data-default="'+i+'">复原</button></div>'
        }
        html('keyRows',rows||'<p>没有匹配的快捷键</p>')
        wire('clear',i=>assign(keyCommands[i],''))
        wire('default',i=>assign(keyCommands[i],keyCommands[i].key))
        wire('bind',(i,b)=>{
            b.textContent='请按键…';b.classList.add('on');b.focus();b.dataset.record='1'
            b.onblur=()=>{delete b.dataset.record;b.textContent=binding(keyCommands[i],draft.shortcuts)||'未绑定';b.classList.remove('on')}
            b.onkeydown=e=>{
                e.preventDefault();e.stopPropagation()
                if(e.key==='Escape'){b.blur();return}
                const key=keyOf(e)
                if(!key||e.isComposing)return
                if(['Alt+F4','Ctrl+Alt+Delete','Alt+Tab','Ctrl+Esc'].includes(key)||(!e.ctrlKey&&!e.altKey&&['reply','save','settings'].includes(keyCommands[i].id)&&!/^F\d+$/.test(key))){
                    $('keyTip').textContent='请使用可用的 Ctrl、Alt 组合或功能键';return
                }
                assign(keyCommands[i],key)
            }
        })
    }
    $('keySearch').oninput=render
    action('resetKeys',()=>{draft.shortcuts={};$('keySearch').value='';render();$('keyTip').textContent='已恢复默认，保存后生效'})
    render()
}
function focusSearch(){
    if(page===1)return graphCommand('graphFind')
    if(page===0&&active)openLibrary()
    if(page===3)$('mailarea').classList.remove('reading')
    const input=$(page===3?'mailQuery':page===0?'q':'assetQuery')
    if(input?.offsetWidth){input.focus();input.select()}
}
function stepMail(n){
    const items=all('[data-msg]'),i=items.indexOf(document.activeElement.closest('[data-msg]'))
    const item=items[i+n];if(item){item.focus();item.click()}
}
function stepRow(n){
    if(!display.length)return
    const i=clamp(display.indexOf(sel)+n,0,display.length-1)
    chooseFile({},display[i]);listBox.focus()
    all('[data-file]')[i]?.scrollIntoView({block:'nearest'})
}
function goBack(){if(active)returnFolder();else $('back').click()}
function escapeAction(){
    if($('menu').style.display==='block')return hideMenu()
    if($('pop').style.display==='flex')return closeModal()
    if(treeExpanding){stopTreeExpansion();return notice('已停止展开目录')}
    if(cutBuffer.length){cutBuffer=[];return notice('已取消剪切')}
    if(desk.classList.contains('focused'))return endFocus()
    filterPopup(false);hideDrawer();$('mailarea').classList.remove('reading')
    if(page===1)return graphCommand('escape')
    const otherSelection=picked.size>1||picked.size===1&&!picked.has(active)
    if(page===0&&(active?otherSelection:treePicking)){
        resetSelection();sel=display.find(f=>f.path===active)||null;anchor=active
        document.activeElement?.blur();markSelection();folderInfo();return
    }
    if(page===0&&active)returnFolder()
    else if(page===0){resetSelection();sel=null;markSelection();folderInfo()}
}
document.addEventListener('keydown',e=>{
    if(e.defaultPrevented||e.isComposing||e.keyCode===229||e.target.closest('[data-record]'))return
    const key=keyOf(e)
    if(!key)return
    if($('pop').style.display==='flex'){
        if(key==='Escape'||(!e.target.closest('input,textarea,select')&&key===hint('escape'))){e.preventDefault();closeModal()}
        return
    }
    if(page===0&&pendingFolder&&!pendingFolder.saving&&key==='Escape'){
        e.preventDefault();closeFolderDraft();listBox.focus({preventScroll:true});return
    }
    if(!ready||$('newName')||$('renameInput'))return
    const c=keyCommands.find(c=>binding(c)===key&&(c.group==='通用'||(c.group==='AI 协同'?page===3:c.group==='关系图谱'?page===1:page===0&&(c.group==='文件管理'||c.group===(active?'文件预览':'目录树')))))
    if(!c)return
    if((c.group==='目录树'||['toggleCurrent','collapseAll','expandAll'].includes(c.id))&&(pendingFolder||mutating||busy))return
    const field=e.target.isContentEditable||e.target.closest('input,textarea,select')
    if(field&&!['save','reply','escape','settings','find','findAlt','refresh','keys'].includes(c.id))return
    if(c.id==='reply'&&e.target!==$('reply'))return
    if(c.id==='copy'&&!getSelection().isCollapsed)return
    if(field&&key!=='Escape'&&!e.ctrlKey&&!e.altKey&&!/^F\d+$/.test(key))return
    if(field&&c.id==='save'&&!e.target.closest('.markdown'))return
    if(e.target.closest('button:not([data-leaf])')&&['Space','Enter'].includes(key))return
    if(c.group==='文件管理'&&['delete','permanentDelete','rename','cut','copy','enter','space'].includes(c.id)&&e.target.closest('button:not([data-dir],[data-leaf])'))return
    e.preventDefault()
    if(e.repeat&&!['next','prev','prevRow','nextRow','larger','smaller','mailPrev','mailNext'].includes(c.id))return
    const tree=e.target.closest('[data-dir],[data-leaf]')
    let items=selection()
    if(tree&&!treePicking)items=[treeFiles.get(tree.title)||folderEntry(tree.title)]
    else if(selectedFolder===current&&current&&e.target===document.body)items=[folderEntry(current)]
    else if(!treePicking&&!items.length&&sel&&display.includes(sel))items=[sel]
    hideMenu();c.run(items,e)
})
document.addEventListener('mouseup',e=>{
    if(page!==0||$('pop').style.display==='flex'||![3,4].includes(e.button))return
    e.preventDefault();if(e.button===3)goBack();else $('forward').click()
})
