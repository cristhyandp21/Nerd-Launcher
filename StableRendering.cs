using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private readonly Timer networkViewDelay=new Timer{Interval=350};
    private FlowLayoutPanel homeServersSection,homeNewsSection,homeStatusSection;
    private string serverCatalogStamp,serverStatusStamp,newsStamp;
    private int homeSectionWidth;
    private bool networkViewPending,popularViewPending;
    private static void Stamp(StringBuilder b,object value){
        string s=value==null?"":Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture);
        b.Append(s.Length).Append(':').Append(s).Append(';');
    }
    private string ServerCatalogStamp(){
        var b=new StringBuilder();
        foreach(var s in portal.Servers){Stamp(b,s.Name);Stamp(b,s.Page);Stamp(b,s.Address);Stamp(b,s.Pack);Stamp(b,s.ComingSoon);Stamp(b,s.Thumbnail==null?0:s.Thumbnail.GetHashCode());}
        foreach(var s in data.Servers){Stamp(b,s.Name);Stamp(b,Address(s));}
        return b.ToString();
    }
    private string ServerStatusStamp(){
        var b=new StringBuilder();
        foreach(var s in PingTargets()){
            string state,version;serverResults.TryGetValue(Address(s),out state);serverVersions.TryGetValue(Address(s),out version);
            Stamp(b,Address(s));Stamp(b,state);Stamp(b,version);byte[] icon;Stamp(b,serverIcons.TryGetValue(Address(s),out icon)?Convert.ToBase64String(icon):null);
        }
        // Starting a refresh doesn't erase an already displayed result.
        if(PingTargets().Any(s=>!serverResults.ContainsKey(Address(s))))Stamp(b,readingServers);
        return b.ToString();
    }
    private string NewsStamp(){
        var b=new StringBuilder();Stamp(b,portal.NewsChecked);Stamp(b,syncingPortal);Stamp(b,portalMessage);
        foreach(var a in portal.News){Stamp(b,a.Title);Stamp(b,a.Category);Stamp(b,a.Date);Stamp(b,a.Author);Stamp(b,a.Url);Stamp(b,a.Thumbnail==null?0:a.Thumbnail.GetHashCode());}
        return b.ToString();
    }
    private void CaptureNetworkStamps(){
        serverCatalogStamp=ServerCatalogStamp();serverStatusStamp=ServerStatusStamp();newsStamp=NewsStamp();
        popularViewPending=false;
    }
    private void InitStableRendering(){networkViewDelay.Tick+=(s,e)=>FlushNetworkView();}
    private void QueueNetworkView(){
        if(IsDisposed||Disposing)return;
        networkViewPending=true;
        if(!networkViewDelay.Enabled)networkViewDelay.Start();
    }
    private bool CanRefreshSections(){
        return Visible&&!inTray&&!changingTray&&!fadingOut&&!minimizeQueued&&!busy&&WindowState!=FormWindowState.Minimized&&popups.Count==0&&
            (searchResults==null||!searchResults.Visible)&&!viewport.Animating&&
            (current!="Início"||carousel==null||!carousel.Animating)&&!Descendants(viewport).OfType<StyledComboBox>().Any(c=>c.DroppedDown);
    }
    private static void ReplaceSection(FlowLayoutPanel section,Action build){
        if(section==null||section.IsDisposed)return;
        bool freeze=section.IsHandleCreated&&section.Visible;
        if(freeze)RedrawMessage(section.Handle,0x000B,IntPtr.Zero,IntPtr.Zero);
        section.SuspendLayout();
        try{
            var old=section.Controls.Cast<Control>().ToArray();
            build();
            foreach(var c in old)c.Dispose();
        }finally{
            section.ResumeLayout(true);
            if(freeze){RedrawMessage(section.Handle,0x000B,new IntPtr(1),IntPtr.Zero);RedrawWindow(section.Handle,IntPtr.Zero,IntPtr.Zero,0x0181);}
        }
    }
    private void FlushNetworkView(){
        if(IsDisposed||Disposing){networkViewDelay.Stop();return;}
        if(current!="Início"&&current!="Servidores"){networkViewPending=popularViewPending=false;networkViewDelay.Stop();return;}
        if(!networkViewPending&&!popularViewPending){networkViewDelay.Stop();return;} if(!CanRefreshSections())return;
        networkViewDelay.Stop();
        string catalog=ServerCatalogStamp(),status=ServerStatusStamp(),news=NewsStamp();
        bool catalogChanged=serverCatalogStamp!=catalog,statusChanged=serverStatusStamp!=status,newsChanged=newsStamp!=news;
        bool popularChanged=popularViewPending;
        networkViewPending=popularViewPending=false;
        if(current=="Início"){
            if(homeServersSection==null||homeServersSection.IsDisposed||homeStatusSection==null||homeStatusSection.IsDisposed)return;
            if(!catalogChanged&&!statusChanged&&!newsChanged&&!popularChanged)return;
            int scroll=viewport.Position;
            var page=viewport.Controls.Count==1?viewport.Controls[0]:null;
            if(page!=null)page.SuspendLayout();
            try{
                if(catalogChanged||popularChanged)PopulateShortcuts();
                if(catalogChanged||statusChanged){
                    ReplaceSection(homeServersSection,()=>HomeServers(homeServersSection,homeSectionWidth));
                    ReplaceSection(homeStatusSection,()=>FillNetworkStatus(homeStatusSection));
                }
                if(newsChanged)ReplaceSection(homeNewsSection,()=>NewsCards(homeNewsSection,homeSectionWidth));
            }finally{if(page!=null)page.ResumeLayout(true);}
            viewport.RefreshMetrics();viewport.ScrollTo(scroll);
        }else if(catalogChanged||statusChanged||newsChanged){
            int scroll=viewport.Position;Go(current);viewport.ScrollTo(scroll);
        }
        serverCatalogStamp=catalog;serverStatusStamp=status;newsStamp=news;
    }
    internal void TestStableRendering(){
        Go("Início");Application.DoEvents();
        var page=viewport.Controls[0];var banner=carousel;
        var newsGroup=homeNewsSection;
        var serverGroup=homeServersSection;
        var original=portal;var oldResults=serverResults.ToArray();
        try{
            var next=PortalCatalog.Included();
            portal=next;
            Server first;if(!PortalCatalog.Endpoint(next.Servers[0].Address,next.Servers[0].Name,out first))throw new InvalidOperationException("Servidor de teste inválido.");
            serverResults[Address(first)]="5/80 jogadores";
            QueueNetworkView();FlushNetworkView();
            if(page!=viewport.Controls[0]||banner!=carousel||serverGroup!=homeServersSection||newsGroup!=homeNewsSection)throw new InvalidOperationException("Atualização de rede recriou a página.");
            if(!Descendants(homeServersSection).OfType<HomeServerCard>().Any(c=>c.Endpoint==PublicAddress(first)))throw new InvalidOperationException("Status não atualizado.");
            var controls=homeServersSection.Controls.Cast<Control>().ToArray();
            QueueNetworkView();FlushNetworkView();
            if(!controls.SequenceEqual(homeServersSection.Controls.Cast<Control>()))throw new InvalidOperationException("Atualização idêntica recriou controles.");
        }finally{portal=original;serverResults.Clear();foreach(var r in oldResults)serverResults[r.Key]=r.Value;networkViewDelay.Stop();Go("Início");}
    }
}
