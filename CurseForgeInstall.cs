using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class Vanilla
{
    private static System.Net.HttpWebResponse RequestCfDownload(string url){
        for(int n=0;n<4;n++){
            Uri uri;
            if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||!new[]{"edge.forgecdn.net","mediafilez.forgecdn.net"}.Contains(uri.Host)||!uri.AbsolutePath.StartsWith("/files/",StringComparison.Ordinal))throw new IOException("CDN nao autorizado.");
            var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(uri);req.AllowAutoRedirect=false;req.UserAgent=UserAgent;req.Timeout=15000;req.ReadWriteTimeout=20000;
            var res=(System.Net.HttpWebResponse)req.GetResponse();
            if(res.StatusCode==System.Net.HttpStatusCode.OK)return res;
            int code=(int)res.StatusCode;string location=res.Headers["Location"];res.Dispose();
            Uri next;if(!new[]{301,302,303,307,308}.Contains(code)||!Uri.TryCreate(uri,location,out next)||!string.Equals(Uri.UnescapeDataString(next.AbsolutePath),Uri.UnescapeDataString(uri.AbsolutePath),StringComparison.Ordinal))throw new IOException("Redirecionamento CDN invalido.");url=next.AbsoluteUri;
        }
        throw new IOException("Limite de redirecionamentos.");
    }
    private static string CfValue(Dictionary<string,object> f,string k){return CurseForgeCatalog.Value(f,k);}
    private static string CfHash(Dictionary<string,object> f,int algorithm){
        return CurseForgeCatalog.Array(f,"hashes").Select(Object).Where(h=>CfValue(h,"algo")==algorithm.ToString()).Select(h=>CfValue(h,"value").ToLowerInvariant()).FirstOrDefault();
    }
    private static bool CfValid(string path,long size,string hash){
        if(!File.Exists(path)||new FileInfo(path).Length!=size)return false;
        RejectLinkedPath(path);
        using(var s=File.OpenRead(path))using(var h=SHA1.Create())return Hex(h.ComputeHash(s))==hash;
    }
    internal static bool CfCanInstall(Dictionary<string,object> f,Instance i,int category,bool requireCfDownload=true){
        if(i==null||!new[]{6,12,6552}.Contains(category)||(requireCfDownload&&!CurseForgeCatalog.DownloadAllowed(f)))return false;
        string name=CfValue(f,"fileName");
        if(category==6?!ModFilename(name):!VisualFilename(name))return false;
        if(!CurseForgeCatalog.Array(f,"gameVersions").OfType<string>().Contains(i.GameVersion))return false;
        if(category==6&&!CurseForgeCatalog.Array(f,"gameVersions").OfType<string>().Any(x=>string.Equals(x,i.Loader,StringComparison.OrdinalIgnoreCase)))return false;
        long size;return long.TryParse(CfValue(f,"fileLength"),out size)&&size>0&&size<=PackFileLimit&&Regex.IsMatch(CfHash(f,1)??"",@"\A[a-f0-9]{40}\z");
    }
    internal static void CfInstall(string root,Instance i,int category,Dictionary<string,object> f,Action<string> report,CancellationToken token,bool resolved=false){
        if(!CfCanInstall(f,i,category))throw new IOException("Arquivo indisponivel ou incompativel.");
        string project=CfValue(f,"modId"),id=CfValue(f,"id");
        if(!CurseForgeCatalog.Id(project)||!CurseForgeCatalog.Id(id))throw new IOException("Identificador invalido.");
        var meta=Object(CurseForgeCatalog.Read("mods/"+project)["data"]);
        if(CfValue(meta,"id")!=project||CfValue(meta,"classId")!=category.ToString()||CfValue(meta,"gameId")!="432"||!string.Equals(CfValue(meta,"allowModDistribution"),"True",StringComparison.OrdinalIgnoreCase))throw new IOException("Distribuicao automatica nao autorizada.");
        if(!resolved&&CurseForgeCatalog.Array(f,"dependencies").Select(Object).Any(d=>CfValue(d,"relationType")=="3"||CfValue(d,"relationType")=="5"))throw new IOException("Arquivo possui dependencias obrigatorias ou incompatibilidades. Resolucao automatica ainda indisponivel.");
        string kind=category==12?"resourcepack":"shader";
        string dir=category==6?Path.Combine(ModFolder(root,i),"mods"):VisualDirectory(root,i,kind);
        string name=CfValue(f,"fileName"),target=PackPath(dir,name),hash=CfHash(f,1);
        long size=Convert.ToInt64(f["fileLength"]);
        string cache=Path.Combine(root,"curseforge-cache",hash.Substring(0,2),hash);
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            if(File.Exists(target)||File.Exists(target+".disabled"))throw new IOException("Arquivo ja existente; nada sera sobrescrito.");
            Directory.CreateDirectory(Path.GetDirectoryName(cache));RejectLinkedPath(cache);
            if(!CfValid(cache,size,hash)){
                string temp=cache+"."+Guid.NewGuid().ToString("N")+".part";
                try{
                    report("Verificando cache local...");
                    using(var response=RequestCfDownload(CfValue(f,"downloadUrl")))
                    using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew))Copy(input,output,size,token);
                    if(!CfValid(temp,size,hash))throw new IOException("Falha na verificacao SHA-1 do CurseForge.");
                    token.ThrowIfCancellationRequested();Commit(temp,cache);
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
            string stage=Path.Combine(dir,".nerd-"+Guid.NewGuid().ToString("N")+".part");
            try{File.Copy(cache,stage,false);if(!CfValid(stage,size,hash))throw new IOException("Cache invalido.");token.ThrowIfCancellationRequested();File.Move(stage,target);}
            finally{if(File.Exists(stage))File.Delete(stage);}
            report("Arquivo instalado e verificado.");
        }
    }
}
