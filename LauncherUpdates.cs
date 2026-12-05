using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class LauncherUpdates
{
    internal const string Repo="https://github.com/cristhyandp21/Nerd-Launcher";
    internal const string Api="https://api.github.com/repos/cristhyandp21/Nerd-Launcher/releases/latest";
    internal static Version Current {get{return Assembly.GetExecutingAssembly().GetName().Version;}}
    internal sealed class Release {internal Version Version;internal string Tag,Name,Url,Hash;internal long Size;}
    private static Version Parse(string value)
    {
        Version v;
        if(!Regex.IsMatch(value??"",@"\Av?\d{1,5}\.\d{1,5}\.\d{1,5}\z")||!Version.TryParse(value.TrimStart('v')+".0",out v))
            throw new IOException("Versão de release inválida.");
        return v;
    }
    internal static Release Read(byte[] json)
    {
        var data=Vanilla.Json(json);
        if(Convert.ToBoolean(data["draft"])||Convert.ToBoolean(data["prerelease"]))return null;
        string tag=Vanilla.Field(data,"tag_name");var version=Parse(tag);
        if(version<=Current)return null;
        string name="Nerd-Launcher-"+version.ToString(3)+".zip";
        foreach(var item in (IEnumerable)data["assets"]){
            var a=Vanilla.Object(item);
            if(Vanilla.Field(a,"name")!=name)continue;
            string url=Vanilla.Field(a,"browser_download_url");
            if(url!=Repo+"/releases/download/"+tag+"/"+name)throw new IOException("Endereço de pacote inválido.");
            object digest; a.TryGetValue("digest",out digest);
            string hash=digest as string;
            if(!Regex.IsMatch(hash??"",@"\Asha256:[a-fA-F0-9]{64}\z"))throw new IOException("A release não possui SHA-256 verificável no GitHub.");
            long size=Convert.ToInt64(a["size"]);
            if(size<=0||size>100L*1024*1024)throw new IOException("Tamanho de atualização inválido.");
            return new Release{Version=version,Tag=tag,Name=name,Url=url,Hash=hash.Substring(7),Size=size};
        }
        throw new IOException("A release não contém o pacote "+name+".");
    }
    internal static Release Check()
    {
        try{return Read(Vanilla.Fetch(Api,new[]{"api.github.com"},1024*1024));}
        catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)return null;
            }
            throw new IOException("Não foi possível consultar as releases do GitHub.",ex);
        }
    }
    private static string Hash(string path)
    {
        using(var file=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
    }
    private static bool HashMatches(string path,string expected){return string.Equals(Hash(path),expected,StringComparison.OrdinalIgnoreCase);}
    private static void Download(Release release,string path,Action<int> report)
    {
        string address=release.Url;
        for(int redirect=0;redirect<5;redirect++){
            Uri uri;
            if(!Uri.TryCreate(address,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
                !new[]{"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com","github-releases.githubusercontent.com"}.Contains(uri.Host,StringComparer.OrdinalIgnoreCase))
                throw new IOException("Redirecionamento de download não autorizado.");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent=Vanilla.UserAgent;request.AllowAutoRedirect=false;request.Timeout=20000;request.ReadWriteTimeout=20000;
            using(var response=(HttpWebResponse)request.GetResponse()){
                int status=(int)response.StatusCode;
                if(status>=300&&status<400){address=new Uri(uri,response.Headers["Location"]).AbsoluteUri;continue;}
                if(status!=200)throw new IOException("Download recusado.");
                using(var input=response.GetResponseStream())using(var output=new FileStream(path,FileMode.CreateNew)){
                    var buffer=new byte[65536];long total=0;int read,last=-1;
                    var watch=Stopwatch.StartNew();
                    while((read=input.Read(buffer,0,buffer.Length))>0){
                        total+=read;if(total>release.Size||watch.Elapsed>TimeSpan.FromMinutes(10))throw new IOException("Download ultrapassou o limite.");
                        output.Write(buffer,0,read);
                        int percent=(int)(total*100/release.Size);if(percent!=last){last=percent;report(percent);}
                    }
                    if(total!=release.Size)throw new IOException("Download incompleto.");
                }
                if(!HashMatches(path,release.Hash))throw new IOException("SHA-256 do pacote não confere.");
                return;
            }
        }
        throw new IOException("Redirecionamentos em excesso.");
    }
    internal static string Extract(string archive,string dir,string expectedName,Version version)
    {
        string candidate=Path.Combine(dir,"new.exe");
        using(var file=File.OpenRead(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
            if(zip.Entries.Count!=1||zip.Entries[0].FullName!=expectedName||zip.Entries[0].Length<=0||zip.Entries[0].Length>100L*1024*1024)
                throw new IOException("Estrutura do ZIP inválida.");
            using(var source=zip.Entries[0].Open())using(var dest=new FileStream(candidate,FileMode.CreateNew)){
                byte[] buffer=new byte[65536];int n;long total=0;
                while((n=source.Read(buffer,0,buffer.Length))>0){total+=n;if(total>zip.Entries[0].Length)throw new IOException("ZIP inválido.");dest.Write(buffer,0,n);}
                if(total!=zip.Entries[0].Length)throw new IOException("ZIP incompleto.");
            }
        }
        var info=FileVersionInfo.GetVersionInfo(candidate);
        if(info.ProductName!="Nerd Launcher"||new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart)!=version)
            throw new IOException("Executável ou versão incorreta no pacote.");
        return candidate;
    }
    internal static void StageAndStart(Release release,Action<int> report)
    {
        string target=Application.ExecutablePath;
        string dir=Path.Combine(Path.GetDirectoryName(target),".nerd-update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string archive=Path.Combine(dir,"package.zip");
            Download(release,archive,report);
            string candidate=Extract(archive,dir,Path.ChangeExtension(release.Name,".exe"),release.Version);
            string helper=Path.Combine(dir,"updater.exe");File.Copy(target,helper);
            var start=new ProcessStartInfo(helper,"--apply-update "+Process.GetCurrentProcess().Id+" \""+Path.GetFileName(target)+"\" "+Hash(candidate)+" "+release.Version.ToString(3));
            start.UseShellExecute=false;start.WorkingDirectory=dir;start.CreateNoWindow=true;
            using(var process=Process.Start(start)){if(process==null)throw new IOException("Não foi possível iniciar o atualizador.");}
        }catch{try{Directory.Delete(dir,true);}catch{}throw;}
    }
    internal static int Apply(string[] args)
    {
        string dir=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string target=null,backup=null;bool replaced=false;
        try{
            int pid;
            if(args.Length!=5||!int.TryParse(args[1],out pid)||!Regex.IsMatch(Path.GetFileName(dir),@"\A\.nerd-update-[a-f0-9]{32}\z")||
               Path.GetFileName(Assembly.GetExecutingAssembly().Location)!="updater.exe"||Path.GetFileName(args[2])!=args[2]||!args[2].EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||
               !Regex.IsMatch(args[3],@"\A[a-f0-9]{64}\z"))return 2;
            target=Path.Combine(Path.GetDirectoryName(dir),args[2]);string candidate=Path.Combine(dir,"new.exe");
            if(!File.Exists(target)||!File.Exists(candidate)||!HashMatches(candidate,args[3])||!HashMatches(target,Hash(Assembly.GetExecutingAssembly().Location)))throw new IOException("Arquivos de atualização não conferem.");
            if(Parse(args[4])<=Current)throw new IOException("Versão não é mais recente.");
            try{using(var parent=Process.GetProcessById(pid)){
                if(!string.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))throw new IOException("Processo de origem inválido.");
                if(!parent.WaitForExit(30000))throw new IOException("O launcher não encerrou para atualizar.");
            }}catch(ArgumentException){}
            if(!HashMatches(candidate,args[3]))throw new IOException("Integridade do executável alterada.");
            backup=target+".backup-"+Guid.NewGuid().ToString("N");
            File.Replace(candidate,target,backup);replaced=true;
            using(var process=Process.Start(new ProcessStartInfo(target){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)})){
                if(process==null||process.WaitForExit(8000)&&process.ExitCode!=0)throw new IOException("A nova versão não iniciou corretamente.");
            }
            try{File.Delete(Path.Combine(dir,"package.zip"));}catch(IOException){}catch(UnauthorizedAccessException){}
            return 0;
        }catch(Exception ex){
            if(replaced&&backup!=null&&File.Exists(backup)){
                try{File.Replace(backup,target,null);Process.Start(new ProcessStartInfo(target){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)});}catch{}
            }
            MessageBox.Show("Não foi possível concluir a atualização. "+ex.Message,"Nerd Launcher");
            return 1;
        }
    }
    internal static void Test()
    {
        var json="{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v99.0.0\",\"assets\":[{\"name\":\"Nerd-Launcher-99.0.0.zip\",\"browser_download_url\":\""+Repo+"/releases/download/v99.0.0/Nerd-Launcher-99.0.0.zip\",\"digest\":\"sha256:"+new string('a',64)+"\",\"size\":123}]}";
        var release=Read(System.Text.Encoding.UTF8.GetBytes(json));
        if(release==null||release.Version!=new Version(99,0,0,0))throw new IOException("Leitura da release falhou.");
        bool rejected=false;try{Read(System.Text.Encoding.UTF8.GetBytes(json.Replace("sha256:","sha1:")));}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Digest inválido aceito.");
        var dir=Path.Combine(Path.GetTempPath(),"nerd-update-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{
            string archive=Path.Combine(dir,"test.zip");
            using(var file=File.Create(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                using(var output=zip.CreateEntry("Nerd-Launcher-test.exe").Open())using(var input=File.OpenRead(Assembly.GetExecutingAssembly().Location))input.CopyTo(output);
            }
            string extracted=Extract(archive,dir,"Nerd-Launcher-test.exe",Current);
            if(!HashMatches(extracted,Hash(Assembly.GetExecutingAssembly().Location)))throw new IOException("Extração divergente.");
            string target=Path.Combine(dir,"old.exe"),backup=Path.Combine(dir,"backup.exe");File.WriteAllText(target,"old");File.Replace(extracted,target,backup);
            if(File.ReadAllText(backup)!="old")throw new IOException("Backup inválido.");
            File.Replace(backup,target,null);if(File.ReadAllText(target)!="old")throw new IOException("Rollback inválido.");
        }finally{Directory.Delete(dir,true);}
    }
}
internal sealed partial class Dashboard
{
    private LauncherUpdates.Release updateRelease;
    private bool checkingUpdate, applyingUpdate;
    private string updateStatus="Nenhuma verificação realizada.";
    private Label updateLabel,updateHomeLabel;
    private Button updateButton,updateCheck,updateHomeButton;
    private NerdProgress updateProgress;
    private void RefreshUpdateUi()
    {
        if(updateLabel!=null&&!updateLabel.IsDisposed)updateLabel.Text=updateStatus;
        if(updateButton!=null&&!updateButton.IsDisposed)updateButton.Enabled=updateRelease!=null&&!busy&&!signingIn&&!checkingUpdate&&!applyingUpdate;
        if(updateCheck!=null&&!updateCheck.IsDisposed)updateCheck.Enabled=!checkingUpdate&&!applyingUpdate;
        if(updateHomeLabel!=null&&!updateHomeLabel.IsDisposed){updateHomeLabel.Text=updateRelease==null?"":"Nova versão disponível: "+updateRelease.Version.ToString(3);updateHomeLabel.Visible=updateRelease!=null;}
        if(updateHomeButton!=null&&!updateHomeButton.IsDisposed)updateHomeButton.Visible=updateRelease!=null;
    }
    private async void CheckLauncherUpdate(bool manual)
    {
        if(testing||checkingUpdate||applyingUpdate||IsDisposed||!manual&&(!data.PrivacyAcknowledged||!data.AutoUpdateCheck))return;
        checkingUpdate=true;updateStatus="Verificando atualizações…";RefreshUpdateUi();
        try{
            updateRelease=await Task.Run(()=>LauncherUpdates.Check());
            updateStatus=updateRelease==null?"Nenhuma release mais recente disponível.":"Versão "+updateRelease.Version.ToString(3)+" disponível.";
        }catch(Exception ex){updateStatus=ErrorText(ex);}
        finally{checkingUpdate=false;if(!IsDisposed){RefreshUpdateUi();if(manual&&current!="Configurações")Go("Configurações");}}
    }
    private async void InstallLauncherUpdate()
    {
        if(updateRelease==null||busy||signingIn||applyingUpdate||testing)return;
        if(PopupMessage(this,"Baixar a versão "+updateRelease.Version.ToString(3)+" e reiniciar o launcher?","Atualizar Nerd Launcher",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(busy||signingIn||applyingUpdate)return;
        applyingUpdate=busy=true;RefreshUpdateUi();Go("Configurações");
        var release=updateRelease;
        var progress=new Progress<int>(value=>{
            if(IsDisposed)return;
            updateStatus="Baixando atualização · "+value+"%";RefreshUpdateUi();
            if(updateProgress!=null&&!updateProgress.IsDisposed)updateProgress.SetStatus(updateStatus);
        });
        try{
            await Task.Run(()=>LauncherUpdates.StageAndStart(release,v=>((IProgress<int>)progress).Report(v)));
            allowClose=true;exiting=true;Close();
        }catch(Exception ex){busy=applyingUpdate=false;updateStatus=ErrorText(ex);if(!IsDisposed)Go("Configurações");}
    }
    private void AddUpdateSettings(FlowLayoutPanel body)
    {
        var card=Card(Math.Min(760,WidthForPage));
        card.Controls.Add(LabelText("Atualizações do launcher",15,Ink,true));
        card.Controls.Add(LabelText("Versão instalada: "+LauncherUpdates.Current.ToString(3)+" · GitHub Releases",11,Muted));
        updateLabel=LabelText(updateStatus,11,Blue,false,card.Width-40);card.Controls.Add(updateLabel);
        var auto=new CheckBox{Text="Verificar automaticamente ao abrir",AutoSize=true,ForeColor=Ink,BackColor=Surface,Checked=data.AutoUpdateCheck,FlatStyle=FlatStyle.Flat};
        auto.CheckedChanged+=(s,e)=>{bool old=data.AutoUpdateCheck;data.AutoUpdateCheck=auto.Checked;try{PersistTrayPreferences();}catch{data.AutoUpdateCheck=old;updateLabel.Text="Não foi possível salvar a preferência.";}};card.Controls.Add(auto);
        updateCheck=Btn("Verificar atualizações",()=>CheckLauncherUpdate(true));updateCheck.Width=210;
        updateButton=Btn("Baixar e atualizar",InstallLauncherUpdate,true);updateButton.Width=190;
        card.Controls.Add(Row(updateCheck,updateButton));
        card.Controls.Add(Btn("Abrir releases",()=>Process.Start(new ProcessStartInfo(LauncherUpdates.Repo+"/releases"){UseShellExecute=true})));
        updateProgress=null;
        if(applyingUpdate){updateProgress=new NerdProgress(card.Width-40);card.Controls.Add(updateProgress);updateProgress.SetStatus(updateStatus);}
        body.Controls.Add(card);RefreshUpdateUi();
    }
    private void AddHomeUpdate(FlowLayoutPanel body)
    {
        updateHomeLabel=LabelText("",11,Blue,true);body.Controls.Add(updateHomeLabel);
        updateHomeButton=Btn("Ver atualização →",()=>Go("Configurações"));body.Controls.Add(updateHomeButton);
        RefreshUpdateUi();
    }
}
