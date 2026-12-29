// Keep the reflection on the material, never on the text or the hit targets.
function followGlassLight(surface){
    let frame=0,x=0,y=0,button
    function paint(){
        frame=0
        if(!motionOK()||!surface.isConnected)return
        const r=surface.getBoundingClientRect()
        if(!r.width||!r.height)return
        surface.style.setProperty('--light-x',((x-r.left)*100/r.width).toFixed(1)+'%')
        surface.style.setProperty('--light-y',((y-r.top)*100/r.height).toFixed(1)+'%')
        if(button){
            const b=button.getBoundingClientRect()
            if(b.width)surface.style.setProperty('--lens-x',clamp((x-b.left)*100/b.width,0,100).toFixed(1)+'%')
        }
    }
    surface.addEventListener('pointermove',e=>{
        if(!motionOK()||e.pointerType==='touch')return
        x=e.clientX;y=e.clientY
        button=e.target.closest('.glassTrack>button')
        if(!frame)frame=requestAnimationFrame(paint)
    },{passive:true})
    surface.addEventListener('pointerleave',()=>{
        cancelAnimationFrame(frame);frame=0;button=null
        surface.style.removeProperty('--light-x')
        surface.style.removeProperty('--light-y')
        surface.style.removeProperty('--lens-x')
    })
}

// The travelling lens is a sibling of the controls. Only its transform changes
// during a slide. Buttons and text stay at their final, clickable positions.
function glassTrack(track,hover=false){
    track.classList.add('glassTrack')
    const pill=document.createElement('span')
    pill.className='glassLens'
    pill.setAttribute('aria-hidden','true')
    track.append(pill)
    followGlassLight(track)
    let preview=null,last='',slide,drag
    function place(button,animate){
        if(!button?.offsetWidth){
            if(!button){pill.hidden=true;last='';slide?.cancel()}
            return
        }
        const {offsetLeft:x,offsetTop:y,offsetWidth:w,offsetHeight:h}=button
        const destination=[x,y,w,h].join(',')
        if(last===destination&&!pill.style.transform)return
        const start=animate&&last&&motionOK()?pill.getBoundingClientRect():null
        slide?.cancel()
        pill.style.transform=''
        last=destination
        pill.hidden=false
        Object.assign(pill.style,{left:x+'px',top:y+'px',width:w+'px',height:h+'px'})
        if(!start?.width)return
        const end=pill.getBoundingClientRect()
        const dx=(start.x+start.width/2-end.x-end.width/2)*w/end.width
        const dy=(start.y+start.height/2-end.y-end.height/2)*h/end.height
        const distance=Math.hypot(dx,dy)
        // DECENNIA's stretch, overshoot and small return. Cap both the extension
        // and travel past the button so a jump across the whole nav stays legible.
        const stretch=Math.min(w*.52,distance*.34)
        const bounce=Math.min(.045,6/Math.max(distance,1))
        const frame=(t,extra,squash)=>{
            const sx=(1-t)*(start.width/end.width-1)+1+extra/w
            const sy=(1-t)*(start.height/end.height-1)+squash
            return 'translate('+dx*(1-t)+'px,'+dy*(1-t)+'px) scale('+sx+','+sy+')'
        }
        slide=pill.animate([
            {transform:frame(0,0,1),easing:'cubic-bezier(.33,0,.68,.62)'},
            {transform:frame(.43,stretch,.885),offset:.32,easing:'cubic-bezier(.22,.65,.32,1)'},
            {transform:frame(1+bounce,-stretch*.16,1.065),offset:.69,easing:'ease-in-out'},
            {transform:frame(1-bounce*.28,stretch*.05,.98),offset:.87,easing:'ease-out'},
            {transform:'none'}
        ],{duration:hover?440:380,id:'glassSlide'})
    }
    const active=()=>track.querySelector('button.on')
    function select(animate=false){
        preview=null
        place(active(),animate)
    }
    if(hover){
        window.addEventListener('blur',()=>select(true))
        track.addEventListener('pointerover',e=>{
            if(e.pointerType!=='mouse'||e.buttons||!motionOK())return
            const button=e.target.closest('button')
            if(button&&!button.disabled&&button!==preview){
                preview=button
                place(button,true)
            }
        })
        track.addEventListener('pointerleave',()=>select(true))
        track.addEventListener('pointercancel',()=>select(false))
        track.addEventListener('focusin',e=>{
            if(!e.target.matches('button:focus-visible')||!motionOK())return
            preview=e.target
            place(preview,true)
        })
        track.addEventListener('focusout',e=>{if(!track.contains(e.relatedTarget))select(true)})
    }
    // Drag the selected directory lens directly. Keep ordinary clicks native
    // until horizontal movement passes the threshold, then capture on the track.
    if(track.id==='places'){
        track.addEventListener('pointerdown',e=>{
            if(e.button||!e.isPrimary||!e.target.closest('button.on'))return
            const center=b=>{const r=b.getBoundingClientRect();return r.left+r.width/2}
            const [a,b]=track.querySelectorAll('button')
            drag={id:e.pointerId,x:e.clientX,start:center(pill),min:center(a),max:center(b),
                anchor:center(active()),zoom:Number(app.style.zoom)||1}
        })
        track.addEventListener('pointermove',e=>{
            if(e.pointerId!==drag?.id)return
            const delta=e.clientX-drag.x
            if(!drag.moved){
                if(Math.abs(delta)<5*drag.zoom)return
                track.setPointerCapture(e.pointerId)
                drag.moved=true
                slide?.cancel()
            }
            const x=clamp(drag.start+delta,drag.min,drag.max)
            drag.index=Number(x>(drag.min+drag.max)/2)
            const shift=(x-drag.anchor)/drag.zoom
            pill.style.transform='translateX('+shift+'px)'+(motionOK()?' scale(1.09,1.06)':'')
        })
        function endDrag(e){
            if(e.pointerId!==drag?.id)return
            const released=drag
            drag=null
            if(!released.moved)return
            if(e.type==='pointerup')track.querySelectorAll('button')[released.index].click()
            if(pill.style.transform)select(true)
        }
        track.addEventListener('pointerup',endDrag)
        track.addEventListener('pointercancel',endDrag)
        track.addEventListener('lostpointercapture',e=>{if(e.target===track)endDrag(e)})
        track.addEventListener('pointerleave',()=>{if(!drag?.moved)drag=null})
    }
    const resize=new ResizeObserver(()=>{if(!drag?.moved)place(preview||active(),false)})
    resize.observe(track)
    for(const b of track.querySelectorAll('button'))resize.observe(b)
    function settle(){slide?.cancel();select()}
    select()
    return {select,pill,settle,dispose(){resize.disconnect();slide?.cancel()}}
}
const navGlass=glassTrack(app.querySelector('header nav'),true)
const placeGlass=glassTrack($('places'))
let configGlass
for(const b of $('places').querySelectorAll('button'))b.setAttribute('aria-pressed',String(b.classList.contains('on')))
for(const el of [$('menu'),$('workMenu'),$('filterPopup'),$('settings'),$('addFiles')])followGlassLight(el)

// Give quick clicks a tactile release, even when the hover lens already arrived.
const glassPulses=new Set()
app.addEventListener('click',e=>{
    const button=e.target.closest('.glassTrack button,#viewGrid,#libraryToggle,#infoToggle,#tiles,#inspect,#pinFolder,#settings,#taskToggle')
    if(!button||button.disabled||!motionOK()||!button.offsetWidth)return
    const icon=button.querySelector(':scope > .ico')
    if(!icon)return
    for(const a of icon.getAnimations())if(a.id==='glassPulse')a.cancel()
    const pulse=icon.animate([
        {scale:'.84',rotate:'-7deg',easing:'ease-out'},
        {scale:'1.17',rotate:'6deg',offset:.37,easing:'ease-in-out'},
        {scale:'.96',rotate:'-2deg',offset:.7,easing:'ease-out'},
        {scale:'1',rotate:'0deg'}
    ],{id:'glassPulse',duration:345})
    glassPulses.add(pulse)
    pulse.onfinish=pulse.oncancel=()=>glassPulses.delete(pulse)
},true)

function revealMenu(el,x,y){
    el.getAnimations().forEach(a=>a.cancel())
    if(!motionOK())return
    el.style.transformOrigin=clamp(x-el.offsetLeft,0,el.offsetWidth)+'px '+clamp(y-el.offsetTop,0,el.offsetHeight)+'px'
    const sub=el.id==='workMenu'
    el.animate([
        {opacity:.08,transform:sub?'scale(.82,.96)':'scale(.94,.84)',easing:'cubic-bezier(.18,.72,.22,1)'},
        {opacity:1,transform:'scale(1.008,1.009)',offset:.65,easing:'ease-in-out'},
        {opacity:1,transform:'none'}
    ],{duration:sub?220:265,id:'glassMenu'})
}
window.addEventListener('motionchange',()=>{
    if(motionOK())return
    navGlass.settle()
    placeGlass.settle()
    configGlass?.settle()
    for(const a of glassPulses)a.cancel()
    for(const el of [$('menu'),$('workMenu'),$('filterPopup')])el.getAnimations().forEach(a=>a.cancel())
})
