using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static partial class Vanilla
{
    // Copy-on-write: never modify the active instance or its worlds.
    private static HashSet<string> OwnedPackPaths(string archive,PackManifest manifest){
        var paths=new HashSet<string>(manifest.Files.Select(f=>f.Path),StringComparer.OrdinalIgnoreCase);
        using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var e in zip.Entries){
                string prefix=e.FullName.StartsWith("overrides/",StringComparison.Ordinal)?"overrides/":e.FullName.StartsWith("client-overrides/",StringComparison.Ordinal)?"client-overrides/":null;
                if(prefix==null||e.FullName.EndsWith("/"))continue;
                string relative=e.FullName.Substring(prefix.Length);PackPath(Path.GetTempPath(),relative);paths.Add(relative);
            }
        }
        return paths;
    }
    private static bool PersonalPackPath(string relative){
        string top=relative.Split('/')[0];
        return new[]{"saves","config","defaultconfigs","resourcepacks","shaderpacks","screenshots","journeymap","XaeroWaypoints","XaeroWorldMap","options.txt","optionsof.txt","servers.dat","servers.dat_old","hotbar.nbt","local","kubejs"}.Contains(top,StringComparer.OrdinalIgnoreCase);
    }
    private static void MergePackUserFiles(string source,string target,HashSet<string> owned,HashSet<string> nextOwned,CancellationToken token,Action<string> report){
        RejectLinkedPath(source);RejectLinkedPath(target);
        var pending=new Stack<string>();pending.Push(source);int count=0;
        while(pending.Count>0){
            token.ThrowIfCancellationRequested();string folder=pending.Pop();RejectLinkedPath(folder);
            foreach(var entry in Directory.EnumerateFileSystemEntries(folder)){
                token.ThrowIfCancellationRequested();RejectLinkedPath(entry);
                string relative=entry.Substring(source.Length+1).Replace('\\','/');
                string top=relative.Split('/')[0];
                if(top.StartsWith("nerd-",StringComparison.OrdinalIgnoreCase)||top.StartsWith(".nerd-",StringComparison.OrdinalIgnoreCase)||new[]{"logs","crash-reports","natives","session.lock"}.Contains(top,StringComparer.OrdinalIgnoreCase))continue;
                if(Directory.Exists(entry)){pending.Push(entry);continue;}
                if(++count>250000)throw new IOException("Limite de arquivos da instancia excedido.");
                bool personal=PersonalPackPath(relative);
                bool disabled=relative.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
                string original=disabled?relative.Substring(0,relative.Length-9):relative;
                // Old pack files must not leak into the new version, except user data.
                if(!personal&&owned.Contains(original)){
                    if(disabled&&nextOwned.Contains(original)){
                        string enabled=PackPath(target,original);
                        if(File.Exists(enabled)){string off=enabled+".disabled";RejectLinkedPath(off);if(File.Exists(off))throw new IOException("Conflito de mod desativado.");File.Move(enabled,off);}
                    }
                    continue;
                }
                string dest=PackPath(target,relative);
                if(File.Exists(dest)&&!personal)throw new IOException("Conflito com complemento local: "+relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(entry,dest,personal);
                if(count%100==0)report("Preservando dados locais: "+count+" arquivos.");
            }
        }
    }
    private static void SeedPackCache(string root,string source,PackManifest target,CancellationToken token){
        foreach(var f in target.Files){
            token.ThrowIfCancellationRequested();
            string cache=SafePath(root,"pack-cache/"+f.Sha512.Substring(0,2)+"/"+f.Sha512);
            if(PackFileValid(cache,f))continue;
            string path=PackPath(source,f.Path);
            if(!PackFileValid(path,f))continue;
            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            string temp=cache+"."+Guid.NewGuid().ToString("N")+".part";
            try{File.Copy(path,temp,false);if(!PackFileValid(temp,f))throw new IOException("Arquivo local mudou durante a copia.");Commit(temp,cache);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static Instance MigratePackFiles(string root,Instance instance,string oldArchive,PackRelease oldRelease,string newArchive,PackRelease nextRelease,Action<string> report,CancellationToken token){
        var before=InspectPack(oldArchive,oldRelease);var after=InspectPack(newArchive,nextRelease);
        if(before.Game!=instance.GameVersion||(before.Loader??"")!=(instance.Loader??"")||(before.Version??"")!=(instance.LoaderVersion??""))throw new IOException("Manifesto original diferente do perfil.");
        // World conversion and loader-family changes are deliberately excluded.
        if(after.Game!=before.Game||(after.Loader??"")!=(before.Loader??""))throw new IOException("Mudanca de Minecraft ou tipo de loader: use instalacao paralela.");
        string source=SafePath(root,"instances/"+instance.GameVersion+"/"+instance.Id);
        if(!Directory.Exists(source))throw new IOException("Instancia original ausente.");
        string id=Guid.NewGuid().ToString("N"),destination=SafePath(root,"instances/"+after.Game+"/"+id);
        using(var gate=new FileStream(SafePath(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            try{
                var oldOwned=OwnedPackPaths(oldArchive,before);var nextOwned=OwnedPackPaths(newArchive,after);
                // Reject packs that try to inject worlds or launcher-account files into a migration.
                if(nextOwned.Any(x=>x.StartsWith("saves/",StringComparison.OrdinalIgnoreCase)))throw new IOException("Pacote contem mundos; use instalacao paralela.");
                SeedPackCache(root,source,after,token);
                var created=InstallPackFiles(root,newArchive,new Pack{Id=instance.PackProjectId,Title=instance.Name},nextRelease,id,instance.Memory,report,token);
                MergePackUserFiles(source,destination,oldOwned,nextOwned,token,report);
                // Preserve ledger only for untouched user-installed mods; conflicts already abort.
                var ledger=ReadModLedger(source);
                if(ledger.Any(m=>oldOwned.Contains("mods/"+m.Filename)||nextOwned.Contains("mods/"+m.Filename)))throw new IOException("Conflito com registro de complementos.");
                if(ledger.Count>0)WriteModLedger(destination,ledger);
                token.ThrowIfCancellationRequested();return created;
            }catch{if(Directory.Exists(destination)){RejectLinkedPath(destination);Directory.Delete(destination,true);}throw;}
        }
    }
    internal static Instance MigratePack(string root,Instance instance,PackRelease target,Action<string> report,CancellationToken token){
        if(!ModId(instance.PackProjectId)||!ModId(instance.PackReleaseId)||target==null||!ModId(target.Id))throw new IOException("Perfil invalido.");
        DateTime? cached;var versions=ModrinthCatalog.Versions(root,instance.PackProjectId,out cached);
        var old=versions.FirstOrDefault(v=>v.Id==instance.PackReleaseId);var next=versions.FirstOrDefault(v=>v.Id==target.Id);
        if(old==null||next==null||old.Id==next.Id)throw new IOException("Versao indisponivel.");
        var pack=new Pack{Id=instance.PackProjectId,Title=instance.Name};
        return MigratePackFiles(root,instance,SavePack(root,pack,old,report,token),old,SavePack(root,pack,next,report,token),next,report,token);
    }
    internal static void TestPackMigration(){
        string root=Path.Combine(Path.GetTempPath(),"nl-migrate-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(root);
        try{
            string source=Path.Combine(root,"old"),target=Path.Combine(root,"new");
            Directory.CreateDirectory(Path.Combine(source,"mods"));Directory.CreateDirectory(Path.Combine(source,"saves"));Directory.CreateDirectory(Path.Combine(source,"config"));Directory.CreateDirectory(Path.Combine(target,"mods"));Directory.CreateDirectory(Path.Combine(target,"config"));
            File.WriteAllText(Path.Combine(source,"mods","old.jar"),"old");File.WriteAllText(Path.Combine(source,"mods","keep.jar.disabled"),"old");
            File.WriteAllText(Path.Combine(source,"mods","extra.jar"),"extra");File.WriteAllText(Path.Combine(source,"saves","world.dat"),"world");File.WriteAllText(Path.Combine(source,"config","user.txt"),"user");
            File.WriteAllText(Path.Combine(target,"mods","keep.jar"),"new");File.WriteAllText(Path.Combine(target,"config","user.txt"),"default");
            var old=new HashSet<string>(new[]{"mods/old.jar","mods/keep.jar","config/user.txt"},StringComparer.OrdinalIgnoreCase);
            var next=new HashSet<string>(new[]{"mods/keep.jar","config/user.txt"},StringComparer.OrdinalIgnoreCase);
            MergePackUserFiles(source,target,old,next,CancellationToken.None,x=>{});
            if(File.Exists(Path.Combine(target,"mods","old.jar"))||File.Exists(Path.Combine(target,"mods","keep.jar"))||File.ReadAllText(Path.Combine(target,"mods","keep.jar.disabled"))!="new"||File.ReadAllText(Path.Combine(target,"mods","extra.jar"))!="extra"||File.ReadAllText(Path.Combine(target,"config","user.txt"))!="user"||File.ReadAllText(Path.Combine(target,"saves","world.dat"))!="world"||!File.Exists(Path.Combine(source,"mods","old.jar")))throw new IOException("Migration fixture failed.");
            bool conflict=false;try{MergePackUserFiles(source,target,old,next,CancellationToken.None,x=>{});}catch(IOException){conflict=true;}if(!conflict)throw new IOException("Local conflict accepted.");
        }finally{Directory.Delete(root,true);}
    }
}
internal sealed partial class Dashboard
{
    private async void UpdatePackProfile(Instance instance,PackRelease target){
        if(busy||signingIn||target==null||!data.Instances.Contains(instance))return;
        if(PopupMessage(this,"Criar uma nova copia com os arquivos da versao selecionada e seus dados locais? A instancia anterior ficara na biblioteca como backup. Feche qualquer Minecraft aberto fora deste launcher. Configuracoes locais prevalecem sobre as novas; conflitos de mods interrompem a operacao.","Atualizar modpack",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        var operation=new CancellationTokenSource();busy=canCancel=true;preparation=operation;
        activity="Preparando atualizacao de "+instance.Name;BeginHomeTransfer(instance.Name);Go("Downloads");
        IProgress<string> progress=new Progress<string>(value=>{if(preparation==operation&&!operation.IsCancellationRequested){activity=value;UpdateActivityView();}});
        try{
            var created=await Task.Run(()=>{var next=Vanilla.MigratePack(root,instance,target,progress.Report,operation.Token);Vanilla.CreateCompactPackBackup(root,instance,next,progress.Report,operation.Token);InstancePackArt.Copy(root,instance,next);InstancePackArt.Ensure(root,next);return next;});
            // Original profile and directory remain usable even after a power failure.
            string original=instance.Name;int index=data.Instances.IndexOf(instance);
            string suffix=" (backup)";instance.Name=original.Substring(0,Math.Min(original.Length,48-suffix.Length))+suffix;
            data.Instances.Insert(index,created);
            try{PersistTrayPreferences();}catch{data.Instances.Remove(created);instance.Name=original;throw;}
            activity="Modpack atualizado. A versao anterior permanece na biblioteca como backup.";
        }catch(Exception ex){activity=operation.IsCancellationRequested?"Atualizacao cancelada. Original preservado.":ErrorText(ex);}
        finally{busy=canCancel=false;preparation=null;operation.Dispose();Go("Downloads");EndHomeTransfer(true);}
    }
}
