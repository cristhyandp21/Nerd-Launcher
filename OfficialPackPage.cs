using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal static partial class Vanilla
{
    // Proposed publishing endpoint: only RN-controlled HTTPS, no automatic polling.
    internal static string OfficialPackSlug(NetworkServer server){
        if(server==null||!PortalCatalog.ServerPage(server.Page))throw new IOException("Servidor oficial inválido.");
        string slug=new Uri(server.Page).Query.Substring("?servidor=".Length).ToLowerInvariant();
        if(!Regex.IsMatch(slug,@"\A[a-z0-9][a-z0-9-]{0,63}\z"))throw new IOException("Identificador oficial incompatível.");
        return slug;
    }
    internal static Tuple<Pack,PackRelease> ResolveOfficialPack(string root,NetworkServer server){
        string slug=OfficialPackSlug(server);
        string url=PortalCatalog.Site+"/downloads/launcher/packs/"+slug;
        byte[] manifest=Fetch(url+".manifest",new[]{"redenerds.com.br"},2048);
        byte[] signature=Fetch(url+".sig",new[]{"redenerds.com.br"},512);
        var entry=OfficialPackManifest.Authenticate(manifest,signature,slug);
        DateTime? cached;
        var release=ModrinthCatalog.Versions(root,entry.Project,out cached).FirstOrDefault(x=>x.Id==entry.Release);
        OfficialPackManifest.Match(entry,entry.Project,release);
        string title=server.Name??slug;
        if(title.Length>48)title=title.Substring(0,48);
        return Tuple.Create(new Pack{Id=entry.Project,Title=title,Author="RN Team"},release);
    }
    internal static void TestOfficialPackEndpoint(){
        if(OfficialPackSlug(new NetworkServer{Page=PortalCatalog.Site+"/servidores/?servidor=PotatoMaster2"})!="potatomaster2")throw new IOException("Slug inválido.");
        bool rejected=false;
        try{OfficialPackSlug(new NetworkServer{Page="https://example.com/servidores/?servidor=potatomaster2"});}catch(IOException){rejected=true;}
        if(!rejected)throw new IOException("Servidor externo aceito.");
    }
}
internal sealed partial class Dashboard
{
    private void OpenOfficialPack(NetworkServer server)
    {
        if(busy||signingIn||!PrivacyAccepted)return;
        var fields=Column();
        Tuple<Pack,PackRelease> verified=null;
        bool install=false;
        using(var dialog=Dialog("Nerd Pack Manager",fields)){
            dialog.ClientSize=new Size(640,470);
            var hero=Card(540);
            hero.Controls.Add(LabelText("RN TEAM  /  MODPACKS OFICIAIS",10,Blue,true));
            hero.Controls.Add(LabelText(server.Name,22,Ink,true,500));
            hero.Controls.Add(LabelText("Instalação autenticada • downloads verificados • cache compartilhado",11,Muted,false,500));
            fields.Controls.Add(hero);
            var status=LabelText("Consultando manifesto oficial...",12,Muted,false,510);
            var info=Card(540);info.Controls.Add(status);fields.Controls.Add(info);
            var action=Btn("Instalar versão oficial",()=>{if(verified!=null){install=true;dialog.DialogResult=DialogResult.OK;}},true);action.Width=220;action.Enabled=false;
            var close=Btn("Fechar",()=>dialog.DialogResult=DialogResult.Cancel);
            var row=Row(action,close);
            if(PortalCatalog.ValidPack(server.Pack))row.Controls.Add(Btn("Página do modpack",()=>OpenUrl(server.Pack)));
            fields.Controls.Add(row);dialog.CancelButton=close;
            dialog.Shown+=async(s,e)=>{
                try{
                    var result=await Task.Run(()=>Vanilla.ResolveOfficialPack(root,server));
                    if(dialog.IsDisposed)return;
                    verified=result;
                    status.ForeColor=OnlineGreen;
                    status.Text="Assinatura RN Team validada\nVersão: "+result.Item2.Number+"\nMinecraft: "+string.Join(", ",result.Item2.Games);
                    action.Enabled=true;
                }catch(Exception){
                    if(dialog.IsDisposed)return;
                    status.ForeColor=Waiting;
                    status.Text="Instalação autenticada indisponível. O manifesto oficial não foi publicado, está inacessível ou não passou na validação. Nenhum arquivo será instalado.";
                }
            };
            if(dialog.ShowDialog(this)!=DialogResult.OK||!install||verified==null)return;
        }
        InstallModpack(verified.Item1,verified.Item2,false);
    }
}
