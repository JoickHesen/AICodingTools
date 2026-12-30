using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
namespace NexusStudio;

internal sealed partial class Workspace {
    public void Note(string path,string value){
        var p=Check(path);
        if(value.Length>4000)throw new IOException("备注最多 4000 字");
        Commit(x=>{if(value.Length==0)x.Notes.Remove(p);else x.Notes[p]=value;});
    }

    // Decode one bounded, non-interactive page or bitmap at a time.
    readonly SemaphoreSlim decoding=new(1);
    public async Task<object> Preview(string path,int page,bool thumb){
        await decoding.WaitAsync();
        try{
            var p=Check(path);
            var info=new FileInfo(p);
            var f=new Entry(info.Name,p,false,Kind(p),info.Length,new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds(),false);
            var ext=info.Extension.ToLowerInvariant();
            object Skip(string message)=>new {f,message};
            if(ext is ".txt" or ".md" or ".markdown" or ".csv" or ".log" or ".xml" or ".yaml" or ".yml" or ".sql" or ".tsx" or ".jsx" or ".c" or ".hpp" or ".rs" or ".go" or ".ps1" || f.Kind=="代码"){
                using var reader=new StreamReader(p,true);
                var buffer=new char[131073];
                int n=reader.ReadBlock(buffer);
                return new {f,text=new string(buffer,0,Math.Min(n,131072)),truncated=n>131072};
            }
            if(ext is ".mp4" or ".webm" or ".mov" or ".m4v" or ".mp3" or ".wav" or ".ogg" or ".m4a" or ".flac")
                return new {f,media=ext};
            if(ext is not (".pdf" or ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" or ".gif" or ".tif" or ".tiff"))
                return Skip("暂不支持此格式的内嵌预览");
            using var file=File.OpenRead(p);
            int maxMB=thumb?12:64;
            if(file.Length>maxMB*1024*1024)return Skip($"文件过大，已跳过解码（上限 {maxMB} MB）");
            using var input=file.AsRandomAccessStream();
            using var output=new InMemoryRandomAccessStream();
            uint pages=1,limit=thumb?336u:2200u;
            string dimensions="";
            if(ext==".pdf"){
                var pdf=await PdfDocument.LoadFromStreamAsync(input);
                pages=pdf.PageCount;
                using var sheet=pdf.GetPage((uint)page);
                var size=sheet.Size;
                if(!(size.Width>0&&size.Height>0))return Skip("无效页面");
                double scale=limit/Math.Max(size.Width,size.Height);
                await sheet.RenderToStreamAsync(output,new PdfPageRenderOptions{
                    DestinationWidth=(uint)Math.Max(1,size.Width*scale),DestinationHeight=(uint)Math.Max(1,size.Height*scale)});
            }else{
                var decoder=await BitmapDecoder.CreateAsync(input);
                uint w=decoder.PixelWidth,h=decoder.PixelHeight;
                // The JPEG decoder supports downscaling during decode. Keep tighter limits for other codecs.
                ulong maxPixels=decoder.DecoderInformation.CodecId==BitmapDecoder.JpegDecoderId
                    ?64000000UL:thumb?16000000UL:40000000UL;
                if((ulong)w*h>maxPixels)return Skip("像素过多，已停止解码");
                dimensions=$"{w} × {h}";
                double scale=Math.Min(1,(double)limit/Math.Max(w,h));
                using var bitmap=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,
                    new BitmapTransform{ScaledWidth=(uint)Math.Max(1,Math.Round(w*scale)),ScaledHeight=(uint)Math.Max(1,Math.Round(h*scale))},
                    ExifOrientationMode.RespectExifOrientation,ColorManagementMode.DoNotColorManage);
                var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,output);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync();
            }
            output.Seek(0);
            var data=new byte[output.Size];
            await output.AsStreamForRead().ReadExactlyAsync(data);
            return new {f,pages,dimensions,image="data:image/png;base64,"+Convert.ToBase64String(data)};
        }finally{decoding.Release();}
    }
}
