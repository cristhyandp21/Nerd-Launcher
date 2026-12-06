using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private static readonly Color OccupancyOrange=Color.FromArgb(255,175,83);
    private static readonly Color OccupancyRed=Color.FromArgb(255,104,113);
    private readonly Dictionary<string,byte[]> serverIcons=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);

    private static bool PlayerCounts(string result,out int online,out int max){
        online=max=0;
        var m=Regex.Match(result??"",@"\A(\d+)/(\d+) jogadores(?:\s.*)?\z");
        return m.Success&&int.TryParse(m.Groups[1].Value,out online)&&int.TryParse(m.Groups[2].Value,out max);
    }
    private static Color PlayerColor(string result){
        int n,max;
        if(!PlayerCounts(result,out n,out max)||max<=0)return Muted;
        if(n>=max)return OccupancyRed;
        return (long)n*100>=70L*max?OccupancyOrange:OnlineGreen;
    }
    private static bool IsServerOnline(string result){
        int n,max;return PlayerCounts(result,out n,out max);
    }
    private static Bitmap DecodeServerIcon(byte[] bytes){
        if(!ServerStatus.ValidIcon(bytes))return null;
        try{
            using(var stream=new MemoryStream(bytes))using(var image=Image.FromStream(stream,false,true))
                if(image.Width==64&&image.Height==64&&image.RawFormat.Guid==System.Drawing.Imaging.ImageFormat.Png.Guid)return new Bitmap(image);
        }catch(ArgumentException){}catch(OutOfMemoryException){}
        return null;
    }
    private Image ServerArt(NetworkServer record,Server server){
        var logo=record==null?null:DecodeThumbnail(record.Thumbnail);
        if(logo!=null)return logo;
        byte[] bytes;
        return server!=null&&serverIcons.TryGetValue(Address(server),out bytes)?DecodeServerIcon(bytes):null;
    }
    private sealed class ServerLogo : Control
    {
        private readonly Image image;
        private readonly string initials;
        internal ServerLogo(string name,Image image){
            this.image=image;initials=new string((name??"").Where(char.IsLetterOrDigit).Take(2).ToArray()).ToUpperInvariant();
            Size=new Size(78,78);Margin=new Padding(0,0,16,8);BackColor=Surface;
            AccessibleName="Logo de "+name;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<5||Height<5)return;
            using(var shape=Rounded(new Rectangle(1,1,Width-3,Height-3),12)){
                using(var fill=new SolidBrush(Nav))g.FillPath(fill,shape);
                if(image!=null){
                    var state=g.Save();g.SetClip(shape);
                    float scale=Math.Min((Width-8)/(float)image.Width,(Height-8)/(float)image.Height);
                    int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image,new Rectangle((Width-w)/2,(Height-h)/2,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel);g.Restore(state);
                }else using(var font=new Font("Segoe UI",23,FontStyle.Bold))
                    TextRenderer.DrawText(g,initials,font,ClientRectangle,Blue,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
                using(var pen=new Pen(Border))g.DrawPath(pen,shape);
            }
        }
        protected override void Dispose(bool disposing){if(disposing&&image!=null)image.Dispose();base.Dispose(disposing);}
    }
    private sealed class SlotMeter : Control
    {
        private readonly float fraction;
        private readonly Color color;
        internal SlotMeter(int online,int max,int width,Color color){
            fraction=max>0?Math.Min(1,online/(float)max):0;this.color=color;
            Size=new Size(Math.Max(80,width),8);Margin=new Padding(0,3,0,10);BackColor=Surface;
            AccessibleName=max>0?"Ocupação: "+((double)online*100/max).ToString("0.#")+"%":"Ocupação não informada";
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<2||Height<2)return;
            using(var path=Rounded(new Rectangle(0,0,Width-1,Height-1),4))using(var fill=new SolidBrush(Border))g.FillPath(fill,path);
            int w=(int)Math.Round((Width-1)*fraction);
            if(w>0)using(var path=Rounded(new Rectangle(0,0,w,Height-1),4))using(var fill=new SolidBrush(color))g.FillPath(fill,path);
        }
    }
    private Control DetailedServerCard(NetworkServer record,Server server)
    {
        bool official=record!=null;
        string name=official?record.Name:server.Name;
        string result=null,version=null;
        if(server!=null){serverResults.TryGetValue(Address(server),out result);serverVersions.TryGetValue(Address(server),out version);}
        bool online=IsServerOnline(result);
        bool waiting=string.IsNullOrEmpty(result);
        int n,max;bool counts=PlayerCounts(result,out n,out max);
        var card=Card(Math.Min(760,WidthForPage));
        card.Name=official?record.Page:"personal-"+Address(server);
        card.AccessibleName=name;
        var title=LabelText(name,17,online?OnlineGreen:Ink,true,Math.Max(150,Math.Min(330,card.Width-150)));
        title.Name="server-name";
        var details=Column();
        details.Controls.Add(title);
        var status=online?"● Online":server==null?(record.ComingSoon?"● Em breve":"● Endereço a confirmar"):waiting?(readingServers?"● Consultando…":"● Aguardando consulta"):"● Sem resposta";
        details.Controls.Add(LabelText(status,10,online?OnlineGreen:server!=null&&!waiting?Unavailable:Waiting));
        details.Controls.Add(LabelText(PublicAddress(server),10,Blue,false,Math.Max(150,Math.Min(330,card.Width-150))));
        details.Controls.Add(LabelText("Versão: "+(string.IsNullOrWhiteSpace(version)?"Não informada":version),9,Muted,false,Math.Max(150,Math.Min(330,card.Width-150))));
        var occupancy=LabelText(counts?result:"Jogadores: não informado",14,counts?PlayerColor(result):Muted,true,240);
        occupancy.Name="server-players";
        var capacity=Column();
        capacity.Padding=new Padding(8,4,0,0);
        capacity.Controls.Add(occupancy);
        if(counts&&max>0){
            capacity.Controls.Add(LabelText(((double)n*100/max).ToString("0.#")+"% dos slots ocupados",10,Muted));
            capacity.Controls.Add(new SlotMeter(n,max,Math.Min(210,card.Width-40),PlayerColor(result)));
        }
        var header=Row(new ServerLogo(name,ServerArt(record,server)),details,capacity);
        card.Controls.Add(header);
        var actions=Row();
        if(server!=null){
            var copy=Btn("Copiar IP",null,true);
            copy.Click+=(s,e)=>{try{Clipboard.SetText(PublicAddress(server));copy.Text="IP copiado";}catch(System.Runtime.InteropServices.ExternalException){copy.Text="Tente novamente";}};
            actions.Controls.Add(copy);
        }
        if(official){
            actions.Controls.Add(Btn("Site do servidor ↗",()=>OpenUrl(record.Page)));
            actions.Controls.Add(TrackTransferButton(Btn(RnInstalled(record)!=null?"Jogar":"Instalar e jogar",()=>PlayOfficialServer(record),true),record.Name)); if(PortalCatalog.ValidPack(record.Pack))actions.Controls.Add(Btn("Modpack oficial ↗",()=>OpenUrl(record.Pack)));
        }else{
            actions.Controls.Add(Btn("Remover",()=>{if(PopupMessage(this,"Remover "+name+" da sua lista?","Remover servidor",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){data.Servers.Remove(server);Save("Servidores");}}));
        }
        card.Controls.Add(actions);
        return card;
    }
    internal void TestDetailedServers(){
        if(PlayerColor("69/100 jogadores")!=OnlineGreen||PlayerColor("70/100 jogadores")!=OccupancyOrange||
            PlayerColor("99/100 jogadores")!=OccupancyOrange||PlayerColor("100/100 jogadores")!=OccupancyRed||
            PlayerColor("101/100 jogadores")!=OccupancyRed||PlayerColor("0/0 jogadores")!=Muted||IsServerOnline("Sem resposta"))
            throw new InvalidOperationException("Limites de ocupação incorretos.");
        using(var bitmap=new Bitmap(64,64))using(var stream=new MemoryStream()){
            using(var graphics=Graphics.FromImage(bitmap))graphics.Clear(OnlineGreen);
            bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            string encoded="data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());
            byte[] icon=ServerStatus.StatusIcon(encoded);
            using(var decoded=DecodeServerIcon(icon)){
                if(decoded==null||decoded.Width!=64||decoded.Height!=64)throw new InvalidOperationException("Ícone do servidor inválido.");
            }
            if(ServerStatus.StatusIcon("data:image/png;base64,invalid")!=null||ServerStatus.StatusIcon("https://example.com/icon.png")!=null)
                throw new InvalidOperationException("Ícone malformado aceito.");
        }
        var original=portal;var results=serverResults.ToArray();var servers=data.Servers.ToArray();
        try{
            portal=PortalCatalog.Included();
            data.Servers.Clear();data.Servers.Add(new Server{Name="Servidor cheio · teste",Host="example.com",Port=25565});
            serverResults.Clear();
            Server first,second;PortalCatalog.Endpoint(portal.Servers[0].Address,portal.Servers[0].Name,out first);PortalCatalog.Endpoint(portal.Servers[1].Address,portal.Servers[1].Name,out second);
            serverResults[Address(first)]="35/80 jogadores";serverResults[Address(second)]="85/100 jogadores";serverResults[Address(data.Servers[0])]="100/100 jogadores";
            Go("Servidores");Application.DoEvents();PerformLayout();
            var names=Descendants(viewport).OfType<Label>().Where(l=>l.Name=="server-name").ToArray();
            var slots=Descendants(viewport).OfType<Label>().Where(l=>l.Name=="server-players").ToArray();
            if(names.Length!=3||names.Any(l=>l.ForeColor!=OnlineGreen)||slots.Length!=3||slots[0].ForeColor!=OnlineGreen||slots[1].ForeColor!=OccupancyOrange||slots[2].ForeColor!=OccupancyRed||
               Descendants(viewport).OfType<ServerLogo>().Count()!=3||Descendants(viewport).OfType<SlotMeter>().Count()!=3)
                throw new InvalidOperationException("Cards de servidor inválidos.");
            using(var bitmap=new Bitmap(Width,Height)){
                DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
                bitmap.Save("nerd-server-cards-preview.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            var savedCatalog=PortalCatalog.Load(root);
            if(savedCatalog.Servers.Any(x=>x.Thumbnail!=null)){
                portal=savedCatalog;data.Servers.Clear();serverResults.Clear();
                int k=0;
                foreach(var record in savedCatalog.Servers){
                    Server endpoint;
                    if(PortalCatalog.Endpoint(record.Address,record.Name,out endpoint)){
                        serverResults[Address(endpoint)]=k==0?"35/80 jogadores":k==1?"85/100 jogadores":"100/100 jogadores";
                        k++;
                    }
                }
                Go("Servidores");Application.DoEvents();PerformLayout();
                using(var bitmap=new Bitmap(Width,Height)){
                    DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
                    bitmap.Save("nerd-server-catalog-sample.png",System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            Go("Conta");Application.DoEvents();
            var nick=Descendants(viewport).OfType<TextBox>().FirstOrDefault(t=>t.MaxLength==16);
            if(nick==null||nick.Width>280||nick.Height>nick.PreferredHeight+2)throw new InvalidOperationException("Campo de apelido desproporcional.");
            using(var bitmap=new Bitmap(Width,Height)){
                DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save("nerd-offline-account-preview.png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }finally{
            portal=original;serverResults.Clear();foreach(var item in results)serverResults[item.Key]=item.Value;data.Servers.Clear();data.Servers.AddRange(servers);Go("Início");
        }
    }
}
