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
    private string homeTransferTitle; private Label homeTransferHeading; private readonly List<Tuple<Button,string,string,bool>> transferButtons=new List<Tuple<Button,string,string,bool>>();

    private void HomeTransfers(FlowLayoutPanel parent,int width)
    {
        homeTransfer=Card(Math.Min(width-8,760));
        homeTransferHeading=LabelText("Instalação e execução",15,Ink,true);homeTransfer.Controls.Add(homeTransferHeading);
        homeTransferText=LabelText("",10,Ink,false,homeTransfer.Width-40);
        homeTransfer.Controls.Add(homeTransferText);
        homeTransferBar=new NerdProgress(homeTransfer.Width-40);
        homeTransfer.Controls.Add(homeTransferBar);
        homeTransferCancel=Btn("Cancelar instalação",()=>{
            if(preparation==null||!canCancel)return;
            preparation.Cancel();canCancel=false;activity="Cancelando a preparação…";
            UpdateActivityView();
        });

        homeTransferDismiss=Btn("Fechar",()=>EndHomeTransfer(false)); homeTransfer.Controls.Add(Row(homeTransferCancel,Btn("Ver downloads",()=>Go("Downloads")),homeTransferDismiss)); parent.Controls.Add(homeTransfer);
        RefreshHomeTransfer();
    }
    private void RefreshHomeTransfer()
    {
        RefreshTransferButtons(); if(homeTransfer==null||homeTransfer.IsDisposed)return;
        bool show=homeTransferRequested&&(busy||!string.IsNullOrEmpty(homeTransferTitle));
        bool running=!homeTransferFinished && activity=="Minecraft em execução."; bool active=busy&&!homeTransferFinished;
        if(show){
            homeTransferText.Text=(string.IsNullOrEmpty(homeTransferTitle)?"":homeTransferTitle+" · ")+(homeTransferFinished?homeTransferFinalText:activity);
            homeTransferHeading.Text=running?"Minecraft em execução":homeTransferFinished?"Última operação":"Instalação e preparação";homeTransferText.ForeColor=running?OnlineGreen:homeTransferFinished&&activity.StartsWith("Minecraft encerrado")?OnlineGreen:Ink;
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
        homeTransferFinished=false; homeTransferFinalText=null; homeTransferRequested=true;
        homeTransferTitle=title;
        RefreshHomeTransfer(); RevealTransfer();
    }
    private void RevealTransfer(){if(homeTransfer!=null&&!homeTransfer.IsDisposed&&homeTransfer.Visible)viewport.ScrollControlIntoView(homeTransfer);}
    private Button TrackTransferButton(Button button,string title){transferButtons.Add(Tuple.Create(button,title,button.Text,button.Enabled));RefreshTransferButtons();return button;}
    private void RefreshTransferButtons(){transferButtons.RemoveAll(x=>x.Item1.IsDisposed);foreach(var x in transferButtons){bool active=busy&&homeTransferRequested&&string.Equals(homeTransferTitle,x.Item2,StringComparison.OrdinalIgnoreCase);string label=active?(activity=="Minecraft em execução."?"Em execução":"Em andamento..."):x.Item3;if(x.Item1.Text!=label)x.Item1.Text=label;bool enabled=x.Item4&&!busy;if(x.Item1.Enabled!=enabled)x.Item1.Enabled=enabled;}}
    private void EndHomeTransfer(bool keepMessage)
    {
        homeTransferFinished=keepMessage&&homeTransferRequested; homeTransferFinalText=homeTransferFinished?activity:null; if(!keepMessage){homeTransferRequested=false;homeTransferTitle=null;}
        RefreshHomeTransfer();
    }

    internal void TestTransferPages(){
        var previous=portal;var previousPacks=packs;var previousActivity=activity;
        var op=new System.Threading.CancellationTokenSource();
        try{
            portal=PortalCatalog.Included();Go("Servidores");Application.DoEvents();
            var title=portal.Servers[0].Name;var page=viewport.Controls[0];
            busy=canCancel=true;preparation=op;activity="Verificando fontes: 10/20";BeginHomeTransfer(title);UpdateActivityView();
            if(current!="Servidores"||page!=viewport.Controls[0]||!homeTransfer.Visible||!homeTransferBar.HasPercentage||Math.Abs(homeTransferBar.Fraction-.5f)>.001f||!homeTransferCancel.Visible)throw new InvalidOperationException("Server transfer view failed.");
            if(!transferButtons.Any(x=>x.Item2==title&&!x.Item1.Enabled&&x.Item1.Text=="Em andamento..."))throw new InvalidOperationException("Server action feedback failed.");
            activity="Instalando pacote: 42/100 · example.jar";UpdateActivityView();
            if(Math.Abs(homeTransferBar.Fraction-.42f)>.001f)throw new InvalidOperationException("File progress failed.");
            RevealTransfer();Application.DoEvents();using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save("nerd-server-transfer-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
            packs=new[]{new Pack{Id="12345678",Provider="curseforge",Title=title,Description="Teste de progresso",Author="RN"}};
            Go("Explorar");Application.DoEvents();if(!homeTransfer.Visible||Math.Abs(homeTransferBar.Fraction-.42f)>.001f)throw new InvalidOperationException("Explore transfer state lost.");
            Go("Downloads");Application.DoEvents();if(activityProgress==null||Math.Abs(activityProgress.Fraction-.42f)>.001f)throw new InvalidOperationException("Downloads state lost.");
            Go("Servidores");Application.DoEvents();homeTransferCancel.PerformClick();if(!op.IsCancellationRequested||canCancel)throw new InvalidOperationException("Cancel action failed.");
            activity="Minecraft em execução.";UpdateActivityView();if(!homeTransfer.Visible||homeTransferBar.Visible||!homeTransferText.Text.Contains(activity))throw new InvalidOperationException("Running status failed.");
            busy=false;activity="Minecraft encerrado.";EndHomeTransfer(true);if(!homeTransfer.Visible||!homeTransferDismiss.Visible||homeTransferBar.Visible)throw new InvalidOperationException("Completion state failed.");
            homeTransferDismiss.PerformClick();if(homeTransfer.Visible)throw new InvalidOperationException("Dismiss failed.");
        }finally{busy=canCancel=false;preparation=null;op.Dispose();EndHomeTransfer(false);portal=previous;packs=previousPacks;activity=previousActivity;Go("Início");}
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
            var supported=Vanilla.RnPackFor(record)!=null;var installed=supported&&owner.RnInstalled(record)!=null;var available=NewsLine(installed?"Modpack instalado":supported?"Instalação oficial disponível":"Download não publicado",width-28,installed?OnlineGreen:Waiting,false);
            available.Location=new Point(14,130);Controls.Add(available);
            PlayButton=Btn(installed?"Jogar":"Instalar e jogar",()=>owner.PlayOfficialServer(record),supported);PlayButton.Enabled=supported;owner.TrackTransferButton(PlayButton,record.Name);
            PlayButton.AccessibleName=PlayButton.Text+" "+record.Name;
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
                cards.Any(c=>!c.PlayButton.Enabled||!c.CopyButton.Enabled)||cards[1].Endpoint!="xomaps.redenerds.com.br")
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
