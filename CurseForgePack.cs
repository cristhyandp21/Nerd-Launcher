using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

internal static partial class Vanilla
{
    internal static Dictionary<string,object>[] CfBatch(string route,string field,string[] ids,CancellationToken token){
        var result=new List<Dictionary<string,object>>();
        foreach(var group in ids.Distinct().Select((x,n)=>new{x,n}).GroupBy(x=>x.n/50)){
            token.ThrowIfCancellationRequested();
            var numbers=group.Select(x=>{if(!CurseForgeCatalog.Id(x.x))throw new IOException("ID invalido.");return long.Parse(x.x);}).ToArray();
            var req=(HttpWebRequest)WebRequest.Create(CurseForgeCatalog.Base+route);
            req.Method="POST";req.ContentType="application/json";req.UserAgent=UserAgent;req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=20000;
            var body=Utf8.GetBytes(new JavaScriptSerializer().Serialize(new Dictionary<string,object>{{field,numbers}}));req.ContentLength=body.Length;
            using(var stream=req.GetRequestStream())stream.Write(body,0,body.Length);
            using(var res=(HttpWebResponse)req.GetResponse())using(var input=res.GetResponseStream())using(var output=new MemoryStream()){
                if(res.StatusCode!=HttpStatusCode.OK)throw new IOException("Consulta em lote recusada.");
                Copy(input,output,4*1024*1024,token);
                result.AddRange(CurseForgeCatalog.Array(Json(output.ToArray()),"data").Select(Object));
            }
        }
        return result.ToArray();
    }
    internal static bool CfPackAvailable(Dictionary<string,object> f){
        long size;return CurseForgeCatalog.DownloadAllowed(f)&&CfValue(f,"fileName").EndsWith(".zip",StringComparison.OrdinalIgnoreCase)&&long.TryParse(CfValue(f,"fileLength"),out size)&&size>0&&size<=PackFileLimit&&System.Text.RegularExpressions.Regex.IsMatch(CfHash(f,1)??"",@"\A[a-f0-9]{40}\z");
    }
    private static string CfCacheFile(string root,Dictionary<string,object> f,CancellationToken token){
        string hash=CfHash(f,1);long size=Convert.ToInt64(f["fileLength"]);
        if(!System.Text.RegularExpressions.Regex.IsMatch(hash??"",@"\A[a-f0-9]{40}\z")||size<=0||size>PackFileLimit||!CurseForgeCatalog.DownloadAllowed(f))throw new IOException("Arquivo sem download autorizado.");
        string cache=Path.Combine(root,"curseforge-cache",hash.Substring(0,2),hash);
        Directory.CreateDirectory(Path.GetDirectoryName(cache));RejectLinkedPath(cache);
        if(CfValid(cache,size,hash))return cache;
        string temp=cache+"."+Guid.NewGuid().ToString("N")+".part";
        try{using(var response=RequestCfDownload(CfValue(f,"downloadUrl")))using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew))Copy(input,output,size,token);
            if(!CfValid(temp,size,hash))throw new IOException("SHA-1 invalido.");
            token.ThrowIfCancellationRequested();Commit(temp,cache);return cache;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static Instance CfInstallPackArchive(string root,string archive,string project,string release,string title,string version,int memory,Action<string> report,CancellationToken token,string expectedGame=null,bool preflightOnly=false,Func<CfManualFile[],CancellationToken,bool> manual=null){
        using(var input=File.OpenRead(archive))using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            if(zip.Entries.Count>15000||zip.Entries.Count(e=>e.FullName=="manifest.json")!=1)throw new IOException("Manifesto CurseForge ausente ou duplicado.");
            var m=Json(Utf8.GetBytes(ReadZipText(zip,"manifest.json")));
            if(CfValue(m,"manifestType")!="minecraftModpack"||CfValue(m,"manifestVersion")!="1"||CfValue(m,"overrides")!="overrides")throw new IOException("Formato de manifesto nao suportado.");
            var mc=Object(m["minecraft"]);string game=CfValue(mc,"version");if(expectedGame!=null&&expectedGame!=game)throw new IOException("Minecraft do pacote oficial divergente.");
            var loaders=CurseForgeCatalog.Array(mc,"modLoaders").Select(Object).ToArray();
            if(loaders.Length!=1)throw new IOException("Loader do pacote nao suportado.");
            string spec=CfValue(loaders[0],"id");int split=spec.IndexOf('-');
            if(split<1)throw new IOException("Loader invalido.");
            string loader=spec.Substring(0,split),loaderVersion=spec.Substring(split+1);
            if(!CompatibleLoader(loader,game,loaderVersion)||!Preferences.MemoryValid(memory))throw new IOException("Versao de Minecraft/loader nao suportada.");
            var refs=CurseForgeCatalog.Array(m,"files").Select(Object).Where(x=>!string.Equals(CfValue(x,"required"),"False",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(refs.Length>5000||refs.Select(x=>CfValue(x,"projectID")).Distinct().Count()!=refs.Length)throw new IOException("Manifesto duplicado ou acima do limite.");
            string parent=Path.Combine(root,"instances",game),id=Guid.NewGuid().ToString("N"),stage=Path.Combine(parent,".nerd-"+id.Substring(0,12)),target=Path.Combine(parent,id);
            Directory.CreateDirectory(parent);RejectLinkedPath(parent);
            report("Consultando arquivos e permissoes em lote...");
            var projects=CfBatch("mods","modIds",refs.Select(x=>CfValue(x,"projectID")).ToArray(),token).ToDictionary(x=>CfValue(x,"id"));
            var files=CfBatch("mods/files","fileIds",refs.Select(x=>CfValue(x,"fileID")).ToArray(),token).ToDictionary(x=>CfValue(x,"id"));
            var sources=new Dictionary<string,CfSource>(StringComparer.Ordinal);var plan=new List<KeyValuePair<string,Dictionary<string,object>>>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
            var profile=new Instance{Id=id,Name=(title??"CurseForge").Substring(0,Math.Min(48,(title??"CurseForge").Length)),GameVersion=game,Loader=loader,LoaderVersion=loaderVersion,Memory=memory,PackProjectId=project,PackReleaseId=release,PackVersion=version,PackProvider="curseforge"};
            var missing=new Dictionary<string,CfManualFile>();int checkedSources=0;foreach(var r in refs){token.ThrowIfCancellationRequested();
                string pid=CfValue(r,"projectID"),fid=CfValue(r,"fileID");Dictionary<string,object> meta,f;
                if(!projects.TryGetValue(pid,out meta)||!files.TryGetValue(fid,out f)||CfValue(f,"modId")!=pid||CfValue(meta,"gameId")!="432")throw new IOException("Metadados indisponiveis: "+pid+"/"+fid);
                int category; if(!int.TryParse(CfValue(meta,"classId"),out category)||!CfCanInstall(f,profile,category,false))throw new IOException("Arquivo de pacote nao suportado: "+pid+"/"+fid);
                string folder=category==6?"mods":category==12?"resourcepacks":"shaderpacks";string relative=folder+"/"+CfValue(f,"fileName");
                PackPath(stage,relative);
                total+=Convert.ToInt64(f["fileLength"]);if(total>PackTotalLimit||!seen.Add(relative))throw new IOException("Pacote acima do limite ou arquivo duplicado.");
                var source=CfResolveSource(root,f,meta);if(source==null){var request=CfManualRequest(f,meta);if(CfManualReady(root,request))source=CfManualSource(root,request);else{request.CanSkipVisual=CfCanSkipVisual(category,request.FileName,pid,files.Values);missing.Add(relative,request);}}if(source!=null)sources.Add(relative,source);plan.Add(new KeyValuePair<string,Dictionary<string,object>>(relative,f));report("Verificando fontes: "+(++checkedSources)+"/"+refs.Length);
            }
            // CurseForge overrides take precedence over manifest files after their downloads have been verified.
            if(missing.Count>0){
                report("Aguardando "+missing.Count+" arquivo(s) de download manual.");
                if(manual==null)throw new IOException("Download manual necessário: "+string.Join("; ",missing.Values.Select(v=>v.ToString())));
                if(!manual(missing.Values.ToArray(),token))throw new OperationCanceledException("Importação cancelada.",token);
                token.ThrowIfCancellationRequested();profile.SkippedClientVisuals=CfFinishManual(root,missing,sources,plan,token);if(profile.SkippedClientVisuals>0)report("Continuando sem "+profile.SkippedClientVisuals+" pacote(s) visual(is) de cliente. O launcher continuará normalmente.");
            }
            if(preflightOnly){report("PASS official preflight "+title+" "+plan.Count+" files "+total+" bytes");return profile;}
            using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                if(Directory.Exists(stage)||File.Exists(stage)||Directory.Exists(target)||File.Exists(target))throw new IOException("Diretorio de instalacao ja existente."); Directory.CreateDirectory(stage);
                try{
                    int n=0;
                    foreach(var pair in plan){token.ThrowIfCancellationRequested();report("Instalando pacote: "+n+"/"+plan.Count+" · "+Path.GetFileName(pair.Key));string cached=CfCacheFromSource(root,pair.Value,sources[pair.Key],token),dest=PackPath(stage,pair.Key);Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(cached,dest,false);report("Instalando pacote: "+(++n)+"/"+plan.Count);}
                    report("Aplicando arquivos do modpack...");
                    int replaced=ExtractPackOverrides(zip,stage,token);
                    if(replaced>0)report("Arquivos substituídos pelos overrides: "+replaced);
                    token.ThrowIfCancellationRequested();
                    Directory.Move(stage,target);
                    return profile;
                }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
            }
        }
    }
    internal static Instance CfInstallCatalogPack(string root,Pack pack,Dictionary<string,object> f,int memory,Action<string> report,CancellationToken token,Func<CfManualFile[],CancellationToken,bool> manual=null){
        if(!CfPackAvailable(f)||CfValue(f,"modId")!=pack.Id||!CurseForgeCatalog.Id(pack.Id))throw new IOException("Modpack indisponivel.");
        var meta=Object(CurseForgeCatalog.Read("mods/"+pack.Id)["data"]);
        if(CfValue(meta,"id")!=pack.Id||CfValue(meta,"classId")!="4471"||!string.Equals(CfValue(meta,"allowModDistribution"),"True",StringComparison.OrdinalIgnoreCase))throw new IOException("Distribuicao do modpack nao autorizada.");
        Directory.CreateDirectory(root);string archive=CfCacheFile(root,f,token);
        var profile=CfInstallPackArchive(root,archive,pack.Id,CfValue(f,"id"),pack.Title,CfValue(f,"displayName"),memory,report,token,null,false,manual);InstancePackArt.Ensure(root,profile,InstancePackArt.FromCurseForge(meta,pack.Id));return profile;
    }
}
