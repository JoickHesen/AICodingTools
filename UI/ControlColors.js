// Only these workbench surfaces can be styled. Settings stay readable during edits.
const controlParts={
    header:['顶部栏','Nexus Studio','header','header .brand','bg','white'],
    nav:['导航选中项','工作台','header nav .glassLens','header nav button.on','selected','active'],
    tabs:['导航未选项','AI 协同','header nav','header nav button:not(.on)','track','sub'],
    settings:['设置按钮','设置','#settings',null,'rail','sub'],
    library:['左侧工作目录','工作目录','#library','#library .head h2','rail','white'],
    create:['新建按钮','新建','#mkdir',null,'rail','sub'],
    note:['速记按钮','速记','#quickNote',null,'rail','sub'],
    add:['添加按钮','添加','#addFiles',null,'action','onP'],
    places:['目录选中项','目录','#places .glassLens','#places button.on','selected','active'],
    favorites:['目录未选项','收藏','#places','#places button:not(.on)','track','sub'],
    folder:['选中目录','项目资料','#dirs .item:is(.on,.selected,.chosenFolder)',null,'folder','folderInk'],
    path:['路径栏','工作文件  /  项目资料','#address','#address button','soft','sub'],
    view:['视图切换按钮','视图','#viewGrid',null,'tint','p'],
    search:['搜索框','搜索文件名…','#filePanel .find','#q, #q::placeholder','field','dim'],
    files:['文件区','设计文档','#filebox','#filebox .file:not(.chosen) .fname','rail','white'],
    picked:['选中文件','示例.html','#filebox .file.chosen','#filebox .file.chosen :is(.fname,.suffix)','picked','white'],
    info:['属性面板','文件属性','#folderInfo, #filesRail > .head','#folderInfo, #folderInfo .propRow > *, #filesRail > .head h2','rail','white'],
    todos:['待办面板','我的待办','#tasks','#taskToggle, #joblist .job:not(.done) button','rail','white']
}
const controlSheet=document.createElement('style')
document.head.append(controlSheet)
const validColor=value=>/^#[0-9a-f]{6}$/i.test(value)
function applyControlColors(choice){
    const rules=[],tone=app.dataset.tone
    for(const [id,[,,surface,label]] of Object.entries(controlParts)){
        for(const key of ['bg','ink']){
            const value=choice.controlColors?.[tone+'.'+id+'.'+key]
            const prop=key==='bg'?'background-color':'color'
            if(validColor(value)){
                const selectors=key==='bg'?surface:label||surface
                rules.push(selectors.split(', ').map(s=>'#app '+s).join(',')+'{'+prop+':'+value+'!important}')
                if(key==='bg'&&['add','settings','create','note','view'].includes(id))
                    rules.push('#app '+surface+':hover{filter:brightness(.92)}')
            }
        }
    }
    controlSheet.textContent=rules.join('\n')
    if(draft&&$('colorEditor')?.hidden===false)refreshColorEditor()
}
function setupControlColors(){
    const entries=Object.entries(controlParts)
    html('colorEditor',`
        <div class="bt"><button id="backColors">‹ 返回外观</button><b id="colorMode"></b><button id="clearColors">重置当前主题</button></div>
        <div id="colorMap">${entries.map(([id,[name,text]])=>
            '<button data-part="'+id+'" title="'+name+'" aria-label="'+name+'">'+text+'</button>').join('')}</div>
        <div class="bt"><select id="partName" class="inp" aria-label="选择控件">${entries.map(([id,[name]])=>'<option value="'+id+'">'+name+'</option>').join('')}</select>
        <button id="clearPart">恢复此控件</button></div>
        <div class="colorFields">${['bg','ink'].map((key,i)=>{
            const label=i?'文字':'背景'
            return '<div><b>'+label+'</b><input type="color" aria-label="'+label+'颜色" id="pick'+key+'"><input class="inp" aria-label="'+label+'色值" id="hex'+key+'" maxlength="7" spellcheck="false"><button id="reset'+key+'" title="恢复默认'+label+'">'+ic('reset')+'</button></div>'
        }).join('')}</div>
        <small id="colorHint" role="status"></small>`)
    const toggle=open=>{
        $('lookOptions').hidden=open;$('colorEditor').hidden=!open
        document.querySelector('.configBody').scrollTop=0
        if(open)refreshColorEditor()
    }
    action('openColors',()=>toggle(true))
    action('backColors',()=>toggle(false))
    const select=$('partName')
    select.value='add';select.onchange=refreshColorEditor
    all('#colorMap button').forEach(b=>{
        b.style.gridArea=b.dataset.part
        b.onclick=()=>{select.value=b.dataset.part;refreshColorEditor()}
    })
    const prefix=()=>app.dataset.tone+'.'+select.value+'.'
    function change(key,value){
        if(value)draft.controlColors[prefix()+key]=value
        else delete draft.controlColors[prefix()+key]
        applyControlColors(draft)
    }
    for(const key of ['bg','ink']){
        const hex=$('hex'+key)
        $('pick'+key).oninput=e=>change(key,e.target.value)
        hex.onfocus=()=>hex.select()
        hex.oninput=()=>{
            const value='#'+hex.value.replace(/^#/,'')
            if(validColor(value))change(key,value)
            else $('colorHint').textContent='请输入六位十六进制色值，例如 #485A92'
        }
        hex.onblur=refreshColorEditor
        action('reset'+key,()=>change(key))
    }
    action('clearPart',()=>{delete draft.controlColors[prefix()+'bg'];change('ink')})
    action('clearColors',()=>{
        for(const key of Object.keys(draft.controlColors))
            if(key.startsWith(app.dataset.tone+'.'))delete draft.controlColors[key]
        applyControlColors(draft)
    })
}
function refreshColorEditor(){
    const tone=app.dataset.tone,id=$('partName').value
    $('colorMode').textContent=(tone==='dark'?'深色':'浅色')+' · 点击控件调色'
    for(const b of all('#colorMap button')){
        const part=b.dataset.part,[,,,,bg,ink]=controlParts[part]
        const get=(key,fallback)=>draft.controlColors[tone+'.'+part+'.'+key]||'var(--'+fallback+')'
        b.style.backgroundColor=get('bg',bg);b.style.color=get('ink',ink)
        b.setAttribute('aria-pressed',part===id)
    }
    const css=getComputedStyle(document.querySelector('#colorMap [aria-pressed=true]'))
    // Canvas converts both rgb() and color-mix() results to sRGB bytes.
    const ctx=document.createElement('canvas').getContext('2d')
    function channel(key,color){
        ctx.fillStyle=color;ctx.fillRect(0,0,1,1)
        const rgb=[...ctx.getImageData(0,0,1,1).data].slice(0,3)
        const hex='#'+rgb.map(x=>x.toString(16).padStart(2,'0')).join('')
        $('pick'+key).value=hex;$('hex'+key).value=hex.toUpperCase()
        return rgb.reduce((sum,x,i)=>{
            const c=x/255
            return sum+[.2126,.7152,.0722][i]*(c<=.04045?c/12.92:((c+.055)/1.055)**2.4)
        },.05)
    }
    const bg=channel('bg',css.backgroundColor),ink=channel('ink',css.color)
    const ratio=Math.max(bg,ink)/Math.min(bg,ink)
    $('colorHint').textContent='文字对比度 '+ratio.toFixed(2)+' : 1　'+(ratio<4.5?'对比度偏低，建议加大明暗差异':'浅色和深色分别保存，可在外观中切换主题')
}
