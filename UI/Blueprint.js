// Embedded in the graph iframe. The project graph and its navigation history
// stay mounted while the user explores an individual Blueprint.
blueprint=(()=>{
    const view=$('bpView')
    const palette={
        entry:['入口','#fc929e','run'],branch:['分支','#ffbc74','split'],
        flow:['流程','#d7aeff','branch'],call:['函数','#85c3ff','fn'],
        data:['数据','#62d9c8','grid'],end:['返回','#eaa2ee','back']
    }
    const labels={
        IfThenElse:'Branch',ExecutionSequence:'Sequence',Knot:'转接点',FunctionResult:'Return',
        FunctionEntry:'函数入口',MacroInstance:'宏实例',DynamicCast:'类型转换',Self:'Self',
        Tunnel:'隧道',Select:'Select',MakeArray:'创建数组',VariableGet:'读取变量',VariableSet:'写入变量'
    }
    let asset=-1,payload,graph,nodes,incoming,outgoing,selected,origin,previous=[],dataOn=false
    let scene,scale=1,dx=0,dy=0,drag
    const isEntry=n=>/Event$|FunctionEntry$|^K2Node_(?:Input|EnhancedInput)/.test(n.kind)
    const isExec=p=>p.category.toLowerCase()==='exec'
    const kind=n=>n.kind.replace(/^(?:K2Node_|AnimGraphNode_)/,'')
    const order=(a,b)=>a.y-b.y||a.x-b.x||a.id-b.id
    function style(n){
        const k=kind(n)
        if(isEntry(n))return palette.entry
        if(k==='FunctionResult')return palette.end
        if(k==='IfThenElse'||k.startsWith('Switch'))return palette.branch
        if(/ExecutionSequence|Tunnel|MacroInstance|Knot|DynamicCast|MultiGate/.test(k))return palette.flow
        return n.pins.some(isExec)?palette.call:palette.data
    }
    function title(n){
        const k=kind(n)
        if(n.member&&n.member!=='None'){
            if(k==='InputKey')return '按键 '+n.member
            if(k==='MacroInstance')return '宏 · '+n.member
            if(k==='Timeline')return '时间轴 · '+n.member
            if(k==='FunctionResult')return 'Return · '+n.member
            if(k==='VariableSet')return 'Set '+n.member
            if(k==='VariableGet')return 'Get '+n.member
            return n.member
        }
        return labels[k]||k
    }
    function port(n,i){
        const p=n.pins[i]
        if(kind(n)==='IfThenElse'&&p.output){
            if(p.name==='then')return 'True'
            if(p.name==='else')return 'False'
        }
        return p.name||p.category
    }
    function close(){
        if(view.hidden)return
        asset=-1;view.hidden=true;view.classList.remove('flowMax');view.replaceChildren()
        for(const part of app.children)part.inert=false
        payload=graph=nodes=incoming=outgoing=scene=drag=null
        previous=[]
        $('nodeLogic')?.focus()
    }
    function open(number){
        if(!live||live.nodes[number]?.type!=='bp')return
        asset=number;payload=null;graph=null;scene=null;drag=null;previous=[]
        $('toast').style.opacity=0
        view.hidden=false
        for(const part of app.children)if(part!==view)part.inert=true
        const options=live.groups.find(g=>g.type==='bp').list.map(id=>{
            const i=Number(id.slice(1)),n=live.nodes[i]
            return '<option value="'+i+'" title="'+safe(n.path)+'">'+safe(n.name)+'</option>'
        }).join('')
        view.innerHTML='<div class="flowHead row"><button id="bpExit" title="返回文件关系图谱 (Esc)">'+ic('prev')+'返回图谱</button><span class="vl"></span>'+
            '<span class="row blue">'+ic('bp')+'<b>蓝图逻辑</b></span><select class="grow" id="bpAsset" aria-label="蓝图">'+options+'</select>'+
            '<span id="bpGraphLabel" class="dim">图表</span><select id="bpGraph" aria-label="图表" disabled></select>'+
            '<button class="soft" id="bpProject" title="聚焦此蓝图的文件依赖">'+ic('ref')+'文件依赖</button></div>'+
            '<div id="bpBody"><div class="bpEmpty">正在读取节点与引脚…</div></div>'+
            '<div class="status"><span id="bpStats" class="cut"></span><span>静态连线 · 分支结果与运行顺序需在 UE 中验证</span></div>'
        action('bpExit',close)
        action('bpProject',()=>{const id='u'+asset;close();go(0,id)})
        $('bpAsset').value=String(asset)
        $('bpAsset').title=live.nodes[asset].path
        $('bpAsset').disabled=true
        $('bpAsset').onchange=()=>open(Number($('bpAsset').value))
        $('bpExit').focus()
        if(live.blueprints){
            receive(live.blueprints[asset]||{index:live.id,asset,error:'此快照未收录该蓝图的节点，请在桌面版中打开。'})
        }else if(parent!==window)parent.postMessage({ue:'blueprint',index:live.id,node:asset},'*')
        else receive({index:live.id,asset,error:'此快照未收录节点。'})
    }
    function receive(data){
        if(view.hidden||live?.id!==data.index||asset!==data.asset)return
        payload=data
        $('bpAsset').disabled=false
        if(!data.graphs?.length){
            const issue=data.error||data.notices?.[0]
            const message=issue?'未能读取节点逻辑':'没有找到可展示的蓝图节点'
            html('bpBody','<div class="bpEmpty">'+ic('bp')+'<h2>'+message+'</h2><p>'+
                safe(issue||'此资产可能仅保存默认值、继承父类逻辑，或使用了其他图表类型。可以切换蓝图或查看文件依赖。')+'</p></div>')
            $('bpStats').textContent=live.nodes[asset].name
            return
        }
        const options=data.graphs.map((g,i)=>'<option value="'+i+'">'+safe(g.name)+' · '+g.nodes.length+' 节点</option>')
        html('bpGraph',options.join(''))
        $('bpGraph').disabled=false
        $('bpGraph').onchange=()=>{rememberStep();setGraph(Number($('bpGraph').value))}
        let start=data.graphs.findIndex(g=>g.name==='EventGraph'&&g.links.some(e=>e.exec))
        if(start<0)start=data.graphs.findIndex(g=>g.links.some(e=>e.exec))
        setGraph(max(0,start))
    }
    function rememberStep(){
        previous.push({index:payload.graphs.indexOf(graph),selected,origin,dataOn,query:$('bpQuery').value})
        if(previous.length>80)previous.shift()
    }
    function setGraph(index,restore){
        graph=payload.graphs[index]
        $('bpGraph').value=String(index)
        $('bpGraph').title=graph.name
        nodes=new Map(graph.nodes.map(n=>[n.id,n]))
        incoming=new Map();outgoing=new Map()
        for(const id of nodes.keys()){incoming.set(id,[]);outgoing.set(id,[])}
        for(const e of graph.links){incoming.get(e.to).push(e);outgoing.get(e.from).push(e)}
        const entries=graph.nodes.filter(isEntry).sort(order)
        const first=entries.find(n=>!n.disabled&&outgoing.get(n.id).some(e=>e.exec))
        const execCount=graph.links.filter(e=>e.exec).length
        selected=first?.id||graph.links.find(e=>e.exec)?.from||entries[0]?.id||graph.nodes[0].id
        origin=first?.id||0;dataOn=!execCount
        if(restore)({selected,origin,dataOn}=restore)
        html('bpBody','<div class="flowRail"><label class="row">'+ic('search')+'<input id="bpQuery" placeholder="搜索事件、函数或节点" aria-label="搜索图中节点"></label><div id="bpList"></div></div>'+
            '<div id="bpCenter"><div class="row flowTools"><button class="i" id="bpPrev" title="上一步">'+ic('prev')+'</button><button id="bpAll">整张图</button>'+
            '<button id="bpTrace" title="从选中节点沿执行线向后追踪">从此追踪</button><span class="grow"></span><button id="bpData">'+ic('flow')+'数据线</button>'+
            '<button class="i" id="bpMax" title="专注画布">'+ic('expand')+'</button></div>'+
            '<div id="bpStage"><div id="bpWorld"></div></div><div class="row bpZoom"><button class="i" id="bpMinus" title="缩小">'+ic('minus')+'</button><button id="bpScale" title="原始大小"></button><button class="i" id="bpPlus" title="放大">'+ic('plus')+
            '</button><button class="i" id="bpFit" title="适应画布">'+ic('focus')+'</button></div><div id="bpScope" class="cut"></div></div>'+
            '<div class="flowDetails"><div class="head"><h2>节点详情</h2><span id="bpNumber" class="dim mono"></span></div><div id="bpInfo"></div></div>')
        $('bpStats').textContent=graph.nodes.length+' 个节点 · '+execCount+' 条执行线 · '+(graph.links.length-execCount)+' 条数据线'+
            (payload.skipped||payload.unverified?'　此蓝图跳过 '+payload.skipped+' 个节点，未核实 '+payload.unverified+' 个引脚引用':'')
        $('bpStats').title=payload.notices.join('\n')
        $('bpStats').classList.toggle('flowWarn',!!(payload.skipped||payload.unverified))
        action('bpAll',()=>change(selected,0))
        action('bpTrace',()=>change(selected,selected))
        $('bpData').disabled=!graph.nodes.some(n=>n.pins.some(isExec))
        action('bpData',()=>change(selected,origin,!dataOn))
        action('bpPrev',()=>{
            const last=previous.pop()
            if(!last)return
            if(payload.graphs[last.index]!==graph){setGraph(last.index,last);return}
            ;({selected,origin,dataOn}=last)
            $('bpQuery').value=last.query;renderList();redraw()
        })
        action('bpMax',()=>{view.classList.toggle('flowMax');fit(true)})
        $('bpQuery').value=restore?.query||''
        $('bpQuery').oninput=renderList
        $('bpQuery').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)$('bpList').querySelector('button')?.click()}
        $('bpList').onclick=e=>{
            const b=e.target.closest('[data-bpitem]')
            if(!b)return
            const id=+b.dataset.bpitem
            const node=nodes.get(id)
            change(id,isEntry(node)&&node.pins.some(isExec)?id:scene.boxes.has(id)?origin:0,dataOn||!node.pins.some(isExec))
        }
        $('bpInfo').onclick=e=>{
            const dest=e.target.closest('[data-dest]')
            if(!dest)return
            const id=+dest.dataset.dest
            change(id,scene.boxes.has(id)?origin:0,dataOn||dest.hasAttribute('data-data'))
        }
        $('bpWorld').onclick=e=>{
            const b=e.target.closest('[data-bpnode]')
            if(b)change(+b.dataset.bpnode,origin,dataOn,false)
        }
        $('bpWorld').ondblclick=e=>{
            const b=e.target.closest('[data-bpnode]')
            if(b&&nodes.get(+b.dataset.bpnode).pins.some(isExec))change(+b.dataset.bpnode,+b.dataset.bpnode)
        }
        attachCanvas()
        renderList();redraw()
    }
    function change(id,scope,show=dataOn,center=true){
        if(id!==selected||scope!==origin||show!==dataOn)rememberStep()
        const rebuild=scope!==origin||show!==dataOn||!scene.boxes.has(id)
        selected=id;origin=scope;dataOn=show
        if(rebuild)redraw()
        else{highlightNode();if(center)panTo(id)}
    }
    function renderList(){
        const q=$('bpQuery').value.trim().toLowerCase()
        const rows=graph.nodes.filter(n=>!q||[title(n),n.kind,n.name,n.owner,'#'+n.id].join(' ').toLowerCase().includes(q)).sort(order)
        function list(name,items){
            if(!items.length)return ''
            return '<div class="bt sm dim">'+name+'<span>'+items.length+'</span></div>'+items.map(n=>{
                const [label,color,icon]=style(n)
                return '<button class="treeItem" data-bpitem="'+n.id+'" title="'+safe(title(n)+' · '+n.name)+'" style="--t:'+color+'">'+ic(icon)+'<span class="cut grow">'+safe(title(n))+'</span>'+(n.disabled?'<small>禁用</small>':'')+'</button>'
            }).join('')
        }
        html('bpList',list('入口',rows.filter(isEntry))+list('节点',rows.filter(n=>!isEntry(n)))||'<div class="unit dim">没有匹配的节点</div>')
        $('bpList').querySelector('[data-bpitem="'+selected+'"]')?.classList.add('current')
    }
    // A nested graph has an explicit local export. For a call on self, offer
    // navigation only to a unique local entry. This never adds execution wires.
    function localTarget(n){
        if(n.target>0&&['Composite','MacroInstance'].includes(kind(n))){
            const index=payload.graphs.findIndex(g=>g.id===n.target)
            if(index>=0)return {index,label:'打开子图'}
        }
        if(!n.selfContext||!n.member||kind(n)!=='CallFunction')return
        let target
        for(const [index,g] of payload.graphs.entries())for(const entry of g.nodes){
            if(!['K2Node_FunctionEntry','K2Node_CustomEvent'].includes(entry.kind)||entry.member!==n.member)continue
            if(target)return
            target={index,id:entry.id,label:kind(entry)==='CustomEvent'?'查看同名自定义事件':'查看同名函数入口'}
        }
        return target
    }
    function details(){
        const n=nodes.get(selected)
        $('bpNumber').textContent='#'+selected
        const [label,color,icon]=style(n)
        const target=localTarget(n)
        const owner=n.owner?'所属对象 · '+n.owner:n.selfContext?'自身上下文 · Self':''
        let text='<div class="unit"><span class="lb" style="--c:'+color+'">'+label+'</span>'+(n.disabled?' <span class="flowWarn">已禁用</span>':'')+
            '<h2>'+safe(title(n))+'</h2><div class="mini">'+safe(n.name)+'</div>'+
            (owner?'<div class="mini">'+safe(owner)+'</div>':'')+
            (target?'<button id="bpEnter" class="soft">'+ic('next')+target.label+'</button>':'')+'</div>'
        function pinRows(output,exec){
            const list=output?outgoing.get(selected):incoming.get(selected)
            const byPin=new Map()
            for(const e of list){
                if(e.exec!==exec)continue
                const index=output?e.output:e.input
                if(!byPin.has(index))byPin.set(index,[])
                byPin.get(index).push(e)
            }
            const rows=n.pins.map((pin,i)=>{
                if(pin.output!==output||isExec(pin)!==exec)return ''
                const links=byPin.get(i)||[]
                const label=port(n,i),info=exec?label:label+' · '+pin.category
                const hint='<span class="cut" title="'+safe(pin.name)+'">'+safe(info)+'</span>'
                if(!links.length&&!pin.references){
                    return '<div class="bpIdle">'+hint+'<small>'+safe(pin.value||'未连接')+'</small></div>'
                }
                const missing=pin.references>links.length?'<div class="bpIdle">'+hint+'<small class="flowWarn">引用未核实</small></div>':''
                return links.map(e=>{
                    const dest=nodes.get(output?e.to:e.from),other=port(dest,output?e.input:e.output)
                    return '<button data-dest="'+dest.id+'" '+(exec?'':'data-data')+' title="'+safe(dest.name+' · '+other)+'">'+hint+
                        '<b class="cut">'+ic(output?'next':'prev')+safe(title(dest))+'</b></button>'
                }).join('')+missing
            }).join('')
            if(!rows)return ''
            const heading=exec?(output?'后续执行':'执行来源'):(output?'数据输出':'数据输入')
            return '<div class="unit flowPorts '+(exec?'':'values')+'"><h3>'+heading+'</h3>'+rows+'</div>'
        }
        text+=pinRows(true,true)+pinRows(false,true)+pinRows(false,false)+pinRows(true,false)
        html('bpInfo',text);$('bpInfo').scrollTop=0
        if(target)action('bpEnter',()=>{
            rememberStep()
            if(!target.id){setGraph(target.index);return}
            const exec=payload.graphs[target.index].nodes.find(node=>node.id===target.id).pins.some(isExec)
            setGraph(target.index,{selected:target.id,origin:exec?target.id:0,dataOn:!exec})
        })
    }

    // Assign columns by walking each edge once. A back edge (including a loop)
    // is drawn back to its existing node rather than expanding the node twice.
    function layout(){
        const column=new Map(),queue=[]
        function add(id,depth){
            if(column.has(id))return
            column.set(id,depth);queue.push(id)
        }
        const dataOnly=!graph.nodes.some(n=>n.pins.some(isExec))
        if(origin)add(origin,0)
        else if(dataOnly){
            for(const n of graph.nodes)if(!incoming.get(n.id).length)add(n.id,0)
        }
        else for(const n of graph.nodes){
            if(isEntry(n)||!incoming.get(n.id).some(e=>e.exec)&&n.pins.some(isExec))add(n.id,0)
        }
        for(let i=0;i<queue.length;i++){
            const id=queue[i]
            for(const e of outgoing.get(id))if(e.exec||dataOnly)add(e.to,column.get(id)+1)
        }
        if(!origin)for(const n of graph.nodes)if(n.pins.some(isExec))add(n.id,0)
        if(dataOn){
            const inputs=[...column.keys()]
            const seen=new Set(inputs)
            for(let i=0;i<inputs.length;i++){
                const id=inputs[i]
                for(const e of incoming.get(id)){
                    if(e.exec||seen.has(e.from))continue
                    seen.add(e.from);add(e.from,column.get(id)-1)
                    if(!nodes.get(e.from).pins.some(isExec))inputs.push(e.from)
                }
            }
            if(!origin)for(const n of graph.nodes)add(n.id,0)
        }
        if(!column.has(selected))add(selected,0)
        const links=graph.links.filter(e=>(e.exec||dataOn)&&column.has(e.from)&&column.has(e.to))
        const cols=new Map(),boxes=new Map()
        for(const [id,col] of column){
            if(!cols.has(col))cols.set(col,[])
            cols.get(col).push(nodes.get(id))
        }
        const first=min(...cols.keys()),last=max(...cols.keys())
        const w=204,gap=92
        let height=0
        for(const [col,list] of cols){
            let y=0
            for(const n of list.sort(order)){
                const ports=[[],[]]
                const connected=dataOn?new Set([
                    ...outgoing.get(n.id).map(e=>e.output),...incoming.get(n.id).map(e=>e.input)
                ]):null
                n.pins.forEach((p,i)=>{
                    if(isExec(p)||connected?.has(i))ports[+p.output].push(i)
                })
                const rows=max(1,...ports.map(a=>min(5,a.length)))
                const h=67+rows*21
                boxes.set(n.id,{n,x:36+(col-first)*(w+gap),y,w,h,ports})
                y+=h+55
            }
            const span=y-55
            for(const n of list)boxes.get(n.id).span=span
            height=max(height,span)
        }
        for(const b of boxes.values())b.y+=50+(height-b.span)/2
        return {width:(last-first)*(w+gap)+w+72,height:height+100,boxes,links}
    }
    function makeCard(b){
        const {n,x,y,w,h,ports}=b,[label,color,icon]=style(n)
        const pins=ports.map((list,side)=>'<div>'+list.slice(0,5).map((i,row)=>{
            const name=list.length>5&&row===4?'另 '+(list.length-4)+' 项':port(n,i)
            return '<span class="cut '+(isExec(n.pins[i])?'':'dataPort')+'">'+safe(name)+'</span>'
        }).join('')+'</div>').join('')
        return '<button class="flowCard'+(n.disabled?' mutedNode':'')+'" data-bpnode="'+n.id+'" style="--t:'+color+';left:'+x+'px;top:'+y+'px;width:'+w+'px;height:'+h+'px" title="'+safe(title(n)+' · '+n.name)+'">'+
            '<span class="flowKind row">'+ic(icon)+label+'<span class="grow"></span>'+(n.disabled?'已禁用':'#'+n.id)+'</span>'+
            '<b class="cut">'+safe(title(n))+'</b><span class="flowPins">'+pins+'</span></button>'
    }
    function wirePath(e){
        const a=scene.boxes.get(e.from),b=scene.boxes.get(e.to)
        const x=a.x+a.w,y=a.y+68+21*min(4,a.ports[1].indexOf(e.output))
        const X=b.x,Y=b.y+68+21*min(4,b.ports[0].indexOf(e.input))
        const bend=clamp((X-x)*.47,36,90)
        let d='M'+x+' '+y
        if(X>x)d+='C'+(x+bend)+' '+y+' '+(X-bend)+' '+Y+' '+X+' '+Y
        else{
            const above=min(a.y,b.y)-24-(e.output%4)*4
            d+=' C'+(x+30)+' '+y+' '+(x+30)+' '+above+' '+x+' '+above+' H'+X+' C'+(X-30)+' '+above+' '+(X-30)+' '+Y+' '+X+' '+Y
        }
        const name=port(a.n,e.output)
        const color=!e.exec?'#55d9c5':name==='True'?'#79e3a8':name==='False'?'#ffab7d':'#b3ccfc'
        return '<g data-bpfrom="'+e.from+'" data-bpto="'+e.to+'" stroke="'+color+'" fill="none">'+
            '<title>'+safe(title(a.n)+' · '+name+' → '+title(b.n)+' · '+port(b.n,e.input))+'</title>'+
            '<path d="'+d+'" stroke-width="'+(e.exec?2.4:1.8)+'" '+(e.exec?'':'stroke-dasharray="5 4"')+'/>'+
            '<circle cx="'+x+'" cy="'+y+'" r="4" fill="#161c29" stroke-width="2"/>'+
            '<path d="M'+(X-8)+' '+(Y-4)+'l7 4 -7 4Z" fill="'+color+'"/></g>'
    }
    function redraw(){
        scene=layout()
        const world=$('bpWorld')
        world.style.width=scene.width+'px';world.style.height=scene.height+'px'
        world.innerHTML='<svg width="'+scene.width+'" height="'+scene.height+'">'+scene.links.map(wirePath).join('')+'</svg>'+
            [...scene.boxes.values()].map(makeCard).join('')
        $('bpScope').textContent=(origin?'从 '+title(nodes.get(origin))+' 追踪':'整张图')+' · 显示 '+scene.boxes.size+' / '+nodes.size+' 个节点'
        $('bpScope').title=$('bpScope').textContent
        $('bpAll').classList.toggle('on',!origin)
        $('bpData').classList.toggle('on',dataOn)
        $('bpData').setAttribute('aria-pressed',String(dataOn))
        highlightNode();fit(true)
    }
    function highlightNode(){
        $('bpPrev').disabled=!previous.length
        $('bpTrace').disabled=origin===selected||!nodes.get(selected).pins.some(isExec)
        $('bpTrace').classList.toggle('on',!!origin&&selected===origin)
        for(const b of view.querySelectorAll('[data-bpnode]'))b.classList.toggle('current',+b.dataset.bpnode===selected)
        for(const g of view.querySelectorAll('[data-bpfrom]'))g.classList.toggle('dimEdge',selected!==+g.dataset.bpfrom&&selected!==+g.dataset.bpto)
        $('bpList').querySelector('.current')?.classList.remove('current')
        const b=$('bpList').querySelector('[data-bpitem="'+selected+'"]')
        b?.classList.add('current')
        b?.scrollIntoView({block:'nearest'})
        details()
    }
    function transform(){
        $('bpWorld').style.transform='translate('+dx+'px,'+dy+'px) scale('+scale+')'
        $('bpScale').textContent=round(scale*100)+'%'
    }
    function panTo(id){
        const b=scene.boxes.get(id),stage=$('bpStage')
        if(!b||!stage)return
        if(scale<.65)scale=.85
        if(scene.width*scale>stage.clientWidth)dx=clamp(stage.clientWidth/2-(b.x+b.w/2)*scale,stage.clientWidth-scene.width*scale,0)
        else dx=(stage.clientWidth-scene.width*scale)/2
        if(scene.height*scale>stage.clientHeight-50)dy=clamp((stage.clientHeight-50)/2-(b.y+b.h/2)*scale,stage.clientHeight-50-scene.height*scale,0)
        else dy=(stage.clientHeight-50-scene.height*scale)/2
        transform()
    }
    function fit(readable=false){
        if(!scene)return
        const stage=$('bpStage'),w=stage.clientWidth,h=stage.clientHeight-50
        if(w<=0||h<=0)return
        scale=min(1.16,w/scene.width,h/scene.height)
        if(readable&&scale<.66){scale=.8;panTo(selected);return}
        dx=(w-scene.width*scale)/2;dy=(h-scene.height*scale)/2;transform()
    }
    function zoom(factor,x=$('bpStage').clientWidth/2,y=$('bpStage').clientHeight/2){
        const next=clamp(scale*factor,min(.12,scale),2.5)
        dx=x-(x-dx)*next/scale;dy=y-(y-dy)*next/scale;scale=next;transform()
    }
    function attachCanvas(){
        const stage=$('bpStage')
        action('bpFit',()=>fit());action('bpPlus',()=>zoom(1.2));action('bpMinus',()=>zoom(1/1.2))
        action('bpScale',()=>{scale=1;panTo(selected)})
        stage.onwheel=e=>{
            e.preventDefault()
            const rect=stage.getBoundingClientRect(),z=Number(app.style.zoom)||1
            zoom(e.deltaY>0?1/1.14:1.14,(e.clientX-rect.left)/z,(e.clientY-rect.top)/z)
        }
        stage.onpointerdown=e=>{
            if(e.target.closest('button')||e.button!==0)return
            stage.setPointerCapture(e.pointerId)
            drag=[e.clientX,e.clientY,dx,dy]
        }
        stage.onpointermove=e=>{
            if(!drag||!stage.hasPointerCapture(e.pointerId))return
            const z=Number(app.style.zoom)||1
            dx=drag[2]+(e.clientX-drag[0])/z;dy=drag[3]+(e.clientY-drag[1])/z;transform()
        }
        stage.onlostpointercapture=()=>{drag=null}
    }
    window.addEventListener('resize',()=>{if(!view.hidden&&scene)fit(true)})
    function handleKey(id){
        if(id==='escape')close()
        else if(['graphFind','graphAlt','find','findAlt'].includes(id))$('bpQuery')?.focus()
        else if(id==='graphFull')$('bpMax')?.click()
        else if(id==='graphReset')fit()
        else return false
        return true
    }
    return {open,close,receive,handleKey}
})()
