using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private sealed class HistoryEntry
    {
        internal string Page;
        internal int Scroll;
    }
    private readonly List<HistoryEntry> pageHistory=new List<HistoryEntry>();
    private int historyIndex=-1;
    private bool travelingHistory;
    private Button backPage,forwardPage;
    private Action arrangeNavigation;
    private NavigationMouse historyMouse;
    private ToolTip historyTips;
    private void InitHistory(Panel header)
    {
        backPage=Btn("←",()=>TravelHistory(-1));
        forwardPage=Btn("→",()=>TravelHistory(1));
        backPage.AccessibleName="Voltar página";
        forwardPage.AccessibleName="Avançar página";
        foreach(var button in new[]{backPage,forwardPage}){
            button.Size=new Size(36,40);button.Font=new Font("Segoe UI",15,FontStyle.Regular);
            button.Visible=false;button.Margin=Padding.Empty;header.Controls.Add(button);
        }
        historyTips=new ToolTip{InitialDelay=350,AutoPopDelay=4500};
        historyTips.SetToolTip(backPage,"Voltar (Alt + ← / botão lateral do mouse)");
        historyTips.SetToolTip(forwardPage,"Avançar (Alt + → / botão lateral do mouse)");
        historyMouse=new NavigationMouse(this);Application.AddMessageFilter(historyMouse);
    }
    private void DisposeHistory(){
        if(historyMouse!=null){Application.RemoveMessageFilter(historyMouse);historyMouse=null;}
        if(historyTips!=null){historyTips.Dispose();historyTips=null;}
    }
    private int HistoryTarget(int direction){
        for(int i=historyIndex+direction;i>=0&&i<pageHistory.Count;i+=direction)
            if(pageHistory[i].Page!="Skins"||CanManageSkins)return i;
        return -1;
    }
    private void UpdateHistoryButtons(){
        if(backPage==null||forwardPage==null)return;
        backPage.Visible=HistoryTarget(-1)>=0;
        forwardPage.Visible=HistoryTarget(1)>=0;
        if(arrangeNavigation!=null)arrangeNavigation();
    }
    private void RecordNavigation(string page){
        if(travelingHistory)return;
        if(historyIndex>=0&&pageHistory[historyIndex].Page==page)return;
        if(historyIndex>=0)pageHistory[historyIndex].Scroll=viewport.Position;
        if(historyIndex+1<pageHistory.Count)pageHistory.RemoveRange(historyIndex+1,pageHistory.Count-historyIndex-1);
        pageHistory.Add(new HistoryEntry{Page=page});
        if(pageHistory.Count>80)pageHistory.RemoveAt(0);
        historyIndex=pageHistory.Count-1;
    }
    private bool TravelHistory(int direction){
        if(IsDisposed||Disposing||!Visible||inTray||exiting||popups.Count>0||signingIn)return false;
        int target=HistoryTarget(direction);
        if(target<0)return false;
        if(historyIndex>=0)pageHistory[historyIndex].Scroll=viewport.Position;
        foreach(var select in Descendants(this).OfType<StyledComboBox>().ToArray())if(select.DroppedDown)select.DroppedDown=false;
        CloseQuickSearch();
        int previous=historyIndex;
        travelingHistory=true;historyIndex=target;
        try{
            Go(pageHistory[target].Page);
            viewport.ScrollTo(pageHistory[target].Scroll);
        }catch{historyIndex=previous;throw;}
        finally{travelingHistory=false;UpdateHistoryButtons();}
        return true;
    }
    private bool HistoryKey(Keys key){
        int direction=key==(Keys.Alt|Keys.Left)||key==Keys.BrowserBack?-1:
            key==(Keys.Alt|Keys.Right)||key==Keys.BrowserForward?1:0;
        if(direction==0)return false;
        TravelHistory(direction);return true;
    }
    private sealed class NavigationMouse : IMessageFilter
    {
        private readonly Dashboard owner;
        internal NavigationMouse(Dashboard owner){this.owner=owner;}
        public bool PreFilterMessage(ref Message m){
            if(m.Msg!=0x020B&&m.Msg!=0x020C&&m.Msg!=0x020D)return false;
            if(owner.IsDisposed||!owner.Visible)return false;
            var control=Control.FromChildHandle(m.HWnd);
            if(control==null||control.FindForm()!=owner)return false;
            int button=(int)((m.WParam.ToInt64()>>16)&0xffff);
            if(button!=1&&button!=2)return false;
            if(m.Msg==0x020C)owner.TravelHistory(button==1?-1:1);
            return true;
        }
    }
    internal void TestNavigationHistory(){
        Go("Início");pageHistory.Clear();historyIndex=-1;RecordNavigation("Início");UpdateHistoryButtons();
        if(backPage.Visible||forwardPage.Visible)throw new InvalidOperationException("Histórico inicial incorreto.");
        Go("Servidores");Go("Conta");
        int count=pageHistory.Count;
        Go("Conta");
        if(pageHistory.Count!=count||!backPage.Visible||forwardPage.Visible)throw new InvalidOperationException("Histórico duplicado.");
        backPage.PerformClick();
        if(current!="Servidores"||!forwardPage.Visible)throw new InvalidOperationException("Voltar não funcionou.");
        forwardPage.PerformClick();
        if(current!="Conta")throw new InvalidOperationException("Avançar não funcionou.");
        var message=Message.Create(global.Handle,0x020C,new IntPtr(1<<16),IntPtr.Zero);
        if(!historyMouse.PreFilterMessage(ref message)||current!="Servidores")throw new InvalidOperationException("Botão lateral voltar inválido.");
        message=Message.Create(global.Handle,0x020C,new IntPtr(2<<16),IntPtr.Zero);
        if(!historyMouse.PreFilterMessage(ref message)||current!="Conta")throw new InvalidOperationException("Botão lateral avançar inválido.");
        if(!HistoryKey(Keys.Alt|Keys.Left)||current!="Servidores")throw new InvalidOperationException("Atalho voltar inválido.");
        Go("Instâncias");if(forwardPage.Visible||pageHistory.Any(x=>x.Page=="Conta"))throw new InvalidOperationException("Histórico futuro não descartado.");
        Go("Conta");TravelHistory(-1);
        using(var image=new Bitmap(Width,Height)){
            DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
            image.Save("nerd-navigation-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
