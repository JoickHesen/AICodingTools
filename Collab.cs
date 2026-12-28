using System.Drawing.Imaging;
using System.Text;

namespace NexusStudio;

internal sealed partial class MainWindow {
    static string LocalFile(string path){
        if(path.Length<3||!char.IsAsciiLetter(path[0])||path[1]!=':'||!Path.IsPathFullyQualified(path)||path.IndexOf(':',2)>=0)
            throw new IOException("仅支持本机文件");
        var full=Path.GetFullPath(path);
        if(new DriveInfo(full[..3]).DriveType==DriveType.Network||!File.Exists(full))
            throw new IOException("文件不存在或不在本机");
        for(string? p=full;p!=null;p=Path.GetDirectoryName(p))
            if(File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))throw new IOException("不支持链接文件");
        return full;
    }
    static string[] ReplyPaths(string[] files){
        if(files.Length is 0 or >12)throw new IOException("每次请选择 1 至 12 个本机文件");
        return files.Select(LocalFile).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    string SaveReplyImage(string png){
        if(png.Length>16*1024*1024)throw new IOException("截图超过 12 MB");
        using var stream=new MemoryStream(Convert.FromBase64String(png));
        using var image=Image.FromStream(stream);
        if(image.RawFormat.Guid!=ImageFormat.Png.Guid||(long)image.Width*image.Height>32000000)
            throw new IOException("需要不超过 3200 万像素的 PNG 截图");
        var dir=test?Path.Combine(data,"Attachments"):@"F:\ArcStudio\Documents\Attachments";
        Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,$"Screenshot-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.png");
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
        image.Save(output,ImageFormat.Png);
        return path;
    }
    static object DeliveryPreview(string url){
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||!uri.IsFile||uri.Host!="")throw new IOException("请选择本机文件");
        var path=LocalFile(uri.LocalPath);
        var size=new FileInfo(path).Length;
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp"){
            if(size>24*1024*1024)throw new IOException("图片过大，请在资源管理器中查看");
            using var src=Image.FromFile(path);
            if((long)src.Width*src.Height>40000000)throw new IOException("图片尺寸过大");
            double ratio=Math.Min(1,1800d/Math.Max(src.Width,src.Height));
            using var reduced=new Bitmap(src,Math.Max(1,(int)(src.Width*ratio)),Math.Max(1,(int)(src.Height*ratio)));
            using var buffer=new MemoryStream();
            reduced.Save(buffer,ImageFormat.Png);
            return new{image="data:image/png;base64,"+Convert.ToBase64String(buffer.ToArray()),size};
        }
        if(ext is ".md" or ".txt" or ".log" or ".json" or ".csv"){
            using var reader=new StreamReader(path,Encoding.UTF8,true);
            var chars=new char[64001];
            var count=reader.ReadBlock(chars,0,chars.Length);
            return new{text=new string(chars,0,Math.Min(count,64000)),limited=count>64000,markdown=ext==".md",size};
        }
        return new{size};
    }
}
