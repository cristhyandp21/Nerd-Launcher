using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ShowPrivacyPolicy(IWin32Window owner){
        using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("privacy-policy.md"))
        using(var reader=new System.IO.StreamReader(stream,System.Text.Encoding.UTF8)){
            var fields=Column();using(var dialog=Dialog("Política de privacidade",fields)){
                dialog.ClientSize=new Size(740,550);
                fields.Controls.Add(LabelText("RN Team · Documento oficial",11,Blue,true));
                var content=new RichTextBox{Width=650,Height=350,ReadOnly=true,BackColor=Surface,ForeColor=Ink,BorderStyle=BorderStyle.None,Font=new Font("Segoe UI",11),Text=reader.ReadToEnd(),DetectUrls=false,WordWrap=true};
                fields.Controls.Add(content);var close=Btn("Fechar",()=>dialog.Close(),true);fields.Controls.Add(close);dialog.CancelButton=close;dialog.AcceptButton=close;dialog.ShowDialog(owner);
            }
        }
    }
    private const int RequiredPrivacyRevision=4;
    private static bool AcceptedPrivacy(Preferences prefs){return prefs!=null&&prefs.PrivacyAcknowledged&&prefs.PrivacyRevision==RequiredPrivacyRevision;}
    private bool PrivacyAccepted {get{return AcceptedPrivacy(data);}}
    internal static void TestPrivacyRevision(){
        var prefs=new Preferences();
        if(AcceptedPrivacy(prefs))throw new InvalidOperationException("First run accepted without consent.");
        prefs.PrivacyAcknowledged=true;
        if(AcceptedPrivacy(prefs))throw new InvalidOperationException("Old privacy notice accepted.");
        prefs.PrivacyRevision=3;if(AcceptedPrivacy(prefs))throw new InvalidOperationException("Previous privacy revision accepted.");prefs.PrivacyRevision=RequiredPrivacyRevision;
        if(!AcceptedPrivacy(prefs)||prefs.BackgroundNetwork||prefs.AllowAvatarLookup||prefs.AutoUpdateCheck)throw new InvalidOperationException("Consent or optional preferences invalid.");
        prefs.PrivacyAcknowledged=false;
        if(AcceptedPrivacy(prefs))throw new InvalidOperationException("Declined privacy accepted.");
    }
    private bool EnsurePrivacy()
    {
        if(testing||PrivacyAccepted)return true;
        var fields=Column();
        using(var dialog=Dialog("Privacidade e conexões",fields)){
            dialog.ClientSize=new Size(640,500);
            fields.Controls.Add(LabelText("Aceite obrigatório da política de privacidade",15,Ink,true,520));
            fields.Controls.Add(LabelText("Ao abrir Início ou Servidores, o launcher consulta o portal oficial e os endereços Minecraft exibidos para atualizar notícias, imagens e status. Enquanto a página está aberta, uma leitura incompleta pode ser repetida. Esses serviços podem registrar seu IP e dados de conexão. Login e downloads solicitados usam os serviços oficiais. A busca CurseForge usa a API da RN Team, que encaminha consultas ao CurseForge. Downloads usam os CDNs autorizados; hashes de arquivos podem ser consultados no Modrinth. Consultas periódicas e avatares continuam opcionais. Ao abrir ou restaurar o launcher, uma consulta de atualização ao GitHub é realizada.",11,Muted,false,520));
            var network=PrivacyCheck("Atualizar periodicamente catálogo, servidores e modpacks",data.BackgroundNetwork);
            var avatars=PrivacyCheck("Consultar meu avatar automaticamente (nick ou UUID)",data.AllowAvatarLookup);

            fields.Controls.Add(network);fields.Controls.Add(avatars);
            fields.Controls.Add(Btn("Ler política de privacidade",()=>ShowPrivacyPolicy(dialog)));
            var accept=PrivacyCheck("Li e aceito a política de privacidade para utilizar o launcher.",false);
            fields.Controls.Add(accept);
            var proceed=Btn("Aceitar e continuar",()=>{
                if(!accept.Checked)return;
                bool oldNetwork=data.BackgroundNetwork,oldAvatars=data.AllowAvatarLookup,oldUpdates=data.AutoUpdateCheck,oldAck=data.PrivacyAcknowledged;int oldRevision=data.PrivacyRevision;
                data.BackgroundNetwork=network.Checked;data.AllowAvatarLookup=avatars.Checked;data.AutoUpdateCheck=true;data.PrivacyAcknowledged=true;data.PrivacyRevision=RequiredPrivacyRevision;
                try{PersistTrayPreferences();dialog.DialogResult=DialogResult.OK;}
                catch(Exception ex){data.PrivacyAcknowledged=oldAck;data.PrivacyRevision=oldRevision;data.BackgroundNetwork=oldNetwork;data.AllowAvatarLookup=oldAvatars;data.AutoUpdateCheck=oldUpdates;PopupMessage(dialog,ErrorText(ex));}
            },true);proceed.Width=200;
            proceed.Enabled=false;accept.CheckedChanged+=(s,e)=>proceed.Enabled=accept.Checked;
            fields.Controls.Add(Row(proceed,Btn("Fechar launcher",()=>{dialog.DialogResult=DialogResult.Cancel;dialog.Close();})));dialog.AcceptButton=proceed;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
        }
        avatarKey=null;RefreshAvatar();
        if(Visible){StartNetwork();CheckLauncherUpdate(false);}
        return true;
    }
    private static CheckBox PrivacyCheck(string text,bool value)
    {
        return new CheckBox{Text=text,Checked=value,AutoSize=true,ForeColor=Ink,BackColor=Surface,FlatStyle=FlatStyle.Flat,Margin=new Padding(0,5,0,8)};
    }
    private void AddPrivacySettings(FlowLayoutPanel body)
    {
        var card=Card(Math.Min(760,WidthForPage));
        card.Controls.Add(LabelText("Privacidade",15,Ink,true));
        card.Controls.Add(LabelText("Abrir Início ou Servidores consulta o catálogo e o status. A atualização periódica e avatares são opcionais. A consulta de versão ocorre ao abrir ou restaurar o launcher.",10,Muted,false,card.Width-40));
        var network=PrivacyCheck("Atualizar catálogo, servidores e modpacks periodicamente",data.BackgroundNetwork);
        var avatars=PrivacyCheck("Consultar avatar automaticamente (nick ou UUID)",data.AllowAvatarLookup);
        card.Controls.Add(network);card.Controls.Add(avatars);
        var feedback=LabelText("",10,Blue,false,card.Width-40);
        card.Controls.Add(Row(Btn("Salvar privacidade",()=>{
            bool oldNetwork=data.BackgroundNetwork,oldAvatar=data.AllowAvatarLookup;
            data.BackgroundNetwork=network.Checked;data.AllowAvatarLookup=avatars.Checked;
            try{PersistTrayPreferences();feedback.Text="Preferências salvas.";avatarKey=null;RefreshAvatar();if(data.BackgroundNetwork)StartNetwork();}
            catch(Exception ex){data.BackgroundNetwork=oldNetwork;data.AllowAvatarLookup=oldAvatar;feedback.Text=ErrorText(ex);}
        },true),Btn("Ler política",()=>ShowPrivacyPolicy(this))));
        card.Controls.Add(feedback);body.Controls.Add(card);
    }
}
