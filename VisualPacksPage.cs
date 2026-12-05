using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ManageVisuals(Instance instance,string testRoot=null)
    {
        if(busy)return; string storage=testing&&testRoot!=null?testRoot:root;
        var fields=Column();
        using(var dialog=Dialog("Recursos e shaders",fields)){
            dialog.ClientSize=new Size(720,650);
            var cancellation=new CancellationTokenSource();var token=cancellation.Token;
            fields.Controls.Add(LabelText(instance.Name+" · Minecraft "+instance.GameVersion,16,Ink,true,600));
            fields.Controls.Add(LabelText("Arquivos ZIP ficam disponíveis para seleção dentro do jogo. Shaders precisam de um carregador compatível (por exemplo, Iris ou OptiFine). Dependências adicionais não são instaladas automaticamente nesta seção.",10,Muted,false,600));
            var category=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            category.Items.AddRange(new object[]{"Resource packs","Shaders"});category.SelectedIndex=0;
            Field(fields,"Categoria",category);
            Func<string> kind=()=>category.SelectedIndex==0?"resourcepack":"shader";
            var local=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};Field(fields,"Instalados",local);
            var toggle=Btn("Desativar",null);var remove=Btn("Remover",null);fields.Controls.Add(Row(toggle,remove));
            var term=Input(360,100);var search=Btn("Buscar",null,true);fields.Controls.Add(Row(term,search));
            var projects=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};Field(fields,"Projeto",projects);
            var versions=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};Field(fields,"Versão publicada",versions);
            var status=LabelText("Busque um recurso para instalar.",10,Blue,false,600);fields.Controls.Add(status);
            var bar=new NerdProgress(600);bar.Visible=false;fields.Controls.Add(bar);
            var install=Btn("Instalar ZIP",null,true);var close=Btn("Fechar",()=>dialog.Close());fields.Controls.Add(Row(install,close));dialog.CancelButton=close;
            bool working=false,closed=false;
            Action controls=()=>{
                category.Enabled=local.Enabled=term.Enabled=search.Enabled=projects.Enabled=versions.Enabled=!working;
                var selected=local.SelectedItem as Vanilla.LocalVisual;
                toggle.Enabled=remove.Enabled=!working&&selected!=null;
                toggle.Text=selected!=null&&!selected.Enabled?"Ativar":"Desativar";
                install.Enabled=!working&&versions.SelectedItem is Vanilla.VisualVersion;
            };
            Action refresh=()=>{
                local.Items.Clear();local.Items.AddRange(Vanilla.ListVisuals(storage,instance,kind()).Cast<object>().ToArray());if(local.Items.Count>0)local.SelectedIndex=0;controls();
            };
            Func<string,Func<Task>,Task> run=async(message,action)=>{
                if(working||busy||dialog.IsDisposed)return;
                working=busy=true;status.Text=message;bar.Visible=true;bar.SetStatus(message);controls();
                try{await action();}
                catch(Exception ex){if(!dialog.IsDisposed)status.Text=token.IsCancellationRequested?"Operação cancelada.":ErrorText(ex);}
                finally{working=busy=false;if(!dialog.IsDisposed){bar.Visible=false;controls();}if(closed)cancellation.Dispose();}
            };
            dialog.FormClosed+=(s,e)=>{closed=true;if(working)cancellation.Cancel();else cancellation.Dispose();};
            local.SelectedIndexChanged+=(s,e)=>controls();versions.SelectedIndexChanged+=(s,e)=>controls();
            category.SelectedIndexChanged+=(s,e)=>{
                if(working)return;projects.Items.Clear();versions.Items.Clear();try{refresh();status.Text="Categoria alterada.";}catch(Exception ex){status.Text=ErrorText(ex);}
            };
            Func<string,string,Task> getVersions=async(id,type)=>{
                var found=await Task.Run(()=>Vanilla.VisualVersions(id,instance,type));
                if(dialog.IsDisposed)return;versions.Items.Clear();versions.Items.AddRange(found.Cast<object>().ToArray());if(found.Length>0)versions.SelectedIndex=0;status.Text=found.Length+" versões para Minecraft "+instance.GameVersion+".";
            };
            projects.SelectedIndexChanged+=async(s,e)=>{
                var project=projects.SelectedItem as Pack;if(working||project==null)return;
                string type=kind();versions.Items.Clear();await run("Consultando versões…",()=>getVersions(project.Id,type));
            };
            search.Click+=async(s,e)=>{
                string type=kind(),query=term.Text.Trim();
                await run("Buscando recursos…",async()=>{
                    var found=await Task.Run(()=>Vanilla.SearchVisuals(query,instance,type));
                    if(dialog.IsDisposed)return;
                    projects.Items.Clear();versions.Items.Clear();projects.Items.AddRange(found.Cast<object>().ToArray());
                    if(found.Length==0){status.Text="Nenhum resultado.";return;}
                    projects.SelectedIndex=0;await getVersions(found[0].Id,type);
                });
            };
            term.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;search.PerformClick();}};
            install.Click+=async(s,e)=>{
                var version=versions.SelectedItem as Vanilla.VisualVersion;if(version==null)return;string type=kind();
                string warning=version.Required>0?" Há "+version.Required+" dependência(s) obrigatória(s) publicada(s); instale-as manualmente.":"";
                if(PopupMessage(dialog,"Instalar "+version.Number+"?"+warning+" O recurso deverá ser selecionado dentro do jogo.","Confirmar instalação",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                await run("Baixando recurso…",async()=>{
                    var progress=new Progress<string>(value=>{if(!dialog.IsDisposed){status.Text=value;bar.SetStatus(value);}});
                    await Task.Run(()=>Vanilla.InstallVisual(storage,instance,type,version,((IProgress<string>)progress).Report,token));
                    if(!dialog.IsDisposed){refresh();status.Text="Recurso instalado e verificado.";}
                });
            };
            Action<bool> change=async erase=>{
                var selected=local.SelectedItem as Vanilla.LocalVisual;if(selected==null)return;
                string type=kind();if(PopupMessage(dialog,(erase?"Mover para backup: ":"Alterar disponibilidade: ")+selected.Name+"?","Confirmar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                await run("Alterando recurso…",async()=>{
                    await Task.Run(()=>Vanilla.ChangeVisual(storage,instance,type,selected,erase));
                    if(!dialog.IsDisposed){refresh();status.Text=erase?"Recurso movido para backup.":"Disponibilidade alterada.";}
                });
            };
            toggle.Click+=(s,e)=>change(false);remove.Click+=(s,e)=>change(true);
            try{refresh();}catch(Exception ex){status.Text=ErrorText(ex);controls();}
            dialog.ShowDialog(this);
        }
    }
}
