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
        backPage=CreateHistoryButton(-1);
        forwardPage=CreateHistoryButton(1);
        backPage.AccessibleName="Voltar página";
        forwardPage.AccessibleName="Avançar página";
        foreach(var button in new[]{backPage,forwardPage}){
            button.Size=new Size(40,40);
            button.Visible=false;button.Margin=Padding.Empty;header.Controls.Add(button);
        }
        historyTips=new ToolTip{InitialDelay=350,AutoPopDelay=4500};
        historyTips.SetToolTip(backPage,"Voltar (Alt + ← / botão lateral do mouse)");
        historyTips.SetToolTip(forwardPage,"Avançar (Alt + → / botão lateral do mouse)");
        historyMouse=new NavigationMouse(this);Application.AddMessageFilter(historyMouse);
    }
    private Button CreateHistoryButton(int direction){
        var button=(AccentButton)Btn("",()=>TravelHistory(direction));
        button.HistoryArrow=direction;
        button.AutoSize=false;button.Size=new Size(40,40);
        button.Padding=Padding.Empty;button.Margin=Padding.Empty;
        button.TextAlign=ContentAlignment.MiddleCenter;
        return button;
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
            viewport.RestoreScroll(pageHistory[target].Scroll);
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

    private void AssertArrowGeometry(Button button){
        if(button.Width!=40||button.Height!=40||button.Parent==null||
            button.Top!=(button.Parent.ClientSize.Height-40)/2||
            button.Top!=user.Top||button.Top!=headerSearch.Parent.Top)
            throw new InvalidOperationException("Botões de navegação desalinhados.");
        using(var image=new Bitmap(button.Width,button.Height)){
            button.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
            int left=40,right=-1,top=40,bottom=-1;
            for(int y=8;y<32;y++)for(int x=8;x<32;x++){
                var c=image.GetPixel(x,y);
                if(c.R>115&&c.G>155&&c.B>190){
                    left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                }
            }
            if(right-left<14||bottom-top<8||Math.Abs(left+right-39)>1||Math.Abs(top+bottom-39)>1)
                throw new InvalidOperationException("Seta fora do centro: "+left+","+top+","+right+","+bottom);
            image.Save(button==backPage?"nerd-back-arrow-preview.png":"nerd-forward-arrow-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    internal void TestNavigationMotion(){
        Go("Início");Go("Instâncias");Go("Conta");TravelHistory(-1);
        Application.DoEvents();
        AssertArrowGeometry(backPage);AssertArrowGeometry(forwardPage);
        if(forwardPage.Left-backPage.Right!=10)throw new InvalidOperationException("Espaçamento das setas inválido.");
        if(!MotionEnabled)return;
        testPageMotion=true;
        try{
            Go("Configurações");
            if(!viewport.Animating||viewport.Controls[0].Top!=BufferedViewport.EntranceDistance)
                throw new InvalidOperationException("A navegação não iniciou a transição.");
            var watch=System.Diagnostics.Stopwatch.StartNew();bool intermediate=false;
            while(viewport.Animating&&watch.ElapsedMilliseconds<1500){
                Application.DoEvents();
                int y=viewport.Controls[0].Top;
                if(y>0&&y<BufferedViewport.EntranceDistance)intermediate=true;
                System.Threading.Thread.Sleep(12);
            }
            if(!intermediate||viewport.Animating||viewport.Controls[0].Top!=0)
                throw new InvalidOperationException("Transição real não concluiu.");
            Go("Configurações");
            if(viewport.Animating)throw new InvalidOperationException("Atualização da mesma página animada.");
            Go("Servidores");Go("Conta");
            if(!viewport.Animating||viewport.Controls.Count!=1)throw new InvalidOperationException("Navegação rápida inválida.");
            if(!TravelHistory(-1)||!viewport.Animating||current!="Servidores")throw new InvalidOperationException("Histórico cancelou a transição.");
            viewport.ScrollTo(0);
            if(viewport.Animating||viewport.Controls[0].Top!=0)throw new InvalidOperationException("Rolagem não interrompeu a animação.");
            Go("Início");viewport.FinishEntrance();
            if(viewport.Animating||viewport.Controls.Count!=1)throw new InvalidOperationException("Cancelamento inválido.");
        }finally{testPageMotion=false;viewport.FinishEntrance();}
        Go("Conta");TravelHistory(-1);Application.DoEvents();
        using(var image=new Bitmap(Width,Height)){
            DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
            image.Save("nerd-navigation-aligned-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
