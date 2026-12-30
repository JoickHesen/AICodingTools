// Only catalogue entries can supply SVG content and colours.
const iconCatalog=new Map(),defaultIcons=new Map();
function registerFileIcon(id,name,label,color,extensions,shape='page'){
    iconCatalog.set(id,{name,label,color,shape});
    for(const ext of extensions.split(' '))defaultIcons.set(ext,id);
}
registerFileIcon('word','Word','W','#3d75d6','doc docx docm dotx rtf');
registerFileIcon('pdf','PDF','PDF','#da4651','pdf');
registerFileIcon('ppt','PowerPoint','P','#da6438','ppt pptx pptm ppsx','slide');
registerFileIcon('excel','Excel','X','#21875e','xls xlsx xlsm csv tsv','sheet');
registerFileIcon('cpp','C++','C++','#417bcd','cpp cxx cc hpp hxx','hex');
registerFileIcon('c','C','C','#6287bc','c h','hex');
registerFileIcon('cs','C#','C#','#845bcf','cs csx','hex');
registerFileIcon('py','Python','Py','#3277ac','py pyw pyi','python');
registerFileIcon('html','HTML','5','#e9612a','html htm xhtml','shield');
registerFileIcon('css','CSS','3','#288dd9','css scss less','shield');
registerFileIcon('js','JavaScript','JS','#f4ce4f','js jsx mjs cjs','square');
registerFileIcon('ts','TypeScript','TS','#3178c6','ts tsx mts cts','square');
registerFileIcon('json','JSON','{}','#ab7c36','json jsonc jsonl');
registerFileIcon('md','Markdown','M↓','#617d9b','md markdown mdx','square');
registerFileIcon('txt','纯文本','T','#75849b','txt log');
registerFileIcon('xml','XML','</>','#199b92','xml xaml');
registerFileIcon('sql','SQL','SQL','#268da8','sql');
registerFileIcon('java','Java','J','#ba5442','java jar');
registerFileIcon('zip','压缩包','ZIP','#9365c9','zip rar 7z tar gz bz2 xz');
registerFileIcon('ps','Photoshop','Ps','#194d87','psd psb','square');
registerFileIcon('ai','Illustrator','Ai','#b76215','ai','square');
registerFileIcon('ue','Unreal','U','#566389','uproject uasset umap uplugin','hex');
registerFileIcon('model','三维模型','3D','#8056c1','fbx glb gltf obj blend max skp','hex');
registerFileIcon('cad','CAD','A','#c54255','dwg dxf','square');

function iconExtension(f){
    const name=f.name||'',dot=name.lastIndexOf('.');
    return f.isDir||f.kind==='文件夹'||dot<0?'':name.slice(dot+1).toLowerCase();
}
function customFileIcon(f){
    const id=prefs?.fileIcons?.[iconExtension(f)];
    return iconCatalog.has(id)?id:null;
}
function extensionView(f){
    const ext=iconExtension(f),id=customFileIcon(f)||defaultIcons.get(ext);
    if(id)return [id,iconCatalog.get(id).color];
    if(/^(png|jpe?g|bmp|webp|gif|tiff?|exr|tga|svg)$/.test(ext))return kindView['图片'];
    if(/^(webm|mov|mp4|avi|m4v|mkv|wmv)$/.test(ext))return kindView['视频'];
    if(/^(mp3|wav|ogg|flac|m4a|aac)$/.test(ext))return ['music','#9772cb'];
}
function fileView(f){
    return extensionView(f)||kindView[f.kind]||kindView['其他'];
}
// Keep the full illustration in the file grid and a simpler mark at 16–20 px.
const compactMarks={
    page:'<path d="M5 1h10l7 7v12q0 3-3 3H5q-3 0-3-3V4q0-3 3-3"/><path fill="white" opacity=".5" d="M15 1v7h7z"/>',
    slide:'<rect x="1" y="2" width="22" height="17" rx="3"/><path d="M11 18h2v3h5v2H6v-2h5z"/>',
    sheet:'<rect x="1" y="2" width="22" height="20" rx="3"/><path fill="white" opacity=".45" d="M16 5h5v3h-5zm0 5h5v3h-5zm0 5h5v3h-5z"/>',
    hex:'<path d="M12 0 23 6v12l-11 6L1 18V6z"/>',
    square:'<rect x="1" y="1" width="22" height="22" rx="5"/>',
    python:'<rect x="1" y="1" width="22" height="22" rx="7"/><path fill="#ffd157" d="M11 23v-4h11q-1 4-6 4z"/>',
    shield:'<path d="M1 1h22l-2 19-9 4-9-4z"/><path fill="white" opacity=".18" d="M12 3h9l-2 15-7 3z"/>'
};
const fileSilhouettes={
    square:'M13 4h22q9 0 9 9v22q0 9-9 9H13q-9 0-9-9V13q0-9 9-9Z',
    hex:'M21 3q3-1.7 6 0l14 8q3 1.7 3 5v16q0 3.3-3 5l-14 8q-3 1.7-6 0L7 37q-3-1.7-3-5V16q0-3.3 3-5Z',
    shield:'M6 4h36q2 0 1.8 2L40 38q-.2 1.7-2 2.3L25 45q-1 .4-2 0l-13-4.7Q8.2 39.7 8 38L4.2 6Q4 4 6 4Z',
    python:'M14 3h12q9 0 9 9v14q0 9-9 9H12q-9 0-9-9V14Q3 3 14 3Z'
};
function glyphText(id,label,x,y,size){
    return '<text x="'+x+'" y="'+y+'" text-anchor="middle" dominant-baseline="central" fill="'+(id==='js'?'#423524':'white')+'" font-family="Segoe UI,Arial,sans-serif" font-weight="700" font-size="'+size+'">'+safe(label)+'</text>';
}
function documentArt(id,label){
    const wide=label.length===3;
    const detail=id==='ppt'?'<path opacity=".7" d="M30 17a10 10 0 1 0 10 10H30z"/><path d="M32 15v10h10a10 10 0 0 0-10-10"/>':
        id==='excel'?'<path opacity=".6" d="M20 18h9v5h-9zm11 0h8v5h-8zm-11 7h9v5h-9zm11 0h8v5h-8zm-11 7h9v5h-9zm11 0h8v5h-8z"/>':
        id==='pdf'?'<path fill="none" stroke="currentColor" stroke-width="1.7" d="M25 8c-4 1 2 15 9 14 5-2-4-6-14 0-6 3-3 6 0 3 5-5 8-18 5-17Z"/>':
        id==='zip'?'<path d="M22 3h5v4h-5zm5 4h5v4h-5zm-5 4h5v4h-5zm5 4h5v4h-5zm-5 4h5v4h-5z"/>':
        '<path opacity=".6" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" d="M17 14h9M17 21h19M17 28h19M17 35h15"/>';
    const tab=wide?'M8 26h28q4 0 4 4v9q0 4-4 4H8q-4 0-4-4v-9q0-4 4-4Z':'M8 18h15q4 0 4 4v15q0 4-4 4H8q-4 0-4-4V22q0-4 4-4Z';
    return '<path class="paper" d="M15 2h16l11 11v28q0 5-5 5H15q-5 0-5-5V7q0-5 5-5Z"/>'+
        '<path opacity=".42" d="M31 2v7q0 4 4 4h7Z"/>'+detail+
        '<path d="'+tab+'"/><path d="'+tab+'" fill="url(#fileSheen)"/>'+
        glyphText(id,label,wide?22:15.5,wide?34:29,wide?11:label.length===2?13:16);
}
const folderArt='<path fill="#d99839" d="M3 11q0-5 5-5h9q2 0 4 2l3 3h16q5 0 5 5v20q0 5-5 5H8q-5 0-5-5Z"/>'+
    '<rect x="6" y="13" width="36" height="20" rx="3" fill="#fff7e1"/>'+
    '<path fill="url(#folderFace)" stroke="#d99533" stroke-opacity=".48" stroke-width=".8" d="M2 20q0-4 4-4h36q4 0 4 4l-1 17q-.3 5-5 5H8q-4.7 0-5-5Z"/>';
const builtinArt=new Map([
    ['folder',folderArt],
    ['file','<path fill="#e4eaf2" stroke="#a0acc0" d="M13 2h16l11 11v28q0 5-5 5H13q-5 0-5-5V7q0-5 5-5Z"/>'+
        '<path fill="#a0acc0" d="M29 2v7q0 4 4 4h7Z"/><path fill="none" stroke="#8695ad" stroke-width="3" stroke-linecap="round" d="M16 21h16M16 28h16M16 35h10"/>'],
    ['image','<rect x="3" y="6" width="42" height="36" rx="7" fill="#81c4d8"/><circle cx="32" cy="16" r="5" fill="#fff2c2"/>'+
        '<path fill="#448f83" d="M3 31l12-14 23 25H10q-7 0-7-7Z"/><path fill="#66b394" d="M15 42l17-18 13 10v1q0 7-7 7Z"/>'],
    ['video','<rect x="3" y="6" width="42" height="36" rx="8" fill="#9677c9"/><rect x="3" y="6" width="42" height="36" rx="8" fill="url(#fileSheen)"/>'+
        '<path fill="white" d="M18 16q0-2 2-1l14 8q1.6 1 0 2l-14 8q-2 1-2-1Z"/>'],
    ['music','<rect x="4" y="4" width="40" height="40" rx="10" fill="#d05d83"/><path fill="white" d="M18 15l16-4v18a5 4 0 1 1-3-3.7V18l-10 2.5V33a5 4 0 1 1-3-3.7Z"/>']
]);
function fileGlyph(id,large=false){
    const item=iconCatalog.get(id);
    if(!item){
        const art=builtinArt.get(id);
        return art?'<svg class="ico formatGlyph" viewBox="0 0 48 48" aria-hidden="true" style="stroke:none">'+art+'</svg>':ic(id);
    }
    const {shape,label,color}=item;
    let art;
    if(!large){
        const size=label.length===3?8:label.length===2?12:15;
        art=compactMarks[shape]+glyphText(id,label,shape==='sheet'?9:12,shape==='page'?14.5:shape==='slide'?10.5:12,size);
    }else if(fileSilhouettes[shape]){
        const path=fileSilhouettes[shape],py=shape==='python';
        art=(py?'<rect x="13" y="13" width="32" height="32" rx="10" fill="#f6c448"/>':'')+
            '<path d="'+path+'"/><path fill="url(#fileSheen)" d="'+path+'"/>'+
            (shape==='shield'?'<path fill="white" opacity=".16" d="M24 8h15l-3 29-12 4z"/>':'')+
            glyphText(id,label,py?19:24,py?18.5:23.5,label.length===3?15:label.length===2?19:26);
    }else art=documentArt(id,label);
    return '<svg class="ico formatGlyph" viewBox="0 0 '+(large?'48 48':'24 24')+'" aria-hidden="true" style="color:'+color+';fill:currentColor;stroke:none">'+art+'</svg>';
}
function fileIcon(f){
    const [id,color]=fileView(f);
    return '<span class="badge" style="--c:'+color+'">'+fileGlyph(id,tiles)+'</span>';
}
function fileCaption(f){
    const dot=f.name.lastIndexOf('.');
    const part=(text,extra='')=>'<span class="cut captionClip'+extra+'"><span>'+safe(text)+'</span></span>';
    if(f.isDir||dot<=0||dot===f.name.length-1)return part(f.name);
    return part(f.name.slice(0,dot))+part(f.name.slice(dot),' suffix');
}

function setupFileIcons(){
    const rules=draft.fileIcons=Object.create(null);
    for(const [ext,id] of Object.entries(prefs.fileIcons||{})){
        if(iconCatalog.has(id))rules[ext]=id;
    }
    html('iconPanel','<div id="iconEditor" class="row"><label for="iconExt">文件后缀</label>'+
        '<input class="inp" id="iconExt" maxlength="33" placeholder="如 .docx" list="iconTypes" value=".docx" autocomplete="off" spellcheck="false">'+
        '<datalist id="iconTypes">'+Array.from(defaultIcons.keys(),ext=>'<option value=".'+ext+'"></option>').join('')+'</datalist>'+
        '<div id="iconHint" role="status"></div><button id="iconReset">重置此项</button></div>'+
        '<div id="iconChoices" role="group" aria-label="选择图标">'+
        Array.from(iconCatalog,([id,item])=>'<button data-format="'+id+'" title="'+item.name+'">'+fileGlyph(id,true)+'<span class="cut">'+item.name+'</span></button>').join('')+
        '</div><div id="iconOverrides"><div class="between"><h3>已自定义</h3><button id="iconsReset">全部恢复默认</button></div><div id="iconRules"></div></div>');
    const input=$('iconExt'),choices=all('[data-format]');
    function suffix(){
        const ext=input.value.trim().replace(/^\./,'').toLowerCase();
        return /^[\p{L}\p{N}_+-]{1,32}$/u.test(ext)?ext:'';
    }
    function refresh(){
        const ext=suffix(),id=rules[ext]||defaultIcons.get(ext);
        const item=iconCatalog.get(id);
        html('iconHint',!ext?'请输入单个后缀':item?fileGlyph(id,true)+'<span>'+safe(item.name)+'</span><small>'+(rules[ext]?'自定义':'默认')+'</small>':'选择下方图标');
        $('iconReset').disabled=!rules[ext];
        for(const b of choices){
            b.disabled=!ext;
            b.setAttribute('aria-pressed',String(b.dataset.format===id));
        }
        const keys=Object.keys(rules).sort();
        $('iconsReset').disabled=!keys.length;
        html('iconRules',keys.map(key=>'<button data-rule="'+safe(key)+'" aria-current="'+(key===ext)+'">'+fileGlyph(rules[key])+'<span class="cut">.'+safe(key)+'</span></button>').join('')||'<small>输入后缀，选好图标后点击「保存设置」。</small>');
        all('[data-rule]').forEach(b=>b.onclick=()=>{input.value='.'+b.dataset.rule;refresh();input.select()});
    }
    input.oninput=refresh;
    input.onfocus=()=>input.select();
    for(const b of choices)b.onclick=()=>{
        const ext=suffix();
        if(!ext)return;
        if(b.dataset.format===defaultIcons.get(ext))delete rules[ext];
        else rules[ext]=b.dataset.format;
        refresh();
    };
    action('iconReset',()=>{delete rules[suffix()];refresh()});
    action('iconsReset',()=>{for(const ext of Object.keys(rules))delete rules[ext];refresh()});
    refresh();
}
