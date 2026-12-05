using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal static class PortalImages
{
    internal const int Revision=3;
    private const int MaxBytes=8*1024*1024;
    internal static bool Allowed(string url){
        Uri uri;
        return !String.IsNullOrEmpty(url)&&url.Length<=1500&&Uri.TryCreate(url,UriKind.Absolute,out uri)&&
            uri.Fragment.Length==0&&PortalSdk.ResourceAllowed(url,"GET","Image")&&
            !url.Contains("%")&&!url.Contains("\\")&&!url.Contains("/../")&&!url.Contains("/./")&&
            new[]{".jpg",".jpeg",".png",".gif",".webp"}.Any(ext=>uri.AbsolutePath.EndsWith(ext,StringComparison.OrdinalIgnoreCase));
    }
    internal static string Source(string url){return Allowed(url)?url:null;}
    internal static PortalCatalog Snapshot(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("portal-snapshot.json")){
            if(stream==null||stream.Length>16*1024*1024)throw new IOException("Public portal snapshot unavailable.");
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true))){
                var c=PortalCatalog.Serializer().Deserialize<PortalCatalog>(reader.ReadToEnd());
                c.News=PortalCatalog.Articles(c.News);c.Servers=PortalCatalog.IncludeConfiguredServers(PortalCatalog.DirectoryEntries(c.Servers));
                c.NewsChecked=c.ServersChecked=0;c.ImageRevision=Revision;return c;
            }
        }
    }
    internal static bool Missing(PortalCatalog catalog){
        return catalog.News.Any(x=>x.Thumbnail==null)||catalog.Servers.Any(x=>x.Thumbnail==null);
    }
    internal static string Merge(string latest,string prior,string source,string priorSource){
        if(PortalCatalog.Thumbnail(latest)!=null)return latest;
        // Avoid keeping an old image if the site explicitly changed its image URL.
        if(!String.IsNullOrEmpty(source)&&!String.IsNullOrEmpty(priorSource)&&source!=priorSource)return null;
        return PortalCatalog.Thumbnail(prior);
    }
    private static string ConvertImage(byte[] data,int maxW,int maxH){
        if(data==null||data.Length<12||data.Length>MaxBytes)return null;
        bool jpg=data[0]==255&&data[1]==216;
        bool png=data.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10});
        bool gif=Encoding.ASCII.GetString(data,0,6)=="GIF87a"||Encoding.ASCII.GetString(data,0,6)=="GIF89a";
        bool webp=Encoding.ASCII.GetString(data,0,4)=="RIFF"&&Encoding.ASCII.GetString(data,8,4)=="WEBP";
        if(webp)return ConvertWebP(data,maxW,maxH);
        if(!jpg&&!png&&!gif)return null;
        using(var input=new MemoryStream(data))using(var img=Image.FromStream(input,false,true)){
            if(img.Width<1||img.Height<1||img.Width>4096||img.Height>4096||(long)img.Width*img.Height>16000000)return null;
            double scale=Math.Min(1,Math.Min((double)maxW/img.Width,(double)maxH/img.Height));
            using(var thumb=new Bitmap(Math.Max(1,(int)Math.Round(img.Width*scale)),Math.Max(1,(int)Math.Round(img.Height*scale)))){
                using(var g=Graphics.FromImage(thumb)){
                    g.Clear(Color.FromArgb(25,31,45));g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img,0,0,thumb.Width,thumb.Height);
                }
                var encoder=ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==ImageFormat.Jpeg.Guid);
                foreach(long quality in new long[]{90,75,60}){
                    using(var output=new MemoryStream())using(var options=new EncoderParameters(1)){
                        options.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,quality);
                        thumb.Save(output,encoder,options);
                        string result="data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
                        if(result.Length<=550000)return result;
                    }
                }
            }
        }
        return null;
    }
    private static string ConvertWebP(byte[] data,int maxW,int maxH){
        // Uses the installed Windows Imaging Component codec, never downloads a codec.
        try{
            using(var input=new MemoryStream(data,false)){
                var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(input,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                if(decoder.Frames.Count<1)return null;
                System.Windows.Media.Imaging.BitmapSource source=decoder.Frames[0];
                int w=source.PixelWidth,h=source.PixelHeight;
                if(w<1||h<1||w>4096||h>4096||(long)w*h>16000000)return null;
                double scale=Math.Min(1,Math.Min((double)maxW/w,(double)maxH/h));
                if(scale<1)source=new System.Windows.Media.Imaging.TransformedBitmap(source,new System.Windows.Media.ScaleTransform(scale,scale));
                source=new System.Windows.Media.Imaging.FormatConvertedBitmap(source,System.Windows.Media.PixelFormats.Bgr24,null,0);
                foreach(int quality in new[]{90,75,60}){
                    using(var output=new MemoryStream()){
                        var encoder=new System.Windows.Media.Imaging.JpegBitmapEncoder{QualityLevel=quality};
                        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));encoder.Save(output);
                        string result="data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
                        if(result.Length<=550000)return result;
                    }
                }
            }
        }catch(NotSupportedException){}catch(ArgumentException){}catch(IOException){}
        catch(System.Runtime.InteropServices.COMException){}catch(InvalidOperationException){}
        return null;
    }
    internal static string Fetch(string url,int width,int height,CancellationToken token,Action<string> log){
        if(!Allowed(url))return null;
        token.ThrowIfCancellationRequested();
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent=Vanilla.UserAgent;request.AllowAutoRedirect=false;request.Timeout=6500;request.ReadWriteTimeout=6500;
        using(token.Register(()=>request.Abort())){
            try{
                using(var response=(HttpWebResponse)request.GetResponse()){
                    if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>MaxBytes||
                       !(response.ContentType??"").StartsWith("image/",StringComparison.OrdinalIgnoreCase)){log("imagem: resposta nao permitida");return null;}
                    using(var stream=response.GetResponseStream())using(var output=new MemoryStream()){
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        byte[] buffer=new byte[16384];int n;
                        while((n=stream.Read(buffer,0,buffer.Length))>0){
                            token.ThrowIfCancellationRequested();
                            if(output.Length+n>MaxBytes||watch.ElapsedMilliseconds>10000)throw new IOException("Image limit");
                            output.Write(buffer,0,n);
                        }
                        var converted=ConvertImage(output.ToArray(),width,height);
                        log(converted==null?"imagem: formato nao suportado":"imagem: download direto validado");
                        return converted;
                    }
                }
            }catch(WebException ex){
                token.ThrowIfCancellationRequested();
                using(var response=ex.Response as HttpWebResponse)log(response==null?"imagem: "+ex.Status:"imagem: HTTP "+(int)response.StatusCode);
            }catch(ArgumentException){log("imagem: decodificacao invalida");}
            catch(OutOfMemoryException){log("imagem: decodificacao recusada");}
            catch(IOException){log("imagem: erro de leitura");}
            catch(System.Runtime.InteropServices.ExternalException){log("imagem: erro de conversao");}
        }
        return null;
    }
    internal static Task Recover(NetworkArticle[] news,NetworkServer[] servers,CancellationToken token,Action<string> log){
        return Task.Run(()=>{
            var jobs=new System.Collections.Generic.List<Action>();
            foreach(var item in news.Where(x=>x.Thumbnail==null&&Allowed(x.ImageUrl))){
                var a=item;jobs.Add(()=>a.Thumbnail=Fetch(a.ImageUrl,1280,720,token,log));
            }
            foreach(var item in servers.Where(x=>x.Thumbnail==null&&Allowed(x.ImageUrl))){
                var s=item;jobs.Add(()=>s.Thumbnail=Fetch(s.ImageUrl,768,768,token,log));
            }
            Parallel.ForEach(jobs,new ParallelOptions{MaxDegreeOfParallelism=3,CancellationToken=token},job=>job());
        },token);
    }
    internal static void Test(){
        var snapshot=Snapshot();
        if(snapshot.News.Length!=3||snapshot.Servers.Length<2||Missing(snapshot)||snapshot.NewsChecked!=0||snapshot.ServersChecked!=0)throw new IOException("Invalid bundled portal snapshot.");
        if(!Allowed("https://redenerds.com.br/assets/novidades/a.png")||Allowed("https://redenerds.com.br/assets/novidades/a.svg")||
            Allowed("https://evil.example/assets/novidades/a.png")||Allowed("http://redenerds.com.br/assets/novidades/a.png")||
            Allowed("https://redenerds.com.br/assets/novidades/a%2fb.png")||Allowed("https://redenerds.com.br/api/a.png"))throw new IOException("Image origin policy failed.");
        var thumb=snapshot.News[0].Thumbnail;
        if(Merge(null,thumb,null,null)!=thumb||Merge(null,thumb,"new","old")!=null)throw new IOException("Image cache merge failed.");
        using(var bitmap=new Bitmap(80,40))using(var stream=new MemoryStream()){
            bitmap.Save(stream,ImageFormat.Png);
            if(PortalCatalog.Thumbnail(ConvertImage(stream.ToArray(),40,20))==null)throw new IOException("Image conversion failed.");
        }
        if(ConvertImage(Encoding.UTF8.GetBytes("<html>403</html>"),40,20)!=null)throw new IOException("Nonimage accepted.");
    }
}
