using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private readonly Dictionary<string,string> serverVersions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    private FlowLayoutPanel homeTransfer;
    private Label homeTransferText;
    private NerdProgress homeTransferBar;
    private Button homeTransferCancel, homeTransferDismiss; private bool homeTransferFinished; private string homeTransferFinalText;
    private bool homeTransferRequested;
    private string homeTransferTitle;

    private void HomeTransfers(FlowLayoutPanel parent,int width)
    {
        homeTransfer=Card(Math.Min(width-8,760));
        homeTransfer.Controls.Add(LabelText("Carregando",15,Ink,true));
        homeTransferText=LabelText("",10,Ink,false,homeTransfer.Width-40);
        homeTransfer.Controls.Add(homeTransferText);
        homeTransferBar=new NerdProgress(homeTransfer.Width-40);
        homeTransfer.Controls.Add(homeTransferBar);
        homeTransferCancel=Btn("Cancelar preparação",()=>{
            if(preparation==null||!canCancel)return;
            preparation.Cancel();canCancel=false;activity="Cancelando a preparação…";
            UpdateActivityView();
        });
        homeTransfer.Controls.Add(homeTransferCancel);
        homeTransferDismiss=Btn("Fechar",()=>EndHomeTransfer(false)); homeTransfer.Controls.Add(homeTransferDismiss); parent.Controls.Add(homeTransfer);
        RefreshHomeTransfer();
    }
    private void RefreshHomeTransfer()
    {
        if(current!="Início"||homeTransfer==null||homeTransfer.IsDisposed)return;
        bool show=homeTransferRequested&&(busy||!string.IsNullOrEmpty(homeTransferTitle));
        bool running=!homeTransferFinished && activity=="Minecraft em execução."; bool active=busy&&!homeTransferFinished;
        if(show){
            homeTransferText.Text=(string.IsNullOrEmpty(homeTransferTitle)?"":homeTransferTitle+" · ")+(homeTransferFinished?homeTransferFinalText:activity);
            homeTransferText.ForeColor=running?OnlineGreen:Ink;
            homeTransferBar.Visible=active&&!running;
            if(active&&!running)homeTransferBar.SetStatus(activity);
            homeTransferCancel.Visible=active&&canCancel&&preparation!=null; homeTransferDismiss.Visible=homeTransferFinished;
        }
        homeTransfer.Visible=show;
        if(!show||!active||running)homeTransferBar.Visible=false;
        viewport.RefreshMetrics();
    }
    private void BeginHomeTransfer(string title)
    {
        homeTransferFinished=false; homeTransferFinalText=null; homeTransferRequested=current=="Início";
        homeTransferTitle=homeTransferRequested?title:null;
        RefreshHomeTransfer();
    }
    private void EndHomeTransfer(bool keepMessage)
    {
        homeTransferFinished=keepMessage&&homeTransferRequested; homeTransferFinalText=homeTransferFinished?activity:null; if(!keepMessage){homeTransferRequested=false;homeTransferTitle=null;}
        RefreshHomeTransfer();
    }

    private sealed class HomeServerCard : Panel
    {
        internal readonly Button PlayButton,CopyButton;
        internal readonly string ServerName,Endpoint,Game;
        private readonly Image logo;
        internal HomeServerCard(Dashboard owner,NetworkServer record,Server server,string result,string version,int width)
        {
            ServerName=record.Name;Endpoint=PublicAddress(server);
            var game=Regex.Match(version??"",@"(?<![\d.])(?:1\.\d{1,2}(?:\.\d{1,2})?|[2-9]\d\.\d{1,2}(?:\.\d{1,2})?)(?![\d.])");
            Game=game.Success?game.Value:"Não informada";
            Size=new Size(width,218);Margin=new Padding(0,0,8,12);BackColor=Surface;DoubleBuffered=true;
            logo=owner.ServerArt(record,server);
            var icon=new InstanceLogo(logo??owner.grass){Location=new Point(14,14),Size=new Size(54,54)};
            Controls.Add(icon);
            var title=NewsLine(record.Name,width-90,OnlineGreen,true);
            title.Location=new Point(80,15);Controls.Add(title);
            var online=NewsLine("● Online  ·  "+result,width-90,PlayerColor(result),false);
            online.Location=new Point(80,40);Controls.Add(online);
            var ver=NewsLine("Minecraft "+Game,width-28,Blue,true);
            ver.Location=new Point(14,80);Controls.Add(ver);
            var addr=NewsLine(Endpoint,width-28,Muted,false);
            addr.Location=new Point(14,104);Controls.Add(addr);
            var available=NewsLine(PortalCatalog.ValidPack(record.Pack)?"Instalação automática indisponível":"Download não publicado",width-28,Waiting,false);
            available.Location=new Point(14,130);Controls.Add(available);
            PlayButton=Btn("Jogar",null);PlayButton.Enabled=false;
            PlayButton.AccessibleName="Jogar "+record.Name+" (indisponível)";
            int buttonWidth=(width-36)/2;
            PlayButton.Bounds=new Rectangle(14,166,buttonWidth,38);Controls.Add(PlayButton);
            CopyButton=Btn("Copiar IP",null);
            CopyButton.Bounds=new Rectangle(22+buttonWidth,166,buttonWidth,38);
            CopyButton.Click+=(s,e)=>{
                try{Clipboard.SetText(Endpoint);CopyButton.Text="IP copiado";}catch(System.Runtime.InteropServices.ExternalException){CopyButton.Text="Tente novamente";}
            };
            Controls.Add(CopyButton);
            AccessibleName=record.Name+" · Minecraft "+Game+" · "+Endpoint+" · "+result;
            ClipRounded(this,14);
        }
        protected override void Dispose(bool disposing){if(disposing&&logo!=null)logo.Dispose();base.Dispose(disposing);}
    }

    private void HomeServers(FlowLayoutPanel parent,int width)
    {
        parent.Controls.Add(Row(LabelText("Servidores",17,Ink,true),Btn("Ver servidores →",()=>Go("Servidores"))));
        var row=Row();row.WrapContents=true;row.MaximumSize=new Size(width,0);
        int columns=Math.Max(1,Math.Min(3,width/294));
        int tileWidth=Math.Min(390,Math.Max(220,width/columns-8));
        foreach(var record in portal.Servers){
            Server endpoint;string result,version;
            if(record.ComingSoon||!PortalCatalog.Endpoint(record.Address,record.Name,out endpoint)||
                !serverResults.TryGetValue(Address(endpoint),out result)||
                !Regex.IsMatch(result??"", @"^\d+/\d+ jogadores$"))continue;
            serverVersions.TryGetValue(Address(endpoint),out version);
            row.Controls.Add(new HomeServerCard(this,record,endpoint,result,version,tileWidth));
        }
        if(row.Controls.Count==0)parent.Controls.Add(LabelText(readingServers?"Consultando servidores ativos…":"Nenhum servidor ativo confirmado no momento.",10,Muted,false,width-16));
        else parent.Controls.Add(row);
    }

    internal void TestHomeServers()
    {
        var oldPortal=portal;
        var oldResults=serverResults.ToArray();var oldVersions=serverVersions.ToArray();
        string oldActivity=activity;
        try{
            portal=PortalCatalog.Included();
            portal.Servers=portal.Servers.Concat(new[]{new NetworkServer{Name="Offline",Page=PortalCatalog.Site+"/servidores/?servidor=offline",Address="offline.example.com"}}).ToArray();
            serverResults.Clear();serverVersions.Clear();
            for(int i=0;i<portal.Servers.Length;i++){
                Server server;PortalCatalog.Endpoint(portal.Servers[i].Address,portal.Servers[i].Name,out server);
                serverResults[Address(server)]=i==2?"Sem resposta":"0/80 jogadores";
                serverVersions[Address(server)]=i==0?"mohist 1.20.1":"Youer 1.21.1";
            }
            Go("Início");Application.DoEvents();PerformLayout();
            var cards=Descendants(viewport).OfType<HomeServerCard>().ToArray();
            if(cards.Length!=2||cards[0].Game!="1.20.1"||cards[1].Game!="1.21.1"||
                cards.Any(c=>c.PlayButton.Enabled||!c.CopyButton.Enabled)||cards[1].Endpoint!="xomaps.redenerds.com.br")
                throw new InvalidOperationException("Servidores ativos ou disponibilidade inválidos.");
            var page=viewport.Controls[0];
            busy=true;activity="Baixando modpack teste · 42%";BeginHomeTransfer("Servidor de teste");UpdateActivityView();
            if(current!="Início"||viewport.Controls[0]!=page||!homeTransfer.Visible||!homeTransferBar.HasPercentage||Math.Abs(homeTransferBar.Fraction-.42f)>.001f)
                throw new InvalidOperationException("Progresso na página inicial inválido.");
            viewport.ScrollControlIntoView(homeTransfer);Application.DoEvents();PerformLayout();
            using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save("nerd-home-servers.png",System.Drawing.Imaging.ImageFormat.Png);}
            busy=false;EndHomeTransfer(false); viewport.ScrollControlIntoView(cards[0]); Application.DoEvents(); PerformLayout(); using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save("nerd-active-servers-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
            if(homeTransfer.Visible)throw new InvalidOperationException("Progresso não ocultado.");
        }finally{
            busy=false;activity=oldActivity;EndHomeTransfer(false);portal=oldPortal;
            serverResults.Clear();foreach(var x in oldResults)serverResults[x.Key]=x.Value;
            serverVersions.Clear();foreach(var x in oldVersions)serverVersions[x.Key]=x.Value;
            Go("Início");
        }
    }
}
