using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class LauncherUpdates
{
    internal const string Repo="https://github.com/cristhyandp21/Nerd-Launcher";
    internal static string TrustNotice{get{return UpdateSignature.InstallationEnabled?"Somente pacotes assinados pelo editor podem ser instalados.":"Instalação assinada indisponível.";}}
    internal static Version Current {get{return Assembly.GetExecutingAssembly().GetName().Version;}}
    internal sealed class Release {internal Version Version;internal string Tag,Name,Url;}
    internal static Version ReadLatestLocation(string location){
        string prefix=Repo+"/releases/tag/v";
        if(String.IsNullOrEmpty(location)||!location.StartsWith(prefix,StringComparison.Ordinal))
            throw new IOException("O GitHub não retornou uma release oficial válida.");
        string number=location.Substring(prefix.Length);
        if(!Regex.IsMatch(number,@"\A(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\z"))
            throw new IOException("Tag de release não canônica.");
        return new Version(number+".0");
    }
    internal static Release Check(){
        var request=(HttpWebRequest)WebRequest.Create(Repo+"/releases/latest");
        request.Method="HEAD";request.UserAgent=Vanilla.UserAgent;
        request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;
        try{
            using(var response=(HttpWebResponse)request.GetResponse()){
                int status=(int)response.StatusCode;
                if(status!=301&&status!=302&&status!=303&&status!=307&&status!=308)
                    throw new IOException("O GitHub não indicou uma release estável publicada.");
                var version=ReadLatestLocation(response.Headers["Location"]);
                if(version<=Current)return null;
                string tag="v"+version.ToString(3),name="Nerd-Launcher-"+version.ToString(3)+".zip";
                return new Release{Version=version,Tag=tag,Name=name,Url=Repo+"/releases/download/"+tag+"/"+name};
            }
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)return null;
                if(response!=null&&((int)response.StatusCode==403||(int)response.StatusCode==429))
                    throw new IOException("O GitHub recusou temporariamente a consulta. Aguarde antes de tentar novamente.",ex);
            }
            throw new IOException("Não foi possível consultar as releases do GitHub.",ex);
        }
    }
    internal static int Apply(string[] args){return 2;}
    internal static void Test(){
        if(ReadLatestLocation(Repo+"/releases/tag/v99.0.0")!=new Version(99,0,0,0))throw new IOException("Leitura de release falhou.");
        foreach(var address in new[]{Repo+"/releases/tag/v99.0.0-beta",Repo+"/releases/tag/v099.0.0",Repo+"/releases/tag/v99.0.0?x=1","https://github.com.evil.example/releases/tag/v99.0.0","http://github.com/cristhyandp21/Nerd-Launcher/releases/tag/v99.0.0",null}){
            bool rejected=false;try{ReadLatestLocation(address);}catch(IOException){rejected=true;}
            if(!rejected)throw new IOException("Endereço de release inválido aceito.");
        }
        if(Apply(new[]{"--apply-update","123","launcher.exe",new string('a',64),"99.0.0"})!=2)throw new IOException("Atualizador legado não foi bloqueado.");
    }
}

internal sealed partial class Dashboard
{
    private LauncherUpdates.Release updateRelease;
    private bool checkingUpdate,applyingUpdate; private SignedUpdateInstaller.Package signedUpdate;
    private string updateStatus="Nenhuma verificação realizada.";
    private Label updateLabel,updateHomeLabel;
    private Button updateCheck,updateHomeButton,installSignedUpdate;
    private void RefreshUpdateUi()
    {
        if(updateLabel!=null&&!updateLabel.IsDisposed)updateLabel.Text=updateStatus;
        if(updateCheck!=null&&!updateCheck.IsDisposed)updateCheck.Enabled=!checkingUpdate&&!applyingUpdate; if(installSignedUpdate!=null&&!installSignedUpdate.IsDisposed)installSignedUpdate.Enabled=UpdateSignature.InstallationEnabled&&signedUpdate!=null&&!busy&&!signingIn&&!checkingUpdate&&!applyingUpdate;
        if(updateHomeLabel!=null&&!updateHomeLabel.IsDisposed){updateHomeLabel.Text=updateRelease==null?"":"Nova versão anunciada: "+updateRelease.Version.ToString(3);updateHomeLabel.Visible=updateRelease!=null;}
        if(updateHomeButton!=null&&!updateHomeButton.IsDisposed)updateHomeButton.Visible=updateRelease!=null;
    }
    private async void CheckLauncherUpdate(bool manual)
    {
        if(testing||checkingUpdate||applyingUpdate||IsDisposed||!manual&&(!data.PrivacyAcknowledged||!data.AutoUpdateCheck))return;
        checkingUpdate=true;signedUpdate=null;updateStatus="Verificando atualizações…";RefreshUpdateUi();
        try{
            updateRelease=await Task.Run(()=>LauncherUpdates.Check());
                        if(updateRelease==null)updateStatus="Nenhuma release mais recente disponível.";
            else if(!UpdateSignature.Enrolled)updateStatus="Versão "+updateRelease.Version.ToString(3)+" anunciada. Chave de produção ainda não cadastrada.";
            else{
                var release=updateRelease;
                signedUpdate=await Task.Run(()=>SignedUpdateInstaller.Authenticate(release));
                updateStatus="Versão "+release.Version.ToString(3)+" autenticada pelo editor.";
            }
        }catch(Exception ex){updateRelease=null;updateStatus=ErrorText(ex);}
        finally{checkingUpdate=false;if(!IsDisposed){RefreshUpdateUi();if(manual&&current!="Configurações")Go("Configurações");}}
    }
    private async void InstallSignedUpdate(){
        if(!UpdateSignature.InstallationEnabled||signedUpdate==null||busy||signingIn||checkingUpdate||applyingUpdate||testing)return;
        if(PopupMessage(this,"Instalar a versão assinada "+signedUpdate.Metadata.Version+" e reiniciar?","Atualização assinada",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(busy||signingIn||checkingUpdate||applyingUpdate)return;
        var package=signedUpdate;applyingUpdate=busy=true;RefreshUpdateUi();
        IProgress<int> progress=new Progress<int>(value=>{if(!IsDisposed){updateStatus="Baixando pacote assinado · "+value+"%";RefreshUpdateUi();}});
        try{
            await Task.Run(()=>SignedUpdateInstaller.Stage(package,progress.Report));
            allowClose=true;exiting=true;Close();
        }catch(Exception ex){applyingUpdate=busy=false;updateStatus=ErrorText(ex);if(!IsDisposed)Go("Configurações");}
    }
    private void AddUpdateSettings(FlowLayoutPanel body)
    {
        var card=Card(Math.Min(760,WidthForPage));
        card.Controls.Add(LabelText("Atualizações do launcher",15,Ink,true));
        card.Controls.Add(LabelText("Versão instalada: "+LauncherUpdates.Current.ToString(3)+" · GitHub Releases",11,Muted));
        card.Controls.Add(LabelText(LauncherUpdates.TrustNotice,11,Muted,false,card.Width-40));
        updateLabel=LabelText(updateStatus,11,Blue,false,card.Width-40);card.Controls.Add(updateLabel);
        var auto=new CheckBox{Text="Verificar automaticamente ao abrir",AutoSize=true,ForeColor=Ink,BackColor=Surface,Checked=data.AutoUpdateCheck,FlatStyle=FlatStyle.Flat};
        auto.CheckedChanged+=(s,e)=>{bool old=data.AutoUpdateCheck;data.AutoUpdateCheck=auto.Checked;try{PersistTrayPreferences();}catch{data.AutoUpdateCheck=old;updateLabel.Text="Não foi possível salvar a preferência.";}};card.Controls.Add(auto);
        updateCheck=Btn("Verificar versões",()=>CheckLauncherUpdate(true));updateCheck.Width=210;card.Controls.Add(updateCheck);
        installSignedUpdate=Btn("Instalar atualização assinada",InstallSignedUpdate,true);card.Controls.Add(installSignedUpdate);card.Controls.Add(Btn("Consultar releases oficiais",()=>OpenUrl(LauncherUpdates.Repo+"/releases")));
        body.Controls.Add(card);RefreshUpdateUi();
    }
    private void AddHomeUpdate(FlowLayoutPanel body)
    {
        updateHomeLabel=LabelText("",11,Blue,true);body.Controls.Add(updateHomeLabel);
        updateHomeButton=Btn("Consultar versão →",()=>Go("Configurações"));body.Controls.Add(updateHomeButton);
        RefreshUpdateUi();
    }
}
