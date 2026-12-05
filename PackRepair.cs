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
    internal static int RepairPackMods(string root,Instance instance,Action<string> report,CancellationToken token)
    {
        if(!ModId(instance.PackProjectId)||!ModId(instance.PackReleaseId))throw new IOException("Perfil Modrinth inválido.");
        DateTime? cached;
        var release=ModrinthCatalog.Versions(root,instance.PackProjectId,out cached).FirstOrDefault(r=>r.Id==instance.PackReleaseId);
        if(release==null)throw new IOException("A versão original não está disponível no catálogo.");
        string archive=SavePack(root,new Pack{Id=instance.PackProjectId,Title=instance.Name},release,report,token);
        return RepairPackFiles(root,instance,archive,release,report,token);
    }
    internal static int RepairPackFiles(string root,Instance instance,string archive,PackRelease release,Action<string> report,CancellationToken token)
    {
        var game=ModFolder(root,instance);
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            if(zip.Entries.Count>15000||zip.Entries.Count(e=>e.FullName=="modrinth.index.json")!=1)throw new IOException("Índice inválido.");
            var manifest=ReadPackManifest(Utf8.GetBytes(ReadZipText(zip,"modrinth.index.json")),release);
            if(manifest.Game!=instance.GameVersion||(manifest.Loader??"")!=(instance.Loader??"")||(manifest.Version??"")!=(instance.LoaderVersion??""))throw new IOException("O manifesto original não corresponde ao perfil.");
            var ledger=ReadModLedger(game);var needed=new List<PackFile>();
            var mods=manifest.Files.Where(f=>f.Path.StartsWith("mods/",StringComparison.OrdinalIgnoreCase)&&ModFilename(f.Path.Substring(5))).ToArray();
            int n=0;
            foreach(var f in mods){
                token.ThrowIfCancellationRequested();string path=PackPath(game,f.Path),disabled=path+".disabled";
                if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Arquivo vinculado não será reparado.");
                if(File.Exists(disabled))continue;
                if(!PackFileValid(path,f)){
                    if(ledger.Any(m=>string.Equals(m.Filename,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)))throw new IOException("Um complemento ocupa o nome original: "+f.Path);
                    needed.Add(f);
                }
                report("Verificando mods originais · "+(++n*100/Math.Max(1,mods.Length))+"%");
            }
            if(needed.Count==0)return 0;
            string stage=Path.Combine(game,"nerd-mod-stage-"+Guid.NewGuid().ToString("N")),backup=Path.Combine(game,"nerd-mod-backup-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);var changes=new List<Tuple<string,string>>();
            try{
                n=0;foreach(var f in needed){
                    token.ThrowIfCancellationRequested();
                    var cache=Path.Combine(root,"pack-cache",f.Sha512.Substring(0,2),f.Sha512);
                    PackFileDownload(cache,f,token);File.Copy(cache,Path.Combine(stage,Path.GetFileName(f.Path)),false);
                    report("Baixando mods originais · "+(++n*100/needed.Count)+"%");
                }
                token.ThrowIfCancellationRequested();
                foreach(var f in needed){
                    var path=PackPath(game,f.Path);string old=null;
                    if(File.Exists(path)){
                        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Arquivo vinculado não será reparado.");
                        Directory.CreateDirectory(backup);old=Path.Combine(backup,Path.GetFileName(path));File.Move(path,old);
                    }
                    changes.Add(Tuple.Create(path,old));File.Move(Path.Combine(stage,Path.GetFileName(path)),path);
                }
                return needed.Count;
            }catch{
                foreach(var c in changes.AsEnumerable().Reverse()){
                    if(File.Exists(c.Item1))File.Delete(c.Item1);
                    if(c.Item2!=null&&File.Exists(c.Item2))File.Move(c.Item2,c.Item1);
                }
                throw;
            }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
        }
    }
}
internal sealed partial class Dashboard
{
    private async void RepairOriginalMods(Instance instance)
    {
        if(busy||string.IsNullOrEmpty(instance.PackReleaseId))return;
        if(PopupMessage(this,"Verificar os JARs obrigatórios do manifesto original e restaurar os ausentes ou alterados? Configurações, mundos, arquivos desativados e complementos serão preservados. Arquivos substituídos terão backup.","Reparar mods",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        var operation=new CancellationTokenSource();busy=canCancel=true;preparation=operation;
        activity="Verificando mods de "+instance.Name+"…";BeginHomeTransfer(instance.Name);
        if(current!="Início")Go("Downloads");else if(homeTransfer!=null)viewport.ScrollControlIntoView(homeTransfer);
        var progress=new Progress<string>(value=>{if(preparation==operation&&!operation.IsCancellationRequested){activity=value;UpdateActivityView();}});
        try{
            int count=await Task.Run(()=>Vanilla.RepairPackMods(root,instance,((IProgress<string>)progress).Report,operation.Token));
            activity=count==0?"Mods originais do manifesto verificados.":"Mods originais reparados: "+count+".";
        }catch(Exception ex){activity=operation.IsCancellationRequested?"Reparo cancelado.":ErrorText(ex);}
        finally{busy=canCancel=false;preparation=null;operation.Dispose();if(current=="Downloads")Go(current);EndHomeTransfer(true);}
    }
}
