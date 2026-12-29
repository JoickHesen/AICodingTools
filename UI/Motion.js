// A single preference gates JS animation and the corresponding CSS transitions.
const systemMotion=matchMedia('(prefers-reduced-motion: reduce)')
function motionOK(){return !document.documentElement.classList.contains('reduceMotion')}
function applyMotion(choice){
    const reduce=systemMotion.matches||!!choice?.reduceMotion
    if(reduce===document.documentElement.classList.contains('reduceMotion'))return
    document.documentElement.classList.toggle('reduceMotion',reduce)
    window.dispatchEvent(new Event('motionchange'))
}
systemMotion.addEventListener('change',()=>applyLook(draft||prefs||defaultLook))
applyMotion(null)

// Only the content surface is captured. The glass navigation remains live,
// including when two pages render into the same scene container.
let pageTransition=null
function stopPageFade(){
    pageTransition?.skipTransition()
    pageTransition=null
    document.documentElement.classList.remove('pageFading')
}
window.addEventListener('motionchange',()=>{if(!motionOK())stopPageFade()})
function crossfadePage(render){
    if(!motionOK()||document.hidden||!document.startViewTransition)return render()
    document.documentElement.classList.add('pageFading')
    const transition=pageTransition=document.startViewTransition(render)
    // Skipping a transition rejects ready but still runs its update callback.
    transition.ready.catch(()=>{})
    const cleanup=()=>{
        if(transition!==pageTransition)return
        pageTransition=null
        document.documentElement.classList.remove('pageFading')
    }
    transition.finished.then(cleanup,cleanup)
    return transition.updateCallbackDone
}

function dismissNotice(){
    clearTimeout(timer)
    const toast=$('toast')
    toast.style.opacity=0
    toast.inert=true
    toast.onmouseenter=toast.onmouseleave=toast.onfocusin=toast.onfocusout=null
}
function notice(text,action){
    const toast=$('toast')
    dismissNotice()
    toast.textContent=text
    toast.inert=false
    toast.style.opacity=1
    if(!action?.run){
        timer=setTimeout(dismissNotice,3500)
        return
    }
    const button=document.createElement('button')
    button.type='button'
    button.textContent=action.label
    button.onclick=async()=>{
        if(toast.inert||!button.isConnected||button.disabled)return
        button.disabled=true
        dismissNotice()
        try{await action.run()}catch(error){notice(error.message||'操作未完成')}
    }
    toast.append(button)
    const schedule=()=>{
        clearTimeout(timer)
        if(!toast.matches(':hover,:focus-within'))timer=setTimeout(dismissNotice,6500)
    }
    toast.onmouseenter=toast.onfocusin=()=>clearTimeout(timer)
    toast.onmouseleave=toast.onfocusout=schedule
    schedule()
}
