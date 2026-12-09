using System;
using System.Collections;
using System.IO;
using System.Drawing;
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
    private Panel updateNotice;
    private string deferredUpdateNotice,visibleUpdateNotice;
    private readonly System.Windows.Forms.Timer updateNoticeDelay=new System.Windows.Forms.Timer{Interval=350};
    private bool CanPresentUpdateNotice(){
        return Visible&&!inTray&&!exiting&&!Disposing&&!IsDisposed&&!busy&&!signingIn&&!applyingUpdate&&!checkingUpdate&&popups.Count==0&&WindowState!=FormWindowState.Minimized&&!changingTray&&!minimizeQueued&&!fadingOut;
    }
    private void InitUpdateNotice(){
        updateNoticeDelay.Tick+=(s,e)=>FlushDeferredUpdateNotice();
    }
    private void FlushDeferredUpdateNotice(){
        if(IsDisposed||Disposing||exiting){updateNoticeDelay.Stop();deferredUpdateNotice=null;return;}
        if(deferredUpdateNotice==null){updateNoticeDelay.Stop();return;}
        if(!CanPresentUpdateNotice())return;
        string version=deferredUpdateNotice;deferredUpdateNotice=null;updateNoticeDelay.Stop();ShowUpdateNotice(version);
    }
    private void SuspendUpdateNotice(){
        if(updateNotice!=null){string version=visibleUpdateNotice;HideUpdateNotice();if(version!=null){deferredUpdateNotice=version;updateNoticeDelay.Start();}}
    }
    private void HideUpdateNotice(){
        deferredUpdateNotice=null;visibleUpdateNotice=null;updateNoticeDelay.Stop();if(updateNotice==null)return;
        var notice=updateNotice;updateNotice=null;Controls.Remove(notice);notice.Dispose();
    }
    private void ShowUpdateNotice(string version){
        HideUpdateNotice();
        if(exiting||Disposing||IsDisposed)return;if(!CanPresentUpdateNotice()){deferredUpdateNotice=version;updateNoticeDelay.Start();return;}visibleUpdateNotice=version;
        var notice=new Panel{Size=new Size(370,158),BackColor=Surface,BorderStyle=BorderStyle.FixedSingle,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
        notice.Location=new Point(Math.Max(0,ClientSize.Width-notice.Width-18),Math.Max(0,ClientSize.Height-notice.Height-18));
        var heading=new Label{Text="Atualização disponível!",Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=Ink,AutoSize=true,Location=new Point(14,12)};
        var detail=new Label{Text="Nerd Launcher "+version+" está disponível.\nPacote autenticado pela RN Team.",Font=new Font("Segoe UI",10),ForeColor=Muted,Location=new Point(14,46),Size=new Size(338,44)};
        var install=Btn("Atualizar agora",()=>{
            if(popups.Count>0){SuspendUpdateNotice();return;}if(busy||signingIn||checkingUpdate||applyingUpdate){
                PopupMessage(this,"Há uma atividade em andamento. Tente atualizar quando ela terminar.","Atualização pendente");
                return;
            }
            if(signedUpdate==null||!UpdateSignature.InstallationEnabled)return;
            HideUpdateNotice();Go("Configurações");InstallSignedUpdate();
        },true);
        install.SetBounds(14,101,166,40);
        var later=Btn("Mais tarde",HideUpdateNotice);later.SetBounds(188,101,166,40);
        notice.Controls.AddRange(new Control[]{heading,detail,install,later});updateNotice=notice;Controls.Add(notice);notice.BringToFront();
    }
    internal void TestUpdateNotice(){
        ShowUpdateNotice("99.0.0");
        if(updateNotice==null||updateNotice.Parent!=this||updateNotice.Controls.Count!=4)throw new InvalidOperationException("Update notice missing.");
        var first=updateNotice;
        ShowUpdateNotice("99.0.1");
        if(!first.IsDisposed||updateNotice==null)throw new InvalidOperationException("Duplicate notice.");
        if(updateNotice.Right!=ClientSize.Width-18||updateNotice.Bottom!=ClientSize.Height-18)
            throw new InvalidOperationException("Notice placement failed.");
        ((Button)updateNotice.Controls[3]).PerformClick();
        if(updateNotice!=null)throw new InvalidOperationException("Notice dismissal failed.");
        ShowUpdateNotice("99.0.2");MinimizeToTray();
        if(updateNotice!=null)throw new InvalidOperationException("Notice remained in tray.");
        RestoreTray();
        ShowUpdateNotice("99.0.3");
        Exception failure=null;
        using(var timer=new System.Windows.Forms.Timer{Interval=100}){
            timer.Tick+=(s,e)=>{
                timer.Stop();try{
                    if(popups.Count!=1||updateNotice!=null||deferredUpdateNotice!="99.0.3")throw new InvalidOperationException("Notice not suspended for modal.");
                    ShowUpdateNotice("99.0.4");
                    if(updateNotice!=null||deferredUpdateNotice!="99.0.4"||!(Controls[0] is Overlay))throw new InvalidOperationException("Update notice interrupted modal.");
                }catch(Exception ex){failure=ex;}finally{if(popups.Count>0)popups.Peek().Close();}
            };
            timer.Start();PopupMessage(this,"Modal test","Fixture");
        }
        if(failure!=null)throw failure;
        FlushDeferredUpdateNotice();
        if(updateNotice==null||visibleUpdateNotice!="99.0.4"||popups.Count!=0)throw new InvalidOperationException("Deferred update notice missing.");
        HideUpdateNotice();
    }
    private void RefreshUpdateUi()
    {
        if(updateLabel!=null&&!updateLabel.IsDisposed)updateLabel.Text=updateStatus;
        if(updateCheck!=null&&!updateCheck.IsDisposed)updateCheck.Enabled=!checkingUpdate&&!applyingUpdate; if(installSignedUpdate!=null&&!installSignedUpdate.IsDisposed)installSignedUpdate.Enabled=UpdateSignature.InstallationEnabled&&signedUpdate!=null&&!busy&&!signingIn&&!checkingUpdate&&!applyingUpdate;
        if(updateHomeLabel!=null&&!updateHomeLabel.IsDisposed){updateHomeLabel.Text=updateRelease==null?"":"Nova versão anunciada: "+updateRelease.Version.ToString(3);updateHomeLabel.Visible=updateRelease!=null;}
        if(updateHomeButton!=null&&!updateHomeButton.IsDisposed)updateHomeButton.Visible=updateRelease!=null;
    }
    private async void CheckLauncherUpdate(bool manual)
    {
        if(testing||checkingUpdate||applyingUpdate||IsDisposed||Disposing||exiting||!PrivacyAccepted)return;
        HideUpdateNotice();checkingUpdate=true;signedUpdate=null;updateStatus="Verificando atualizações…";RefreshUpdateUi();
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
        finally{checkingUpdate=false;if(!IsDisposed&&!Disposing&&!exiting){RefreshUpdateUi();if(manual&&current!="Configurações"&&popups.Count==0&&!busy&&!signingIn)Go("Configurações");if(signedUpdate!=null&&UpdateSignature.InstallationEnabled)ShowUpdateNotice(updateRelease.Version.ToString(3));}}
    }
    private async void InstallSignedUpdate(){
        if(!UpdateSignature.InstallationEnabled||signedUpdate==null||busy||signingIn||checkingUpdate||applyingUpdate||popups.Count>0||testing)return;
        if(PopupMessage(this,"Instalar a versão assinada "+signedUpdate.Metadata.Version+" e reiniciar?","Atualização assinada",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(busy||signingIn||checkingUpdate||applyingUpdate||popups.Count>0)return;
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
        card.Controls.Add(LabelText("Verificação automática ao abrir ou restaurar o launcher.",10,Muted));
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
