// Keep visual positions separate from the saved state. Row indices change on every filter or sort.
const todoChanges=new Map();
let latestTodoChange;
const todoById=id=>prefs.todos.find(t=>t.id===id);
const todoRow=id=>Array.from($('joblist').querySelectorAll('.job')).find(row=>row.dataset.todoId===id);

function drawJobs(){
    updateLinks();paintWorkDots();linkedJobs();
    $('pending').textContent=prefs.todos.filter(t=>!t.done).length;
    const list=$('joblist'),focus=document.activeElement,prior=focus?.closest('#joblist .job');
    const control=prior&&['done','edit','attach'].find(key=>focus.hasAttribute('data-'+key));
    const view=$('jobsView').selectedIndex,today=day(),labels=['已逾期','今天','待处理','已完成'];
    // A successful completion stays in its former group only in the originating view.
    const complete=t=>t.done&&!holdingTodo(todoChanges.get(t.id));
    const group=t=>complete(t)?3:!t.due||t.due>today?2:t.due===today?1:0;
    const data=prefs.todos.filter(t=>!jobFilter||workPaths(t).some(p=>under(p,jobFilter)))
        .filter(t=>[true,!complete(t),!complete(t)&&t.due&&t.due<=today,complete(t)][view])
        .sort((a,b)=>group(a)-group(b)||Number(b.important)-Number(a.important)||(a.due||'9999').localeCompare(b.due||'9999')||b.created-a.created);
    html('joblist',data.map((t,i)=>{
        const done=todoChanges.get(t.id)?.done??t.done,parent=byTask(t.taskId);
        const heading=i&&group(data[i-1])===group(t)?'':'<h3 class="jobGroup">'+labels[group(t)]+'</h3>';
        return heading+'<div class="job '+(done?'done':'')+'" data-todo-id="'+safe(t.id)+'">'+
            '<span class="todoCheck"><input type="checkbox" aria-label="完成待办 · '+safe(t.title)+'" data-done="'+i+'" '+(done?'checked':'')+'>'+
            '<svg aria-hidden="true" viewBox="0 0 16 16"><path d="M2 8L6 12L14 4"/></svg></span>'+
            '<button class="grow" data-edit="'+i+'">'+(t.important?'<span class="gold">★</span>':'')+'<b>'+safe(t.title)+'</b>'+
            (parent?'<small class="parentTask cut">'+safe(parent.title)+'</small>':'')+'</button>'+
            (workPaths(t).length?'<button title="打开关联文件" class="i" data-attach="'+i+'">'+ic('link')+'</button>':'')+
            (t.due?'<span class="chip '+(t.due<today&&!done?'over':'')+'">'+(t.due===today?'今天':safe(t.due.slice(5)))+'</span>':'')+'</div>'
    }).join('')||'<p class="small dim" style="padding:10px 0">这里还没有待办</p>');
    wire('done',(i,b)=>changeTodo(data[i].id,b.checked));
    // Completion may already be persisted while the old row is still visible.
    wire('edit',i=>{const t=todoById(data[i].id);if(t)todoDlg(t)});
    wire('attach',i=>{const t=todoById(data[i].id);if(t)pathListDialog(t)});
    for(const change of todoChanges.values())paintTodoChange(change);
    if(prior&&control){
        const index=+focus.dataset[control],same=todoRow(prior.dataset.todoId);
        // Keep keyboard focus near the next unfinished item instead of jumping to the end.
        const moved=control==='done'&&prior.classList.contains('todoLeaving')&&!todoChanges.has(prior.dataset.todoId);
        const next=(!moved&&same?.querySelector('[data-'+control+']'))||list.querySelector('[data-done="'+Math.min(index,data.length-1)+'"]')||$('jobsView');
        next.focus({preventScroll:true});
        if(next.matches(':focus-visible'))next.scrollIntoView({block:'nearest'})
    }
}

function holdingTodo(change){
    return change?.done&&change.view===$('jobsView').selectedIndex&&change.filter===jobFilter
}
function paintTodoChange(change){
    const row=todoRow(change.id);
    if(!row)return;
    const box=row.querySelector('[data-done]');
    box.checked=change.done;
    box.setAttribute('aria-disabled',String(change.saving));
    row.setAttribute('aria-busy',String(change.saving));
    row.querySelector('[data-edit]').disabled=change.saving;
    row.classList.toggle('done',change.done);
    row.classList.toggle('todoLeaving',!!holdingTodo(change));
    if(!change.closing||!holdingTodo(change)||!motionOK())return;
    const fold=el=>{
        el.style.overflow='hidden';
        el.style.pointerEvents='none';
        el.animate([{height:el.offsetHeight+'px'},{height:'0px',minHeight:'0px',opacity:0,paddingBlock:'0px',marginBlock:'0px',borderWidth:'0px'}],
            {duration:150,delay:change.closing-performance.now(),fill:'forwards',easing:'cubic-bezier(.2,.7,.3,1)'})
    };
    fold(row);
    if(row.previousElementSibling?.matches('.jobGroup')&&!row.nextElementSibling?.matches('.job'))fold(row.previousElementSibling)
}
function finishTodoChange(change){
    if(todoChanges.get(change.id)!==change)return;
    todoChanges.delete(change.id);drawJobs()
}
async function changeTodo(id,done,undo=false){
    const current=todoById(id),pending=todoChanges.get(id);
    if(pending?.saving){paintTodoChange(pending);return}
    if(!current||current.done===done){drawJobs();return}
    const change={id,done,view:$('jobsView').selectedIndex,filter:jobFilter,saving:true};
    latestTodoChange=change;
    todoChanges.set(id,change);
    const start=performance.now();
    if(pending?.closing)drawJobs();else paintTodoChange(change);
    try{
        await save('todo',{...current,done})
    }catch(error){
        finishTodoChange(change);
        notice((undo?'撤销失败 · ':'待办保存失败 · ')+error.message);return
    }
    change.saving=false;
    const saved=todoById(id);
    if(!saved||saved.done!==done)return finishTodoChange(change);
    if(latestTodoChange===change){
        const title=Array.from(saved.title);
        const name='「'+title.slice(0,24).join('')+(title.length>24?'…':'')+'」';
        if(undo)notice('已撤销 · '+name);
        else notice((done?'已完成':'已恢复')+name,{label:'撤销',run:async()=>{
            if(latestTodoChange!==change||todoById(id)?.done!==done)return notice('待办状态已变化');
            await changeTodo(id,!done,true)
        }})
    }
    if(undo||!holdingTodo(change)||!motionOK())return finishTodoChange(change);
    $('pending').textContent=prefs.todos.filter(t=>!t.done).length;
    paintTodoChange(change);
    // Do not delay the write. A slow save keeps the row in place until acknowledged.
    setTimeout(()=>{
        if(todoChanges.get(id)!==change)return;
        if(!holdingTodo(change)||!motionOK()||!todoRow(id)?.offsetHeight)return finishTodoChange(change);
        change.closing=performance.now();
        paintTodoChange(change);
        setTimeout(()=>finishTodoChange(change),150)
    },Math.max(0,300-(performance.now()-start)))
}
