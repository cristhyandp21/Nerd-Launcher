using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal static class PlayerHead
{
    internal static Bitmap Extract(Image texture)
    {
        if (texture.Width!=64 || (texture.Height!=64 && texture.Height!=32))
            throw new InvalidDataException("Skin inválida.");
        var result=new Bitmap(8,8,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(result)) {
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(texture,new Rectangle(0,0,8,8),new Rectangle(8,8,8,8),GraphicsUnit.Pixel);
            g.DrawImage(texture,new Rectangle(0,0,8,8),new Rectangle(40,8,8,8),GraphicsUnit.Pixel);
        }
        return result;
    }
    internal static Bitmap Default()
    {
        string[] rows={"HHHHHHHH","HHHHHHHH","HSSSSSSH","SSSSSSSS","SEESSEES","SWBSWBSS","SSNNSSSS","SSMMMMSS"};
        var bitmap=new Bitmap(8,8,PixelFormat.Format32bppArgb);
        for(int y=0;y<8;y++)for(int x=0;x<8;x++){
            char c=rows[y][x]; Color color;
            switch(c){
                case 'H':color=Color.FromArgb(68,44,31);break;
                case 'E':color=Color.FromArgb(190,140,104);break;
                case 'W':color=Color.FromArgb(239,239,240);break;
                case 'B':color=Color.FromArgb(73,86,151);break;
                case 'N':color=Color.FromArgb(155,102,76);break;
                case 'M':color=Color.FromArgb(104,65,46);break;
                default:color=Color.FromArgb(191,143,106);break;
            }
            bitmap.SetPixel(x,y,color);
        }
        return bitmap;
    }
    internal static Bitmap Read(string path)
    {
        try {
            if(!File.Exists(path)||new FileInfo(path).Length>32768)return null;
            using(var image=Image.FromFile(path))
                if(image.Width==8 && image.Height==8)return new Bitmap(image);
        }catch(Exception){}
        return null;
    }
    internal static void Save(string path,Image head)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try {
            head.Save(temp,ImageFormat.Png);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static Bitmap Fetch(string uuid,string nickname)
    {
        if(string.IsNullOrEmpty(uuid)){
            if(!Preferences.NicknameValid(nickname))return null;
            var identity=Vanilla.Json(Vanilla.Fetch("https://api.mojang.com/users/profiles/minecraft/"+Uri.EscapeDataString(nickname),new[]{"api.mojang.com"},32768));
            uuid=Vanilla.Field(identity,"id");
        }
        if(!Regex.IsMatch(uuid??"",@"\A[0-9a-fA-F]{32}\z"))return null;
        var profile=Vanilla.Json(Vanilla.Fetch("https://sessionserver.mojang.com/session/minecraft/profile/"+uuid,new[]{"sessionserver.mojang.com"},65536));
        if(!string.Equals(Vanilla.Field(profile,"id"),uuid,StringComparison.OrdinalIgnoreCase))return null;
        foreach(var item in (IEnumerable)profile["properties"]){
            var prop=Vanilla.Object(item);
            if(Vanilla.Field(prop,"name")!="textures")continue;
            var decoded=Convert.FromBase64String(Vanilla.Field(prop,"value"));
            if(decoded.Length>32768)return null;
            var textures=Vanilla.Object(Vanilla.Json(decoded)["textures"]);
            object skin;
            if(!textures.TryGetValue("SKIN",out skin))return null;
            string url=Vanilla.Field(Vanilla.Object(skin),"url");
            Uri uri;
            if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Host!="textures.minecraft.net"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
                !Regex.IsMatch(uri.AbsolutePath,@"\A/texture/[0-9a-fA-F]{32,128}\z")||uri.Query.Length!=0||uri.Fragment.Length!=0)return null;
            var bytes=Vanilla.Fetch("https://textures.minecraft.net"+uri.AbsolutePath,new[]{"textures.minecraft.net"},128*1024);
            using(var stream=new MemoryStream(bytes))
            using(var image=Image.FromStream(stream,false,true)){
                if(image.RawFormat.Guid!=ImageFormat.Png.Guid)return null;
                return Extract(image);
            }
        }
        return null;
    }
}

internal sealed partial class Dashboard
{
    private string avatarKey;
    private int avatarRevision;
    private string AvatarKey { get { return microsoftAccount!=null ? "ms-"+microsoftAccount.Id.ToLowerInvariant() : !testing&&accountStore!=null&&accountStore.Active!=null&&accountStore.Active.Mode=="microsoft"?"ms-"+accountStore.Active.MinecraftId:"offline-"+data.Nickname.ToLowerInvariant(); } }
    private string AvatarPath(string key,bool local) { return Path.Combine(root,"avatars",key+(local?".local.png":".png")); }
    private void SetHead(Image head)
    {
        var button=(AccentButton)user;
        var old=button.Avatar;
        button.Avatar=head;
        button.Invalidate();
        if(old!=null)old.Dispose();
    }
    private async void RefreshAvatar()
    {
        string key=AvatarKey;
        if(avatarKey==key)return;
        avatarKey=key;
        int revision=++avatarRevision;
        string nick=microsoftAccount==null?data.Nickname:microsoftAccount.Name;
        string uuid=microsoftAccount!=null?microsoftAccount.Id:!testing&&accountStore!=null&&accountStore.Active!=null&&accountStore.Active.Mode=="microsoft"?accountStore.Active.MinecraftId:null;
        string path=AvatarPath(key,false);
        var local=uuid==null&&!testing?PlayerHead.Read(AvatarPath(key,true)):null;
        var cached=testing?null:PlayerHead.Read(path);
        SetHead(local??cached??PlayerHead.Default());
        if(local!=null){if(cached!=null)cached.Dispose();return;}
        if(testing||!Visible||!data.PrivacyAcknowledged||!data.AllowAvatarLookup||data.AccountMode==null){if(!testing)avatarKey=null;return;}
        if(cached!=null && DateTime.UtcNow-File.GetLastWriteTimeUtc(path)<TimeSpan.FromHours(6))return;
        Bitmap head=null;
        try{
            head=await Task.Run(()=>PlayerHead.Fetch(uuid,nick));
            if(head==null||IsDisposed||!data.AllowAvatarLookup||revision!=avatarRevision||AvatarKey!=key)return;
            try{PlayerHead.Save(path,head);}catch(Exception){}
            SetHead(head);head=null;
        }catch(Exception){}finally{if(head!=null)head.Dispose();}
    }
    private void RememberOfflineHead(Image head)
    {
        if(microsoftAccount!=null||testing)return;
        ++avatarRevision;
        try{PlayerHead.Save(AvatarPath(AvatarKey,true),head);}catch(Exception){notice="Skin exibida nesta sessão; não foi possível salvar o avatar.";}
        SetHead(new Bitmap(head));
    }
    internal void TestAvatar()
    {
        using(var texture=new Bitmap(64,64,PixelFormat.Format32bppArgb)){
            texture.SetPixel(8,8,Color.Red);texture.SetPixel(40,8,Color.Blue);
            texture.SetPixel(9,8,Color.Green);
            using(var face=PlayerHead.Extract(texture)){
                if(face.GetPixel(0,0).ToArgb()!=Color.Blue.ToArgb()||face.GetPixel(1,0).ToArgb()!=Color.Green.ToArgb())throw new InvalidOperationException("Recorte de skin incorreto.");
            }
        }
        var button=(AccentButton)user;
        if(button.Avatar==null||button.Avatar.Width!=8)throw new InvalidOperationException("Avatar padrão ausente.");
        Go("Início"); ApplicationDoPreview();
    }
    private void ApplicationDoPreview()
    {
        System.Windows.Forms.Application.DoEvents();
        using(var preview=new Bitmap(Width,Height)){
            DrawToBitmap(preview,new Rectangle(0,0,Width,Height));
            preview.Save("nerd-avatar-preview.png",ImageFormat.Png);
        }
    }
}
