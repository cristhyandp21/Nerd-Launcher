using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

internal static partial class Vanilla
{
    internal sealed class PackDelta {
        internal List<PackFile> Add=new List<PackFile>(), Remove=new List<PackFile>();
        internal int Reused;
        internal long Bytes;
    }
    internal static PackDelta ComparePackMods(PackManifest before,PackManifest after){
        var result=new PackDelta();
        var old=before.Files.Where(IsPackJar).ToDictionary(f=>f.Path,StringComparer.OrdinalIgnoreCase);
        var next=after.Files.Where(IsPackJar).ToDictionary(f=>f.Path,StringComparer.OrdinalIgnoreCase);
        foreach(var f in next.Values){
            PackFile prior;
            if(old.TryGetValue(f.Path,out prior)&&prior.Sha512==f.Sha512&&prior.Sha1==f.Sha1&&prior.Size==f.Size){result.Reused++;continue;}
            result.Add.Add(f);result.Bytes+=f.Size;
        }
        foreach(var f in old.Values){PackFile replacement;if(!next.TryGetValue(f.Path,out replacement)||replacement.Sha512!=f.Sha512||replacement.Sha1!=f.Sha1||replacement.Size!=f.Size)result.Remove.Add(f);}
        return result;
    }
    private static bool IsPackJar(PackFile f){return f.Path.StartsWith("mods/",StringComparison.OrdinalIgnoreCase)&&ModFilename(f.Path.Substring(5));}
    private static PackManifest InspectPack(string archive,PackRelease release){
        using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            if(zip.Entries.Count>15000||zip.Entries.Count(e=>e.FullName=="modrinth.index.json")!=1)throw new IOException("Invalid pack index.");
            return ReadPackManifest(Utf8.GetBytes(ReadZipText(zip,"modrinth.index.json")),release);
        }
    }
    internal static PackDelta PreviewPackDelta(string root,Instance instance,PackRelease target,Action<string> report,CancellationToken token){
        if(!ModId(instance.PackProjectId)||!ModId(instance.PackReleaseId)||target==null||!ModId(target.Id))throw new IOException("Invalid pack profile.");
        DateTime? cached;var versions=ModrinthCatalog.Versions(root,instance.PackProjectId,out cached);
        var old=versions.FirstOrDefault(v=>v.Id==instance.PackReleaseId);
        var next=versions.FirstOrDefault(v=>v.Id==target.Id);
        if(old==null||next==null)throw new IOException("Version unavailable.");
        var pack=new Pack{Id=instance.PackProjectId,Title=instance.Name};
        var before=InspectPack(SavePack(root,pack,old,report,token),old);
        var after=InspectPack(SavePack(root,pack,next,report,token),next);
        return ComparePackMods(before,after);
    }
    internal static void TestPackManager(){
        var a=new PackFile{Path="mods/a.jar",Sha512="a",Sha1="a",Size=10};
        var b=new PackFile{Path="mods/b.jar",Sha512="b",Sha1="b",Size=20};
        var c=new PackFile{Path="mods/a.jar",Sha512="c",Sha1="c",Size=30};
        var old=new PackManifest();old.Files.Add(a);old.Files.Add(b);
        var next=new PackManifest();next.Files.Add(c);next.Files.Add(b);
        var d=ComparePackMods(old,next);
        if(d.Add.Count!=1||d.Remove.Count!=1||d.Reused!=1||d.Bytes!=30)throw new IOException("Pack delta mismatch.");
    }
}
internal sealed partial class Dashboard
{
    private void ManagePack(Instance instance){
        if(busy||signingIn)return;
        var fields=Column();
        using(var dialog=Dialog("Nerd Pack Manager",fields)){
            dialog.ClientSize=new Size(680,580);
            fields.Controls.Add(LabelText(instance.Name,19,Ink,true,550));
            fields.Controls.Add(LabelText("Versao instalada: "+instance.PackVersion,12,Blue,true));
            var versions=new StyledComboBox{Width=530,BackColor=Surface,ForeColor=Ink};
            Field(fields,"Versoes do Modrinth",versions);
            var status=LabelText("Consultando catalogo oficial...",11,Muted,false,540);
            fields.Controls.Add(status);
            fields.Controls.Add(LabelText("Atualize com backup para copiar mundos e configuracoes ou instale uma versao separada. O cache verificado e reutilizado.",11,Muted,false,540));
            PackRelease selected=null;bool repair=false,migrate=false,backups=false;
            var install=Btn("Instalar outra versao",()=>{selected=versions.SelectedItem as PackRelease;if(selected!=null)dialog.DialogResult=DialogResult.OK;},true);
            var update=Btn("Atualizar com backup",()=>{selected=versions.SelectedItem as PackRelease;migrate=true;if(selected!=null)dialog.DialogResult=DialogResult.OK;},true);var compare=Btn("Comparar mods",null);update.Enabled=install.Enabled=compare.Enabled=false;
            versions.SelectedIndexChanged+=(s,e)=>{update.Enabled=install.Enabled=compare.Enabled=versions.SelectedItem is PackRelease;};
            compare.Click+=async(s,e)=>{
                var target=versions.SelectedItem as PackRelease;if(target==null)return;
                update.Enabled=compare.Enabled=install.Enabled=versions.Enabled=false;
                status.Text="Verificando manifestos...";
                try{
                    var delta=await Task.Run(()=>Vanilla.PreviewPackDelta(root,instance,target,x=>{},CancellationToken.None));
                    if(!dialog.IsDisposed)status.Text=delta.Reused+" mods iguais | "+delta.Add.Count+" novos/alterados | "+delta.Remove.Count+" removidos/substituidos | "+(delta.Bytes/1048576d).ToString("0.##")+" MiB de mods alterados (antes do cache).";
                }catch(Exception ex){if(!dialog.IsDisposed)status.Text=ErrorText(ex);}
                finally{if(!dialog.IsDisposed){update.Enabled=compare.Enabled=install.Enabled=versions.Enabled=true;}}
            };
            fields.Controls.Add(Row(compare,install,update));
            fields.Controls.Add(Row(Btn("Reparar mods originais",()=>{repair=true;dialog.DialogResult=DialogResult.OK;}),Btn("Histórico de backups",()=>{backups=true;dialog.DialogResult=DialogResult.OK;}),Btn("Fechar",()=>dialog.DialogResult=DialogResult.Cancel)));
            dialog.Shown+=async(s,e)=>{
                try{
                    DateTime? cached=null;
                    var releases=await Task.Run(()=>ModrinthCatalog.Versions(root,instance.PackProjectId,out cached));
                    if(dialog.IsDisposed)return;
                    versions.Items.AddRange(releases.Where(v=>v.Id!=instance.PackReleaseId&&v.Games.Any(g=>v.Loaders.Any(l=>Vanilla.LoaderGameSupported(l,g)))).ToArray());
                    if(versions.Items.Count>0)versions.SelectedIndex=0;
                    status.Text=versions.Items.Count+" versoes disponiveis"+(cached.HasValue?" (catalogo em cache).":".");
                }catch(Exception ex){if(!dialog.IsDisposed)status.Text=ErrorText(ex);}
            };
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            if(backups)ManagePackBackups(instance);else if(repair)RepairOriginalMods(instance);
            else if(migrate&&selected!=null)UpdatePackProfile(instance,selected);else if(selected!=null)InstallModpack(new Pack{Id=instance.PackProjectId,Title=instance.Name},selected,false);
        }
    }
}
