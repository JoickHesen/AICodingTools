// Isolated sample state. No workspace writes or UE calls.
const sceneTools=(()=>{
    paths.direction='M4 12h16m-6-6 6 6-6 6';
    const tabs=[['check','资产体检'],['stack','批量处理'],['target','场景巡检'],['sun','氛围管理'],['mouse','漫游辅助']];
    const rooms=['入口门厅','主展厅','临水回廊'];
    const rules={
        lod:['缺少 LOD','cube','仅 LOD 0','三级 LOD','为远景准备两级简化模型，先对照轮廓和高光，再确定切换距离。'],
        large:['贴图尺寸过大','image','8192 px','4096 px','将最大尺寸限制到 4096 px，检查近处的纹理细节和接缝。'],
        hit:['缺少碰撞','cube','无碰撞','简单碰撞','为阻挡物添加简单碰撞，并从入口和反向各走一次，检查是否挡路。'],
        slots:['材质槽偏多','palette','12 个槽','6 个槽','合并重复材质槽，核对不同表面的材质分配是否仍然正确。']
    };
    const records=[
        ['SM_Orbit','lod',1,'环形雕塑'],['T_Terrazzo_BaseColor','large',0,'水磨石地面'],
        ['SM_GlassRail','hit',2,'玻璃护栏'],['SM_GalleryBench','lod',1,'展厅长凳'],
        ['T_Oak_Normal','large',2,'橡木饰面'],['SM_Reception','slots',0,'前台'],
        ['SM_DoorFrame','hit',0,'门框'],['T_Marble_Roughness','large',1,'大理石展台'],
        ['SM_Spotlight','lod',1,'轨道射灯'],['T_Concrete_BaseColor','large',2,'清水混凝土']
    ].map(([name,kind,room,label],id)=>({name,kind,room,label,id}));
    const picked=new Set(),done=new Set(),history=[];
    let tool=0,active=0,filter='',query='',area='',point=1,zone=1,target=60,baseline=true;
    const enable=flag=>flag?'':' disabled';
    const checked=flag=>flag?' checked':'';
    const getRows=()=>records.filter(r=>(!filter||r.kind===filter)&&(area===''||r.room===+area)&&
        [r.name,r.label,rules[r.kind][0]].some(v=>v.toLowerCase().includes(query.trim().toLowerCase())));
    const options=(items,chosen)=>items.map(([k,v])=>`<option value="${k}"${String(k)===chosen?' selected':''}>${v}</option>`).join('');
    const button=(id,label,icon,cls='soft',enabled=true)=>`<button id="${id}" class="${cls}"${enable(enabled)}>${ic(icon)}${label}</button>`;
    const icon=r=>`<span class="assetIcon ${r.kind}">${ic(rules[r.kind][1])}</span>`;
    const title=(name,sub)=>`<div class="sceneTitle"><h1>${name}</h1><span>${sub}</span></div>`;
    function open(performance=false){
        const light=!performance&&tool===3;
        html('toolTabs',performance?`<b class="row">${ic('pulse')}帧时间对比</b>`:
            tabs.map(([x,t],i)=>`<button data-tool="${i}" aria-pressed="${i===tool}">${ic(x)}${t}</button>`).join(''));
        wire('tool',select);
        $('lightFrame').hidden=!light;
        $('toolView').hidden=light;
        if(light){loadLighting();return}
        if(performance)performanceView();
        else if(tool===0)inspect();
        else if(tool===1)batch();
        else floorView();
    }
    let loading=false;
    async function loadLighting(){
        const f=$('lightFrame');
        if(loading||f.srcdoc)return;
        loading=true;
        try{f.srcdoc=await rpc('demo',{page:'light'})}
        finally{loading=false}
    }
    function select(i){tool=i;open()}
    function inspect(){
        html('toolView',`<div class="sceneSplit">
          <div class="sceneMain">
            <div class="between sceneHeading">
              ${title('资产体检',`${records.length-done.size} 项待处理 · 已处理 ${done.size} 项`)}
              <div class="row">${button('undoAudit','撤销','undo','soft',history.length)}
                ${button('toBatch','批量处理','stack','primary')}</div>
            </div>
            <div class="row auditFilters">
              <label>${ic('search')}<input type="search" id="assetQuery" aria-label="搜索资产" placeholder="搜索资产或问题" value="${safe(query)}"><kbd>Ctrl F</kbd></label>
              <select id="ruleFilter" aria-label="问题类型">${options([['','全部问题'],...Object.entries(rules).map(([k,v])=>[k,v[0]])],filter)}</select>
              <select id="roomFilter" aria-label="所在区域">${options([['','全部区域'],...rooms.entries()],area)}</select>
            </div>
            <div class="sceneScroll" id="assetRows"></div>
            <div class="between sceneFoot"><span id="auditCount" aria-live="polite"></span><button id="clearPick">清空选择</button></div>
          </div>
          <div class="sceneSide" id="assetDetail"></div>
        </div>`);
        $('assetQuery').oninput=e=>{query=e.target.value;drawRows()};
        $('ruleFilter').onchange=e=>{filter=e.target.value;drawRows()};
        $('roomFilter').onchange=e=>{area=e.target.value;drawRows()};
        action('clearPick',()=>{picked.clear();syncChecks()});
        action('toBatch',()=>select(1));action('undoAudit',undo);
        drawRows();
    }
    function drawRows(){
        const rows=getRows();
        if(!rows.some(r=>r.id===active))active=rows[0]?.id;
        html('assetRows',`<table class="sceneTable"><thead><tr>
            <th><input id="allAssets" type="checkbox" aria-label="选择筛选结果中所有待处理项"></th>
            <th>资产名称</th><th>区域</th><th>体检结果</th><th>当前值</th>
          </tr></thead><tbody>${rows.map(r=>{
            const [issue,,from,to]=rules[r.kind],fixed=done.has(r.id);
            return `<tr data-asset="${r.id}" aria-selected="${active===r.id}">
              <td><input type="checkbox" data-pick="${r.id}" aria-label="选择 ${r.name}"${enable(!fixed)}></td>
              <td><button data-detail="${r.id}">${icon(r)}<span>${r.name}</span></button></td>
              <td>${rooms[r.room]}</td><td><span class="issue ${fixed?'fixed':r.kind}">${fixed?'已处理':issue}</span></td>
              <td>${fixed?to:from}</td></tr>`
          }).join('')}</tbody></table>${rows.length?'':'<div class="noRows">没有匹配的资产。请更换关键词或清除筛选。</div>'}`);
        wire('asset',(id,b,e)=>{
            if(e.target.matches('input'))return;
            active=id;
            all('[data-asset]').forEach(tr=>tr.setAttribute('aria-selected',+tr.dataset.asset===id));
            details();
        });
        all('[data-pick]').forEach(el=>el.onchange=()=>toggle(+el.dataset.pick,el.checked));
        $('allAssets').onchange=e=>{
            for(const r of rows)if(!done.has(r.id))e.target.checked?picked.add(r.id):picked.delete(r.id);
            syncChecks()
        };
        details();
    }
    function toggle(id,on){
        if(!done.has(id))on?picked.add(id):picked.delete(id);
        syncChecks();
    }
    function syncChecks(){
        const visible=all('[data-pick]:enabled');
        let count=0;
        for(const el of visible){
            el.checked=picked.has(+el.dataset.pick);
            if(el.checked)count++;
        }
        $('allAssets').disabled=!visible.length;
        $('allAssets').indeterminate=count>0&&count<visible.length;
        $('allAssets').checked=count>0&&count===visible.length;
        $('toBatch').disabled=!picked.size;
        $('auditCount').textContent=`显示 ${getRows().length} / ${records.length} 项　·　已选 ${picked.size} 项`+
            (picked.size>count?`（含 ${picked.size-count} 项已隐藏）`:'');
        $('clearPick').disabled=!picked.size;
        if($('pickDetail'))$('pickDetail').innerHTML=picked.has(active)?ic('check')+'已选中 · 取消选择':ic('plus')+'加入批量处理';
    }
    function details(){
        const r=records[active];
        if(!r){html('assetDetail','<div class="noRows">请选择一项资产</div>');syncChecks();return}
        const [issue,,from,to,tip]=rules[r.kind],fixed=done.has(active);
        html('assetDetail',`<div class="between"><h2>检查详情</h2><small>${rooms[r.room]}</small></div>
          ${art(r)}
          <h2 class="assetName">${r.name}</h2>
          <div class="assetMeta">${r.label} · ${r.kind==='large'?'纹理贴图':'静态网格体'}</div>
          <div class="sceneLine"></div>
          <div class="between"><b>${issue}</b><span class="issue ${fixed?'fixed':r.kind}">${fixed?'已处理':'待处理'}</span></div>
          <div class="beforeAfter"><div><small>原始值</small><b>${from}</b></div>${ic('direction')}
             <div><small>${fixed?'处理后':'建议值'}</small><b>${to}</b></div></div>
          <p class="sceneNote">${tip}</p>
          ${fixed?'<p class="sceneNote">仅示例数据已更新。</p>':button('pickDetail','加入批量处理','plus','soft wideBtn')}`);
        if(!fixed)action('pickDetail',()=>toggle(active,!picked.has(active)));
        syncChecks();
    }
    function art(r){
        const orbit=r.id===0;
        const texture=r.kind==='large';
        const rings=[-47,13,73].map(a=>`<ellipse cx="165" cy="84" rx="62" ry="29" transform="rotate(${a} 165 84)" fill="none" stroke="url(#metal)" stroke-width="8"/>`).join('');
        const planes=[0,1,2].map(i=>`<path transform="translate(0 ${(2-i)*26})" d="M83 65l82-37 82 37v7l-82 37-82-37z" stroke="#a7e7ff" fill="url(#surface)"/>`).join('');
        const mesh=`<g stroke="#b0d3fa" stroke-width="1.5" fill="#75abed35"><path d="M100 55l65-31 65 31v65l-65 32-65-32z M100 55l65 31 65-31 M165 86v66"/>
           <path d="M100 55l65 97 65-97 M100 120l65-34 65 34 M165 24v62" opacity=".68"/></g>`;
        return `<div class="sceneArt"><svg viewBox="0 0 330 190" role="img" aria-label="${r.label} · ${orbit?'雕塑示意':'类型示意'}">
         <defs>
          <linearGradient id="metal" x2="1" y2=".3"><stop stop-color="#a8612a"/><stop offset=".26" stop-color="#ffdb8f"/><stop offset=".51" stop-color="#c7893f"/><stop offset=".78" stop-color="#fff1bc"/><stop offset="1" stop-color="#b47230"/></linearGradient>
          <linearGradient id="surface" x2=".9" y2=".5"><stop stop-color="#6252b7"/><stop offset="1" stop-color="#439cac"/></linearGradient>
          <pattern id="artGrid" width="48" height="20" patternUnits="userSpaceOnUse"><path d="M0 0l48 20M48 0L0 20" stroke="#8f9dc1" opacity=".2" fill="none"/></pattern>
         </defs>
         <rect y="105" width="330" height="85" fill="url(#artGrid)"/><ellipse cx="166" cy="154" rx="80" ry="15" fill="#0004"/>
         ${orbit?`<path d="M109 136l48-12 63 9-45 13z" fill="#d7d6de"/><path d="M109 136l66 10v20l-66-12z" fill="#958f91"/><path d="M175 146l45-13v18l-45 15z" fill="#555665"/>${rings}`:texture?planes:mesh}
        </svg><span>${orbit?'资产示意':'类型示意'}</span></div>`
    }
    function batch(){
        const pending=records.filter(r=>picked.has(r.id));
        html('toolView',`<div class="sceneSplit"><div class="sceneMain">
          <div class="between sceneHeading">${title('批量处理',`已选 ${pending.length} 项`)}
            ${button('backAudit','选择资产','prev')}</div>
          <div class="sceneScroll">${pending.length?`<table class="sceneTable changeTable">
          <thead><tr><th>资产名称</th><th>处理规则</th><th>修改前</th><th>修改后</th><th></th></tr></thead>
          <tbody>${pending.map(r=>`<tr><td><div class="row">${icon(r)}${r.name}</div></td>
            <td>${rules[r.kind][0]}</td><td>${rules[r.kind][2]}</td><td class="purple">${rules[r.kind][3]}</td>
            <td><button aria-label="移除 ${r.name}" data-drop="${r.id}">${ic('close')}</button></td></tr>`).join('')}</tbody>
          </table>`:`<div class="batchEmpty">${ic('stack')}<h2>${history.length?'示例已更新':'尚未选择资产'}</h2>
             <p>在资产体检中勾选待处理项，再来核对修改前后的差异。</p>
             ${button('chooseAssets','前往资产体检','prev','primary')}</div>`}</div></div>
          <div class="sceneSide"><h2>变更预览</h2>
            ${Object.entries(rules).map(([k,[issue,,,to]])=>{
                const n=pending.filter(r=>r.kind===k).length;
                return n?`<div class="changeSummary between"><div><b>${issue}</b><small>调整为 ${to}</small></div><b>${n} 项</b></div>`:''
            }).join('')}
            <p class="sceneNote">只更新本次演示的资产清单。退出应用后会重置，UE 工程和磁盘文件保持原样。</p>
            ${button('applyBatch',`应用到示例（${pending.length}）`,'check','primary wideBtn',pending.length)}
            ${button('undoBatch','撤销上次处理','undo','soft wideBtn',history.length)}
          </div></div>`);
        action('backAudit',()=>select(0));
        if(!pending.length)action('chooseAssets',()=>select(0));
        wire('drop',id=>{picked.delete(id);batch()});
        action('applyBatch',()=>{
            if(!picked.size)return;
            history.push([...picked]);picked.forEach(id=>done.add(id));picked.clear();
            select(0);notice(`已更新 ${pending.length} 项示例资产，可撤销`);
        });
        action('undoBatch',undo);
    }
    function undo(){
        const ids=history.pop();if(!ids)return;
        ids.forEach(id=>{done.delete(id);picked.add(id)});
        open();notice(`已撤销 ${ids.length} 项示例修改`);
    }

    // Inspection markers and walkthrough use the same sample camera positions.
    const stops=[
        [0,'门厅入口','门框碰撞缺失','沿入口左侧穿行，检查是否能穿过立柱。',19,76],
        [1,'雕塑展台','展台悬空','从侧面检查展台底座与地面之间的缝隙。',39,35],
        [1,'展墙转角','墙面重叠','沿展墙向右移动，观察画框背后的表面是否闪烁。',65,22],
        [2,'玻璃护栏','护栏碰撞缺失','向临水侧移动，复核沿线是否有缺失的阻挡。',82,74]
    ];
    function floorView(){
        const walk=tool===4;
        const [room,name,problem,tip]=stops[point];
        const next=(delta)=>{point=(point+delta+stops.length)%stops.length;floorView()};
        const number=i=>String(i+1).padStart(2,'0');
        html('toolView',`<div class="sceneSplit"><div class="sceneMain">
          <div class="between sceneHeading">${title(walk?'漫游辅助':'场景巡检',walk?'机位路线 · 1F':stops.length + ' 处待复核 · 1F')}
            <div class="row">${button('prevStop','上一处','prev')}${button('nextStop','下一处','next')}</div></div>
          <div class="planStage"><div class="scenePlan">
            <svg viewBox="0 0 800 500" aria-label="湖畔美术馆一层平面示意" role="img">
             <g stroke="var(--line)" stroke-width="2" fill="var(--soft)">
              <path d="M44 36H756V464H44Z"/>
              <path d="M44 295H284V464H44Z" fill="var(${room===0?'--tint':'--rail'})"/>
              <path d="M44 36H756V295H44Z" fill="var(${room===1?'--tint':'--rail'})"/>
              <path d="M284 295H756V464H284Z" fill="var(${room===2?'--tint':'--rail'})"/>
              <g fill="var(--soft)"><circle cx="389" cy="160" r="39"/><rect x="210" y="110" width="25" height="114" rx="6"/>
               <rect x="525" y="204" width="105" height="22" rx="5"/><rect x="75" y="325" width="32" height="68" rx="4"/>
               <path d="M350 425H730M480 65H615M80 68h250M156 297H231M524 296H647" stroke-width="7"/></g></g>
             <path d="M152 380L312 175 520 110 656 370" stroke="var(--p)" stroke-dasharray="7 7" stroke-width="3" fill="none"/>
             <g fill="var(--sub)" font-size="16" text-anchor="middle"><text x="164" y="435">入口门厅</text>
               <text x="405" y="260">主展厅</text><text x="496" y="396">临水回廊</text></g>
            </svg>
            ${stops.map((s,i)=>`<button data-stop="${i}" aria-pressed="${point===i}" aria-label="${s[1]}" style="left:${s[4]}%;top:${s[5]}%">${number(i)}</button>`).join('')}
          </div></div>
          <div class="between sceneFoot"><span>${walk?'机位切换仅在平面图上演示':'点击标记查看复核建议'}</span><b>${number(point)} / ${number(stops.length-1)}</b></div>
          </div><div class="sceneSide"><h2>${walk?'漫游机位':'问题清单'}</h2>
          <div class="stopList">${stops.map(([z,n,p],i)=>`<button data-stop="${i}" aria-pressed="${i===point}">
             <span class="mono">${number(i)}</span><span class="grow"><b>${walk?n:p}</b><small>${rooms[z]}${walk?'':' · '+n}</small></span>${ic('next')}</button>`).join('')}</div>
          <div class="sceneLine"></div><h3>${walk?name+' · 复核要点':problem}</h3><p class="sceneNote">${tip}</p>
          ${button('jumpTool',walk?'返回场景巡检':'在漫游辅助中查看',walk?'target':'mouse','primary wideBtn')}</div></div>`);
        wire('stop',i=>{point=i;floorView()});
        action('prevStop',()=>next(-1));action('nextStop',()=>next(1));
        action('jumpTool',()=>select(walk?2:4));
    }

    // Paired, illustrative frame-time samples in ms. Independent of the demo edits.
    const samples=[
        [[17,15,18,17,19,22,26,20,15,16,17,19,20,18,14,16,18,17,15,16],
         [14,12,14,15,14,16,20,15,14,12,13,15,17,13,11,13,15,16,13,14]],
        [[23,21,22,26,25,29,23,20,22,26,29,38,31,27,28,22,19,21,20,23],
         [15,14,16,19,17,21,16,14,16,18,21,29,23,18,17,16,14,18,16,15]],
        [[14,17,19,17,14,15,18,20,18,21,15,14,13,14,16,18,24,19,17,15],
         [12,13,15,14,11,12,13,15,12,17,14,12,10,13,14,15,18,15,12,13]]
    ];
    const mean=a=>a.reduce((x,y)=>x+y,0)/a.length;
    function performanceView(){
        const [previous,now]=samples[zone],budget=1000/target;
        const y=n=>240-5.5*n,x=i=>42+713*i/(now.length-1);
        const path=a=>a.map((n,i)=>`${i?'L':'M'}${x(i).toFixed(1)} ${y(n)}`).join('');
        const worst=now.indexOf(max(...now)),delta=mean(now)-mean(previous);
        const metrics=[['平均帧时间',mean(now).toFixed(1)+' ms'],['最慢采样',now[worst]+' ms'],
            ['超过目标',now.filter(v=>v>budget).length+' / '+now.length],['均值变化',(delta>0?'+':'')+delta.toFixed(1)+' ms']];
        html('toolView',`<div class="sceneSplit"><div class="sceneMain perfMain">
          <div class="between sceneHeading">${title(rooms[zone], '同一路线 · 两组示例采样')}
            <select id="fpsTarget" aria-label="目标帧率">${options([30,60,90].map(n=>[n,'目标 '+n+' FPS']),String(target))}</select></div>
          <div class="sceneScroll perfBody">
            <div class="perfNumbers">${metrics.map(([label,value])=>`<div><small>${label}</small><strong>${value}</strong></div>`).join('')}</div>
            <div class="between chartHead"><h2>帧时间 <small>ms</small></h2>
              <label class="row"><input type="checkbox" id="showBaseline"${checked(baseline)}>显示基准曲线</label></div>
            <svg class="frameChart" viewBox="0 0 780 278" role="img" aria-label="当前版本和基准版本的帧时间，单位毫秒">
              ${[0,10,20,30,40].map(v=>`<path d="M42 ${y(v)} H755" stroke="var(--border)"/><text x="12" y="${y(v)+4}">${v}</text>`).join('')}
              ${[0,4,9,14,19].map(i=>`<text x="${x(i)}" y="264" text-anchor="middle">#${i+1}</text>`).join('')}
              <path d="M42 ${y(budget)} H755" stroke="var(--gold)" stroke-dasharray="6 5"/>
              ${baseline?`<path d="${path(previous)}" fill="none" stroke="var(--dim)" stroke-width="1.8" stroke-dasharray="4 3"/>`:''}
              <path d="${path(now)} V240 H42 Z" fill="var(--p)" opacity=".09"/>
              <path d="${path(now)}" fill="none" stroke="var(--p)" stroke-width="2.5"/>
              ${now.map((ms,i)=>`<circle cx="${x(i)}" cy="${y(ms)}" r="${i===worst?5:3}" fill="var(--p)"><title>采样 #${i+1} · ${ms} ms</title></circle>`).join('')}
              <text x="${x(worst)}" y="${y(now[worst])-12}" text-anchor="middle" style="fill:var(--p)">${now[worst]} ms</text>
            </svg>
            <div class="chartLegend row"><span class="purple">━　当前版本</span>${baseline?'<span>┄　基准版本</span>':''}<span class="gold">┄　目标 ${budget.toFixed(2)} ms</span></div>
          </div></div>
          <div class="sceneSide"><h2>区域热点</h2><p class="sceneNote">按当前版本的平均帧时间排序，点击切换区域。</p>
          <div class="stopList">${rooms.map((_,i)=>i).sort((a,b)=>mean(samples[b][1])-mean(samples[a][1])).map(i=>`<button data-zoneid="${i}" aria-pressed="${i===zone}"><span class="grow">${rooms[i]}</span><b>${mean(samples[i][1]).toFixed(1)} ms</b>${ic('next')}</button>`).join('')}</div>
          <div class="sceneLine"></div><h3>最慢采样 · #${worst+1}</h3>
          <p class="sceneNote">基准 ${previous[worst]} ms，当前 ${now[worst]} ms。${now[worst]>budget?'高于目标 '+(now[worst]-budget).toFixed(2)+' ms。':'在目标范围内。'}</p>
          <p class="sceneNote">帧时间越低越好。图中使用固定样本，与资产体检的模拟修改无关。</p>
          </div></div>`);
        wire('zoneid',i=>{zone=i;performanceView()});
        $('fpsTarget').onchange=e=>{target=+e.target.value;performanceView()};
        $('showBaseline').onchange=e=>{baseline=e.target.checked;performanceView()};
    }
    return {open};
})();
