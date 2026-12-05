using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal static partial class Vanilla
{
    internal sealed class ModDep { internal string Project,Version,Type; }
    internal sealed class ModVersion
    {
        internal string Project,Id,Name,Number,Channel;
        internal string[] Games,Loaders;
        internal PackFile File;
        internal ModDep[] Dependencies;
        public override string ToString(){return Number+" · "+Channel;}
    }
    public sealed class ManagedMod
    {
        public string Project {get;set;}
        public string Version {get;set;}
        public string Filename {get;set;}
        public string Hash {get;set;}
    }
    internal sealed class LocalMod
    {
        internal string Name,Path,Hash;
        internal bool Enabled;
        internal ManagedMod Managed;
        internal ModVersion Known;
        public override string ToString(){return (Enabled?"[Ativo] ":"[Desativado] ")+Name+(Managed==null?"":" · Modrinth");}
    }
    internal sealed class ModPlan
    {
        internal List<ModVersion> Add=new List<ModVersion>();
        internal LocalMod Replace;
        internal List<LocalMod> Local;
        internal string Target;
    }
    private static bool ModId(string s){return Regex.IsMatch(s??"",@"\A[A-Za-z0-9]{8}\z");}
    private static string ModMaybe(Dictionary<string,object> d,string key){object v;return d.TryGetValue(key,out v)?v as string:null;}
    private static string ModFolder(string root,Instance i)
    {
        if(i==null||!Regex.IsMatch(i.Id??"",@"\A[a-f0-9]{32}\z")||!Supports(i.GameVersion))throw new IOException("Instância inválida.");
        string cursor=root;
        foreach(var part in new[]{"instances",i.GameVersion,i.Id,"mods"}){
            cursor=Path.Combine(cursor,part);
            if(Directory.Exists(cursor)&&(File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0)throw new IOException("Pastas vinculadas não são aceitas.");
        }
        Directory.CreateDirectory(cursor);
        return Path.GetDirectoryName(cursor);
    }
    private static bool ModFilename(string s)
    {
        if(string.IsNullOrEmpty(s)||s.Length>180||!s.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)||s.Contains("/")||s.Contains("\\"))return false;
        try{PackPath(Path.GetTempPath(),"mods/"+s);return true;}catch(InvalidDataException){return false;}catch(IOException){return false;}
    }
    private static string ModHash(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length>PackFileLimit)throw new IOException("Arquivo vinculado ou acima do limite.");
        using(var f=File.OpenRead(path))using(var s=SHA512.Create())return Hex(s.ComputeHash(f));
    }
    private static List<ManagedMod> ReadModLedger(string game)
    {
        string p=Path.Combine(game,"nerd-managed-mods.json");
        if(!File.Exists(p))return new List<ManagedMod>();
        if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0||new FileInfo(p).Length>1024*1024)throw new IOException("Registro inválido.");
        var rows=new JavaScriptSerializer().Deserialize<List<ManagedMod>>(File.ReadAllText(p));
        if(rows==null||rows.Count>2000||rows.Any(m=>m==null||!ModId(m.Project)||!ModId(m.Version)||!ModFilename(m.Filename)||!Regex.IsMatch(m.Hash??"",@"\A[a-f0-9]{128}\z"))||
            rows.Select(m=>m.Project).Distinct().Count()!=rows.Count||rows.Select(m=>m.Filename).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Count)throw new IOException("Registro de mods inválido.");
        return rows;
    }
    private static void WriteModLedger(string game,List<ManagedMod> rows){AtomicText(Path.Combine(game,"nerd-managed-mods.json"),new JavaScriptSerializer().Serialize(rows));}
    internal static List<LocalMod> ListMods(string root,Instance i)
    {
        var game=ModFolder(root,i);var ledger=ReadModLedger(game);
        var paths=Directory.GetFiles(Path.Combine(game,"mods"),"*",SearchOption.TopDirectoryOnly);
        if(paths.Length>3000)throw new IOException("Muitos arquivos na pasta de mods.");
        var list=new List<LocalMod>();
        foreach(var p in paths){
            string f=Path.GetFileName(p);bool on=f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase);
            string name=on?f:f.EndsWith(".jar.disabled",StringComparison.OrdinalIgnoreCase)?f.Substring(0,f.Length-9):null;
            if(!ModFilename(name)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)continue;
            list.Add(new LocalMod{Name=name,Path=p,Enabled=on,Managed=ledger.FirstOrDefault(m=>string.Equals(m.Filename,name,StringComparison.OrdinalIgnoreCase))});
        }
        return list.OrderBy(m=>m.Name,StringComparer.OrdinalIgnoreCase).ToList();
    }
    private static object ModApi(string endpoint)
    {
        return new JavaScriptSerializer{MaxJsonLength=24*1024*1024,RecursionLimit=32}.DeserializeObject(Utf8.GetString(Fetch("https://api.modrinth.com/v2/"+endpoint,new[]{"api.modrinth.com"},24*1024*1024)));
    }
    internal static Pack[] SearchMods(string term,Instance i)
    {
        if(string.IsNullOrEmpty(i.Loader))throw new IOException("Mods exigem um loader.");
        string facets=new JavaScriptSerializer().Serialize(new[]{new[]{"project_type:mod"},new[]{"versions:"+i.GameVersion},new[]{"categories:"+i.Loader}});
        var json=Object(ModApi("search?limit=30&index="+(string.IsNullOrWhiteSpace(term)?"downloads":"relevance")+"&query="+Uri.EscapeDataString(term??"")+"&facets="+Uri.EscapeDataString(facets)));
        return ((object[])json["hits"]).Select(Object).Where(x=>ModMaybe(x,"client_side")!="unsupported").Select(x=>new Pack{Id=Field(x,"project_id"),Title=Field(x,"title"),Author=Field(x,"author"),Description=Field(x,"description"),IconUrl=ModMaybe(x,"icon_url"),Downloads=Convert.ToInt64(x["downloads"])}).Where(x=>ModId(x.Id)).ToArray();
    }
    private static ModVersion ReadModVersion(Dictionary<string,object> d)
    {
        var v=new ModVersion{Project=Field(d,"project_id"),Id=Field(d,"id"),Name=Field(d,"name"),Number=Field(d,"version_number"),Channel=Field(d,"version_type"),Games=((object[])d["game_versions"]).OfType<string>().ToArray(),Loaders=((object[])d["loaders"]).OfType<string>().ToArray()};
        if(!ModId(v.Project)||!ModId(v.Id))throw new IOException("Versão inválida.");
        v.Dependencies=((object[])d["dependencies"]).Select(Object).Select(x=>new ModDep{Project=ModMaybe(x,"project_id"),Version=ModMaybe(x,"version_id"),Type=Field(x,"dependency_type")}).ToArray();
        if(v.Dependencies.Length>100)throw new IOException("Dependências acima do limite.");
        var files=((object[])d["files"]).Select(Object).Where(x=>ModFilename(ModMaybe(x,"filename"))).ToArray();
        var f=files.FirstOrDefault(x=>x.ContainsKey("primary")&&object.Equals(x["primary"],true));if(f==null&&files.Length==1)f=files[0];
        if(f!=null){
            string url=Field(f,"url"),name=Field(f,"filename");var h=Object(f["hashes"]);
            string sha1=Field(h,"sha1").ToLowerInvariant(),sha512=Field(h,"sha512").ToLowerInvariant();long size=Convert.ToInt64(f["size"]);
            if(PackUrl(url)&&new Uri(url).AbsolutePath.StartsWith("/data/"+v.Project+"/",StringComparison.Ordinal)&&Regex.IsMatch(sha1,@"\A[a-f0-9]{40}\z")&&Regex.IsMatch(sha512,@"\A[a-f0-9]{128}\z")&&size>0&&size<=PackFileLimit)
                v.File=new PackFile{Path="mods/"+name,Size=size,Sha1=sha1,Sha512=sha512,Urls=new[]{url}};
        }
        return v;
    }
    private static bool ModFits(ModVersion v,Instance i){return v!=null&&v.Games.Contains(i.GameVersion)&&v.Loaders.Contains(i.Loader);}
    internal static ModVersion[] ModVersions(string project,Instance i)
    {
        if(!ModId(project)||string.IsNullOrEmpty(i.Loader))throw new IOException("Projeto inválido.");
        var j=new JavaScriptSerializer();
        string endpoint="project/"+project+"/version?include_changelog=false&loaders="+Uri.EscapeDataString(j.Serialize(new[]{i.Loader}))+"&game_versions="+Uri.EscapeDataString(j.Serialize(new[]{i.GameVersion}));
        return ((object[])ModApi(endpoint)).Select(Object).Select(ReadModVersion).Where(v=>v.Project==project&&ModFits(v,i)&&v.File!=null).OrderBy(v=>v.Channel=="release"?0:v.Channel=="beta"?1:2).ToArray();
    }
    private static ModVersion ExactMod(string id)
    {
        if(!ModId(id))throw new IOException("ID inválido.");var v=ReadModVersion(Object(ModApi("version/"+id)));if(v.Id!=id)throw new IOException("Versão divergente.");return v;
    }
    private static void IdentifyMods(List<LocalMod> list,CancellationToken token)
    {
        foreach(var m in list){token.ThrowIfCancellationRequested();m.Hash=ModHash(m.Path);}
        var hashes=list.Select(m=>m.Hash).Distinct().ToArray();
        for(int offset=0;offset<hashes.Length;offset+=100){
            token.ThrowIfCancellationRequested();var slice=hashes.Skip(offset).Take(100).ToArray();
            var req=(HttpWebRequest)WebRequest.Create("https://api.modrinth.com/v2/version_files");
            req.UserAgent=UserAgent;req.Method="POST";req.ContentType="application/json";req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=20000;
            var bytes=Utf8.GetBytes(new JavaScriptSerializer().Serialize(new{hashes=slice,algorithm="sha512"}));req.ContentLength=bytes.Length;
            using(var s=req.GetRequestStream())s.Write(bytes,0,bytes.Length);
            Dictionary<string,object> result;
            using(var r=(HttpWebResponse)req.GetResponse())using(var s=r.GetResponseStream())using(var output=new MemoryStream()){
                if(r.StatusCode!=HttpStatusCode.OK)throw new IOException("Consulta de hashes recusada.");Copy(s,output,24*1024*1024,token);result=Json(output.ToArray());
            }
            foreach(var m in list.Where(x=>slice.Contains(x.Hash))){
                object raw;if(!result.TryGetValue(m.Hash,out raw))continue;var row=Object(raw);
                if(!((object[])row["files"]).Select(Object).Any(x=>Field(Object(x["hashes"]),"sha512").Equals(m.Hash,StringComparison.OrdinalIgnoreCase)))throw new IOException("Hash divergente.");
                m.Known=ReadModVersion(row);
            }
        }
    }
    private static bool ModMatches(ModDep d,ModVersion v){return v!=null&&(!string.IsNullOrEmpty(d.Version)?d.Version==v.Id&&(string.IsNullOrEmpty(d.Project)||d.Project==v.Project):!string.IsNullOrEmpty(d.Project)&&d.Project==v.Project);}

    internal static ModPlan PlanMod(string root,Instance i,ModVersion selected,CancellationToken token)
    {
        if(selected==null||selected.File==null||!ModFits(selected,i))throw new IOException("Mod incompatível com a instância.");
        var local=ListMods(root,i);IdentifyMods(local,token);
        var plan=new ModPlan{Local=local,Target=selected.Project};
        var same=local.Where(x=>(x.Known!=null&&x.Known.Project==selected.Project)||(x.Managed!=null&&x.Managed.Project==selected.Project)).ToArray();
        if(same.Length>1)throw new IOException("Há mais de uma cópia deste mod.");
        if(same.Length==1){
            var old=same[0];if(old.Hash==selected.File.Sha512)throw new IOException(old.Enabled?"Esta versão já está instalada.":"Ative o mod já instalado.");
            if(old.Managed==null||old.Managed.Hash!=old.Hash||old.Known==null)throw new IOException("Mod original ou alterado protegido contra substituição.");
            if(!old.Enabled)throw new IOException("Ative o mod antes de atualizá-lo.");plan.Replace=old;
        }
        var installed=local.Where(x=>x.Enabled&&x!=plan.Replace&&x.Known!=null).Select(x=>x.Known).ToList();
        var pending=new Dictionary<string,ModVersion>(StringComparer.Ordinal);
        Action<ModVersion,int> visit=null;
        visit=(v,depth)=>{
            token.ThrowIfCancellationRequested();
            if(depth>25||pending.Count>=100||!ModFits(v,i)||v.File==null)throw new IOException("Dependência incompatível ou resolução acima do limite.");
            ModVersion prior;
            if(pending.TryGetValue(v.Project,out prior)){if(prior.Id!=v.Id)throw new IOException("Versões conflitantes.");return;}
            var current=installed.FirstOrDefault(x=>x.Project==v.Project);
            if(current!=null){if(current.Id!=v.Id)throw new IOException("Outra versão de uma dependência já está instalada: "+v.Name);return;}
            if(local.Any(x=>!x.Enabled&&((x.Known!=null&&x.Known.Project==v.Project)||(x.Managed!=null&&x.Managed.Project==v.Project))))throw new IOException("Dependência desativada: "+v.Name);
            pending.Add(v.Project,v);
            foreach(var d in v.Dependencies.Where(x=>x.Type=="required")){
                var all=installed.Concat(pending.Values).ToArray();
                if(all.Any(x=>ModMatches(d,x)&&ModFits(x,i)))continue;
                if(all.Any(x=>d.Project==x.Project))throw new IOException("Dependência exige outra versão: "+v.Name);
                ModVersion dep;
                if(ModId(d.Version))dep=ExactMod(d.Version);
                else if(ModId(d.Project))dep=ModVersions(d.Project,i).FirstOrDefault();
                else throw new IOException("Dependência externa não resolvível automaticamente: "+v.Name);
                if(dep==null||(!string.IsNullOrEmpty(d.Project)&&d.Project!=dep.Project))throw new IOException("Dependência obrigatória indisponível: "+v.Name);
                visit(dep,depth+1);
            }
            plan.Add.Add(v);
        };
        visit(selected,0);
        var final=installed.Concat(pending.Values).ToArray();
        foreach(var v in final)foreach(var d in v.Dependencies){
            if(d.Type=="incompatible"&&final.Any(x=>x!=v&&ModMatches(d,x))&&(pending.ContainsKey(v.Project)||final.Any(x=>pending.ContainsKey(x.Project)&&ModMatches(d,x))))throw new IOException("Incompatibilidade declarada: "+v.Name);
            if(d.Type=="required"&&plan.Replace!=null&&ModMatches(d,plan.Replace.Known)&&!final.Any(x=>ModMatches(d,x)))throw new IOException("Outro mod exige a versão antiga: "+v.Name);
        }
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var v in plan.Add){
            string name=Path.GetFileName(v.File.Path);
            if(!names.Add(name)||local.Any(x=>x!=plan.Replace&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))throw new IOException("Conflito de arquivo: "+name);
        }
        return plan;
    }
    internal static void ApplyModPlan(string root,Instance i,ModPlan plan,Action<string> report,CancellationToken token)
    {
        string game=ModFolder(root,i),mods=Path.Combine(game,"mods");
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            var now=ListMods(root,i);
            if(now.Count!=plan.Local.Count||now.Any(x=>!plan.Local.Any(y=>x.Path==y.Path&&ModHash(x.Path)==y.Hash)))throw new IOException("A pasta mudou. Consulte novamente.");
            var ledger=ReadModLedger(game);
            string stage=Path.Combine(game,"nerd-mod-stage-"+Guid.NewGuid().ToString("N"));
            string backup=Path.Combine(game,"nerd-mod-backup-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var moved=new List<string>();string oldBackup=null;
            try{
                int n=0;
                foreach(var v in plan.Add){
                token.ThrowIfCancellationRequested();
                    var cache=Path.Combine(root,"pack-cache",v.File.Sha512.Substring(0,2),v.File.Sha512);
                    PackFileDownload(cache,v.File,token);File.Copy(cache,Path.Combine(stage,Path.GetFileName(v.File.Path)),false);
                    report("Baixando mods e dependências · "+(++n*100/Math.Max(1,plan.Add.Count))+"%");
                }
                token.ThrowIfCancellationRequested();
                now=ListMods(root,i);if(now.Count!=plan.Local.Count||now.Any(x=>!plan.Local.Any(y=>x.Path==y.Path&&ModHash(x.Path)==y.Hash)))throw new IOException("A pasta mudou durante o download.");
                if(plan.Replace!=null){
                    Directory.CreateDirectory(backup);oldBackup=Path.Combine(backup,Path.GetFileName(plan.Replace.Path));File.Move(plan.Replace.Path,oldBackup);ledger.RemoveAll(x=>x.Project==plan.Target);
                }
                foreach(var v in plan.Add){
                    string name=Path.GetFileName(v.File.Path),target=Path.Combine(mods,name);
                    File.Move(Path.Combine(stage,name),target);moved.Add(target);ledger.RemoveAll(x=>x.Project==v.Project);
                    ledger.Add(new ManagedMod{Project=v.Project,Version=v.Id,Filename=name,Hash=v.File.Sha512});
                }
                WriteModLedger(game,ledger);
            }catch{
                foreach(var path in moved)if(File.Exists(path))File.Delete(path);
                if(oldBackup!=null&&File.Exists(oldBackup)&&!File.Exists(plan.Replace.Path))File.Move(oldBackup,plan.Replace.Path);
                throw;
            }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
        }
    }
    internal static void ChangeMod(string root,Instance i,LocalMod chosen,bool remove,CancellationToken token)
    {
        string game=ModFolder(root,i);
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            var local=ListMods(root,i);var mod=local.FirstOrDefault(x=>x.Path==chosen.Path);
            if(mod==null)throw new IOException("Arquivo não encontrado.");
            if(!string.IsNullOrEmpty(i.PackReleaseId)&&mod.Managed==null)throw new IOException("Mod original do pacote protegido.");
            IdentifyMods(local,token);
            if((remove||mod.Enabled)&&mod.Known!=null&&local.Any(x=>x!=mod&&x.Enabled&&x.Known!=null&&x.Known.Dependencies.Any(d=>d.Type=="required"&&ModMatches(d,mod.Known))))throw new IOException("Outro mod ativo depende deste arquivo.");
            if(!remove&&!mod.Enabled&&mod.Known!=null&&local.Any(x=>x!=mod&&x.Enabled&&x.Known!=null&&(x.Known.Project==mod.Known.Project||x.Known.Dependencies.Any(d=>d.Type=="incompatible"&&ModMatches(d,mod.Known))||mod.Known.Dependencies.Any(d=>d.Type=="incompatible"&&ModMatches(d,x.Known)))))throw new IOException("Conflito com outro mod ativo.");
            if(!remove&&!mod.Enabled&&mod.Known!=null&&(!ModFits(mod.Known,i)||mod.Known.Dependencies.Any(d=>d.Type=="required"&&!local.Any(x=>x!=mod&&x.Enabled&&ModMatches(d,x.Known))&&!ModMatches(d,mod.Known))))throw new IOException("Mod incompatível ou dependência ausente.");
            token.ThrowIfCancellationRequested();
            if(remove){
                string dir=Path.Combine(game,"nerd-mod-backup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
                string target=Path.Combine(dir,Path.GetFileName(mod.Path));File.Move(mod.Path,target);
                try{var ledger=ReadModLedger(game);if(mod.Managed!=null){ledger.RemoveAll(x=>x.Project==mod.Managed.Project);WriteModLedger(game,ledger);}}
                catch{File.Move(target,mod.Path);throw;}
            }else File.Move(mod.Path,mod.Enabled?mod.Path+".disabled":mod.Path.Substring(0,mod.Path.Length-9));
        }
    }
    internal static void TestModManager()
    {
        string root=Path.Combine(Path.GetTempPath(),"nl-mod-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var i=new Instance{Id=new string('a',32),Name="Test",GameVersion="1.21.1",Loader="fabric",LoaderVersion="0.16.10",Memory=4096};
        try{
            if(ModFilename("..\\x.jar")||ModFilename("CON.jar")||!ModFilename("test mod.jar"))throw new IOException("Nome inválido.");
            var game=ModFolder(root,i);var path=Path.Combine(game,"mods","test mod.jar");File.WriteAllText(path,"fixture");
            var rows=ListMods(root,i);if(rows.Count!=1||!rows[0].Enabled)throw new IOException("Inventário incorreto.");
            var hash=ModHash(path);WriteModLedger(game,new List<ManagedMod>{new ManagedMod{Project="12345678",Version="abcdefgh",Filename="test mod.jar",Hash=hash}});
            File.Move(path,path+".disabled");rows=ListMods(root,i);
            if(rows.Count!=1||rows[0].Enabled||rows[0].Managed==null||ModHash(rows[0].Path)!=hash)throw new IOException("Mod desativado inválido.");
            var v=new ModVersion{Project="12345678",Id="abcdefgh",Games=new[]{"1.21.1"},Loaders=new[]{"fabric"}};
            if(!ModFits(v,i)||!ModMatches(new ModDep{Project=v.Project},v)||ModMatches(new ModDep{Project=v.Project,Version="ijklmnop"},v))throw new IOException("Dependência incorreta.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
