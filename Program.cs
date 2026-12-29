using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NexusStudio;

internal static class Program {
    [STAThread]
    static int Main(string[] args){
        bool test=args.Length==1&&args[0]=="--self-check";
        ApplicationConfiguration.Initialize();
        if(!test&&!TrialBuild&&Updater.Redirect())return 0;
        string suffix=test?".Verify":TrialBuild?".Trial":".User";
        // Keep the original instance keys so both versions cannot write the same workspace.
        using var mutex=new Mutex(false,@"Local\ArcStudio.Desktop.1"+suffix,out bool first);
        using var activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ArcStudio.Show.1"+suffix);
        if(!first){
            activate.Set();
            if(!test && Process.GetProcessesByName("ArcStudio").Length>0)
                MessageBox.Show("旧版工作台仍在运行。请先关闭旧窗口，再打开 Nexus Studio。","Nexus Studio",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return 0;
        }
        try{
            using var window=new MainWindow(test,args is ["--graph",var project]?project:null);
            var registration=ThreadPool.RegisterWaitForSingleObject(activate,(_,_)=>{
                if(window.IsHandleCreated&&!window.IsDisposed)window.BeginInvoke((Action)window.BringForward);
            },null,-1,false);
            Application.Run(window);
            registration.Unregister(null);
            return window.ExitCode;
        }catch(Exception ex){
            if(!test)MessageBox.Show(ex.Message,"Nexus Studio",MessageBoxButtons.OK,MessageBoxIcon.Error);
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }
    // A trial runs alongside the regular app and never opens its preferences or update store.
#if NEXUS_TRIAL
    internal static readonly bool TrialBuild=true;
#else
    internal static readonly bool TrialBuild=false;
#endif
}

internal sealed partial class MainWindow:Form {
    readonly WebView2 web=new();
    readonly Inbox inbox=new();
    readonly Workspace ws;
    readonly bool test;
    readonly string? samples=null;
    readonly string data;
    internal int ExitCode {get;private set;}
    CancellationTokenSource? pendingList,graphJob;
    UeGraph? analyzed;
    bool copying,loaded;
    readonly Updater updates=new();
    bool updateReady,confirmedExit;
    static string LocalData() {
        var release=Directory.GetParent(Path.TrimEndingDirectorySeparator(Updater.Home));
        if(release?.Name.Equals("Releases",StringComparison.OrdinalIgnoreCase)==true&&release.Parent!=null)
            return Path.Combine(release.Parent.FullName,"Data");
        return Path.Combine(Updater.Home,"Data");
    }
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
    readonly string? launchProject;
    string GraphHistory=>Path.Combine(data,"LastGraph.txt");
    string? LastProject(){
        if(test)return null;
        if(launchProject!=null)return launchProject;
        try{
            if(File.Exists(GraphHistory)&&new FileInfo(GraphHistory).Length<=32768)
                return File.ReadAllText(GraphHistory);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        return null;
    }
    internal MainWindow(bool isTest,string? project=null){
        launchProject=project;
        test=isTest;
        data=test?PrepareTest():LocalData();
        if(!test&&Program.TrialBuild){
            data=Path.Combine(AppContext.BaseDirectory,"TrialData");
            samples=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"试用文件")).FullName;
        }
        #if DEBUG
        if(!test && Environment.GetEnvironmentVariable("NEXUS_PREVIEW_SAMPLES") is string folder
            && Path.IsPathFullyQualified(folder) && !folder.StartsWith(@"\\") && Directory.Exists(folder)){
            samples=Path.GetFullPath(folder);
            data=Path.Combine(Directory.GetParent(samples)!.FullName,"DebugProfile");
        }
#endif
        ws=new Workspace(data,test?TestRoots:samples!=null?[samples]:null);
        Text=Program.TrialBuild?"Nexus Studio · 交互试用版":"Nexus Studio";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Color.FromArgb(17,20,29);
        StartPosition=FormStartPosition.CenterScreen;
        var avail=Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1440,900);
        Size=new Size(Math.Min(avail.Width,Math.Max(1150,(int)(avail.Width*.87))),
                     Math.Min(avail.Height,Math.Max(764,(int)(avail.Height*.91))));
        MinimumSize=new Size(Math.Min(975,avail.Width),Math.Min(640,avail.Height));
        if(test){ClientSize=new Size(1520,910);Opacity=0;ShowInTaskbar=false;}
        web.Dock=DockStyle.Fill;web.DefaultBackgroundColor=BackColor;
        Controls.Add(web);
        Shown+=async (_,_)=>await StartAsync();
        FormClosing+=async (_,e)=>{
            if(copying&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;MessageBox.Show(this,"请等文件复制完成后再关闭。","Nexus Studio");}
            else if(!test&&loaded&&!confirmedExit&&e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                try{
                    var unsafeExit=await web.CoreWebView2.ExecuteScriptAsync(
                        "!!(mdDrafts.size || sendingTo.size || [...drafts.values()].some(Boolean) || "+(updateReady?"true":"false")+" && (draft || sendingTo.size || [...drafts.values()].some(Boolean) || $('pop').style.display==='flex' || document.activeElement.matches('textarea,input,[contenteditable=true]')))");
                    if(unsafeExit!="false"&&MessageBox.Show(this,"可能有未保存的内容，仍要退出吗？","Nexus Studio",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                }catch{
                    if(MessageBox.Show(this,"无法确认保存状态，仍要关闭吗？","Nexus Studio",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                }
                if(!copying&&!IsDisposed){confirmedExit=true;Close();}
            }
            else {pendingList?.Cancel();graphJob?.Cancel();sizeJob?.Cancel();watch?.Dispose();StopReaders();}
        };
        FormClosed+=(_,e)=>{
            if(updateReady&&confirmedExit&&e.CloseReason==CloseReason.UserClosing&&updates.Staged is string id&&(!updates.Automatic||ws.State.InstallUpdates)){
                try{Updater.Plain(Updater.Store);Updater.Write(Updater.Store,"pending",id);}
                catch{MessageBox.Show("更新未能启用，当前版本保持不变。","Nexus Studio");}
            }
        };
    }
    internal void BringForward() {
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Show();Activate();BringToFront();
    }
    static string Resource(string page,string ext="html"){
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("NexusStudio.UI."+page+"."+ext)??throw new IOException("界面资源缺失 "+page);
        using var r=new StreamReader(stream,Encoding.UTF8);
        return r.ReadToEnd();
    }
    static string GraphPage()=>Resource("Graph")
        .Replace("/* BLUEPRINT_STYLE */",Resource("Blueprint","css"))
        .Replace("/* BLUEPRINT_LOGIC */",Resource("Blueprint","js"));
    async Task StartAsync(){
        try{
            var options=new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-component-update --disk-cache-size=33554432");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"WebView"),options);
            await web.EnsureCoreWebView2Async(env);
            var view=web.CoreWebView2;
            view.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Auto;
            view.Settings.AreDefaultContextMenusEnabled=false;
            view.Settings.AreBrowserAcceleratorKeysEnabled=false;
            view.Settings.IsZoomControlEnabled=false;
            view.Settings.AreDevToolsEnabled=false;
            view.Settings.AreHostObjectsAllowed=false;
            view.Settings.IsPasswordAutosaveEnabled=false;
            view.Settings.IsGeneralAutofillEnabled=false;
            view.Settings.IsStatusBarEnabled=false;
            web.AllowExternalDrop=true;
            view.NavigationStarting+=(_,e)=>{if(e.Uri!="about:blank"&&!e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
            view.NewWindowRequested+=(_,e)=>e.Handled=true;
            view.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            view.DownloadStarting+=(_,e)=>e.Cancel=true;
            var previousState=WindowState;
            Rectangle previousBounds=Bounds;
            view.ContainsFullScreenElementChanged+=(_,_)=>{
                if(view.ContainsFullScreenElement){
                    previousState=WindowState;
                    previousBounds=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
                    var screen=Screen.FromControl(this);
                    WindowState=FormWindowState.Normal;
                    FormBorderStyle=FormBorderStyle.None;
                    Bounds=screen.Bounds;
                }else{
                    FormBorderStyle=FormBorderStyle.Sizable;
                    Bounds=previousBounds;
                    WindowState=previousState;
                }
            };
            SetupMedia(view);
            view.WebMessageReceived+=OnMessage;
            view.NavigationCompleted+=async (_,e)=>{
                if(loaded)return;
                loaded=true;
                if(test)await Verify();
            };
            string Bundle(string ext,params string[] files)=>string.Join("\n",files.Select(name=>Resource(name,ext)));
            view.NavigateToString(Resource("Workspace")
                .Replace("/* SCENE_STYLE */",Resource("SceneTools","css"))
                .Replace("/* SCENE_LOGIC */",Resource("SceneTools","js"))
                .Replace("/* BOARD_STYLE */",Bundle("css","Board","Inbox","Explorer","WorkLinks","Drag","TodoMotion","Switches","Motion","Glass","ControlColors"))
                .Replace("/* APP_LOGIC */",Resource("Workspace","js")
                    .Replace("/* MOTION */",Bundle("js","Motion","Glass","ControlColors"))
                    .Replace("/* INBOX */",Bundle("js","Inbox","Collab"))
                    .Replace("/* BOARD */",Bundle("js","FileIcons","Formats","Board","Explorer","Keys","WorkLinks","Drag","TodoMotion"))));
        }catch(Exception ex){
            if(test)WriteResult("ERROR "+ex);
            else MessageBox.Show(this,ex.Message,"Nexus Studio 启动失败",MessageBoxButtons.OK,MessageBoxIcon.Error);
            ExitCode=1;Close();
        }
    }
    async void OnMessage(object? sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(e.Source!="about:blank")return;
        int id=0;
        try{
            using var doc=JsonDocument.Parse(e.WebMessageAsJson);
            var a=doc.RootElement;
            id=a.GetProperty("id").GetInt32();
            var cmd=a.S("cmd");
            var dropped=(cmd is "dropFiles" or "replyDrop" or "dropRoots")?e.AdditionalObjects.OfType<CoreWebView2File>().Select(f=>f.Path).ToArray():null;
            var result=await Dispatch(cmd,a.GetProperty("args"),dropped);
            Reply(new{id,ok=true,result});
        }catch(Exception ex){Reply(new{id,ok=false,error=ex is OperationCanceledException?"已切换目录":ex.Message});}
    }
    void Reply(object response){
        if(IsDisposed||web.IsDisposed||Disposing)return;
        try {web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(response,Json.Opt));}
        catch(InvalidOperationException){}
    }
    static void Explorer(string p,bool select){
        var start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
            UseShellExecute=false,Arguments=(select?"/select,":"")+"\""+p+"\""};
        Process.Start(start)?.Dispose();
    }
    // Share the same list with the file menu. Dispatch still validates the actual path.
    static readonly HashSet<string> OpenExtensions = new(StringComparer.OrdinalIgnoreCase){
        ".png",".jpg",".jpeg",".gif",".bmp",".webp",".tif",".pdf",".txt",".md",
        ".docx",".xlsx",".pptx",".csv",".mp4",".mov",".avi",".mkv",".wmv",".wav",".mp3",
        ".cpp",".h",".cs",".json",".ini"
    };
    static bool CanOpenFile(string p)=>OpenExtensions.Contains(Path.GetExtension(p));
    async Task<object?> Dispatch(string cmd,JsonElement a,string[]? dropped=null){
        var path=a.S("path");
        if(test&&(cmd is "replyPick" or "reference" or "open" or "explorer" or "copyFile" or "copyPath" or "addRoot" or "import" or "send" or "history" or "chat" or "dataDir"))throw new InvalidOperationException("自测不操作外部应用");
        switch(cmd){
            case "titlebar":{
                int dark=a.B("dark")?1:0;
                DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
                return true;
            }
            case "init":return new{snapshot=ws.Snapshot(),test,samples,trial=Program.TrialBuild&&!test,update=updates.Info,openExtensions=OpenExtensions,
                launchGraph=launchProject!=null,restoreGraph=LastProject()!=null};
            case "graphShown":{
                if(!test&&!Program.TrialBuild&&analyzed!=null&&analyzed.Id==a.S("index"))
                    Text=$"Nexus Studio · {analyzed.Name} · C++ {analyzed.Nodes.Count(n=>n.Type=="code")} 个文件";
                return true;
            }
            case "updateReady":
            case "checkUpdate":
            case "downloadUpdate":
                if(test||samples!=null)return false;
                if(cmd=="updateReady"){
                    if(updateReady)return false;
                    updateReady=true;
                    Updater.Confirm();
                    if(!ws.State.CheckUpdates)return true;
                }
                _=updates.Run(cmd=="downloadUpdate",cmd=="updateReady"&&ws.State.InstallUpdates,()=>Reply(new{update=updates.Info}));
                return true;
            case "demo":return a.S("page")=="light"?Resource("Lighting"):GraphPage();
            case "graphScan":{
                if(graphJob!=null)throw new IOException("工程分析正在进行");
                using var job=new CancellationTokenSource();
                graphJob=job;
                try{
                    string project;
                    if(a.B("refresh"))project=analyzed?.ProjectPath??throw new IOException("请先选择 UE 工程");
                    else if(test)project=Environment.GetEnvironmentVariable("NEXUS_GRAPH_PROJECT")??Path.Combine(TestRoots[0],"Graph.uproject");
                    else if(a.B("restore"))project=LastProject()??throw new IOException("请重新选择 UE 工程");
                    else{
                        await Task.Yield();
                        using var picker=new OpenFileDialog{Title="只读分析 UE 工程",Filter="Unreal Engine 工程 (*.uproject)|*.uproject",RestoreDirectory=true};
                        if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                        project=picker.FileName;
                    }
                    var progress=new Progress<string>(message=>{if(graphJob==job)Reply(new{graphProgress=message});});
                    var next=await Task.Run(()=>UeGraph.Scan(project,job.Token,progress),job.Token);
                    job.Token.ThrowIfCancellationRequested();
                    if(!test){
                        try{File.WriteAllText(GraphHistory,next.ProjectPath);}
                        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){next.Warnings.Add("无法保存上次打开的工程路径");}
                    }
                    return analyzed=next;
                }catch(OperationCanceledException){throw new IOException("已取消工程分析");}
                finally{graphJob=null;}
            }
            case "graphCancel":graphJob?.Cancel();return true;
            case "blueprint":
            case "graphVsCode":
            case "graphExcerpt":
            case "graphLocate":{
                var graph=analyzed;
                if(graph==null||graph.Id!=a.S("index")||!a.TryGetProperty("node",out var number)||!number.TryGetInt32(out int node))
                    throw new IOException("图谱节点已失效");
                if(cmd=="blueprint")return await Task.Run(()=>UeBlueprint.Read(graph,node));
                if(cmd=="graphVsCode"){
                    if(!a.TryGetProperty("line",out var position)||!position.TryGetInt32(out int requested))
                        throw new IOException("无效的源码行号");
                    var location=await Task.Run(()=>graph.CodeLocation(node,requested));
                    if(analyzed!=graph)throw new IOException("图谱已更新，请重新选择文件");
                    if(test)testCodeLocation=location;
                    else VsCode.Open(location);
                    return new{index=graph.Id,node,line=location.Line,column=location.Column};
                }
                if(cmd=="graphExcerpt"){
                    int line=a.GetProperty("line").GetInt32();
                    if(line!=1&&!graph.Links.Any(e=>(e.From==node&&e.Line==line)||(e.To==node&&e.DeclarationLine==line)))
                        throw new IOException("无对应的源码行号");
                    return await Task.Run(()=>graph.Excerpt(node,line));
                }
                if(test)throw new IOException("自测不操作外部应用");
                Explorer(graph.Locate(node),true);
                return true;
            }
            case "layout":ws.SaveLayout(a);return true;
            case "note":ws.Note(path,a.S("value"));break;
            case "remember":ws.Remember(ws.Check(path));break;
            case "frame":{
                if(test)break;
                var raw=a.S("png");
                if(raw.Length>32000000)throw new IOException("Frame too large");
                using var input=new MemoryStream(Convert.FromBase64String(raw));
                using var image=new Bitmap(input);
                Clipboard.SetImage(image);
                break;
            }
            case "readPane":return await ReadPane(a,path);
            case "wordExcerpt":{
                var source=ws.Check(path);
                return await Task.Run(()=>WordExcerpt(source));
            }
            case "stopPane":if(jobs.TryGetValue(a.S("slot"),out var paneJob))paneJob.Cancel();break;
            case "preview":return await Task.Run(()=>ws.Preview(path,int.TryParse(a.S("page"),out int n)?n:0,a.B("thumb")));
            case "stream":{
                var url=MediaOrigin+Guid.NewGuid().ToString("N");
                streams[url]=ws.Check(path);
                return url;
            }
            case "release":Release(a.S("url"));break;
            case "tree":return await Task.Run(()=>ws.List(path,"",false,false,CancellationToken.None));
            case "list":{
                pendingList?.Cancel();
                using var task=new CancellationTokenSource();pendingList=task;
                try{
                    var dir=await Task.Run(()=>ws.List(path,a.S("q").Trim(),a.B("deep"),false,task.Token));
                    if(!task.IsCancellationRequested){ws.Visit(dir.Path);WatchFolder(dir.Path,a.B("deep")&&a.S("q").Length>0);}
                    return dir;
                }finally{if(pendingList==task)pendingList=null;}
            }
            case "addRoot":
            case "dropRoots":
            case "rootPath":{
                string[] selected;
                if(cmd=="dropRoots")selected=dropped??[];
                else if(cmd=="rootPath")selected=[path];
                else{
                    await Task.Yield();
                    using var picker=new FolderBrowserDialog{Description="添加到工作目录（可多选）",UseDescriptionForTitle=true,Multiselect=true,ShowNewFolderButton=true};
                    if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                    selected=picker.SelectedPaths;
                }
                if(test&&selected.Any(p=>!Path.GetFullPath(p).StartsWith(Directory.GetParent(data)!.FullName+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("仅允许添加自测目录");
                var count=ws.State.Extra.Count;
                var added=ws.AddRoots(selected);
                return new{path=added[0],added=ws.State.Extra.Count-count,snapshot=ws.Snapshot()};
            }
            case "removeRoot":ws.RemoveRoot(path);break;
            case "classify":return Directory.Exists(ws.Check(path)); case "pin":ws.Pin(path);break;
            case "newDir":{
                if(copying)throw new IOException("请等待文件复制完成");
                var created=ws.NewDirectory(path,a.S("name"),a.S("suffix"));
                ws.RecordAdded([created],"新建");
                return created;
            }
            case "saveMarkdown":return ws.Markdown(path,a.S("text"),a.S("revision"));
            case "rename":
            case "move":
                if(copying)throw new IOException("请等待文件复制完成");
                return ws.EditPath(path,a.S(cmd=="move"?"dest":"name"),cmd=="move",a.S("group"));
            case "undoFiles":
                if(copying)throw new IOException("请等待文件复制完成");
                return ws.UndoFiles(a.GetProperty("drafts").Deserialize<string[]>()??[]);
            case "workTask":ws.SaveWorkTask(a);break;
            case "deleteWorkTask":ws.DeleteWorkTask(a.S("id"));break;
            case "workLinks":ws.EditWorkLinks(a);break;
            case "cancelSize":sizeJob?.Cancel();return true;
            case "folderDate":return new DateTimeOffset(Directory.GetLastWriteTimeUtc(ws.Check(path,true))).ToUnixTimeMilliseconds();
            case "folderSize":{
                sizeJob?.Cancel();
                using var job=new CancellationTokenSource();sizeJob=job;
                try{
                    var dir=ws.Check(path,true);
                    return await Task.Run(()=>Workspace.Measure(dir,job.Token));
                }finally{if(sizeJob==job)sizeJob=null;}
            }
            case "copyMany":{
                if(test)throw new IOException("自测不修改剪贴板");
                var list=new System.Collections.Specialized.StringCollection();
                foreach(var item in a.GetProperty("paths").EnumerateArray())list.Add(ws.RegularFile(item.GetString()!));
                Clipboard.SetFileDropList(list);
                return true;
            }
            case "copyFile":{
                var files=new System.Collections.Specialized.StringCollection{ws.RegularFile(path)};
                Clipboard.SetFileDropList(files);
                return true;
            }
            case "removalKey":
                return ws.RemovalKey(path,a.B("folder"));
            case "recycle":
            case "permanentDelete":{
                if(copying)throw new IOException("请等待文件复制完成");
                if(test&&!TestRoots.Any(root=>Path.GetFullPath(path).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("自测仅操作独立临时目录");
                if(cmd=="permanentDelete"&&!a.B("confirmed"))throw new IOException("需要确认永久删除");
                return ws.RemoveEntry(path,a.B("folder"),a.S("group"),cmd=="permanentDelete",a.S("key"));
            }
            case "dropFiles":
            case "pasteFiles":
            case "copyInto":
            case "import":{
                if(copying)throw new IOException("已有文件复制任务");
                var dest=ws.Check(path,true);
                string[] files;
                if(cmd=="pasteFiles"){
                    var clipboard=test?testClipboard:Clipboard.GetDataObject();
                    files=clipboard?.GetData(DataFormats.FileDrop) as string[]??[];
                }
                else if(cmd=="dropFiles")files=dropped??[];
                else if(cmd=="copyInto"){
                    var source=a.GetProperty("source");
                    files=source.ValueKind==JsonValueKind.Array
                        ?source.EnumerateArray().Select(item=>ws.RegularFile(item.GetString()!)).ToArray()
                        :[ws.RegularFile(a.S("source"))];
                }
                else{
                    using var picker=new OpenFileDialog{Title="选择要复制到 "+dest+" 的文件",CheckFileExists=true,Multiselect=true,RestoreDirectory=true,DereferenceLinks=false};
                    if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                    files=picker.FileNames;
                    if(MessageBox.Show(this,"将 "+files.Length+" 个文件复制到\n"+dest+"\n\n原件不动，重名文件自动编号。","确认添加文件",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return null;
                }
                if(files.Length==0)throw new IOException(cmd=="pasteFiles"?"剪贴板中没有可粘贴的文件":"请拖入本机普通文件");
                copying=true;
                try{
                    var result=await Task.Run(()=>ws.Import(dest,files));
                    ws.RecordAdded(result.Done.Select(name=>Path.Combine(dest,name)),"复制");
                    return result;
                }finally{copying=false;}
            }
            case "copyPath":Clipboard.SetText(ws.Check(path));return true;
            case "dataDir":Explorer(data,false);return true;
            case "reference":{
                if(!Uri.TryCreate(a.S("url"),UriKind.Absolute,out var uri)||uri.UserInfo!="")
                    throw new IOException("无效链接");
                if(uri.Scheme is "https" or "http"){
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true,Verb="open"})?.Dispose();
                    return true;
                }
                if(!uri.IsFile||uri.Host!=""||!System.Text.RegularExpressions.Regex.IsMatch(uri.LocalPath,@"^[a-zA-Z]:[\\/]")||uri.LocalPath.IndexOf(':',2)>=0)
                    throw new IOException("仅支持本机文件或网页链接");
                var local=Path.GetFullPath(uri.LocalPath);
                if(!Path.Exists(local))throw new IOException("本机路径不存在");
                Explorer(local,true);
                return true;
            }
            case "open":
            case "explorer":{
                var p=ws.Check(path);
                var folder=Directory.Exists(p);
                bool reveal=!folder&&(!CanOpenFile(p)||cmd=="explorer");
                if(folder||reveal)Explorer(p,reveal);
                else Process.Start(new ProcessStartInfo(p){UseShellExecute=true,Verb="open"})?.Dispose();
                if(!folder&&!reveal)ws.Remember(p);
                return new{snapshot=ws.Snapshot(),reveal};
            }
            case "todo":ws.SaveTodo(a);break;
            case "deleteTodo":ws.DeleteTodo(a.S("id"));break;
            case "organize":ws.Organize(a.S("key"),a.S("version"),a.S("action"));break;
            case "replyPick":{
                using var picker=new OpenFileDialog{Multiselect=true,Title="引用本机文件路径",DereferenceLinks=false,RestoreDirectory=true};
                return picker.ShowDialog(this)==DialogResult.OK?ReplyPaths(picker.FileNames):Array.Empty<string>();
            }
            case "replyDrop":return ReplyPaths(dropped??[]);
            case "replyImage":return SaveReplyImage(a.S("png"));
            case "delivery":return await Task.Run(()=>DeliveryPreview(a.S("url")));
            case "seen":ws.MarkSeen(a.TryGetProperty("ids",out var ids)?ids.Deserialize<string[]>()??[]:[a.S("id")],a.B("read"));break;
            case "sync":return await inbox.Refresh();
            case "bots":return await inbox.Bots();
            case "settings":ws.Settings(a);break;
            case "history":return await inbox.History(a.S("id"),a.S("sid"));
            case "send":return await inbox.Send(this,a.S("id"),a.S("sid"),a.S("text"),a.B("steer"));
            case "chat":await inbox.ShowChat(a.S("id"));return true;
            default:throw new ArgumentException("未知操作");
        }
        return ws.Snapshot();
    }
}
