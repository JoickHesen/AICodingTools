"""One read-only preview request per isolated interpreter."""
import base64, csv, io, json, math, os, struct, subprocess, sys, zipfile
from pathlib import Path

lib = Path(os.environ.get("NEXUS_PREVIEW_LIB", r"F:\ArcStudio\Cache\Preview"))
sys.path.insert(0, str(lib))
path = Path(sys.argv[1])
ext = path.suffix.lower()
index = int(sys.argv[2])
query = sys.argv[3].casefold()


def encode(data):
    return base64.b64encode(data).decode("ascii")


def png(image):
    stream = io.BytesIO()
    image.save(stream, format="PNG")
    return "data:image/png;base64," + encode(stream.getvalue())


def locate(count, text):
    if not query:
        return index
    for i in range(count):
        page = (index + i) % count
        if query in text(page).casefold():
            return page
    raise ValueError("未找到匹配文字")


def word():
    import comtypes.client as client
    app = client.CreateObject("Word.Application", dynamic=True)
    try:
        app.AutomationSecurity = 3
        app.DisplayAlerts = 0
        win = app.ProtectedViewWindows.Open(str(path), "", False, False)
        try:
            doc = win.Document
            pages = doc.ActiveWindow.Panes(1).Pages
            count = pages.Count
            def text(i):
                start = doc.GoTo(1, 1, i+1).Start
                end = doc.GoTo(1, 1, i+2).Start if i+1 < count else doc.Content.End
                return doc.Range(start, end).Text or ""
            i = locate(count, text)
            # Flush the requested page before Protected View shutdown.
            for page in [i, *range(i+1, min(count, i+5)), *range(i-1, max(-1,i-3), -1)]:
                print(json.dumps(dict(emf=encode(bytes(pages(page+1).EnhMetaFileBits)),
                                      pages=count, index=page)), flush=True)
                if page == i and count > 1 and "--defer" in sys.argv[4:]:
                    # Defer neighbouring pages until the host has rasterized the first.
                    if not sys.stdin.readline():
                        break
        finally:
            win.Close()
    finally:
        app.Quit(0)


def slides():
    java = lib / "jdk4py/java-runtime/bin/java.exe"
    cp = os.pathsep.join([str(lib/"poi"), str(lib/"poi/*")])
    proc = subprocess.run([java, "-Xmx384m", "-Djava.awt.headless=true", "-cp", cp,
                           "Slides", path, str(index), query], capture_output=True)
    if proc.returncode:
        raise ValueError("未找到匹配文字" if b"No matching slide" in proc.stderr else "幻灯片解析失败")
    count, i = map(int, Path("pages").read_text().split())
    return dict(image="data:image/png;base64,"+encode(Path("slide.png").read_bytes()), pages=count, index=i)


def sheets():
    if ext == ".csv":
        data = path.read_bytes()
        try:
            text = data.decode("utf-16" if data.startswith((b"\xff\xfe", b"\xfe\xff")) else "utf-8-sig")
        except UnicodeDecodeError:
            text = data.decode("gb18030")
        names = ["CSV"]
        rows = csv.reader(io.StringIO(text))
    elif ext == ".xls":
        import xlrd
        book = xlrd.open_workbook(str(path), on_demand=True)
        names = book.sheet_names()
        sheet = book.sheet_by_index(index)
        rows = (sheet.row_values(i) for i in range(sheet.nrows))
    else:
        import openpyxl
        book = openpyxl.load_workbook(path, data_only=True, read_only=True, keep_links=False)
        names = [s.title for s in book.worksheets]
        rows = book.worksheets[index].values
    cells, clipped, total = [], False, 0
    for row in rows:
        if len(cells) >= 5000 or total > 1000000:
            clipped = True
            break
        values = [str(v) if v is not None else "" for v in row[:100]]
        clipped |= len(row)>100 or any(len(x)>2048 for x in values)
        cells.append([x[:2048] for x in values])
        total += sum(map(len,values))+len(values)*12
    return dict(sheets=names, cells=cells, dimensions="部分表格 · 已达显示上限" if clipped else f"{len(cells)} 行", clipped=clipped)


def model():
    import assimp_py as ai
    local = Path("mesh"+ext)
    if ext == ".obj":
        local.write_bytes(b"\n".join(line for line in path.read_bytes().splitlines()
                                     if line.split(None,1)[:1] in ([b"v"],[b"vn"],[b"vt"],[b"f"])))
    elif ext in (".glb", ".gltf"):
        raw = path.read_bytes()
        binary = ext == ".glb"
        length = struct.unpack_from("<I",raw,12)[0] if binary else 0
        doc = json.loads(raw[20:20+length] if binary else raw)
        for buf in doc.get("buffers", []):
            uri = buf.get("uri","")
            if uri and not uri.startswith("data:"):
                if not uri.lower().endswith(".bin") or any(c in uri for c in "/\\:%"):
                    raise ValueError("仅支持同目录普通 bin 文件")
                sibling = path.with_name(uri)
                if sibling.is_symlink() or sibling.resolve().parent != path.resolve().parent or sibling.stat().st_size>32000000:
                    raise ValueError("不安全的缓冲区")
                buf["uri"]="data:application/octet-stream;base64,"+encode(sibling.read_bytes())
        for key in ("images","textures","materials"):
            doc.pop(key,None)
        for mesh in doc["meshes"]:
            for part in mesh["primitives"]:
                part.pop("material",None)
        payload=json.dumps(doc).encode()
        if binary:
            payload+=b" "*(-len(payload)%4)
            tail=raw[20+length:]
            payload=struct.pack("<4sIII4s",b"glTF",2,20+len(payload)+len(tail),len(payload),b"JSON")+payload+tail
        local.write_bytes(payload)
    else:
        local.write_bytes(path.read_bytes())
    scene=ai.import_file(str(local),ai.Process_Triangulate|ai.Process_PreTransformVertices|ai.Process_SortByPType)
    vertices, faces=[],[]
    for mesh in scene.meshes:
        if len(mesh.indices)!=mesh.num_faces*3:
            continue
        if len(faces)+len(mesh.indices)>600000 or len(vertices)+len(mesh.vertices)>1200000:
            raise ValueError("超过 20 万三角面或 40 万顶点")
        offset=len(vertices)//3
        faces.extend(offset+i for i in mesh.indices)
        vertices.extend(mesh.vertices)
    if not faces:
        raise ValueError("未解析到三角面")
    return dict(vertices=vertices, faces=faces, dimensions=f"{len(faces)//3} 三角面 · 静态几何")


def media():
    exe=next((lib/"imageio_ffmpeg/binaries").glob("ffmpeg*.exe"))
    demux={".mp4":"mov",".mov":"mov",".webm":"matroska",".mkv":"matroska"}.get(ext,ext[1:])
    def run(source, fmt, args):
        return subprocess.run([exe,"-v","error","-nostdin","-threads","2","-protocol_whitelist","file",
                               "-f",fmt,"-i",source,*args],check=True,stdout=subprocess.PIPE).stdout
    video=ext in (".mp4",".mov",".webm",".mkv")
    result=dict(media=ext,video=video)
    source=path
    if ext in (".mov",".mkv",".aac"):
        source=Path("video.mp4" if video else "audio.m4a")
        try:
            run(path,demux,["-map","0:v:0","-map","0:a:0?","-c:v","copy","-c:a","aac",source] if video else ["-c:a","copy",source])
        except subprocess.CalledProcessError:
            raise ValueError("该编码无法无损换封装")
        demux="mov"
    if video:
        stamp=run(source,demux,["-map","0:v:0","-c","copy","-frames:v","120000","-f","framecrc","-"]).decode()
        times=[]
        for line in stamp.splitlines():
            if line.startswith("#tb"):
                a,b=map(int,line.split(":")[1].split("/"))
            elif line and line[0].isdigit():
                times.append(int(line.split(",")[2])*a/b)
        result["times"]=sorted(times)
    else:
        data=run(source,demux,["-t","7200","-vn","-ac","1","-ar","2000","-f","s8","-"])
        if len(data)>=14400000:
            raise ValueError("Waveform exceeds 2 hours")
        step=max(1,math.ceil(len(data)/800))
        result["wave"]=[max(abs(x) for x in memoryview(data)[i:i+step].cast("b")) for i in range(0,len(data),step)]
    return result


def illustrator():
    # Illustrator path subset only. Never run the PostScript prolog.
    from PIL import Image, ImageDraw
    lines=path.read_bytes().splitlines()
    if not any(b"Illustrator" in x for x in lines[:50]):
        raise ValueError("Expected Illustrator EPS")
    box=next(x for x in lines if x.startswith(b"%%BoundingBox:"))
    x,y,r,t=map(float,box.split()[1:5])
    scale=1800/max(r-x,t-y)
    canvas=Image.new("RGB",(max(1,int((r-x)*scale)),max(1,int((t-y)*scale))),"white")
    draw=ImageDraw.Draw(canvas)
    fill=stroke=(0,0,0)
    width=1
    points=[]
    drawn=0
    for line in lines:
        parts=line.split()
        if not parts or len(parts)>8: continue
        op=parts[-1]
        try: nums=[float(v) for v in parts[:-1]]
        except ValueError: continue
        if any(not math.isfinite(v) or abs(v)>1e6 for v in nums): continue
        if op in (b"k",b"K") and len(nums)==4:
            rgb=tuple(int(255*max(0,min(1,1-v-nums[3]))) for v in nums[:3])
            if op==b"k": fill=rgb
            else: stroke=rgb
        elif op==b"w" and len(nums)==1: width=max(1,min(100,int(nums[0]*scale)))
        elif op in (b"m",b"l",b"L") and len(nums)==2:
            if op==b"m": points=[]
            points.append(((nums[0]-x)*scale,(t-nums[1])*scale))
        elif op in (b"c",b"C") and len(nums)==6 and points:
            nodes=[points[-1]]+[((u-x)*scale,(t-v)*scale) for u,v in zip(nums[::2],nums[1::2])]
            for n in range(1,25):
                f=n/24
                points.append(tuple(sum(a*b for a,b in zip(axis,[(1-f)**3,3*f*(1-f)**2,3*f*f*(1-f),f**3])) for axis in zip(*nodes)))
        elif op in (b"f",b"F",b"s",b"S",b"b",b"B") and len(points)>1:
            if op.lower()!=b"s" and len(points)>2: draw.polygon(points,fill)
            if op.lower()!=b"f": draw.line(points+points[:int(op.islower())],stroke,width=width)
            drawn+=1
            points=[]
    if not drawn: raise ValueError("No supported Illustrator paths")
    return dict(image=png(canvas),dimensions=f"AI paths: {drawn}")


def read():
    if ext in (".docx",".pptx",".xlsx"):
        with zipfile.ZipFile(path) as z:
            if sum(i.file_size for i in z.infolist())>200000000:
                raise ValueError("解压后超过 200 MB")
    if ext in (".doc",".docx"):
        return word()
    if ext in (".ppt",".pptx"):
        return slides()
    if ext in (".xls",".xlsx",".csv"):
        return sheets()
    if ext in (".pdf",".ai"):
        if ext==".ai":
            with path.open("rb") as f:
                if f.read(4)==b"%!PS": return illustrator()
        import pypdfium2 as pdf
        with pdf.PdfDocument(str(path)) as doc:
            def text(i):
                page=doc[i]
                try: return page.get_textpage().get_text_bounded()
                finally: page.close()
            i=locate(len(doc),text)
            page=doc[i]
            return dict(index=i,pages=len(doc),image=png(page.render(scale=2200/max(page.get_size())).to_pil()))
    if ext in (".psd",".webp"):
        from PIL import Image
        with Image.open(path,formats=[ext[1:].upper()]) as img:
            if img.width*img.height>40000000:
                raise ValueError("超过 4000 万像素")
            size=f"{img.width} × {img.height}"
            img.thumbnail((2200,2200))
            return dict(image=png(img.convert("RGBA")),dimensions=size)
    if ext in (".fbx",".obj",".gltf",".glb"):
        return model()
    return media()


sys.stderr.reconfigure(encoding="utf-8")
result = read()
if result is not None:
    print(json.dumps(result,allow_nan=False))
