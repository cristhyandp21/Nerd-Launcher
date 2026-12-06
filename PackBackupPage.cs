using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ManagePackBackups(Instance original)
    {
        if(busy||signingIn)return;
        string folder=Vanilla.SafePath(root,"pack-backups/"+original.Id);
        string selected=null; Instance successor=null; bool restore=false;
        var fields=Column();
        using(var dialog=Dialog("Nerd Smart Backup",fields)){
            dialog.ClientSize=new Size(680,580);
            var hero=Card(570);
            hero.Controls.Add(LabelText("HISTÓRICO  /  PACK MANAGER",10,Blue,true));
            hero.Controls.Add(LabelText(original.Name,20,Ink,true,530));
            hero.Controls.Add(LabelText("Recupere uma versão anterior sem substituir seus mundos atuais.",11,Muted,false,530));
            fields.Controls.Add(hero);
            var archives=new StyledComboBox{Width=530,BackColor=Surface,ForeColor=Ink};
            Field(fields,"Backup diferencial",archives);
            var status=LabelText("Consultando backups locais...",11,Muted,false,530);fields.Controls.Add(status);
            var info=Card(570);
            var detail=LabelText("Selecione um backup para ver os detalhes.",11,Ink,false,530);info.Controls.Add(detail);fields.Controls.Add(info);
            var action=Btn("Restaurar cópia",()=>{restore=true;dialog.DialogResult=DialogResult.OK;},true);action.Width=200;action.Enabled=false;
            var close=Btn("Fechar",()=>dialog.DialogResult=DialogResult.Cancel);dialog.CancelButton=close;
            fields.Controls.Add(Row(action,close));
            FileInfo[] files=new FileInfo[0];int generation=0;
            archives.SelectedIndexChanged+=async(s,e)=>{
                int request=++generation;
                action.Enabled=false;selected=null;successor=null;
                int index=archives.SelectedIndex;if(index<0||index>=files.Length)return;
                var file=files[index];detail.Text="Verificando índice local...";
                try{
                    var manifest=await Task.Run(()=>Vanilla.GetPackBackupIndex(file.FullName));
                    if(dialog.IsDisposed||request!=generation)return;
                    if(manifest.OriginalId!=original.Id)throw new IOException("Backup pertence a outro perfil.");
                    successor=data.Instances.FirstOrDefault(x=>x.Id==manifest.SuccessorId);
                    selected=file.FullName;
                    detail.Text=manifest.Files.Count+" arquivos • "+manifest.Files.Count(x=>x.Stored)+" no ZIP\n"+(file.Length/1048576d).ToString("0.00")+" MiB em disco\n"+(manifest.Files.Sum(x=>x.Size)/1048576d).ToString("0.00")+" MiB estimados para restaurar.";
                    if(successor==null)detail.Text+="\nPerfil sucessor indisponível.";
                    action.Enabled=successor!=null;
                }catch(Exception ex){if(!dialog.IsDisposed&&request==generation)detail.Text=ErrorText(ex);}
            };
            dialog.Shown+=async(s,e)=>{
                try{
                    files=await Task.Run(()=>{
                        Vanilla.RejectLinkedPath(folder);
                        return Directory.Exists(folder)?new DirectoryInfo(folder).EnumerateFiles("*.zip").OrderByDescending(x=>x.LastWriteTimeUtc).Take(50).ToArray():new FileInfo[0];
                    });
                    if(dialog.IsDisposed)return;
                    archives.Items.AddRange(files.Select(x=>(object)(x.LastWriteTime.ToString("dd/MM/yyyy HH:mm")+" • "+(x.Length/1048576d).ToString("0.00")+" MiB")).ToArray());
                    status.Text=files.Length==0?"Nenhum backup criado para este perfil.":files.Length+" backups recentes.";
                    if(files.Length>0)archives.SelectedIndex=0;
                }catch(Exception ex){if(!dialog.IsDisposed)status.Text=ErrorText(ex);}
            };
            if(dialog.ShowDialog(this)!=DialogResult.OK||!restore||selected==null||successor==null)return;
        }
        RestorePackProfile(original,successor,selected);
    }
    private async void RestorePackProfile(Instance original,Instance successor,string archive)
    {
        if(busy||signingIn||!data.Instances.Contains(original)||!data.Instances.Contains(successor))return;
        if(PopupMessage(this,"Restaurar os arquivos do backup em uma nova instância? Nenhuma instalação existente será substituída. Feche jogos abertos externamente.","Restaurar backup",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        var operation=new CancellationTokenSource();busy=canCancel=true;preparation=operation;
        activity="Restaurando backup de "+original.Name;BeginHomeTransfer(original.Name);Go("Downloads");
        IProgress<string> progress=new Progress<string>(v=>{if(preparation==operation&&!operation.IsCancellationRequested){activity=v;UpdateActivityView();}});
        try{
            string id=Guid.NewGuid().ToString("N");
            await Task.Run(()=>Vanilla.RestoreCompactPackBackup(root,archive,original,successor,id,progress.Report,operation.Token));
            string suffix=" (restaurado)";
            var created=new Instance{Id=id,Name=original.Name.Substring(0,Math.Min(original.Name.Length,48-suffix.Length))+suffix,GameVersion=original.GameVersion,Loader=original.Loader,LoaderVersion=original.LoaderVersion,PackProjectId=original.PackProjectId,PackReleaseId=original.PackReleaseId,PackVersion=original.PackVersion,PackProvider=original.PackProvider,Memory=original.Memory}; InstancePackArt.Copy(root,original,created);
            data.Instances.Insert(0,created);
            try{PersistTrayPreferences();}catch{data.Instances.Remove(created);throw;}
            activity="Backup restaurado em nova instância.";
        }catch(Exception ex){activity=operation.IsCancellationRequested?"Restauração cancelada.":ErrorText(ex);}
        finally{busy=canCancel=false;preparation=null;operation.Dispose();Go("Downloads");EndHomeTransfer(true);}
    }
}
