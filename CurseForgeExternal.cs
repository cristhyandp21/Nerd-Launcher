using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class Vanilla {
    // Only a signed per-file RN authorization can introduce a new external URL.
    private static readonly string[] CfGithubAssets={"release-assets.githubusercontent.com","objects.githubusercontent.com","github-releases.githubusercontent.com"};
    private static bool CfExternalUrl(string url,string project,string id){
        Uri u;
        if(string.IsNullOrEmpty(url)||url.Length>1500||!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo.Length!=0||u.Fragment.Length!=0||u.Query.Length!=0||u.AbsoluteUri!=url)return false;
        string path=u.AbsolutePath;
        if(u.Host=="github.com")return Regex.IsMatch(path,@"\A/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/releases/download/[^/]+/[^/]+\z")&&!Uri.UnescapeDataString(path).Contains("\\")&&Uri.UnescapeDataString(path).Count(c=>c=='/')==path.Count(c=>c=='/');
        if(u.Host=="cdn.modrinth.com")return PackUrl(url)&&Regex.IsMatch(path,@"\A/data/[A-Za-z0-9]{8}/versions/[A-Za-z0-9]{8}/[^/]+\z");
        if(u.Host=="redenerds.com.br")return path=="/downloads/launcher/authorized/"+project+"/"+id+".bin";
        return false;
    }
    private static CfSource CfParseAuthorization(byte[] raw,string project,string id,string sha1,string size,string prefix,string local,string resource,bool embedded){
        if(raw==null||raw.Length>2048)throw new IOException("Manifesto autorizado inválido.");
        var lines=new UTF8Encoding(false,true).GetString(raw).Split('\n');
        if(lines.Length!=7&&lines.Length!=8||lines[1]!=project||lines[2]!=id||lines[3]!=sha1||lines[4]!=size||!Regex.IsMatch(lines[5],@"\A[a-f0-9]{128}\z")||lines[lines.Length-1]!="")throw new IOException("Manifesto autorizado divergente.");
        if(lines.Length==7&&lines[0]=="RNTeam.NerdLauncher.AuthorizedFile.v1")return new CfSource{Url=prefix+".bin",Sha512=lines[5],Host="redenerds.com.br",LocalPath=embedded||local==null?null:local+".bin",ResourceName=embedded?resource+".bin":null};
        if(lines.Length!=8||lines[0]!="RNTeam.NerdLauncher.AuthorizedFile.v2"||embedded||local!=null||!CfExternalUrl(lines[6],project,id))throw new IOException("Origem externa não autorizada.");
        return new CfSource{Url=lines[6],Sha512=lines[5],Host=new Uri(lines[6]).Host,External=true};
    }
    private static bool CfExternalRedirect(Uri from,Uri next){
        if(from==null||next==null||next.Scheme!="https"||!next.IsDefaultPort||next.UserInfo.Length!=0||next.Fragment.Length!=0)return false;
        // GitHub release assets use short-lived signed redirects. No other redirect is allowed.
        return (from.Host=="github.com"||CfGithubAssets.Contains(from.Host))&&CfGithubAssets.Contains(next.Host);
    }
    private static HttpWebResponse CfExternalRequest(CfSource source, CancellationToken token)
    {
        Uri uri = new Uri(source.Url);
        for (int n = 0; n < 5; n++)
        {
            token.ThrowIfCancellationRequested();

            var req = (HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect = false;
            req.UserAgent = UserAgent;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 20000;

            var res = (HttpWebResponse)req.GetResponse();
            if (res.StatusCode == HttpStatusCode.OK)
                return res;

            int status = (int)res.StatusCode;
            string location = res.Headers["Location"];
            res.Dispose();

            Uri next;
            if (!new[] { 301, 302, 303, 307, 308 }.Contains(status) ||
                !Uri.TryCreate(uri, location, out next) || !CfExternalRedirect(uri, next))
                throw new IOException("Redirecionamento externo não autorizado.");

            uri = next;
        }
        throw new IOException("Limite de redirecionamentos externos.");
    }

    internal static void TestCfExternal(){
        string p="1379982",id="7194089",sha1=new string('a',40),sha512=new string('b',128),prefix="https://redenerds.com.br/downloads/launcher/authorized/"+p+"/"+id;
        Func<string,byte[]> manifest=url=>Encoding.UTF8.GetBytes("RNTeam.NerdLauncher.AuthorizedFile.v2\n"+p+"\n"+id+"\n"+sha1+"\n151650\n"+sha512+"\n"+url+"\n");
        var url1="https://github.com/author/project/releases/download/v1/file.zip";
        var url2="https://cdn.modrinth.com/data/abcdefgh/versions/abcdefgh/file.zip";
        foreach(var url in new[]{url1,url2,prefix+".bin"}){
            var source=CfParseAuthorization(manifest(url),p,id,sha1,"151650",prefix,null,null,false);
            if(!source.External||source.Url!=url||source.Sha512!=sha512||UpdateSignature.VerifyProduction(manifest(url),new byte[512]))throw new IOException("External source fixture failed.");
        }
        foreach(var url in new[]{"http://github.com/author/project/releases/download/v1/file.zip","https://github.com.evil.test/author/project/releases/download/v1/file.zip","https://github.com/author/project/archive/v1.zip","https://edge.forgecdn.net/files/7194/89/file.zip","https://github.com/author/project/releases/download/v1/file.zip?token=abc","https://127.0.0.1/file.zip","https://github.com/author/project/releases/download/v1/a%2Fb.zip",prefix+"/other.bin"}){
            bool rejected=false;try{CfParseAuthorization(manifest(url),p,id,sha1,"151650",prefix,null,null,false);}catch(IOException){rejected=true;}if(!rejected)throw new IOException("External URL accepted: "+url);
        }
        bool mismatch=false;try{CfParseAuthorization(manifest(url1),p,"7194090",sha1,"151650",prefix,null,null,false);}catch(IOException){mismatch=true;}if(!mismatch)throw new IOException("Wrong file ID accepted.");
        if(!CfExternalRedirect(new Uri(url1),new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/123?sig=x"))||CfExternalRedirect(new Uri(url1),new Uri("https://example.com/file.zip"))||CfExternalRedirect(new Uri(url2),new Uri("https://release-assets.githubusercontent.com/file.zip")))throw new IOException("External redirect fixture failed.");
        byte[] legacy=Encoding.UTF8.GetBytes("RNTeam.NerdLauncher.AuthorizedFile.v1\n"+p+"\n"+id+"\n"+sha1+"\n151650\n"+sha512+"\n");
        if(CfParseAuthorization(legacy,p,id,sha1,"151650",prefix,null,null,false).Url!=prefix+".bin")throw new IOException("Legacy authorization broken.");
    }
}
