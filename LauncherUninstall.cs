using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class Dashboard
{
    private const string UninstallEntry=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\RNTeam.NerdLauncher";
    private static string DefaultLauncherPath(string local){return Path.Combine(local,"Programs","RN Team","Nerd Launcher","Nerd-Launcher.exe");}
    private static string MaintenancePath(string local){return Path.Combine(local,"RN Team","Nerd Launcher Setup","Nerd-Launcher-Setup.exe");}
    private static bool UninstallRegistrationMatches(string local,string running,string location,string command){
        if(string.IsNullOrEmpty(local)||string.IsNullOrEmpty(running))return false;
        string target=DefaultLauncherPath(local),setup=MaintenancePath(local);
        return string.Equals(Path.GetFullPath(running),target,StringComparison.OrdinalIgnoreCase)&&
            string.Equals(location,Path.GetDirectoryName(target),StringComparison.OrdinalIgnoreCase)&&
            string.Equals(command,"\""+setup+"\" --uninstall",StringComparison.OrdinalIgnoreCase);
    }
    private static string RegisteredMaintenance(){
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string running=Application.ExecutablePath;
        using(var key=Registry.CurrentUser.OpenSubKey(UninstallEntry)){
            if(key==null||Convert.ToString(key.GetValue("DisplayName"))!="Nerd Launcher"||
                Convert.ToString(key.GetValue("Publisher"))!="RN Team"||
                !UninstallRegistrationMatches(local,running,Convert.ToString(key.GetValue("InstallLocation")),Convert.ToString(key.GetValue("UninstallString"))))
                throw new IOException("Esta cópia não está registrada como instalação padrão. Abra o Nerd Launcher Setup para registrar ou remover a instalação. Cópias portáteis podem ser removidas manualmente.");
        }
        string setup=MaintenancePath(local);
        Vanilla.RejectLinkedPath(setup);
        if(!File.Exists(setup)||FileVersionInfo.GetVersionInfo(setup).ProductName!="Nerd Launcher Setup")
            throw new IOException("Instalador de manutenção não encontrado. Abra o Setup oficial para restaurar o registro.");
        return setup;
    }
    private void AddUninstallSettings(FlowLayoutPanel body){
        var card=Card(Math.Min(760,WidthForPage));
        card.Controls.Add(LabelText("Manutenção do launcher",15,Ink,true));
        card.Controls.Add(LabelText("Remova somente o programa instalado. Mundos, mods, contas, configurações e backups são preservados.",11,Muted,false,Math.Max(100,card.Width-40)));
        var remove=Btn("Desinstalar launcher",RequestUninstall,true);
        remove.Width=218;remove.AccessibleName="Desinstalar launcher";
        ((AccentButton)remove).PopupActionAccent=Color.FromArgb(176,68,91);
        remove.Enabled=!ExitBlocked&&!applyingUpdate&&!exiting;
        card.Controls.Add(remove);body.Controls.Add(card);
    }
    private void RequestUninstall(){
        if(testing||exiting||ExitBlocked||applyingUpdate)return;
        try{
            RegisteredMaintenance();
            if(PopupMessage(this,"O launcher será encerrado e o instalador de manutenção será aberto para confirmar a remoção. Seus mundos, mods, contas e backups serão preservados.","Desinstalar Nerd Launcher",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
            if(ExitBlocked||applyingUpdate||exiting)return;
            string setup=RegisteredMaintenance();
            using(var process=Process.Start(new ProcessStartInfo(setup,"--uninstall"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(setup)})){
                if(process==null)throw new IOException("Não foi possível abrir a manutenção.");
            }
            exiting=true;allowClose=true;Close();
        }catch(Exception ex){if(!IsDisposed)PopupMessage(this,ErrorText(ex),"Desinstalar Nerd Launcher",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    internal static void TestUninstallRegistration(){
        string local=Path.Combine(Path.GetTempPath(),"rn-uninstall-fixture"),target=DefaultLauncherPath(local),setup=MaintenancePath(local),location=Path.GetDirectoryName(target),command="\""+setup+"\" --uninstall";
        if(!UninstallRegistrationMatches(local,target,location,command)||
            UninstallRegistrationMatches(local,Path.Combine(local,"portable.exe"),location,command)||
            UninstallRegistrationMatches(local,target,local,command)||
            UninstallRegistrationMatches(local,target,location,command+" --quiet")||
            UninstallRegistrationMatches(local,target,location,"\""+target+"\" --uninstall"))
            throw new IOException("Uninstall registration validation failed.");
    }
    internal void TestUninstallSettings(){
        Go("Configurações");Application.DoEvents();
        var button=Descendants(viewport).OfType<Button>().SingleOrDefault(b=>b.AccessibleName=="Desinstalar launcher");
        if(button==null||!button.Enabled)throw new IOException("Uninstall settings button missing.");
        busy=true;try{Go("Configurações");Application.DoEvents();button=Descendants(viewport).OfType<Button>().SingleOrDefault(b=>b.AccessibleName=="Desinstalar launcher");if(button==null||button.Enabled)throw new IOException("Uninstall activity guard failed.");}finally{busy=false;Go("Início");}
    }
}
