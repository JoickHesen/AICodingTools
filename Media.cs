using Microsoft.Web.WebView2.Core;
using System.Text.RegularExpressions;
namespace NexusStudio;

internal sealed partial class MainWindow {
    const string MediaOrigin="https://nexus-media.invalid/";
    readonly Dictionary<string,string> streams=[];
    void SetupMedia(CoreWebView2 view){
        view.AddWebResourceRequestedFilter(MediaOrigin+"*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        view.WebResourceRequested+=(_,e)=>{
            var req=e.Request;
            if(!req.Uri.StartsWith(MediaOrigin,StringComparison.Ordinal))return;
            try{
                if(!streams.TryGetValue(req.Uri,out var path)||req.Method!="GET")throw new IOException();
                var original=ws.Check(path);
                path=proxies.GetValueOrDefault(req.Uri,original);
                var type=Path.GetExtension(path).ToLowerInvariant() switch {
                    ".mp4" or ".m4v"=>"video/mp4",".webm"=>"video/webm",".mov"=>"video/quicktime",
                    ".mp3"=>"audio/mpeg",".wav"=>"audio/wav",".m4a"=>"audio/mp4",".ogg"=>"audio/ogg",
                    ".flac"=>"audio/flac",_=>throw new IOException()
                };
                using var file=File.OpenRead(path);
                var match=Regex.Match(req.Headers.GetHeader("Range"),@"^bytes=(\d+)-(\d*)$");
                long start=match.Success?long.Parse(match.Groups[1].Value):0;
                long end=Math.Min(file.Length-1,start+1024*1024-1);
                if(match.Groups[2].Length>0)end=Math.Min(end,long.Parse(match.Groups[2].Value));
                if(start<0||end<start)throw new IOException();
                file.Position=start;
                var bytes=new byte[end-start+1];
                file.ReadExactly(bytes);
                e.Response=view.Environment.CreateWebResourceResponse(new MemoryStream(bytes),206,"Partial Content",
                    $"Content-Type: {type}\r\nContent-Length: {bytes.Length}\r\nContent-Range: bytes {start}-{end}/{file.Length}\r\nAccept-Ranges: bytes\r\nAccess-Control-Allow-Origin: null\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
            }catch{e.Response=view.Environment.CreateWebResourceResponse(null,404,"Unavailable","");}
        };
    }
}