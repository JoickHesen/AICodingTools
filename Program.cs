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
        string suffix=test?".Verify":".User";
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
            using var window=new MainWindow(test);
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
}

internal sealed partial class MainWindow:Form {
    readonly WebView2 web=new();
    readonly Inbox inbox=new();
    readonly Workspace ws;
    readonly bool test;
    readonly string data;
    internal int ExitCode {get;private set;}
    CancellationTokenSource? pendingList;
    bool copying,loaded;
    static string LocalData() {
        var release=Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        if(release?.Name.Equals("Releases",StringComparison.OrdinalIgnoreCase)==true&&release.Parent!=null)
            return Path.Combine(release.Parent.FullName,"Data");
        return Path.Combine(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),"Data");
    }
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
    internal MainWindow(bool isTest){
        test=isTest;
        data=test?PrepareTest():LocalData();
        ws=new Workspace(data,test?TestRoots:null);
        Text="Nexus Studio";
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
        FormClosing+=(_,e)=>{
            if(copying&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;MessageBox.Show(this,"请等文件复制完成后再关闭。","Nexus Studio");}
            else pendingList?.Cancel();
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
    async Task StartAsync(){
        try{
            int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
            var options=new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-component-update --disk-cache-size=33554432");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"WebView"),options);
            await web.EnsureCoreWebView2Async(env);
            var view=web.CoreWebView2;
            view.Settings.AreDefaultContextMenusEnabled=false;
            view.Settings.AreDevToolsEnabled=false;
            view.Settings.AreHostObjectsAllowed=false;
            view.Settings.IsPasswordAutosaveEnabled=false;
            view.Settings.IsGeneralAutofillEnabled=false;
            view.Settings.IsStatusBarEnabled=false;
            web.AllowExternalDrop=false;
            view.NavigationStarting+=(_,e)=>{if(e.Uri!="about:blank"&&!e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
            view.NewWindowRequested+=(_,e)=>e.Handled=true;
            view.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            view.DownloadStarting+=(_,e)=>e.Cancel=true;
            view.WebMessageReceived+=OnMessage;
            view.NavigationCompleted+=async (_,e)=>{
                if(loaded)return;
                loaded=true;
                if(test)await Verify();
            };
            view.NavigateToString(Resource("Workspace")
                .Replace("/* SCENE_STYLE */",Resource("SceneTools","css"))
                .Replace("/* SCENE_LOGIC */",Resource("SceneTools","js"))
                .Replace("/* APP_LOGIC */",Resource("Workspace","js")));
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
            var result=await Dispatch(a.S("cmd"),a.GetProperty("args"));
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
    static bool CanOpenFile(string p)=>Path.GetExtension(p).ToLowerInvariant() switch{
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".pdf" or ".txt" or ".md" or
        ".docx" or ".xlsx" or ".pptx" or ".csv" or ".mp4" or ".mov" or ".avi" or ".mkv" or ".wmv" or ".wav" or ".mp3" or
        ".cpp" or ".h" or ".cs" or ".json" or ".ini" => true, _=>false
    };
    async Task<object?> Dispatch(string cmd,JsonElement a){
        var path=a.S("path");
        if(test&&(cmd is "open" or "explorer" or "copyPath" or "addRoot" or "import" or "chat" or "dataDir"))throw new InvalidOperationException("自测不操作外部应用");
        switch(cmd){
            case "titlebar":{
                int dark=a.B("dark")?1:0;
                DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
                return true;
            }
            case "init":return new{snapshot=ws.Snapshot(),test};
            case "demo":return Resource(a.S("page")=="light"?"Lighting":"Graph");
            case "tree":return await Task.Run(()=>ws.List(path,"",false,true,CancellationToken.None));
            case "list":{
                pendingList?.Cancel();
                using var task=new CancellationTokenSource();pendingList=task;
                try{
                    var dir=await Task.Run(()=>ws.List(path,a.S("q").Trim(),a.B("deep"),false,task.Token));
                    if(!task.IsCancellationRequested)ws.Visit(dir.Path);
                    return dir;
                }finally{if(pendingList==task)pendingList=null;}
            }
            case "addRoot":{
                using var picker=new FolderBrowserDialog{Description="添加常用工作目录",UseDescriptionForTitle=true,ShowNewFolderButton=true};
                if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                ws.AddRoot(picker.SelectedPath);
                return new{path=picker.SelectedPath,snapshot=ws.Snapshot()};
            }
            case "removeRoot":ws.RemoveRoot(path);break;
            case "classify":return Directory.Exists(ws.Check(path)); case "pin":ws.Pin(path);break;
            case "newDir":return ws.NewDirectory(path,a.S("name"));
            case "rename":return ws.Rename(path,a.S("name"));
            case "import":{
                if(copying)throw new IOException("已有文件复制任务");
                var dest=ws.Check(path,true);
                using var picker=new OpenFileDialog{Title="选择要复制到 "+dest+" 的文件",CheckFileExists=true,Multiselect=true,RestoreDirectory=true,DereferenceLinks=false};
                if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                var files=picker.FileNames;
                if(MessageBox.Show(this,"将 "+files.Length+" 个文件复制到\n"+dest+"\n\n原件不动，重名文件自动编号。","确认添加文件",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return null;
                copying=true;
                try{return await Task.Run(()=>ws.Import(dest,files));}finally{copying=false;}
            }
            case "copyPath":Clipboard.SetText(ws.Check(path));return true;
            case "dataDir":Explorer(data,false);return true;
            case "open":
            case "explorer":{
                var p=ws.Check(path);
                var folder=Directory.Exists(p);
                bool reveal=!folder&&(!CanOpenFile(p)||cmd=="explorer");
                if(folder||reveal)Explorer(p,reveal);
                else Process.Start(new ProcessStartInfo(p){UseShellExecute=true,Verb="open"})?.Dispose();
                ws.Remember(p);
                return new{snapshot=ws.Snapshot(),reveal};
            }
            case "todo":ws.SaveTodo(a);break;
            case "deleteTodo":ws.DeleteTodo(a.S("id"));break;
            case "seen":ws.MarkSeen(a.S("id"),a.B("read"));break;
            case "sync":return await inbox.Refresh(ws.State.Bot);
            case "bots":return await inbox.Bots();
            case "settings":ws.Settings(a);break;
            case "chat":await inbox.ShowChat(a.S("id"),ws.State.Bot);return true;
            default:throw new ArgumentException("未知操作");
        }
        return ws.Snapshot();
    }
}