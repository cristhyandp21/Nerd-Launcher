using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ChooseCurseForgePack(Pack pack,string game=null,string loader=null){OpenCurseForge(null,4471,pack,game,loader);}
    private void OpenCurseForge(Instance instance=null,int initialCategory=4471,Pack preselected=null,string gameFilter=null,string loaderFilter=null)
    {
        if(busy||signingIn||!PrivacyAccepted)return;
        var fields=Column();
        using(var dialog=Dialog("CurseForge | Biblioteca",fields)){
            dialog.ClientSize=new Size(720,650);
            fields.Controls.Add(LabelText("CURSEFORGE  /  RN TEAM",11,Blue,true));
            fields.Controls.Add(LabelText("Biblioteca de conteudo",24,Ink,true));
            var category=new StyledComboBox{Width=600,BackColor=Surface,ForeColor=Ink};
            var labels=new object[]{"Modpacks","Mods","Resource packs","Shaders"};
            int[] ids={4471,6,12,6552};
            category.Items.AddRange(labels);category.SelectedIndex=Math.Max(0,System.Array.IndexOf(ids,initialCategory));Field(fields,"Categoria",category);
            var term=Input(390,100);var search=Btn("Buscar",null,true);fields.Controls.Add(Row(term,search));
            var projects=new StyledComboBox{Width=600,BackColor=Surface,ForeColor=Ink};Field(fields,"Projetos",projects);
            var detail=LabelText("",10,Muted,false,600);fields.Controls.Add(detail);
            var versions=new StyledComboBox{Width=600,BackColor=Surface,ForeColor=Ink};Field(fields,"Arquivos publicados",versions);
            var status=LabelText("Busque no catalogo oficial. A chave permanece na RN Team.",10,Blue,false,600);fields.Controls.Add(status);
            var close=Btn("Fechar",()=>dialog.Close());var page=Btn("Pagina do projeto",null);page.Enabled=false;fields.Controls.Add(Row(page,close));dialog.CancelButton=close;
            bool working=false; Dictionary<string,object>[] available=new Dictionary<string,object>[0]; var install=Btn("Instalar arquivo",null,true); install.Enabled=false; fields.Controls.Add(install); Action refreshInstall=()=>{int n=versions.SelectedIndex;install.Enabled=!working&&n>=0&&n<available.Length&&(ids[category.SelectedIndex]==4471?Vanilla.CfPackAvailable(available[n]):Vanilla.CfCanInstall(available[n],instance,ids[category.SelectedIndex]));}; versions.SelectedIndexChanged+=(s1,e1)=>refreshInstall();
            Action clear=()=>{projects.Items.Clear();versions.Items.Clear();detail.Text="";page.Enabled=false;};
            Func<Func<Task>,Task> run=async action=>{
                if(working)return;working=true;refreshInstall();category.Enabled=term.Enabled=search.Enabled=projects.Enabled=false;
                try{await action();}catch(Exception ex){if(!dialog.IsDisposed)status.Text=ErrorText(ex);}
                finally{working=false;if(!dialog.IsDisposed){category.Enabled=term.Enabled=search.Enabled=projects.Enabled=true;refreshInstall();}}
            };
            Func<Pack,Task> load=async p=>{
                versions.Items.Clear();detail.Text=p.Description;page.Enabled=true;status.Text="Consultando arquivos...";
                int c=ids[category.SelectedIndex];
                var files=await Task.Run(()=>CurseForgeCatalog.Files(p.Id,instance==null?(c==4471?gameFilter:null):instance.GameVersion,c==4471?loaderFilter:c==6&&instance!=null?instance.Loader:null));
                if(dialog.IsDisposed)return;
                available=files; versions.Items.AddRange(files.Select(f=>(object)(CurseForgeCatalog.Value(f,"displayName")+" | "+string.Join(", ",CurseForgeCatalog.Array(f,"gameVersions").OfType<string>())+" | "+(CurseForgeCatalog.DownloadAllowed(f)?"Download publicado":"Download indisponivel"))).ToArray());
                if(versions.Items.Count>0)versions.SelectedIndex=0;
                status.Text=files.Length+" arquivos publicados. Selecione um arquivo compativel.";
            };
            projects.SelectedIndexChanged+=async(s,e)=>{var p=projects.SelectedItem as Pack;if(p!=null&&!working)await run(()=>load(p));};
            category.SelectedIndexChanged+=(s,e)=>{if(!working)clear();};
            search.Click+=async(s,e)=>{string q=term.Text.Trim();int c=ids[category.SelectedIndex];await run(async()=>{
                clear();status.Text="Buscando no CurseForge...";
                var found=await Task.Run(()=>CurseForgeCatalog.Search(q,c,instance==null?(c==4471?gameFilter:null):instance.GameVersion,c==4471?loaderFilter:c==6&&instance!=null?instance.Loader:null));
                if(dialog.IsDisposed)return;projects.Items.AddRange(found.Cast<object>().ToArray());
                if(found.Length==0){status.Text="Nenhum resultado.";return;}projects.SelectedIndex=0;await load(found[0]);
            });};
            term.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;search.PerformClick();}};
            page.Click+=(s,e)=>{var p=projects.SelectedItem as Pack;if(p!=null&&CurseForgeCatalog.Id(p.Id)){if(CurseForgeCatalog.ValidPage(p.PageUrl))OpenUrl(p.PageUrl);};};
            var cancellation=new System.Threading.CancellationTokenSource(); dialog.FormClosed+=(s,e)=>cancellation.Cancel(); install.Click+=async(s,e)=>{int n=versions.SelectedIndex;if(n<0||n>=available.Length)return;var f=available[n];int c=ids[category.SelectedIndex];if(PopupMessage(dialog,"Instalar "+CurseForgeCatalog.Value(f,"fileName")+"? Dependencias obrigatorias serao instaladas. Arquivos de terceiros podem executar codigo.","Confirmar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await run(async()=>{busy=true;try{var progress=new Progress<string>(v=>{if(!dialog.IsDisposed)status.Text=v;});if(c==4471){var pack=projects.SelectedItem as Pack; if(pack==null)return; var profile=await Task.Run(()=>Vanilla.CfInstallCatalogPack(root,pack,f,data.Memory,((IProgress<string>)progress).Report,cancellation.Token,RequestCfManual)); data.Instances.Insert(0,profile); try{PersistTrayPreferences();}catch{data.Instances.Remove(profile);throw;} }else await Task.Run(()=>Vanilla.CfInstallResolved(root,instance,c,f,((IProgress<string>)progress).Report,cancellation.Token));if(!dialog.IsDisposed)status.Text="Arquivo instalado e verificado.";}finally{busy=false;}});}; if(preselected!=null)dialog.Shown+=async(s,e)=>{await run(async()=>{projects.Items.Add(preselected);projects.SelectedIndex=0;term.Text=preselected.Title;await load(preselected);});}; dialog.ShowDialog(this);
        }
    }
}
