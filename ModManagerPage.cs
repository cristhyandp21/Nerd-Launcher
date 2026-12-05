using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ManageMods(Instance instance,string testRoot=null)
    {
        if(busy)return; string storage=testing&&testRoot!=null?testRoot:root;
        if(string.IsNullOrEmpty(instance.Loader)){PopupMessage(this,"Mods precisam de uma instância com Fabric, Quilt, Forge ou NeoForge.");return;}
        var fields=Column();
        using(var dialog=Dialog("Gerenciar mods",fields)){
            var cancellation=new CancellationTokenSource();var token=cancellation.Token;
            dialog.ClientSize=new Size(720,650);
            fields.Controls.Add(LabelText(instance.Name,18,Ink,true,600));
            fields.Controls.Add(LabelText("Minecraft "+instance.GameVersion+" · "+Vanilla.LoaderName(instance.Loader)+" "+instance.LoaderVersion,11,Blue,false,600));
            fields.Controls.Add(LabelText("Mods executam código de terceiros. Para verificar compatibilidade, o launcher consulta hashes dos JARs no Modrinth. Remoções e substituições preservam backups.",10,Muted,false,600));
            var inventoryTitle=LabelText("Mods instalados",14,Ink,true);fields.Controls.Add(inventoryTitle);
            var inventory=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            fields.Controls.Add(inventory);
            var modState=LabelText("",10,Muted,false,600);fields.Controls.Add(modState);
            var toggle=Btn("Ativar / desativar",null);var remove=Btn("Remover",null);var update=Btn("Ver atualizações",null);
            fields.Controls.Add(Row(toggle,remove,update));
            fields.Controls.Add(LabelText("Buscar no Modrinth",14,Ink,true));
            var term=Input(360,100);var search=Btn("Buscar",null,true);fields.Controls.Add(Row(term,search));
            var results=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            Field(fields,"Projeto",results);
            var detail=LabelText("",10,Muted,false,600);fields.Controls.Add(detail);
            var versions=new StyledComboBox{Width=600,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            Field(fields,"Versão compatível",versions);
            var status=LabelText("Busque um mod ou selecione um instalado.",10,Blue,false,600);fields.Controls.Add(status);
            var bar=new NerdProgress(600);bar.Visible=false;fields.Controls.Add(bar);
            var install=Btn("Instalar versão",null,true);var close=Btn("Fechar",()=>dialog.Close());
            fields.Controls.Add(Row(install,close));dialog.CancelButton=close;
            bool working=false,closed=false;
            Action controls=()=>{
                var mod=inventory.SelectedItem as Vanilla.LocalMod;
                bool editable=mod!=null&&(string.IsNullOrEmpty(instance.PackReleaseId)||mod.Managed!=null);
                inventory.Enabled=term.Enabled=search.Enabled=results.Enabled=versions.Enabled=!working;
                toggle.Enabled=remove.Enabled=!working&&editable;
                update.Enabled=!working&&mod!=null&&mod.Managed!=null&&mod.Enabled;
                install.Enabled=!working&&versions.SelectedItem is Vanilla.ModVersion;
                toggle.Text=mod!=null&&!mod.Enabled?"Ativar":"Desativar";
                modState.Text=mod==null?"Nenhum mod selecionado.":editable?(mod.Managed!=null?"Gerenciado pelo Nerd Launcher":"Arquivo local · compatibilidade não garantida"):"Mod original do pacote · protegido";
            };
            Action refresh=()=>{
                var list=Vanilla.ListMods(storage,instance); inventoryTitle.Text="Mods instalados · "+list.Count+" ("+list.Count(m=>m.Enabled)+" ativos)";inventory.Items.Clear();inventory.Items.AddRange(list.Cast<object>().ToArray());
                if(inventory.Items.Count>0)inventory.SelectedIndex=0;controls();
            };
            Func<string,Func<Task>,Task> run=async(message,action)=>{
                if(working||busy||dialog.IsDisposed)return;
                working=busy=true;status.Text=message;bar.Visible=true;bar.SetStatus(message);controls();
                try{await action();}
                catch(Exception ex){if(!dialog.IsDisposed)status.Text=token.IsCancellationRequested?"Operação cancelada.":ErrorText(ex);}
                finally{working=busy=false;if(!dialog.IsDisposed){bar.Visible=false;controls();}if(closed)cancellation.Dispose();}
            };
            dialog.FormClosed+=(s,e)=>{closed=true;if(working)cancellation.Cancel();else cancellation.Dispose();};
            inventory.SelectedIndexChanged+=(s,e)=>controls();versions.SelectedIndexChanged+=(s,e)=>controls();
            Func<string,Task> getVersions=async id=>{
                var list=await Task.Run(()=>Vanilla.ModVersions(id,instance));
                if(dialog.IsDisposed)return;
                versions.Items.Clear();versions.Items.AddRange(list.Cast<object>().ToArray());
                if(list.Length>0)versions.SelectedIndex=0;
                status.Text=list.Length+" versões compatíveis.";
            };
            results.SelectedIndexChanged+=async(s,e)=>{
                var selected=results.SelectedItem as Pack;if(working||selected==null)return;
                detail.Text=selected.Description;versions.Items.Clear();
                await run("Consultando versões…",()=>getVersions(selected.Id));
            };
            search.Click+=async(s,e)=>{
                string query=term.Text.Trim();
                await run("Buscando mods compatíveis…",async()=>{
                    var found=await Task.Run(()=>Vanilla.SearchMods(query,instance));
                    if(dialog.IsDisposed)return;
                    results.Items.Clear();versions.Items.Clear();results.Items.AddRange(found.Cast<object>().ToArray());
                    if(found.Length==0){detail.Text="";status.Text="Nenhum mod encontrado.";return;}
                    results.SelectedIndex=0;detail.Text=found[0].Description;await getVersions(found[0].Id);
                });
            };
            term.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;search.PerformClick();}};
            update.Click+=async(s,e)=>{
                var mod=inventory.SelectedItem as Vanilla.LocalMod;if(mod==null||mod.Managed==null)return;
                await run("Consultando versões compatíveis…",async()=>{
                    results.Items.Clear();versions.Items.Clear();detail.Text=mod.Name;await getVersions(mod.Managed.Project);if(!dialog.IsDisposed){var available=versions.Items.Cast<Vanilla.ModVersion>().ToArray();var installed=available.FirstOrDefault(v=>v.Id==mod.Managed.Version);status.Text=available.Length==0?"Nenhuma versão disponível.":available[0].Id==mod.Managed.Version?"Você já possui a primeira versão do catálogo.":"Versão instalada: "+(installed==null?mod.Managed.Version:installed.Number)+" · primeira versão disponível: "+available[0].Number;}
                });
            };
            install.Click+=async(s,e)=>{
                var version=versions.SelectedItem as Vanilla.ModVersion;if(version==null)return;
                await run("Verificando mods e dependências…",async()=>{
                    var plan=await Task.Run(()=>Vanilla.PlanMod(storage,instance,version,token));
                    if(dialog.IsDisposed||token.IsCancellationRequested)return;
                    string names=string.Join(", ",plan.Add.Take(12).Select(v=>v.Name+" "+v.Number));
                    if(plan.Add.Count>12)names+=" e outros "+(plan.Add.Count-12);
                    if(PopupMessage(dialog,(plan.Replace==null?"Instalar ":"Substituir a versão atual e instalar ")+plan.Add.Count+" arquivo(s)? "+names+". Mods opcionais não serão instalados.","Confirmar instalação",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){status.Text="Instalação cancelada.";return;}
                    var progress=new Progress<string>(value=>{if(!dialog.IsDisposed){status.Text=value;bar.SetStatus(value);}});
                    await Task.Run(()=>Vanilla.ApplyModPlan(storage,instance,plan,((IProgress<string>)progress).Report,token));
                    if(!dialog.IsDisposed){refresh();status.Text="Mods instalados e verificados.";}
                });
            };
            Action<bool> change=async removeFile=>{
                var mod=inventory.SelectedItem as Vanilla.LocalMod;if(mod==null)return;
                if(PopupMessage(dialog,(removeFile?"Mover para backup: ":mod.Enabled?"Desativar: ":"Ativar: ")+mod.Name+"? Dependências conhecidas serão verificadas.","Confirmar alteração",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                await run("Verificando dependências…",async()=>{
                    await Task.Run(()=>Vanilla.ChangeMod(storage,instance,mod,removeFile,token));
                    if(!dialog.IsDisposed){refresh();status.Text=removeFile?"Mod removido (backup preservado).":"Estado do mod alterado.";}
                });
            };
            toggle.Click+=(s,e)=>change(false);remove.Click+=(s,e)=>change(true);
            try{refresh();}catch(Exception ex){status.Text=ErrorText(ex);controls();}
            dialog.ShowDialog(this);
        }
    }

    internal void TestModManagerUi()
    {
        var storage=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"nl-ui-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var instance=new Instance{Id=new string('f',32),Name="Instância de teste",GameVersion="1.21.1",Loader="fabric",LoaderVersion="0.19.3",Memory=4096,PackReleaseId="abcdefgh"};
        try{
            var mods=System.IO.Path.Combine(storage,"instances",instance.GameVersion,instance.Id,"mods");
            System.IO.Directory.CreateDirectory(mods);
            System.IO.File.WriteAllText(System.IO.Path.Combine(mods,"original-test.jar"),"test");
            Go("Instâncias");Application.DoEvents();
            foreach(bool visual in new[]{false,true}){
                Exception failure=null;
                using(var timer=new System.Windows.Forms.Timer{Interval=150}){
                    timer.Tick+=(s,e)=>{
                        timer.Stop();
                        try{
                            if(popups.Count!=1)throw new InvalidOperationException("Gerenciador não abriu.");
                            var layer=Controls[0];var combos=Descendants(layer).OfType<ComboBox>().ToArray();
                            if(visual){
                                if(!combos.Any(c=>c.Items.Count==2&&c.Items[0].ToString()=="Resource packs"))throw new InvalidOperationException("Categorias de recursos ausentes.");
                            }else{
                                if(!combos.Any(c=>c.Items.Count==1&&c.Items[0].ToString().Contains("original-test.jar")))throw new InvalidOperationException("Inventário não carregou.");
                                var remove=Descendants(layer).OfType<Button>().FirstOrDefault(b=>b.Text=="Remover");
                                if(remove==null||remove.Enabled)throw new InvalidOperationException("Mod original não protegido.");
                            }
                            using(var bitmap=new Bitmap(ClientSize.Width,ClientSize.Height)){
                                layer.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));
                                bitmap.Save(visual?"nerd-resources-preview.png":"nerd-mod-manager-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }catch(Exception ex){failure=ex;}
                        finally{if(popups.Count>0)popups.Peek().Close();}
                    };
                    timer.Start();if(visual)ManageVisuals(instance,storage);else ManageMods(instance,storage);
                }
                if(failure!=null)throw failure;
                if(busy||popups.Count!=0)throw new InvalidOperationException("Gerenciador não restaurou a interface.");
            }
        }finally{if(System.IO.Directory.Exists(storage))System.IO.Directory.Delete(storage,true);}
    }

}
