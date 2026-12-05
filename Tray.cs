using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private NotifyIcon tray;
    private ContextMenuStrip trayMenu;
    private ToolStripMenuItem trayOpen, trayLast, trayExit;
    private bool inTray, changingTray, closePromptPending, exiting, minimizeQueued;
    private FormWindowState restoreState=FormWindowState.Normal;
    private bool ExitBlocked { get { return busy || signingIn; } }

    private void InitTray()
    {
        trayMenu=new ContextMenuStrip { BackColor=Surface, ForeColor=Ink, ShowImageMargin=false, Padding=new Padding(4), Font=new Font("Segoe UI",10), Renderer=new ToolStripProfessionalRenderer(new TrayColors()) };
        trayOpen=new ToolStripMenuItem("Abrir",null,(s,e)=>RestoreTray());
        trayLast=new ToolStripMenuItem("Nenhuma instância recente",null,(s,e)=>PlayLastFromTray());
        trayExit=new ToolStripMenuItem("Fechar",null,(s,e)=>ExitFromTray());
        trayMenu.Items.AddRange(new ToolStripItem[]{trayOpen,trayLast,new ToolStripSeparator(),trayExit});
        trayMenu.Opening+=(s,e)=>UpdateTrayMenu();
        tray=new NotifyIcon { Icon=Icon, Text="Nerd Launcher · RN Team", ContextMenuStrip=trayMenu, Visible=false };
        tray.MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left)RestoreTray();};
        Resize+=(s,e)=>{
            if(changingTray||exiting||inTray||!Visible)return;
            if(WindowState==FormWindowState.Minimized)QueueTrayMinimize();
            else if(!minimizeQueued)restoreState=WindowState;
        };
        UpdateTrayMenu();
    }

    // Consume the native minimize command before Windows starts its animation.
    // The actual hide is deferred until the message and all resize handlers return.
    protected override void WndProc(ref Message m)
    {
        const int WM_SYSCOMMAND=0x0112, SC_MINIMIZE=0xF020;
        if(m.Msg==WM_SYSCOMMAND&&(m.WParam.ToInt64()&0xFFF0)==SC_MINIMIZE&&tray!=null&&!exiting){
            QueueTrayMinimize();
            return;
        }
        base.WndProc(ref m);
    }
    private void QueueTrayMinimize()
    {
        if(minimizeQueued||changingTray||inTray||exiting||IsDisposed||Disposing||!IsHandleCreated)return;
        minimizeQueued=true;
        BeginInvoke((Action)(()=>{
            if(!minimizeQueued)return;
            minimizeQueued=false;
            if(!IsDisposed&&!Disposing&&!exiting&&Visible)MinimizeToTray();
        }));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);

    private sealed class TrayColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground {get{return Surface;}}
        public override Color ImageMarginGradientBegin {get{return Surface;}}
        public override Color ImageMarginGradientMiddle {get{return Surface;}}
        public override Color ImageMarginGradientEnd {get{return Surface;}}
        public override Color MenuBorder {get{return Border;}}
        public override Color MenuItemBorder {get{return Blue;}}
        public override Color MenuItemSelected {get{return Color.FromArgb(48,59,90);}}
        public override Color MenuItemSelectedGradientBegin {get{return Color.FromArgb(48,59,90);}}
        public override Color MenuItemSelectedGradientEnd {get{return Color.FromArgb(48,59,90);}}
        public override Color SeparatorDark {get{return Border;}}
        public override Color SeparatorLight {get{return Surface;}}
    }

    private Instance LastPlayed()
    {
        return data.Instances.FirstOrDefault(i=>i.Id==data.LastPlayedInstanceId);
    }

    private void UpdateTrayMenu()
    {
        if(trayLast==null)return;
        var last=LastPlayed();
        trayLast.Text=last==null?"Nenhuma instância recente":"Jogar · "+last.Name;
        trayLast.Enabled=last!=null&&!ExitBlocked&&popups.Count==0&&!exiting;
        trayExit.Enabled=!exiting;
        if(tray!=null)tray.Text=busy?"Nerd Launcher · Em atividade":"Nerd Launcher · RN Team";
    }

    private void PersistTrayPreferences()
    {
        if(testing)return;
        if(preserveDamagedPreferences&&File.Exists(preferences)){
            File.Copy(preferences,preferences+".recovery-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
            preserveDamagedPreferences=false;
        }
        data.Save(preferences);
    }

    private void RecordLastPlayed(string id)
    {
        if(!data.Instances.Any(i=>i.Id==id)||data.LastPlayedInstanceId==id)return;
        data.LastPlayedInstanceId=id;
        try{PersistTrayPreferences();}catch(Exception){/* Keep the session's history even if saving fails. */}
        UpdateTrayMenu();
    }

    private void MinimizeToTray()
    {
        if(inTray||exiting||tray==null)return;
        changingTray=true;
        try{
            CloseQuickSearch(); HideUpdateNotice();
            minimizeQueued=false; resizeDelay.Stop(); windowMotion.Stop();viewport.FinishEntrance();fadingOut=false;
            if(WindowState!=FormWindowState.Minimized)restoreState=WindowState;
            inTray=true;tray.Visible=!testing;UpdateTrayMenu();
            // Hide the existing HWND; changing ShowInTaskbar recreates the HWND
            // and can leave a stale surface during native minimization.
            Hide();
            Opacity=1;
        }finally{changingTray=false;}
    }

    internal System.Windows.Forms.Timer ListenForActivation(InstanceActivation activation){
        var timer=new System.Windows.Forms.Timer{Interval=120};
        timer.Tick+=(s,e)=>{
            if(IsDisposed||Disposing||exiting||!IsHandleCreated||(!Visible&&!inTray))return;
            if(activation.Pending())RestoreTray();
        };
        timer.Start();
        return timer;
    }

    private void RestoreTray(bool checkUpdates=true)
    {
        if(exiting||IsDisposed||Disposing)return;minimizeQueued=false;
        changingTray=true;
        try{
            if(inTray){
                inTray=false;
                minimizeQueued=false; windowMotion.Stop(); fadingOut=false; Opacity=1;
                WindowState=restoreState==FormWindowState.Maximized?FormWindowState.Maximized:FormWindowState.Normal;
                Show();tray.Visible=false; PerformLayout(); viewport.RefreshMetrics(); Invalidate(true); RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0185);
            }else if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            if(!testing){BringToFront();Activate();}
        }finally{changingTray=false;}
        UpdateTrayMenu();
        if(checkUpdates)CheckLauncherUpdate(false);
    }

    private void PlayLastFromTray()
    {
        var last=LastPlayed();
        if(last==null||ExitBlocked||popups.Count>0||exiting)return;
        RestoreTray();Go("Início");Play(last);
    }

    private void ExitFromTray()
    {
        if(exiting)return;
        RestoreTray(false);
        if(popups.Count>0){Activate();return;}
        if(ExitBlocked){
            PopupMessage(this,"Há uma operação ou jogo em andamento. Aguarde a conclusão antes de encerrar o launcher.","Launcher em atividade");
            return;
        }
        RequestExit();
    }

    private void RequestExit()
    {
        if(exiting||ExitBlocked)return;
        exiting=true;
        if(!testing&&MotionEnabled&&Visible)StartWindowAnimation(true);
        else{allowClose=true;Close();}
    }

    private void HandleLauncherClosing(FormClosingEventArgs e)
    {
        if(e.CloseReason!=CloseReason.UserClosing||allowClose)return;
        if(testing)return;
        e.Cancel=true;
        if(exiting)return;
        if(popups.Count>0){popups.Peek().Close();return;}
        if(closePromptPending)return;
        if(data.CloseBehavior=="background"){QueueTrayMinimize();return;}
        if(data.CloseBehavior=="exit"&&!ExitBlocked){RequestExit();return;}
        closePromptPending=true;
        BeginInvoke((Action)(()=>{
            try{
                if(IsDisposed||exiting)return;
                string choice;bool remember;
                if(!PromptClose(out choice,out remember))return;
                if(choice=="exit"&&ExitBlocked){PopupMessage(this,"Uma operação ainda está em andamento.","Launcher em atividade");return;}
                if(remember){
                    string old=data.CloseBehavior;data.CloseBehavior=choice;
                    try{PersistTrayPreferences();}catch(Exception ex){data.CloseBehavior=old;PopupMessage(this,ErrorText(ex),"Não foi possível lembrar sua escolha");}
                }
                if(choice=="background")MinimizeToTray();else RequestExit();
            }finally{closePromptPending=false;}
        }));
    }

    private bool PromptClose(out string choice,out bool remember)
    {
        choice=null;remember=false;
        var fields=Column();
        using(var dialog=Dialog("Fechar Nerd Launcher",fields)){
            dialog.ClientSize=new Size(590,280);
            fields.Controls.Add(LabelText("O que deseja fazer?",15,Ink,true));
            fields.Controls.Add(LabelText("Você pode deixar o launcher rodando na bandeja do sistema ou encerrar completamente.",11,Muted,false,540));
            if(ExitBlocked)fields.Controls.Add(LabelText("Há uma operação em andamento. Você pode manter o launcher em segundo plano.",10,Waiting,false,540));
            var check=new CheckBox{Text="Lembrar minha escolha",AutoSize=true,ForeColor=Ink,BackColor=Surface,FlatStyle=FlatStyle.Flat,Margin=new Padding(0,8,0,12)};
            fields.Controls.Add(check);
            var background=Btn("Segundo plano",()=>dialog.DialogResult=DialogResult.Yes,true);
            background.Width=180;
            var exit=Btn("Fechar launcher",()=>dialog.DialogResult=DialogResult.No);
            exit.Enabled=!ExitBlocked;
            var cancel=Btn("Cancelar",()=>dialog.Close());
            cancel.Width=120;
            fields.Controls.Add(Row(background,exit,cancel));dialog.AcceptButton=background;dialog.CancelButton=cancel;
            var result=dialog.ShowDialog(this);
            remember=check.Checked;
            if(result==DialogResult.Yes){choice="background";return true;}
            if(result==DialogResult.No&&exit.Enabled){choice="exit";return true;}
            return false;
        }
    }

    private void AddTraySettings(FlowLayoutPanel body)
    {
        var card=Card(Math.Min(760,WidthForPage));
        card.Controls.Add(LabelText("Comportamento do launcher",15,Ink,true));
        card.Controls.Add(LabelText("Ao fechar a janela",10,Muted));
        var options=new StyledComboBox{Width=320,BackColor=Surface,ForeColor=Ink};
        options.Items.AddRange(new object[]{"Sempre perguntar","Manter em segundo plano","Fechar completamente"});
        options.SelectedIndex=data.CloseBehavior=="background"?1:data.CloseBehavior=="exit"?2:0;
        card.Controls.Add(options);
        card.Controls.Add(LabelText("Minimizar envia o launcher para a bandeja do Windows. Abra novamente pelo ícone da bandeja ou pelo executável.",10,Muted,false,card.Width-40));
        var feedback=LabelText("",10,Blue,false,card.Width-40);
        card.Controls.Add(Btn("Salvar preferência",()=>{
            var old=data.CloseBehavior;
            data.CloseBehavior=options.SelectedIndex==1?"background":options.SelectedIndex==2?"exit":"ask";
            try{PersistTrayPreferences();feedback.Text="Preferência salva.";}
            catch(Exception ex){data.CloseBehavior=old;feedback.Text=ErrorText(ex);}
        },true));
        card.Controls.Add(feedback);body.Controls.Add(card);
    }

    private void DisposeTray()
    {
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
    }

    internal void TestTray()
    {
        var previous=data.Instances;var previousId=data.LastPlayedInstanceId;var previousBehavior=data.CloseBehavior;
        try{
            data.Instances=new System.Collections.Generic.List<Instance>{new Instance{Name="Teste bandeja",Id=new string('b',32),Memory=4096}};
            RecordLastPlayed(data.Instances[0].Id);
            if(LastPlayed()!=data.Instances[0]||trayLast.Text!="Jogar · Teste bandeja"||!trayLast.Enabled)throw new InvalidOperationException("Última instância inválida.");
            busy=true;UpdateTrayMenu();if(trayLast.Enabled||!ExitBlocked)throw new InvalidOperationException("Proteção de atividade inválida.");
            busy=false;UpdateTrayMenu();
            Go("Início");var page=viewport.Controls[0];
            var hwnd=Handle; bool taskbar=ShowInTaskbar;
            for(int i=0;i<3;i++){
                // Send the same WM_SYSCOMMAND used by the title-bar minimize button.
                RedrawMessage(Handle,0x0112,new IntPtr(0xF020),IntPtr.Zero);
                if(!minimizeQueued||!Visible)throw new InvalidOperationException("Minimização não foi adiada.");
                Application.DoEvents();
                if(Visible||!inTray||IsWindowVisible(hwnd)||Handle!=hwnd||ShowInTaskbar!=taskbar)
                    throw new InvalidOperationException("Janela nativa não foi ocultada corretamente.");
                RestoreTray(); Application.DoEvents();
                if(!Visible||inTray||!IsWindowVisible(hwnd)||IsIconic(hwnd)||Handle!=hwnd||viewport.Controls[0]!=page)
                    throw new InvalidOperationException("Restauração nativa inválida.");
            }
            MinimizeToTray();if(Visible||!inTray||IsWindowVisible(hwnd))throw new InvalidOperationException("Janela não foi ocultada.");
            RestoreTray();if(!Visible||inTray||viewport.Controls[0]!=page)throw new InvalidOperationException("Janela não foi restaurada.");
            // A launch request must restore the original HWND and page through the same UI timer used in production.
            string activationName=InstanceActivation.Name+".traytest."+Guid.NewGuid().ToString("N");
            using(var activation=InstanceActivation.Create(activationName))
            using(var activationTimer=ListenForActivation(activation)){
                MinimizeToTray();
                if(!InstanceActivation.Signal(activationName,0))throw new InvalidOperationException("Ativação não sinalizada.");
                var clock=System.Diagnostics.Stopwatch.StartNew();
                while(inTray&&clock.ElapsedMilliseconds<3000){Application.DoEvents();System.Threading.Thread.Sleep(15);}
                if(inTray||!Visible||Handle!=hwnd||viewport.Controls[0]!=page)
                    throw new InvalidOperationException("Executável não restaurou a janela existente.");
                QueueTrayMinimize();RestoreTray();Application.DoEvents();
                if(inTray||!Visible)throw new InvalidOperationException("Minimização pendente não cancelada.");
            }
            Exception failure=null;
            using(var timer=new Timer{Interval=100}){
                timer.Tick+=(s,e)=>{
                    timer.Stop();
                    try{
                        var layer=Controls[0];
                        var checkbox=Descendants(layer).OfType<CheckBox>().Single(c=>c.Text=="Lembrar minha escolha");
                        checkbox.Checked=true;
                        using(var bitmap=new Bitmap(ClientSize.Width,ClientSize.Height)){layer.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save("nerd-close-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
                        popups.Peek().DialogResult=DialogResult.Yes;
                    }catch(Exception ex){failure=ex;if(popups.Count>0)popups.Peek().Close();}
                };
                timer.Start();
                string choice;bool remember;
                if(!PromptClose(out choice,out remember)||choice!="background"||!remember)throw new InvalidOperationException("Escolha de fechamento inválida.",failure);
            }
            var temp=Path.Combine(Path.GetTempPath(),"nerd-tray-"+Guid.NewGuid().ToString("N"),"profiles.json");
            try{
                data.CloseBehavior="background";data.Save(temp);
                var loaded=Preferences.Load(temp);
                if(loaded.CloseBehavior!="background"||loaded.LastPlayedInstanceId!=data.LastPlayedInstanceId)throw new InvalidOperationException("Preferência não persistida.");
            }finally{if(Directory.Exists(Path.GetDirectoryName(temp)))Directory.Delete(Path.GetDirectoryName(temp),true);}
            data.Instances.Clear();UpdateTrayMenu();
            if(trayLast.Enabled||LastPlayed()!=null)throw new InvalidOperationException("Instância removida permaneceu no menu.");
        }finally{busy=false;data.Instances=previous;data.LastPlayedInstanceId=previousId;data.CloseBehavior=previousBehavior;UpdateTrayMenu();Go("Início");}
    }
}
