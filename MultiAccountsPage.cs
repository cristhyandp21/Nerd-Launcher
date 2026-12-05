using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private AccountStore accountStore;
    private string accountRoot;
    private string accountLoadError;
    private bool AccountsLocked{get{return busy||signingIn||exiting||accountStore==null;}}
    private void InitAccounts(){
        accountRoot=root;
        if(testing){accountStore=new AccountStore();return;}
        try{accountStore=AccountStore.Load(accountRoot,data);SyncActiveAccount();}
        catch(Exception){accountStore=null;microsoftAccount=null;accountLoadError="Não foi possível ler o registro de contas. Os arquivos existentes foram preservados. Verifique accounts.json e as credenciais antes de continuar.";notice=accountLoadError;}
    }
    private void SyncActiveAccount(){
        var active=accountStore==null?null:accountStore.Active;
        data.AccountMode=active==null?null:active.Mode;
        data.Nickname=active==null?"NerdPlayer":active.Name;
        microsoftAccount=active==null?null:accountStore.Session(accountRoot,active);
        avatarKey=null;
    }
    private bool AddOfflineAccount(string nickname,IWin32Window owner){
        if(AccountsLocked)return false;
        try{accountStore.AddOffline(accountRoot,nickname);SyncActiveAccount();return true;}
        catch(Exception ex){PopupMessage(owner,ErrorText(ex));return false;}
    }
    private bool SwitchAccount(LauncherAccount account){
        if(AccountsLocked||account==null)return false;
        try{
            accountStore.Select(accountRoot,account.Id);SyncActiveAccount();Go(current);return true;
        }catch(Exception ex){PopupMessage(this,ErrorText(ex));return false;}
    }
    private void SaveActiveSession(MicrosoftSession session){
        var active=accountStore==null?null:accountStore.Active;
        if(active==null||active.Mode!="microsoft"||!string.Equals(active.MinecraftId,session.Id,StringComparison.OrdinalIgnoreCase))
            throw new IOException("A sessão não corresponde à conta ativa.");
        accountStore.SaveRenewed(accountRoot,active,session);
        data.Nickname=session.Name;microsoftAccount=session;
        user.Text=session.Name;RefreshAvatar();
    }
    private bool ReadyToLaunch(){
        if(testing)return true;
        if(accountStore!=null&&accountStore.Active!=null&&
            (accountStore.Active.Mode=="offline"||microsoftAccount!=null))return true;
        PopupMessage(this,"Selecione manualmente uma conta válida na aba Conta. Se a sessão Microsoft expirou, autentique novamente a mesma conta.");
        Go("Conta");return false;
    }
    private Image AccountAvatar(LauncherAccount account){
        if(testing)return PlayerHead.Default();
        string key=account.Mode=="microsoft"?"ms-"+account.MinecraftId:"offline-"+account.Name.ToLowerInvariant();
        return (account.Mode=="offline"?PlayerHead.Read(AvatarPath(key,true)):null)??PlayerHead.Read(AvatarPath(key,false))??PlayerHead.Default();
    }
    private Image AccountAvatarLarge(LauncherAccount account){
        using(var small=AccountAvatar(account)){
            var result=new Bitmap(48,48);
            using(var g=Graphics.FromImage(result)){
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(small,new Rectangle(0,0,48,48));
            }
            return result;
        }
    }
    private FlowLayoutPanel AccountIdentity(LauncherAccount account,int width){
        var details=Column();
        details.Controls.Add(LabelText(account.Name,15,Ink,true,Math.Max(110,width-70)));
        bool active=accountStore.ActiveId==account.Id;
        string status=account.Mode=="offline"?"Offline · perfil local":"Microsoft · Minecraft Java";
        if(account.Mode=="microsoft"&&!accountStore.HasCredential(accountRoot,account))status+=" · reconectar";else if(account.Mode=="microsoft"&&active&&microsoftAccount==null)status+=" · reconectar";
        details.Controls.Add(LabelText(status,10,Muted,false,Math.Max(110,width-70)));
        if(active)details.Controls.Add(LabelText("● Conta ativa",10,OnlineGreen,true));
        var avatar=new PictureBox{Size=new Size(48,48),SizeMode=PictureBoxSizeMode.Normal,Image=AccountAvatarLarge(account),Margin=new Padding(0,4,12,0),BackColor=Nav};
        avatar.Disposed+=(s,e)=>{if(avatar.Image!=null){avatar.Image.Dispose();avatar.Image=null;}};
        return Row(avatar,details);
    }
    private void ShowAccountMenu(){
        if(AccountsLocked){if(!busy&&!signingIn)Go("Conta");return;}
        if(accountStore.Accounts.Count==0){Go("Conta");return;}
        var fields=Column();
        LauncherAccount selected=null;
        bool manage=false,addMicrosoft=false;
        using(var dialog=Dialog("Trocar conta",fields)){
            dialog.ClientSize=new Size(600,Math.Min(610,220+accountStore.Accounts.Count*105));
            fields.Controls.Add(LabelText("Selecione a conta que deseja usar para jogar.",11,Muted,false,500));
            foreach(var account in accountStore.Accounts){
                var item=Card(500);item.Controls.Add(AccountIdentity(account,470));
                var select=Btn(accountStore.ActiveId==account.Id?"Conta ativa":"Usar esta conta",()=>{selected=account;dialog.DialogResult=DialogResult.OK;},accountStore.ActiveId!=account.Id);
                select.Enabled=accountStore.ActiveId!=account.Id;
                item.Controls.Add(select);fields.Controls.Add(item);
            }
            fields.Controls.Add(Row(Btn("+ Microsoft",()=>{addMicrosoft=true;dialog.Close();},true),Btn("Gerenciar contas",()=>{manage=true;dialog.Close();}),Btn("Fechar",()=>dialog.Close())));
            dialog.ShowDialog(this);
        }
        if(selected!=null)SwitchAccount(selected);
        else if(addMicrosoft)SignInMicrosoft(this);
        else if(manage)Go("Conta");
    }
    private void Account(FlowLayoutPanel body){
        body.Controls.Add(LabelText("Minhas contas",24,Ink,true));
        body.Controls.Add(LabelText("Cadastre várias contas. Apenas a conta selecionada manualmente será usada para jogar.",11,Muted,false,Math.Min(720,WidthForPage-40)));
        if(accountStore==null){body.Controls.Add(LabelText(accountLoadError??"Registro de contas indisponível.",11,Unavailable,false,Math.Min(700,WidthForPage-40)));return;}
        if(busy||signingIn)body.Controls.Add(LabelText("A troca de conta fica bloqueada durante instalações, login e execução do Minecraft.",10,Blue,false,Math.Min(700,WidthForPage-40)));
        foreach(var account in accountStore.Accounts){
            var card=Card(Math.Min(760,WidthForPage));
            card.Controls.Add(AccountIdentity(account,card.Width-40));
            bool active=accountStore.ActiveId==account.Id;
            var actions=Row();
            var select=Btn(active?"Conta ativa":"Usar esta conta",()=>SwitchAccount(account),!active);
            select.Enabled=!AccountsLocked&&!active;actions.Controls.Add(select);
            if(account.Mode=="microsoft"){
                var reconnect=Btn("Autenticar novamente",()=>SignInMicrosoft(this,account.Id));
                reconnect.Enabled=!AccountsLocked;actions.Controls.Add(reconnect);
            }else{
                var rename=Btn("Editar apelido",()=>RenameOfflineAccount(account));rename.Enabled=!AccountsLocked;actions.Controls.Add(rename);
            }
            var remove=Btn("Remover conta",()=>RemoveAccount(account));remove.Enabled=!AccountsLocked&&(!active||accountStore.Accounts.Count==1);actions.Controls.Add(remove);
            if(active&&accountStore.Accounts.Count>1)card.Controls.Add(LabelText("Para remover esta conta, selecione outra primeiro.",9,Muted));
            card.Controls.Add(actions);body.Controls.Add(card);
        }
        var online=Card(Math.Min(760,WidthForPage));
        online.Controls.Add(LabelText("Adicionar conta Microsoft",15,Ink,true));
        online.Controls.Add(LabelText("Entre pelo navegador oficial. As outras contas continuarão cadastradas.",10,Muted,false,online.Width-40));
        var login=Btn("+ Adicionar Microsoft",()=>SignInMicrosoft(this),true);login.Enabled=!AccountsLocked;online.Controls.Add(login);body.Controls.Add(online);
        var offline=Card(Math.Min(760,WidthForPage));
        offline.Controls.Add(LabelText("Adicionar conta offline",15,Ink,true));
        offline.Controls.Add(LabelText("Perfis locais não são contas Microsoft autenticadas.",10,Muted,false,offline.Width-40));
        var name=NicknameInput();Field(offline,"Apelido",name);
        var add=Btn("+ Adicionar offline",()=>{if(AddOfflineAccount(name.Text,this))Go("Conta");},true);
        add.Enabled=false;name.TextChanged+=(s,e)=>add.Enabled=!AccountsLocked&&Preferences.NicknameValid(name.Text.Trim());
        offline.Controls.Add(add);body.Controls.Add(offline);
    }
    private void RenameOfflineAccount(LauncherAccount account){
        if(AccountsLocked)return;
        var fields=Column();
        using(var dialog=Dialog("Editar apelido offline",fields)){
            dialog.ClientSize=new Size(540,290);
            fields.Controls.Add(LabelText("Mudar o apelido pode mudar a identidade offline usada por mundos e servidores. Os arquivos existentes não serão convertidos.",10,Muted,false,460));
            var name=NicknameInput();name.Text=account.Name;Field(fields,"Apelido",name);
            fields.Controls.Add(Row(Btn("Salvar",()=>{
                try{accountStore.RenameOffline(accountRoot,account,name.Text);SyncActiveAccount();dialog.DialogResult=DialogResult.OK;}
                catch(Exception ex){PopupMessage(dialog,ErrorText(ex));}
            },true),Btn("Cancelar",()=>dialog.Close())));
            if(dialog.ShowDialog(this)==DialogResult.OK)Go("Conta");
        }
    }
    private void RemoveAccount(LauncherAccount account){
        if(AccountsLocked)return;
        if(PopupMessage(this,"Remover "+account.Name+" deste launcher? A sessão local será apagada. Os mundos, mods e instâncias serão preservados.","Remover conta",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        try{accountStore.Remove(accountRoot,account);SyncActiveAccount();Go("Conta");}
        catch(Exception ex){SyncActiveAccount();Go("Conta");PopupMessage(this,ErrorText(ex));}
    }
    internal void TestMultiAccountsUi(){
        var oldStore=accountStore;string oldRoot=accountRoot,oldMode=data.AccountMode,oldNick=data.Nickname;var oldSession=microsoftAccount;
        string folder=Path.Combine(Path.GetTempPath(),"nl-accounts-ui-"+Guid.NewGuid().ToString("N").Substring(0,8));
        try{
            accountRoot=folder;accountStore=new AccountStore();
            var first=accountStore.AddOffline(folder,"NerdPlayer");var second=accountStore.AddOffline(folder,"NerdBuilder");
            var ms=accountStore.AddMicrosoft(folder,new MicrosoftSession{Name="NerdTech",Id=new string('c',32),AccessToken="fixture",RefreshToken="fixture-renew",Expires=DateTime.UtcNow.AddHours(1)},null);
            SyncActiveAccount();Go("Conta");Application.DoEvents();
            if(data.Nickname!=first.Name||accountStore.ActiveId!=first.Id||microsoftAccount!=null)throw new IOException("Conta ativa mudou no cadastro.");
            if(!SwitchAccount(ms)||!CanManageSkins||microsoftAccount.Name!="NerdTech")throw new IOException("Troca Microsoft inválida.");
            busy=true;if(SwitchAccount(second)||accountStore.ActiveId!=ms.Id)throw new IOException("Troca durante atividade permitida.");busy=false;
            if(!SwitchAccount(second)||microsoftAccount!=null||CanManageSkins||data.Nickname!="NerdBuilder")throw new IOException("Troca offline inválida.");
            Go("Conta");Application.DoEvents();
            using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save("nerd-multi-accounts-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
            Exception failure=null;
            using(var timer=new Timer{Interval=150}){
                timer.Tick+=(s,e)=>{
                    timer.Stop();
                    try{
                        if(popups.Count!=1)throw new IOException("Seletor de contas ausente.");
                        using(var bitmap=new Bitmap(Width,Height)){Controls[0].DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save("nerd-account-switch-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
                        var button=Descendants(Controls[0]).OfType<Button>().FirstOrDefault(b=>b.Text=="Usar esta conta"&&b.Enabled);
                        if(button==null)throw new IOException("Ação de troca ausente.");button.PerformClick();
                    }catch(Exception ex){failure=ex;if(popups.Count>0)popups.Peek().Close();}
                };
                timer.Start();ShowAccountMenu();
            }
            if(failure!=null)throw failure;
            if(accountStore.ActiveId!=first.Id||data.Nickname!=first.Name)throw new IOException("Seletor rápido não mudou a conta.");
        }finally{
            busy=false;accountStore=oldStore;accountRoot=oldRoot;data.AccountMode=oldMode;data.Nickname=oldNick;microsoftAccount=oldSession;avatarKey=null;
            if(Directory.Exists(folder))Directory.Delete(folder,true);Go("Início");
        }
    }
}
