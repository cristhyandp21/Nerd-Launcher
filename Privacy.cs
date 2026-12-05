using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private const string PrivacyUrl="https://github.com/cristhyandp21/Nerd-Launcher/blob/main/PRIVACY.md";
    private bool EnsurePrivacy()
    {
        if(testing||data.PrivacyAcknowledged)return true;
        var fields=Column();
        using(var dialog=Dialog("Privacidade e conexões",fields)){
            dialog.ClientSize=new Size(610,410);
            fields.Controls.Add(LabelText("Escolha quais consultas automáticas deseja permitir.",15,Ink,true,520));
            fields.Controls.Add(LabelText("O launcher pode consultar novidades, servidores, catálogo e avatares. O login Microsoft e os downloads solicitados usam os serviços oficiais. O nick ou UUID pode ser enviado à Mojang para obter o avatar.",11,Muted,false,520));
            var network=PrivacyCheck("Atualizar novidades, servidores e modpacks em segundo plano",false);
            var avatars=PrivacyCheck("Consultar meu avatar automaticamente (nick ou UUID)",false);
            var updates=PrivacyCheck("Verificar novas versões do launcher ao abrir",false);
            fields.Controls.Add(network);fields.Controls.Add(avatars);fields.Controls.Add(updates);
            fields.Controls.Add(Btn("Política de privacidade ↗",()=>OpenUrl(PrivacyUrl)));
            var proceed=Btn("Salvar e continuar",()=>{
                bool oldNetwork=data.BackgroundNetwork,oldAvatars=data.AllowAvatarLookup,oldUpdates=data.AutoUpdateCheck;
                data.BackgroundNetwork=network.Checked;data.AllowAvatarLookup=avatars.Checked;data.AutoUpdateCheck=updates.Checked;data.PrivacyAcknowledged=true;
                try{PersistTrayPreferences();dialog.DialogResult=DialogResult.OK;}
                catch(Exception ex){data.PrivacyAcknowledged=false;data.BackgroundNetwork=oldNetwork;data.AllowAvatarLookup=oldAvatars;data.AutoUpdateCheck=oldUpdates;PopupMessage(dialog,ErrorText(ex));}
            },true);proceed.Width=200;
            fields.Controls.Add(Row(proceed,Btn("Cancelar",()=>dialog.Close())));dialog.AcceptButton=proceed;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
        }
        avatarKey=null;RefreshAvatar();
        if(Visible){StartNetwork();if(data.AutoUpdateCheck)CheckLauncherUpdate(false);}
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
        card.Controls.Add(LabelText("Consultas automáticas são opcionais. As ações solicitadas, como login e downloads, continuam disponíveis.",10,Muted,false,card.Width-40));
        var network=PrivacyCheck("Atualizar novidades, servidores e modpacks automaticamente",data.BackgroundNetwork);
        var avatars=PrivacyCheck("Consultar avatar automaticamente (nick ou UUID)",data.AllowAvatarLookup);
        card.Controls.Add(network);card.Controls.Add(avatars);
        var feedback=LabelText("",10,Blue,false,card.Width-40);
        card.Controls.Add(Row(Btn("Salvar privacidade",()=>{
            bool oldNetwork=data.BackgroundNetwork,oldAvatar=data.AllowAvatarLookup;
            data.BackgroundNetwork=network.Checked;data.AllowAvatarLookup=avatars.Checked;
            try{PersistTrayPreferences();feedback.Text="Preferências salvas.";avatarKey=null;RefreshAvatar();if(data.BackgroundNetwork)StartNetwork();}
            catch(Exception ex){data.BackgroundNetwork=oldNetwork;data.AllowAvatarLookup=oldAvatar;feedback.Text=ErrorText(ex);}
        },true),Btn("Ler política ↗",()=>OpenUrl(PrivacyUrl))));
        card.Controls.Add(feedback);body.Controls.Add(card);
    }
}
