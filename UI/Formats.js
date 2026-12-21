function tool(cap,title,click){
    const b=document.createElement('button');
    b.className='soft';b.textContent=title;b.onclick=click;cap.append(b);return b
}
function sheetView(area,cap,r,turn,index){
    const pick=document.createElement('select');
    r.sheets.forEach((name,i)=>pick.add(new Option(name,i)));
    pick.selectedIndex=index;pick.onchange=()=>turn(pick.selectedIndex);cap.append(pick);
    if(r.clipped)cap.append('已截断');
    const table=document.createElement('table');
    for(const [i,values] of r.cells.entries()){
        const row=table.insertRow();
        row.insertCell().textContent=i+1;
        for(const value of values)row.insertCell().textContent=value
    }
    area.append(table)
}
function playView(area,cap,r){
    const player=document.createElement(r.video?'video':'audio');
    player.controls=true;player.preload='auto';player.disableRemotePlayback=true;
    player.onerror=()=>{if(area.isConnected)notice('当前 WebView 不支持此媒体编码或文件已损坏')};
    player.crossOrigin='anonymous';player.src=r.url;area.append(player);
    const speed=document.createElement('select');
    for(const v of [.5,.75,1,1.25,1.5,2])speed.add(new Option(v+'×',v));
    speed.value='1';speed.onchange=()=>player.playbackRate=+speed.value;cap.append(speed);
    tool(cap,'循环',e=>e.currentTarget.classList.toggle('on',player.loop=!player.loop));
    if(r.video){
        function step(dir){
            player.pause();
            const t=player.currentTime,frames=r.times;
            let i=frames.findLastIndex(x=>x<=t+.0001);
            if(i===frames.length-1&&t>frames[i]+.2)return notice('超出逐帧索引范围');
            player.currentTime=Math.max(0,frames[clamp(i+dir,0,frames.length-1)]+.00001)
        }
        tool(cap,'上一帧',()=>step(-1));tool(cap,'下一帧',()=>step(1));
        tool(cap,'截图',async()=>{
            try{
                if(!player.videoWidth)return;
                const c=document.createElement('canvas');c.width=player.videoWidth;c.height=player.videoHeight;
                c.getContext('2d').drawImage(player,0,0);
                await rpc('frame',{png:c.toDataURL().split(',')[1]});notice('已复制当前帧')
            }catch(e){notice(e.message)}
        })
    }else{
        const c=document.createElement('canvas');c.width=1000;c.height=260;
        const ctx=c.getContext('2d'),wave=r.wave,w=c.width/wave.length;
        area.style.flexDirection='column';area.style.justifyContent='center';
        player.style.margin='0';area.prepend(c);c.style.cssText='width:100%;cursor:pointer';
        function paintWave(){
            ctx.clearRect(0,0,c.width,c.height);
            wave.forEach((v,i)=>{
                ctx.fillStyle=i/wave.length<player.currentTime/player.duration?'#e89150':'#548fde';
                ctx.fillRect(i*w,130-v,w*.8,v*2+1)
            })
        }
        c.onclick=e=>player.currentTime=e.offsetX/c.clientWidth*player.duration;
        player.ontimeupdate=paintWave;paintWave()
    }
}
function geometry(area,cap,r){
    const c=document.createElement('canvas');
    c.style.cssText='width:var(--magnify);height:var(--magnify);flex:none;margin:auto;touch-action:none;cursor:grab';
    area.append(c);
    const ctx=c.getContext('2d'),mesh=!!r.faces;
    let a=0,b=0,z=1,dx=0,dy=0;
    const points=[],low=[Infinity,Infinity,Infinity],hi=low.map(x=>-x);
    function add(p){
        points.push(p);
        p.forEach((v,i)=>{low[i]=Math.min(low[i],v);hi[i]=Math.max(hi[i],v)})
    }
    if(mesh)for(let i=0;i<r.vertices.length;i+=3)add(r.vertices.slice(i,i+3));
    else for(const [x,y,u,v] of r.lines){add([x,y,0]);add([u,v,0])}
    const mid=low.map((x,i)=>(x+hi[i])/2),size=Math.max(1e-10,...hi.map((v,i)=>v-low[i]));
    function draw(){
        const W=c.width=Math.max(1,Math.min(3000,c.clientWidth*2)),H=c.height=Math.max(1,Math.min(3000,c.clientHeight*2));
        const s=.82*z*Math.min(W,H)/size,ca=Math.cos(a),sa=Math.sin(a),cb=Math.cos(b),sb=Math.sin(b);
        function project([X,Y,Z]){
            const x=X-mid[0],y=Y-mid[1],d=Z-mid[2],k=d*ca-x*sa;
            return [W/2+dx+s*(ca*x+sa*d),H/2+dy+s*(mesh?sb*k-cb*y:y),k*cb+y*sb]
        }
        const p=points.map(project);
        if(mesh){
            const tris=[];
            for(let i=0;i<r.faces.length;i+=3){
                const u=p[r.faces[i]],v=p[r.faces[i+1]],w=p[r.faces[i+2]];
                tris.push([u[2]+v[2]+w[2],u,v,w])
            }
            tris.sort((u,v)=>u[0]-v[0]);
            for(const [,u,v,w] of tris){
                const x=v[0]-u[0],y=v[1]-u[1],d=(v[2]-u[2])*s,h=w[0]-u[0],j=w[1]-u[1],k=(w[2]-u[2])*s;
                const nx=y*k-d*j,ny=d*h-x*k,nz=x*j-y*h;
                const light=Math.abs((.3*nx-.6*ny+.7*nz)/(Math.hypot(nx,ny,nz)||1));
                ctx.fillStyle='hsl(210 48% '+(32+48*light)+'%)';
                ctx.beginPath();ctx.moveTo(u[0],u[1]);ctx.lineTo(v[0],v[1]);ctx.lineTo(w[0],w[1]);ctx.closePath();ctx.fill()
            }
        }else{
            ctx.strokeStyle=ctx.fillStyle='#518acb';ctx.lineWidth=2;ctx.beginPath();
            for(let i=0;i<p.length;i+=2){ctx.moveTo(...p[i]);ctx.lineTo(...p[i+1])}
            ctx.stroke();
            for(const l of r.labels){ctx.font=Math.max(8,l.h*s)+'px sans-serif';const [x,y]=project([l.x,l.y,0]);ctx.fillText(l.value,x,y)}
        }
        c.dataset.drawn=points.length
    }
    c.onpointerdown=e=>c.setPointerCapture(e.pointerId);
    c.onpointermove=e=>{
        if(!c.hasPointerCapture(e.pointerId))return;
        if(mesh){a+=e.movementX*.012;b+=e.movementY*.012}
        else{dx+=e.movementX*2;dy+=e.movementY*2}
        draw()
    };
    c.onwheel=e=>{e.preventDefault();z=clamp(z*Math.exp(-e.deltaY*.001),.1,30);draw()};
    tool(cap,'复位',()=>{a=b=dx=dy=0;z=1;draw()});
    cap.append(mesh?'拖动旋转 · 滚轮缩放':'拖动平移 · 滚轮缩放');
    const observer=new ResizeObserver(draw);observer.observe(c);area.dispose=()=>observer.disconnect();draw()
}
