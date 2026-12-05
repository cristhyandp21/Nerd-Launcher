using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private string skinOwner, skinLabel, skinStatus="";
    private byte[] selectedSkin;
    private bool slimSkin, walkSkin, skinLoaded, skinWorking;
    private bool CanManageSkins {get{return microsoftAccount!=null&&data.AccountMode=="microsoft";}}
    private void SyncSkinAccount()
    {
        string key=CanManageSkins?microsoftAccount.Id:null;
        if(skinOwner!=key){skinOwner=key;selectedSkin=null;skinLabel=null;skinStatus="";slimSkin=walkSkin=skinLoaded=false;}
        if(buttons.ContainsKey("Skins"))buttons["Skins"].Visible=CanManageSkins;
    }
    private string SkinFolder {get{return Path.Combine(root,"skins",skinOwner);}}
    private sealed class SavedSkin
    {
        internal string Path,Name;internal bool Slim;
        public override string ToString(){return Name+" · "+(Slim?"Alex":"Steve");}
    }
    private SavedSkin[] Library()
    {
        if(testing||!CanManageSkins||!Directory.Exists(SkinFolder))return new SavedSkin[0];
        return new DirectoryInfo(SkinFolder).GetFiles("*.png").Where(f=>f.Length<=131072).OrderByDescending(f=>f.LastWriteTimeUtc).Take(200).Select(f=>{
            string n=System.IO.Path.GetFileNameWithoutExtension(f.Name);bool slim=n.EndsWith("-slim",StringComparison.Ordinal);
            int cut=n.LastIndexOf('-');if(cut>=0)n=n.Substring(0,cut);cut=n.LastIndexOf('-');if(cut>=0)n=n.Substring(0,cut);
            return new SavedSkin{Path=f.FullName,Name=n.Replace('_',' '),Slim=slim};
        }).ToArray();
    }
    private void SaveSkin()
    {
        if(!CanManageSkins||selectedSkin==null||busy||signingIn||testing)return;
        try{
            Directory.CreateDirectory(SkinFolder);
            if(Directory.GetFiles(SkinFolder,"*.png").Length>=200)throw new IOException("Biblioteca cheia (200 skins). Remova uma para continuar.");
            string name=new string((skinLabel??"Skin").Where(c=>char.IsLetterOrDigit(c)||c==' '||c=='_').Take(42).ToArray()).Trim().Replace(' ','_');
            if(name.Length==0)name="Skin";
            string file=Path.Combine(SkinFolder,name+"-"+Guid.NewGuid().ToString("N")+"-"+(slimSkin?"slim":"classic")+".png");
            using(var bmp=SkinService.Decode(selectedSkin)){if(slimSkin&&bmp.Height==32)throw new IOException("O modelo Alex requer 64×64.");}
            File.WriteAllBytes(file,selectedSkin);skinStatus="Skin salva na biblioteca.";
        }catch(Exception ex){skinStatus=ErrorText(ex);}
        Go("Skins");
    }
    private void ImportSkin()
    {
        if(!CanManageSkins||busy||signingIn)return;
        using(var dialog=new OpenFileDialog{Filter="Skin Minecraft PNG|*.png",CheckFileExists=true}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{selectedSkin=SkinService.ReadFile(dialog.FileName);skinLabel=Path.GetFileNameWithoutExtension(dialog.FileName);
                using(var image=SkinService.Decode(selectedSkin))if(image.Height==32)slimSkin=false;
                skinLoaded=true;skinStatus="Prévia local. Clique em Aplicar na conta para alterar a skin oficial.";
            }catch(Exception ex){skinStatus=ErrorText(ex);}
        }
        Go("Skins");
    }
    private async void SkinOperation(string action)
    {
        if(!CanManageSkins||busy||signingIn||testing||skinWorking)return;
        var account=microsoftAccount;
        byte[] png=selectedSkin;bool slim=slimSkin;
        if(action=="apply"&&png==null)return;
        if(action=="reset"&&PopupMessage(this,"Restaurar a skin padrão da conta "+account.Name+"?","Restaurar skin",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(!CanManageSkins||microsoftAccount!=account||busy)return;
        busy=skinWorking=true;skinLoaded=true;skinStatus=action=="read"?"Consultando skin oficial…":"Atualizando perfil Minecraft…";
        Go("Skins");
        MicrosoftSession renewed=account;
        bool changed=false, profileRead=false;
        SkinService.ProfileSkin profile=null;
        try{
            await Task.Run(()=>{
                renewed=MicrosoftAuth.Renew(account);
                if(!string.Equals(renewed.Id,account.Id,StringComparison.OrdinalIgnoreCase))throw new IOException("A conta autenticada mudou.");
                if(action=="apply"){SkinService.Apply(renewed,png,slim);changed=true;}
                else if(action=="reset"){SkinService.Reset(renewed);changed=true;}
                profile=SkinService.Current(renewed);profileRead=true;
            });
            if(!CanManageSkins||microsoftAccount!=account)return;
            microsoftAccount=renewed;
            if(action=="apply"){selectedSkin=png;slimSkin=slim;skinLabel="Skin oficial";} else if(profile!=null){selectedSkin=profile.Png;slimSkin=profile.Slim;skinLabel="Skin oficial";}
            else{selectedSkin=null;skinLabel=null;slimSkin=false;}
            skinStatus=action=="apply"?"Skin aplicada à conta Minecraft.":action=="reset"?"Skin padrão restaurada.":profile==null?"Conta usando a skin padrão, sem textura personalizada.":"Skin oficial carregada.";
        }catch(Exception ex){
            if(CanManageSkins&&microsoftAccount==account){
                if(renewed!=null&&renewed.Id==account.Id)microsoftAccount=renewed;
                if(changed){selectedSkin=action=="apply"?png:null;slimSkin=action=="apply"&&slim;skinLabel=action=="apply"?"Skin oficial":null;
                    skinStatus="Alteração aceita pelo Minecraft. Não foi possível atualizar a prévia oficial.";}
                else skinStatus=ErrorText(ex);
            }
        }finally{
            if(CanManageSkins&&microsoftAccount.Id==account.Id){
                try{MicrosoftAuth.SaveSession(root,microsoftAccount);}catch(Exception){skinStatus+=" Não foi possível salvar a sessão renovada.";}
                if(changed||profileRead){
                    ++avatarRevision;avatarKey=AvatarKey;
                    if(selectedSkin!=null){
                        using(var image=SkinService.Decode(selectedSkin))
                        using(var head=PlayerHead.Extract(image)){
                            try{PlayerHead.Save(AvatarPath(AvatarKey,false),head);}catch(Exception){}
                            SetHead(new Bitmap(head));
                        }
                    }else{
                        try{File.Delete(AvatarPath(AvatarKey,false));}catch(Exception){}
                        avatarKey=null;RefreshAvatar();
                    }
                }
            }
            busy=skinWorking=false;
            if(!IsDisposed&&current=="Skins")Go("Skins");
            else if(!IsDisposed&&current=="Conta")Go("Conta");
        }
    }
    private void Skins(FlowLayoutPanel body)
    {
        if(!CanManageSkins)return;
        int width=Math.Min(760,WidthForPage),inner=width-32;
        bool enabled=!busy&&!signingIn&&!skinWorking;
        body.Controls.Add(LabelText("Skins",24,Ink,true));
        body.Controls.Add(LabelText("Minecraft Java · "+microsoftAccount.Name,11,Blue,true));
        var card=Card(width);
        card.Controls.Add(LabelText("Personalize seu personagem",15,Ink,true));
        card.Controls.Add(LabelText("Arraste para girar. Escolha o modelo e aplique a skin à conta original.",10,Muted,false,inner-8));
        var preview=new SkinPreview(Math.Min(300,inner-8));
        preview.SetSkin(selectedSkin,slimSkin);preview.Walk(walkSkin);
        var options=Column();options.MaximumSize=new Size(Math.Min(350,inner-8),0);
        options.Controls.Add(LabelText(skinLabel??"Nenhuma skin selecionada",13,Ink,true,Math.Min(320,inner-16)));
        var model=new StyledComboBox{Width=220,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink,Enabled=enabled};
        model.Items.AddRange(new object[]{"Steve · clássico","Alex · braços finos"});model.SelectedIndex=slimSkin?1:0;
        model.SelectedIndexChanged+=(s,e)=>{slimSkin=model.SelectedIndex==1;preview.SetModel(slimSkin);};
        Field(options,"Modelo do personagem",model);
        var walk=Btn(walkSkin?"Parar caminhada":"Animar caminhada",null);
        walk.Click+=(s,e)=>{walkSkin=!walkSkin;preview.Walk(walkSkin);walk.Text=walkSkin?"Parar caminhada":"Animar caminhada";};
        options.Controls.Add(walk);options.Controls.Add(Btn("Centralizar visão",()=>preview.ResetView()));
        var import=Btn("Importar PNG",ImportSkin,true);import.Enabled=enabled;options.Controls.Add(import);
        var apply=Btn("Aplicar na conta",()=>SkinOperation("apply"),true);apply.Enabled=enabled&&selectedSkin!=null;options.Controls.Add(apply);
        var row=Row(preview,options);row.WrapContents=true;row.MaximumSize=new Size(inner,0);card.Controls.Add(row);
        var refresh=Btn("Carregar skin oficial",()=>SkinOperation("read"));refresh.Enabled=enabled;
        var reset=Btn("Restaurar padrão",()=>SkinOperation("reset"));reset.Enabled=enabled;
        card.Controls.Add(Row(refresh,reset));
        if(skinStatus.Length>0)card.Controls.Add(LabelText(skinStatus,10,Blue,false,inner-8));
        if(skinWorking){var progress=new NerdProgress(Math.Min(420,inner-8));card.Controls.Add(progress);progress.SetStatus("Sincronizando perfil");}
        body.Controls.Add(card);
        var library=Card(width);
        library.Controls.Add(LabelText("Minha biblioteca",15,Ink,true));
        library.Controls.Add(LabelText("Skins salvas neste computador, separadas por conta Minecraft.",10,Muted,false,inner-8));
        var save=Btn("Salvar na biblioteca",SaveSkin,true);save.Enabled=enabled&&selectedSkin!=null;library.Controls.Add(save);
        SavedSkin[] entries;
        try{entries=Library();}catch(Exception){entries=new SavedSkin[0];library.Controls.Add(LabelText("Não foi possível ler a biblioteca."));}
        if(entries.Length==0)library.Controls.Add(LabelText("Nenhuma skin salva."));
        else{
            var list=new StyledComboBox{Width=Math.Min(480,inner-8),DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            list.Items.AddRange(entries);list.SelectedIndex=0;list.Enabled=enabled;library.Controls.Add(list);
            var load=Btn("Visualizar skin",()=>{
                if(!CanManageSkins||busy||signingIn)return;var entry=list.SelectedItem as SavedSkin;if(entry==null)return;
                try{selectedSkin=SkinService.ReadFile(entry.Path);slimSkin=entry.Slim;skinLabel=entry.Name;skinStatus="Skin da biblioteca selecionada.";}
                catch(Exception ex){skinStatus=ErrorText(ex);}Go("Skins");
            });load.Enabled=enabled;
            var remove=Btn("Remover da biblioteca",()=>{
                if(!CanManageSkins||busy||signingIn)return;var entry=list.SelectedItem as SavedSkin;if(entry==null)return;
                if(PopupMessage(this,"Remover "+entry.Name+" da biblioteca local?","Remover skin",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                try{File.Delete(entry.Path);skinStatus="Skin removida da biblioteca local.";}catch(Exception ex){skinStatus=ErrorText(ex);}Go("Skins");
            });remove.Enabled=enabled;library.Controls.Add(Row(load,remove));
        }
        body.Controls.Add(library);
        if(!skinLoaded&&enabled&&!testing&&IsHandleCreated){BeginInvoke((Action)(()=>{if(!IsDisposed&&current=="Skins"&&!skinLoaded&&CanManageSkins&&!busy)SkinOperation("read");}));}
    }
    internal void TestSkins()
    {
        var old=microsoftAccount;var mode=data.AccountMode;
        try{
            microsoftAccount=null;data.AccountMode="offline";Go("Skins");
            if(current=="Skins"||buttons["Skins"].Visible)throw new InvalidOperationException("Aba de skins acessível offline.");
            microsoftAccount=new MicrosoftSession{Id=new string('a',32),Name="NerdPlayer"};data.AccountMode="microsoft";
            Go("Skins");
            if(current!="Skins"||!buttons["Skins"].Visible)throw new InvalidOperationException("Aba de skins ausente.");
            using(var image=new Bitmap(64,64))
            using(var stream=new MemoryStream()){
                using(var g=Graphics.FromImage(image)){
                                        g.FillRectangle(Brushes.SandyBrown,0,0,32,16);g.FillRectangle(Brushes.SaddleBrown,0,0,32,8);
                    g.FillRectangle(Brushes.SaddleBrown,8,8,8,2);g.FillRectangle(Brushes.White,9,11,2,1);g.FillRectangle(Brushes.White,13,11,2,1);
                    g.FillRectangle(Brushes.DarkBlue,10,11,1,1);g.FillRectangle(Brushes.DarkBlue,13,11,1,1);g.FillRectangle(Brushes.Sienna,11,14,2,1);
                    g.FillRectangle(Brushes.SteelBlue,0,16,56,16);g.FillRectangle(Brushes.SandyBrown,40,25,16,7);
                    g.FillRectangle(Brushes.SteelBlue,16,48,16,16);g.FillRectangle(Brushes.SteelBlue,32,48,16,16);g.FillRectangle(Brushes.SandyBrown,32,57,16,7);
                }
                image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);selectedSkin=stream.ToArray();skinLabel="Skin de teste";
                var multipart=SkinService.Multipart(selectedSkin,true,"test");
                var wire=System.Text.Encoding.ASCII.GetString(multipart);
                if(!wire.Contains("name=\"variant\"\r\n\r\nslim")||!wire.Contains("name=\"file\"; filename=\"skin.png\"")||!wire.EndsWith("\r\n--test--\r\n"))
                    throw new InvalidOperationException("Multipart inválido.");
                string tmp=Path.Combine(Path.GetTempPath(),"nerd-skin-test-"+Guid.NewGuid().ToString("N")+".png");
                try{File.WriteAllBytes(tmp,selectedSkin);if(!SkinService.ReadFile(tmp).SequenceEqual(selectedSkin))throw new InvalidOperationException("Falha ao ler skin salva.");}
                finally{if(File.Exists(tmp))File.Delete(tmp);}
                bool rejected=false;try{using(var bad=SkinService.Decode(new byte[24])){}}catch(IOException){rejected=true;}
                if(!rejected)throw new InvalidOperationException("Skin inválida foi aceita.");
            }
            Go("Skins");Application.DoEvents();PerformLayout();
            var viewer=Descendants(viewport).OfType<SkinPreview>().Single();
            using(var image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save("nerd-skins-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
            viewer.SetModel(true);viewer.Walk(true);viewer.ResetView();
            using(var image=new Bitmap(viewer.Width,viewer.Height)){viewer.DrawToBitmap(image,viewer.ClientRectangle);image.Save("nerd-skin-model.png",System.Drawing.Imaging.ImageFormat.Png);}
            microsoftAccount=null;data.AccountMode="offline";Go("Skins");
            if(current=="Skins"||selectedSkin!=null||buttons["Skins"].Visible)throw new InvalidOperationException("Conta offline reteve skins.");
        }finally{microsoftAccount=old;data.AccountMode=mode;Go("Início");}
    }
}
