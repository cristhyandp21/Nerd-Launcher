using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;

internal static partial class Vanilla {
    internal sealed class CfManualFile {
        internal string Project,Id,Name,FileName,Page,Hash;
        internal long Size; internal bool CanSkipVisual;
        public override string ToString(){return Name+" ("+Id+")";}
    }
    private static bool CfCanSkipVisual(int category,string filename,string project,IEnumerable<Dictionary<string,object>> packFiles){
        if((category!=12&&category!=6552)||!VisualFilename(filename)||!CurseForgeCatalog.Id(project))return false;
        // Never omit a visual file that another included file declares as required.
        return !packFiles.SelectMany(f=>CurseForgeCatalog.Array(f,"dependencies").Select(Object)).Any(d=>CfValue(d,"modId")==project&&CfValue(d,"relationType")=="3");
    }
    private static bool CfCanContinueManual(string root,IEnumerable<CfManualFile> missing){
        return missing.All(f=>f.CanSkipVisual||CfManualReady(root,f));
    }
    private static int CfFinishManual(string root,Dictionary<string,CfManualFile> missing,Dictionary<string,CfSource> sources,List<KeyValuePair<string,Dictionary<string,object>>> plan,CancellationToken token){
        int skipped=0;
        foreach(var pair in missing){
            token.ThrowIfCancellationRequested();
            if(CfManualReady(root,pair.Value))sources.Add(pair.Key,CfManualSource(root,pair.Value));
            else if(pair.Value.CanSkipVisual&&(pair.Key.StartsWith("resourcepacks/",StringComparison.Ordinal)||pair.Key.StartsWith("shaderpacks/",StringComparison.Ordinal))&&VisualFilename(pair.Value.FileName)){
                if(plan.RemoveAll(v=>v.Key==pair.Key)!=1)throw new IOException("Plano de instalação inconsistente.");
                skipped++;
            }else throw new IOException("Arquivo obrigatório ainda não importado: "+pair.Value.FileName);
        }
        return skipped;
    }
    private static CfManualFile CfManualRequest(Dictionary<string,object> f,Dictionary<string,object> meta){
        string project=CfValue(f,"modId"),id=CfValue(f,"id"),hash=CfHash(f,1);
        if(!CurseForgeCatalog.Id(project)||!CurseForgeCatalog.Id(id)||CfValue(meta,"id")!=project||CfValue(meta,"gameId")!="432"||!Regex.IsMatch(hash??"",@"\A[a-f0-9]{40}\z"))throw new IOException("Metadados de importação inválidos.");
        long size=Convert.ToInt64(f["fileLength"]);if(size<=0||size>PackFileLimit)throw new IOException("Tamanho inválido.");
        object links;string page=null;
        if(meta.TryGetValue("links",out links)&&links is Dictionary<string,object>){
            string url=CfValue(Object(links),"websiteUrl");
            if(CurseForgeCatalog.ValidPage(url)&&Regex.IsMatch(new Uri(url).AbsolutePath,@"/minecraft/(mc-mods|texture-packs|shaders|modpacks)/[a-zA-Z0-9_-]+/?\z"))page=url.TrimEnd('/')+"/files/"+id;
        }
        return new CfManualFile{Project=project,Id=id,Name=CfValue(meta,"name"),FileName=CfValue(f,"fileName"),Hash=hash,Size=size,Page=page};
    }
    private static string CfManualPath(string root,CfManualFile file){
        if(!CurseForgeCatalog.Id(file.Project)||!CurseForgeCatalog.Id(file.Id)||!Regex.IsMatch(file.Hash??"",@"\A[a-f0-9]{40}\z"))throw new IOException("Identificador de importação inválido.");
        return SafePath(root,"curseforge-manual/"+file.Project+"/"+file.Id+"/"+file.Hash);
    }
    internal static bool CfManualReady(string root,CfManualFile file){return CfValid(CfManualPath(root,file),file.Size,file.Hash);}
    internal static int CfManualImport(string root,CfManualFile[] files,string[] paths,CancellationToken token){
        int imported=0;
        foreach(string path in paths){
            token.ThrowIfCancellationRequested();RejectLinkedPath(path);
            if(!File.Exists(path))continue;
            var size=new FileInfo(path).Length;
            foreach(var file in files.Where(f=>f.Size==size)){
                token.ThrowIfCancellationRequested();
                if(CfManualReady(root,file)||!CfValid(path,file.Size,file.Hash))continue;
                string dest=CfManualPath(root,file);Directory.CreateDirectory(Path.GetDirectoryName(dest));RejectLinkedPath(dest);
                string temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
                try{
                    using(var input=File.OpenRead(path))using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))Copy(input,output,file.Size,token);
                    if(!CfValid(temp,file.Size,file.Hash))throw new IOException("Arquivo alterado durante a importação.");
                    token.ThrowIfCancellationRequested();Commit(temp,dest);imported++;
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
        return imported;
    }
    private static CfSource CfManualSource(string root,CfManualFile file){
        if(!CfManualReady(root,file))throw new IOException("Arquivo obrigatório ainda não importado: "+file.FileName);
        return new CfSource{LocalPath=CfManualPath(root,file)};
    }
    internal static void TestCfVisualLive(string archive){
        string root=Path.Combine(Path.GetTempPath(),"rn-cf-visual-live-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try{
            var meta=Object(CurseForgeCatalog.Read("mods/490660/files/8448820")["data"]);
            if(!CfValid(archive,Convert.ToInt64(meta["fileLength"]),CfHash(meta,1)))throw new IOException("DeceasedCraft archive hash mismatch.");
            var result=CfInstallPackArchive(root,archive,"490660","8448820","DeceasedCraft","5.10.17",4096,Console.WriteLine,CancellationToken.None,null,true,(missing,token)=>{
                foreach(var f in missing)Console.WriteLine("PENDING "+f.Id+" "+f.Name+" visual="+f.CanSkipVisual);
                if(missing.Any(f=>!f.CanSkipVisual))throw new IOException("Required nonvisual file still missing.");
                return true;
            });
            Console.WriteLine("PASS verified preflight, omitted visuals="+result.SkippedClientVisuals);
        }finally{Directory.Delete(root,true);}
    }
    internal static void TestCfManual(){
        string root=Path.Combine(Path.GetTempPath(),"rn-cf-manual-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string source=Path.Combine(root,"download.zip"),wrong=Path.Combine(root,"wrong.zip");File.WriteAllText(source,"original");File.WriteAllText(wrong,"modified");
            string hash;using(var s=File.OpenRead(source))using(var sha=System.Security.Cryptography.SHA1.Create())hash=Hex(sha.ComputeHash(s));
            var f=new CfManualFile{Project="1379982",Id="7194089",Name="Fixture",FileName="download.zip",Hash=hash,Size=new FileInfo(source).Length};
            if(CfManualReady(root,f)||CfManualImport(root,new[]{f},new[]{wrong},CancellationToken.None)!=0||CfManualReady(root,f))throw new IOException("Wrong manual file accepted.");
            if(CfManualImport(root,new[]{f},new[]{source},CancellationToken.None)!=1||!CfManualReady(root,f))throw new IOException("Manual import failed.");
            if(CfManualSource(root,f).LocalPath!=CfManualPath(root,f)||CfManualImport(root,new[]{f},new[]{source},CancellationToken.None)!=0)throw new IOException("Manual cache reuse failed.");
                        File.WriteAllText(CfManualPath(root,f),"modified");if(CfManualReady(root,f))throw new IOException("Tampered cache accepted.");
            var empty=new Dictionary<string,object>[0];
            if(!CfCanSkipVisual(12,"visual.zip","1379982",empty)||!CfCanSkipVisual(6552,"shader.zip","1379982",empty)||CfCanSkipVisual(6,"client.jar","1379982",empty)||CfCanSkipVisual(12,"client.jar","1379982",empty))throw new IOException("Visual classification failed.");
            var dependency=new Dictionary<string,object>{{"dependencies",new object[]{new Dictionary<string,object>{{"modId","1379982"},{"relationType",3}}}}};
            if(CfCanSkipVisual(12,"visual.zip","1379982",new[]{dependency}))throw new IOException("Required visual dependency skipped.");
            var pending=new Dictionary<string,CfManualFile>{{"resourcepacks/visual.zip",f}};
            var sources=new Dictionary<string,CfSource>();var plan=new List<KeyValuePair<string,Dictionary<string,object>>>{new KeyValuePair<string,Dictionary<string,object>>("resourcepacks/visual.zip",new Dictionary<string,object>())};
            if(CfCanContinueManual(root,new[]{f}))throw new IOException("Missing mandatory file allowed.");
            bool blocked=false;try{CfFinishManual(root,pending,sources,plan,CancellationToken.None);}catch(IOException){blocked=true;}if(!blocked||plan.Count!=1)throw new IOException("Mandatory file omitted.");
            f.CanSkipVisual=true;if(!CfCanContinueManual(root,new[]{f})||CfFinishManual(root,pending,sources,plan,CancellationToken.None)!=1||plan.Count!=0||sources.Count!=0)throw new IOException("Visual omission failed.");
            var required=new CfManualFile{Project="1379982",Id="7194090",FileName="client.jar",Hash=hash,Size=f.Size};
            if(CfCanContinueManual(root,new[]{f,required}))throw new IOException("Mixed mandatory and visual files bypassed.");
        }finally{Directory.Delete(root,true);}
    }
}
internal sealed partial class Dashboard {
    private bool RequestCfManual(Vanilla.CfManualFile[] missing,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(IsDisposed||!IsHandleCreated)return false;
        if(InvokeRequired)return (bool)Invoke(new Func<bool>(()=>RequestCfManual(missing,token)));
        if(token.IsCancellationRequested||IsDisposed)return false;
        var fields=Column();bool hasVisual=missing.Any(f=>f.CanSkipVisual);
        using(var dialog=Dialog(hasVisual?"Aviso: recursos visuais indisponíveis":"Arquivos com download manual",fields)){
            dialog.ClientSize=new Size(680,550);
            fields.Controls.Add(LabelText("O autor de alguns arquivos não permite download automático por launchers externos. Baixe os originais na página oficial e importe-os aqui. Todos os mods obrigatórios serão verificados.",11,Ink,false,590));
            if(hasVisual)fields.Controls.Add(LabelText("O launcher continuará funcionando normalmente sem os recursos visuais marcados como dispensáveis. O jogo deverá iniciar, mas alguns efeitos ou texturas podem mudar. Mods obrigatórios não serão ignorados.",11,Blue,true,590));var list=new ListBox{Width=590,Height=165,BackColor=Nav,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle};
            var status=LabelText("",10,Muted,false,590);
            var fileLabel=LabelText("",10,Muted,false,590);
            var open=Btn("Abrir página oficial",()=>{int n=list.SelectedIndex;if(n>=0&&n<missing.Length&&missing[n].Page!=null)OpenUrl(missing[n].Page);});
            var next=Btn("Continuar instalação",()=>dialog.DialogResult=DialogResult.OK,true);
            bool working=false;
            Action refresh=()=>{
                int old=list.SelectedIndex;list.Items.Clear();int ready=0,optional=0,required=0;
                foreach(var f in missing){bool ok=Vanilla.CfManualReady(root,f);if(ok)ready++;else if(f.CanSkipVisual)optional++;else required++;list.Items.Add((ok?"[OK] ":f.CanSkipVisual?"[Visual dispensável] ":"[Obrigatório] ")+f.Name+" ("+f.Id+")");}
                if(missing.Length>0)list.SelectedIndex=Math.Max(0,Math.Min(old,missing.Length-1));
                status.Text=ready+"/"+missing.Length+" verificados. "+required+" obrigatório(s) pendente(s), "+optional+" visual(is) dispensável(is).";next.Text=optional>0?"Continuar sem visuais":"Continuar instalação";next.Width=230;next.Enabled=!working&&required==0;
            };
            list.SelectedIndexChanged+=(s,e)=>{int n=list.SelectedIndex;open.Enabled=!working&&n>=0&&missing[n].Page!=null;fileLabel.Text=n<0?"":missing[n].FileName;};
            Button import=null;import=Btn("Importar arquivos...",async()=>{
                if(working||token.IsCancellationRequested)return;
                string[] paths;using(var picker=new OpenFileDialog{Title="Selecione os arquivos originais baixados",Filter="Arquivos de mods e pacotes (*.jar;*.zip)|*.jar;*.zip|Todos os arquivos (*.*)|*.*",Multiselect=true,CheckFileExists=true}){if(picker.ShowDialog(this)!=DialogResult.OK)return;paths=picker.FileNames;}
                working=true;import.Enabled=false;open.Enabled=next.Enabled=false;status.Text="Verificando tamanho e SHA-1...";
                string feedback=null;try{int n=await Task.Run(()=>Vanilla.CfManualImport(root,missing,paths,token));if(n==0)feedback=" Nenhum arquivo novo corresponde ao original."; }
                catch(Exception ex){feedback=ErrorText(ex);}
                finally{working=false;if(!dialog.IsDisposed){import.Enabled=true;refresh();if(feedback!=null)status.Text+=" "+feedback;}}
            });

            var cancel=Btn("Cancelar",()=>{if(!working)dialog.DialogResult=DialogResult.Cancel;});
            fields.Controls.Add(list);fields.Controls.Add(fileLabel);fields.Controls.Add(Row(open,import));fields.Controls.Add(status);fields.Controls.Add(Row(next,cancel));dialog.CancelButton=cancel;
            dialog.CanClose=()=>!working;
            refresh();
            return dialog.ShowDialog(this)==DialogResult.OK&&!token.IsCancellationRequested&&missing.All(f=>f.CanSkipVisual||Vanilla.CfManualReady(root,f));
        }
    }

}
