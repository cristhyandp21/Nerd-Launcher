using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

internal static class SkinService
{
    internal sealed class ProfileSkin { internal byte[] Png; internal bool Slim; }
    internal static Bitmap Decode(byte[] bytes)
    {
        if(bytes==null||bytes.Length<24||bytes.Length>131072||bytes[0]!=137||bytes[1]!=80||bytes[2]!=78||bytes[3]!=71||
           bytes[16]!=0||bytes[17]!=0||bytes[18]!=0||bytes[19]!=64||bytes[20]!=0||bytes[21]!=0||bytes[22]!=0||(bytes[23]!=32&&bytes[23]!=64))
            throw new IOException("Selecione uma skin PNG de 64×64 ou 64×32 pixels.");
        using(var stream=new MemoryStream(bytes))
        using(var img=Image.FromStream(stream,false,true)){
            if(img.RawFormat.Guid!=ImageFormat.Png.Guid||img.Width!=64||(img.Height!=64&&img.Height!=32))throw new IOException("Skin PNG inválida.");
            return new Bitmap(img);
        }
    }
    internal static byte[] ReadFile(string file)
    {
        if(new FileInfo(file).Length>131072)throw new IOException("Skin maior que 128 KiB.");
        var bytes=File.ReadAllBytes(file);using(var image=Decode(bytes)){}return bytes;
    }
    private static byte[] Request(MicrosoftSession session,string method,string route,byte[] body=null,string contentType=null)
    {
        if(session==null||string.IsNullOrEmpty(session.AccessToken))throw new IOException("Entre na conta Microsoft.");
        var request=(HttpWebRequest)WebRequest.Create("https://api.minecraftservices.com/minecraft/profile"+route);
        request.Method=method;request.AllowAutoRedirect=false;request.Timeout=20000;request.ReadWriteTimeout=20000;
        request.Headers[HttpRequestHeader.Authorization]="Bearer "+session.AccessToken;request.Accept="application/json";
        if(body!=null){request.ContentType=contentType;request.ContentLength=body.Length;using(var output=request.GetRequestStream())output.Write(body,0,body.Length);}
        try{
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var input=response.GetResponseStream())
            using(var output=new MemoryStream()){
                if((int)response.StatusCode<200||(int)response.StatusCode>=300)throw new IOException("Resposta inesperada do Minecraft.");
                if(input==null)return new byte[0];
                byte[] buffer=new byte[4096];int n;
                while((n=input.Read(buffer,0,buffer.Length))>0){if(output.Length+n>262144)throw new IOException("Resposta de perfil inválida.");output.Write(buffer,0,n);}
                return output.ToArray();
            }
        }catch(WebException ex){
            var response=ex.Response as HttpWebResponse;
            if(response==null)throw new IOException("Não foi possível acessar os serviços Minecraft.");
            using(response){int status=(int)response.StatusCode;throw new IOException(status==401||status==403?"Sessão não autorizada. Entre novamente na conta Microsoft.":"Minecraft recusou a operação (HTTP "+status+").");}
        }
    }
    internal static ProfileSkin Current(MicrosoftSession session)
    {
        var profile=Vanilla.Json(Request(session,"GET",""));
        if(!string.Equals(Vanilla.Field(profile,"id"),session.Id,StringComparison.OrdinalIgnoreCase))throw new IOException("Perfil Minecraft diferente da conta selecionada.");
        object skins;
        if(!profile.TryGetValue("skins",out skins))return null;
        foreach(var item in (IEnumerable)skins){
            var data=Vanilla.Object(item);
            if(Vanilla.Field(data,"state")!="ACTIVE")continue;
            var url=Vanilla.Field(data,"url");Uri uri;
            if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Host!="textures.minecraft.net"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
               !Regex.IsMatch(uri.AbsolutePath,@"\A/texture/[0-9a-fA-F]{32,128}\z")||uri.Query.Length!=0||uri.Fragment.Length!=0)
                throw new IOException("Endereço de skin inválido.");
            var bytes=Vanilla.Fetch("https://textures.minecraft.net"+uri.AbsolutePath,new[]{"textures.minecraft.net"},131072);
            using(var image=Decode(bytes)){}
            return new ProfileSkin{Png=bytes,Slim=string.Equals(Vanilla.Field(data,"variant"),"SLIM",StringComparison.OrdinalIgnoreCase)};
        }
        return null;
    }
    internal static byte[] Multipart(byte[] png,bool slim,string boundary)
    {
        using(var image=Decode(png)){if(slim&&image.Height==32)throw new IOException("O modelo Alex requer uma skin 64×64.");}
        using(var stream=new MemoryStream()){
            var head=Encoding.ASCII.GetBytes("--"+boundary+"\r\nContent-Disposition: form-data; name=\"variant\"\r\n\r\n"+(slim?"slim":"classic")+"\r\n--"+boundary+"\r\nContent-Disposition: form-data; name=\"file\"; filename=\"skin.png\"\r\nContent-Type: image/png\r\n\r\n");
            var tail=Encoding.ASCII.GetBytes("\r\n--"+boundary+"--\r\n");stream.Write(head,0,head.Length);stream.Write(png,0,png.Length);stream.Write(tail,0,tail.Length);return stream.ToArray();
        }
    }
    internal static void Apply(MicrosoftSession session,byte[] png,bool slim)
    {
        string boundary="NerdSkin"+Guid.NewGuid().ToString("N");
        Request(session,"POST","/skins",Multipart(png,slim,boundary),"multipart/form-data; boundary="+boundary);
    }
    internal static void Reset(MicrosoftSession session){Request(session,"DELETE","/skins/active");}
}
