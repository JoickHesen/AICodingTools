using System.Diagnostics;
using Microsoft.Win32;

namespace NexusStudio;

internal static class VsCode {
    // Resolve the installed editor, never an executable or command supplied by the graph.
    static IEnumerable<string?> Candidates(){
        const string app=@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Code.exe";
        foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}){
            string? exe=null;
            try{
                using var key=hive.OpenSubKey(app);
                exe=(key?.GetValue(null) as string)?.Trim('"');
            }catch(Exception e)when(e is UnauthorizedAccessException or IOException or System.Security.SecurityException){}
            yield return exe;
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Microsoft VS Code","Code.exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Microsoft VS Code","Code.exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Microsoft VS Code","Code.exe");
        foreach(string entry in (Environment.GetEnvironmentVariable("PATH")??"").Split(';',StringSplitOptions.RemoveEmptyEntries)){
            var bin=entry.Trim().Trim('"');
            if(!Path.IsPathFullyQualified(bin)||bin.StartsWith(@"\\")||!File.Exists(Path.Combine(bin,"code.cmd")))continue;
            yield return Path.Combine(bin,"..","Code.exe");
        }
    }

    internal static string Installed(){
        foreach(var path in Candidates()){
            if(path!=null&&Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
               Path.GetFileName(path).Equals("Code.exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))
                return Path.GetFullPath(path);
        }
        throw new IOException("没有找到 Visual Studio Code。请安装 VS Code 或把它的 bin 目录加入 PATH，然后重启 Nexus Studio。");
    }

    internal static ProcessStartInfo StartInfo(string editor,(string Folder,string File,int Line,int Column) location){
        var info=new ProcessStartInfo(editor){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(editor)!};
        info.Environment.Remove("ELECTRON_RUN_AS_NODE");
        // A single request lets VS Code associate the file with its project window.
        // Do not force --reuse-window: it may replace an unrelated open workspace.
        info.ArgumentList.Add(location.Folder);
        info.ArgumentList.Add("--goto");
        info.ArgumentList.Add($"{location.File}:{location.Line}:{location.Column}");
        return info;
    }

    internal static void Open((string Folder,string File,int Line,int Column) location){
        var info=StartInfo(Installed(),location);
        try{
            using var process=Process.Start(info)??throw new IOException("无法启动 VS Code");
        }catch(System.ComponentModel.Win32Exception ex){
            throw new IOException("无法启动 VS Code，请检查安装。"+ex.Message,ex);
        }
    }
}
