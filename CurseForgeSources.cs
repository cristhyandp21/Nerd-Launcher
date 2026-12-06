using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class Vanilla
{
    private sealed class CfSource {
        internal string Url, Sha512, Host, LocalPath, ResourceName;
    }
    private static CfSource CfModrinthSource(Dictionary<string,object> f){
        string hash=CfHash(f,1);long size=Convert.ToInt64(f["fileLength"]);
        if(!Regex.IsMatch(hash??"",@"\A[a-f0-9]{40}\z"))throw new IOException("SHA-1 invalido.");
        Dictionary<string,object> result;
        try{result=Json(Fetch("https://api.modrinth.com/v2/version_file/"+hash+"?algorithm=sha1",new[]{"api.modrinth.com"},2*1024*1024));}
        catch(WebException ex){using(var response=ex.Response as HttpWebResponse){if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)return null;}throw;}
        string project=CfValue(result,"project_id"),version=CfValue(result,"id");
        if(!ModId(project)||!ModId(version))throw new IOException("Versao Modrinth invalida.");
        foreach(var file in CurseForgeCatalog.Array(result,"files").Select(Object)){
            var hashes=Object(file["hashes"]);string url=CfValue(file,"url"),sha512=CfValue(hashes,"sha512").ToLowerInvariant();
            long length;
            if(CfValue(hashes,"sha1").ToLowerInvariant()!=hash||!long.TryParse(CfValue(file,"size"),out length)||length!=size||!Regex.IsMatch(sha512,@"\A[a-f0-9]{128}\z")||!PackUrl(url))continue;
            if(!new Uri(url).AbsolutePath.StartsWith("/data/"+project+"/versions/"+version+"/",StringComparison.Ordinal))continue;
            return new CfSource{Url=url,Sha512=sha512,Host="cdn.modrinth.com"};
        }
        return null;
    }
    private static bool CfStrongValid(string path,long size,string sha1,string sha512){
        if(!CfValid(path,size,sha1))return false;
        if(string.IsNullOrEmpty(sha512))return true;
        using(var stream=File.OpenRead(path))using(var algorithm=SHA512.Create())return Hex(algorithm.ComputeHash(stream))==sha512;
    }
    // RN-hosted content requires a separately signed authorization manifest.
    private static CfSource CfRnSource(string root,Dictionary<string,object> f){
        string project=CfValue(f,"modId"),id=CfValue(f,"id"),sha1=CfHash(f,1);
        if(!CurseForgeCatalog.Id(project)||!CurseForgeCatalog.Id(id))throw new IOException("ID invalido.");
        string prefix="https://redenerds.com.br/downloads/launcher/authorized/"+project+"/"+id;
        byte[] raw,signature; string local=null, resource="authorized."+project+"."+id;var assembly=System.Reflection.Assembly.GetExecutingAssembly();bool embedded=assembly.GetManifestResourceInfo(resource+".bin")!=null;
        foreach(var folder in new[]{Path.Combine(root,"authorized"),Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"authorized")}){string candidate=Path.Combine(folder,project,id);RejectLinkedPath(candidate+".manifest");RejectLinkedPath(candidate+".sig");RejectLinkedPath(candidate+".bin");if(File.Exists(candidate+".manifest")&&File.Exists(candidate+".sig")&&File.Exists(candidate+".bin")){local=candidate;break;}}
        try{if(embedded){using(var m=assembly.GetManifestResourceStream(resource+".manifest"))using(var sig=assembly.GetManifestResourceStream(resource+".sig")){if(m==null||sig==null||m.Length>2048||sig.Length!=512)throw new IOException("Manifesto incorporado invalido.");using(var r=new BinaryReader(m))raw=r.ReadBytes((int)m.Length);using(var r=new BinaryReader(sig))signature=r.ReadBytes(512);}}else if(local!=null){if(new FileInfo(local+".manifest").Length>2048||new FileInfo(local+".sig").Length!=512)throw new IOException("Manifesto local invalido.");raw=File.ReadAllBytes(local+".manifest");signature=File.ReadAllBytes(local+".sig");}else{raw=Fetch(prefix+".manifest",new[]{"redenerds.com.br"},2048);signature=Fetch(prefix+".sig",new[]{"redenerds.com.br"},512);}}
        catch(WebException ex){using(var response=ex.Response as HttpWebResponse){if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)return null;}throw;}
        if(signature.Length!=512||!UpdateSignature.VerifyProduction(raw,signature))throw new IOException("Autorizacao RN sem assinatura valida.");
        var lines=new System.Text.UTF8Encoding(false,true).GetString(raw).Split('\n');
        if(lines.Length!=7||lines[0]!="RNTeam.NerdLauncher.AuthorizedFile.v1"||lines[1]!=project||lines[2]!=id||lines[3]!=sha1||lines[4]!=CfValue(f,"fileLength")||!Regex.IsMatch(lines[5],@"\A[a-f0-9]{128}\z")||lines[6]!="")throw new IOException("Manifesto autorizado divergente.");
        return new CfSource{Url=prefix+".bin",Sha512=lines[5],Host="redenerds.com.br",LocalPath=embedded||local==null?null:local+".bin",ResourceName=embedded?resource+".bin":null};
    }
    private static CfSource CfResolveSource(string root,Dictionary<string,object> f,Dictionary<string,object> meta){
        if(CfValue(meta,"id")!=CfValue(f,"modId")||CfValue(meta,"gameId")!="432")throw new IOException("Projeto divergente.");
        if(string.Equals(CfValue(meta,"allowModDistribution"),"True",StringComparison.OrdinalIgnoreCase)&&CurseForgeCatalog.DownloadAllowed(f))return new CfSource{Url=CfValue(f,"downloadUrl"),Host="edge.forgecdn.net"};
        var source=CfModrinthSource(f)??CfRnSource(root,f);
        if(source==null)throw new IOException("Sem fonte autorizada: "+CfValue(meta,"name")+" ("+CfValue(f,"id")+").");
        return source;
    }
    private static string CfCacheFromSource(string root,Dictionary<string,object> f,CfSource source,CancellationToken token){
        string hash=CfHash(f,1);long size=Convert.ToInt64(f["fileLength"]);
        if(!Regex.IsMatch(hash??"",@"\A[a-f0-9]{40}\z")||size<=0||size>PackFileLimit||source==null)throw new IOException("Arquivo invalido.");
        string cache=Path.Combine(root,"curseforge-cache",hash.Substring(0,2),hash);
        Directory.CreateDirectory(Path.GetDirectoryName(cache));RejectLinkedPath(cache);
        if(CfStrongValid(cache,size,hash,source.Sha512))return cache;
        string temp=cache+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            if(source.ResourceName!=null){using(var input=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(source.ResourceName))using(var output=new FileStream(temp,FileMode.CreateNew)){if(input==null)throw new IOException("Recurso ausente.");Copy(input,output,size,token);}}else if(source.LocalPath!=null){RejectLinkedPath(source.LocalPath);using(var input=File.OpenRead(source.LocalPath))using(var output=new FileStream(temp,FileMode.CreateNew))Copy(input,output,size,token);}else using(var response=source.Host=="edge.forgecdn.net"?RequestCfDownload(source.Url):Request(source.Url,new[]{source.Host}))
            using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew))Copy(input,output,size,token);
            if(!CfStrongValid(temp,size,hash,source.Sha512))throw new IOException("Integridade da fonte alternativa invalida.");
            token.ThrowIfCancellationRequested();Commit(temp,cache);return cache;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
