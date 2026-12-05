using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private const int NetworkPanelWidth = 280;
    private static readonly Color OnlineGreen = Color.FromArgb(87,210,158);
    private static readonly Color Unavailable = Color.FromArgb(232,153,143);
    private static readonly Color Waiting = Color.FromArgb(232,191,118);

    private static string PublicAddress(Server server)
    {
        if(server==null)return "Endereço a confirmar";
        if(server.Port==25565)return server.Host;
        return Address(server);
    }
    private sealed class NetworkStatusTile : Control
    {
        private readonly string serverName,address,status,players;
        private readonly Image logo;
        private readonly Color signal,playerColor;
        private readonly float occupancy;
        private readonly bool hasCount;
        internal NetworkStatusTile(string name,string address,string result,Image logo)
        {
            serverName=name;this.address=address;this.logo=logo;playerColor=PlayerColor(result);
            var count=Regex.Match(result??"", @"^(\d+)/(\d+) jogadores(?:\s.*)?$");
            int online,max;
            hasCount=count.Success && int.TryParse(count.Groups[1].Value,out online) && int.TryParse(count.Groups[2].Value,out max);
            if(hasCount) {
                online=int.Parse(count.Groups[1].Value);max=int.Parse(count.Groups[2].Value);
                status="Online";signal=OnlineGreen;players=online+"/"+max+" jogadores";
                occupancy=max>0?Math.Min(1f,online/(float)max):0f;
            } else {
                status=string.IsNullOrEmpty(result)?"Aguardando consulta":result;
                signal=status=="Sem resposta"?Unavailable:Waiting;
                players=status=="Sem resposta"?"Status indisponível":"";
            }
            Size=new Size(NetworkPanelWidth-32,110);
            Margin=new Padding(0,0,0,8);
            BackColor=Surface;
            AccessibleName=serverName+", "+address+", "+status+(players.Length>0?", "+players:"");
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Surface);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(0,0,Width-1,Height-1),10))
            using(var fill=new SolidBrush(Nav))
            using(var border=new Pen(Border)) {
                g.FillPath(fill,path);g.DrawPath(border,path);
            }
            var icon=new Rectangle(10,12,36,36);
            using(var shape=Rounded(icon,8))
            using(var bg=new SolidBrush(Surface)) {
                g.FillPath(bg,shape);
                if(logo!=null) {
                    var state=g.Save();g.SetClip(shape);
                    float z=Math.Min(icon.Width/(float)logo.Width,icon.Height/(float)logo.Height);
                    int w=Math.Max(1,(int)Math.Round(logo.Width*z)),h=Math.Max(1,(int)Math.Round(logo.Height*z));
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(logo,new Rectangle(icon.X+(icon.Width-w)/2,icon.Y+(icon.Height-h)/2,w,h),0,0,logo.Width,logo.Height,GraphicsUnit.Pixel);
                    g.Restore(state);
                } else {
                    using(var font=new Font("Segoe UI",13,FontStyle.Bold))
                        TextRenderer.DrawText(g,new string(serverName.Where(char.IsLetterOrDigit).Take(2).ToArray()).ToUpperInvariant(),font,icon,Blue,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                }
            }
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
            using(var font=new Font("Segoe UI",10,FontStyle.Bold))
                TextRenderer.DrawText(g,serverName,font,new Rectangle(54,9,Width-64,23),hasCount?OnlineGreen:Ink,flags);
            // Use the full width for long DNS names, not the smaller space beside the logo.
            using(var font=new Font("Segoe UI",9,FontStyle.Regular)) {
                using(var brush=new SolidBrush(signal))g.FillEllipse(brush,55,35,7,7);
                TextRenderer.DrawText(g,status,font,new Rectangle(67,27,Width-77,23),signal,flags);
                TextRenderer.DrawText(g,address,font,new Rectangle(10,49,Width-20,23),Blue,flags);
                TextRenderer.DrawText(g,players,font,new Rectangle(10,72,Width-20,21),playerColor,flags);
            }
            if(hasCount){
                var track=new Rectangle(10,98,Width-20,4);
                using(var path=Rounded(track,2))
                using(var brush=new SolidBrush(Border))g.FillPath(brush,path);
                int w=(int)Math.Round(track.Width*occupancy);
                if(w>0)using(var brush=new SolidBrush(playerColor))
                using(var path=Rounded(new Rectangle(track.X,track.Y,w,track.Height),2))g.FillPath(brush,path);
            }
        }
        protected override void Dispose(bool disposing){if(disposing&&logo!=null)logo.Dispose();base.Dispose(disposing);}
    }
    private Control NetworkTile(NetworkServer record)
    {
        Server target;
        bool valid=PortalCatalog.Endpoint(record.Address,record.Name,out target);
        string result=null;
        if(valid)serverResults.TryGetValue(Address(target),out result);
        else result=record.ComingSoon?"Em breve":"Endereço a confirmar";
        if(valid&&result==null&&readingServers)result="Consultando…";
        return new NetworkStatusTile(record.Name,PublicAddress(valid?target:null),result,ServerArt(record,valid?target:null));
    }
    private Control NetworkTile(Server server)
    {
        string result;
        serverResults.TryGetValue(Address(server),out result);
        return new NetworkStatusTile(server.Name,PublicAddress(server),result??(readingServers?"Consultando…":null),ServerArt(null,server));
    }
    internal void TestNetworkTiles()
    {
        var previous=portal;
        var previousResults=serverResults.ToArray();
        try{
            portal=PortalCatalog.Included();
            Server first,second;
            if(!PortalCatalog.Endpoint(portal.Servers[0].Address,portal.Servers[0].Name,out first)||
                !PortalCatalog.Endpoint(portal.Servers[1].Address,portal.Servers[1].Name,out second))throw new InvalidOperationException("Endereços de teste inválidos.");
            serverResults[Address(first)]="0/80 jogadores";
            serverResults[Address(second)]="26/100 jogadores";
            portal.Servers=portal.Servers.Concat(new[]{new NetworkServer{Name="Servidor em teste",ComingSoon=true}}).ToArray();
            Go("Início");Application.DoEvents();PerformLayout();
            var tiles=Descendants(viewport).OfType<NetworkStatusTile>().ToArray();
            if(tiles.Length!=3||tiles.Any(t=>t.Width!=NetworkPanelWidth-32||t.Height!=110)||
               !tiles[0].AccessibleName.Contains("Online")||!tiles[0].AccessibleName.Contains(first.Host)||
               !tiles[1].AccessibleName.Contains("26/100 jogadores")||!tiles[2].AccessibleName.Contains("Em breve"))
                throw new InvalidOperationException("Cards de status inválidos.");
            if(PublicAddress(new Server{Host="example.com",Port=25566})!="example.com:25566")
                throw new InvalidOperationException("Porta personalizada omitida.");
            using(var bitmap=new Bitmap(Width,Height)){
                DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
                bitmap.Save("nerd-network-status-preview.png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }finally{portal=previous;serverResults.Clear();foreach(var item in previousResults)serverResults[item.Key]=item.Value;Go("Início");}
    }
}
