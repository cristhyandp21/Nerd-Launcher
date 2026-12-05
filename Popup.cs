using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private readonly Stack<Popup> popups = new Stack<Popup>();
    private Popup Dialog(string name, FlowLayoutPanel fields) { CloseQuickSearch(); return new Popup(this,name,fields); }

    private DialogResult PopupMessage(IWin32Window owner, string message, string title = "Nerd Launcher",
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
    {
        var fields = Column();
        using (var dialog = Dialog(title,fields)) {
            dialog.ClientSize = new Size(540,260);
            string kind = icon == MessageBoxIcon.Question ? "CONFIRMAÇÃO" : "INFORMAÇÃO";
            fields.Controls.Add(LabelText(kind,10,Blue,true));
            fields.Controls.Add(LabelText(message,12,Ink,false,460));
            if (buttons == MessageBoxButtons.YesNo) {
                var no = Btn("Cancelar",()=>dialog.DialogResult=DialogResult.No);
                var yes = Btn("Confirmar",()=>dialog.DialogResult=DialogResult.Yes,true);
                fields.Controls.Add(Row(yes,no)); dialog.CancelButton=no; dialog.AcceptButton=no;
            } else {
                var ok=Btn("Entendi",()=>dialog.DialogResult=DialogResult.OK,true);
                fields.Controls.Add(ok); dialog.AcceptButton=ok; dialog.CancelButton=ok;
            }
            return dialog.ShowDialog(owner);
        }
    }

    internal void TestPopups()
    {
        if (!testing) return;
        Go("Instâncias");
        int controls = Controls.Count;
        int count = data.Instances.Count;
        Exception failure = null;
        using (var timer = new System.Windows.Forms.Timer { Interval=150 }) {
            timer.Tick += (s,e) => {
                timer.Stop();
                try {
                    if(popups.Count!=1 || Controls.Count!=controls+1 || !popups.Peek().Visible)
                        throw new InvalidOperationException("Popup interno não foi exibido.");
                    if (Controls.Cast<Control>().Count(c=>c.Enabled)!=1)
                        throw new InvalidOperationException("Foco modal não isolado.");
                    using (var image=new Bitmap(ClientSize.Width,ClientSize.Height)) {
                        var layer=Controls[0]; if (!(layer is Overlay) || layer.Size!=ClientSize) throw new InvalidOperationException("Overlay fora da área visível."); layer.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                        image.Save("nerd-popup-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    using(var nestedTimer=new System.Windows.Forms.Timer{Interval=80}) {
                        nestedTimer.Tick+=(a,b)=>{nestedTimer.Stop(); if(popups.Count==2)popups.Peek().DialogResult=DialogResult.No; else {failure=new InvalidOperationException("Popup aninhado ausente."); if(popups.Count>0)popups.Peek().Close();}};
                        nestedTimer.Start();
                        if(PopupMessage(this,"Teste de confirmação.","Confirmar ação",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.No)
                            throw new InvalidOperationException("Confirmação inválida.");
                    }
                } catch(Exception error) {failure=error;}
                finally {if(popups.Count>0)popups.Peek().Close();}
            };
            timer.Start();
            Edit(null);
        }
        if(failure!=null)throw failure;
        if(popups.Count!=0 || Controls.Count!=controls || data.Instances.Count!=count || Controls.Cast<Control>().Any(c=>!c.Enabled))
            throw new InvalidOperationException("Popup não restaurou a interface.");
    }

    private sealed class Popup : IDisposable, IWin32Window
    {
        private readonly Dashboard host;
        private readonly string title;
        private readonly FlowLayoutPanel fields;
        private Overlay overlay;
        private PopupCard card;
        private BufferedViewport content;
        private ViewportWheel wheel;
        private bool closed, disposed, shown, notified;
        private DialogResult result;
        private Size requested = new Size(640,440);
        internal Button AcceptButton, CancelButton;
        internal event EventHandler Shown, FormClosed;
        internal Popup(Dashboard host,string title,FlowLayoutPanel fields) { this.host=host; this.title=title; this.fields=fields; }
        public IntPtr Handle { get { return host.Handle; } }
        internal Size ClientSize { get { return requested; } set { requested=value; } }
        internal bool IsDisposed { get { return disposed || closed || host.IsDisposed; } }
        internal bool Visible { get { return shown && !closed && overlay!=null && overlay.Visible; } }
        internal DialogResult DialogResult { get { return result; } set { result=value; if (value!=DialogResult.None) Close(); } }
        internal void Close() { if (closed) return; closed=true; if (result==DialogResult.None) result=DialogResult.Cancel; NotifyClosed(); } private void NotifyClosed() { if (shown && !notified) { notified=true; if (FormClosed!=null) FormClosed(this,EventArgs.Empty); } }
        internal bool HandleKey(Keys keys)
        {
            if (keys==Keys.Escape) {
                var combo=Descendants(fields).OfType<ComboBox>().FirstOrDefault(c=>c.DroppedDown);
                if (combo!=null) { combo.DroppedDown=false; return true; }
                Close(); return true;
            }
            if (keys==Keys.Enter && AcceptButton!=null && AcceptButton.Enabled) {
                if (Descendants(fields).OfType<ComboBox>().Any(c=>c.DroppedDown)) return false;
                var focused=Descendants(fields).FirstOrDefault(c=>c.Focused);
                if (focused is ButtonBase) return false;
                AcceptButton.PerformClick(); return true;
            }
            if (keys==(Keys.Control|Keys.K)) return true;
            return false;
        }
        internal DialogResult ShowDialog(IWin32Window owner = null)
        {
            if (shown || disposed) throw new InvalidOperationException("Popup já utilizado.");
            var previousFocus=FindFocused(host);
            var disabled=host.Controls.Cast<Control>().Where(c=>c.Enabled).ToArray();
            Bitmap backdrop=null;
            if (host.Visible && host.ClientSize.Width>0 && host.ClientSize.Height>0) {
                try {
                    backdrop=new Bitmap(host.Width,host.Height);
                    host.DrawToBitmap(backdrop,new Rectangle(0,0,host.Width,host.Height));
                } catch { if(backdrop!=null)backdrop.Dispose(); backdrop=null; }
            }
            overlay=new Overlay(backdrop) { Bounds=host.ClientRectangle, Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right, TabStop=false };
            card=new PopupCard { BackColor=Surface };
            var caption=LabelText(title,24,Ink,true);
            caption.AutoSize=false; caption.Height=44; caption.Location=new Point(24,16);
            caption.TextAlign=ContentAlignment.MiddleLeft; caption.AutoEllipsis=true;
            var close=Btn("×",Close); close.Size=new Size(38,38); close.AccessibleName="Fechar popup";
            card.Controls.Add(caption); card.Controls.Add(close);
            fields.Padding=new Padding(24,8,24,12);
            fields.BackColor=Surface; fields.AutoScroll=false;
            content=new BufferedViewport { BackColor=Surface };
            content.Rail.BackColor=Surface;
            card.Controls.Add(content); card.Controls.Add(content.Rail);
            content.Controls.Add(fields);
            overlay.Controls.Add(card);
            Action layout=()=>{
                int w=Math.Min(Math.Max(600,requested.Width+40),Math.Max(240,overlay.ClientSize.Width-48));
                int inner=Math.Max(1,w-30);
                fields.MaximumSize=new Size(inner,0); fields.MinimumSize=new Size(inner,0);
                fields.Width=inner; fields.PerformLayout();
                int desired=Math.Max(160,fields.GetPreferredSize(new Size(inner,0)).Height);
                int h=Math.Min(desired+98,Math.Max(160,overlay.ClientSize.Height-48));
                card.Size=new Size(w,h);
                card.Location=new Point((overlay.ClientSize.Width-w)/2,(overlay.ClientSize.Height-h)/2);
                caption.Width=Math.Max(1,w-100);
                close.Location=new Point(w-56,19);
                content.Bounds=new Rectangle(8,76,inner,Math.Max(1,h-98));
                content.Rail.Dock=DockStyle.None;
                content.Rail.Bounds=new Rectangle(inner+8,76,14,Math.Max(1,h-98));
                content.RefreshMetrics(); ClipRounded(card,18);
            };
            overlay.SizeChanged+=(s,e)=>layout();
            try {
                foreach(var c in disabled)c.Enabled=false;
                host.popups.Push(this);
                host.Controls.Add(overlay); overlay.Bounds=host.ClientRectangle; overlay.BringToFront();
                layout(); content.AttachPage(fields,false); layout();
                wheel=new ViewportWheel(content); Application.AddMessageFilter(wheel);
                shown=true;
                if(!host.Visible)host.Show();
                overlay.BringToFront();
                layout();
                var initial=Descendants(fields).FirstOrDefault(c=>c is TextBoxBase && c.CanFocus);
                if(initial!=null)initial.Focus(); else if(AcceptButton!=null && AcceptButton.CanFocus)AcceptButton.Focus(); else close.Focus();
                if(MotionEnabled && !host.testing) {
                    var start=card.Location; var watch=Stopwatch.StartNew();
                    while(!closed && watch.ElapsedMilliseconds<180 && !host.IsDisposed) {
                        double t=Math.Min(1,watch.Elapsed.TotalMilliseconds/180.0);
                        card.Location=new Point(start.X,start.Y+(int)Math.Round(18*Math.Pow(1-t,3)));
                        Application.DoEvents(); System.Threading.Thread.Sleep(12);
                    }
                    if(!card.IsDisposed)card.Location=start;
                }
                if(!closed && Shown!=null)Shown(this,EventArgs.Empty);
                while(!closed && !host.IsDisposed) { Application.DoEvents(); System.Threading.Thread.Sleep(12); }
                return result==DialogResult.None ? DialogResult.Cancel : result;
            } finally {
                closed=true;
                NotifyClosed();
                if(wheel!=null)Application.RemoveMessageFilter(wheel);
                if(host.popups.Count>0 && host.popups.Peek()==this)host.popups.Pop();
                if(overlay!=null) { host.Controls.Remove(overlay); }
                foreach(var c in disabled)if(!c.IsDisposed)c.Enabled=true;
                if(previousFocus!=null && !previousFocus.IsDisposed && previousFocus.CanFocus)previousFocus.Focus();
            }
        }
        private static Control FindFocused(Control parent) {
            if(parent.Focused)return parent;
            foreach(Control child in parent.Controls) { var focused=FindFocused(child); if(focused!=null)return focused; }
            return null;
        }
        public void Dispose() {
            if(disposed)return; disposed=true; Close();
            if(overlay!=null)overlay.Dispose(); else fields.Dispose();
        }
    }

    private sealed class Overlay : Panel
    {
        private readonly Bitmap backdrop;
        internal Overlay(Bitmap image) {
            backdrop=image; BackColor=Bg;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(Bg);
            if(backdrop!=null) {
                e.Graphics.DrawImage(backdrop,ClientRectangle,new Rectangle(8,31,Math.Max(1,backdrop.Width-16),Math.Max(1,backdrop.Height-39)),GraphicsUnit.Pixel);
                using(var brush=new SolidBrush(Color.FromArgb(185,6,9,17)))e.Graphics.FillRectangle(brush,ClientRectangle);
            }
        }
        protected override void Dispose(bool disposing) { if(disposing && backdrop!=null)backdrop.Dispose(); base.Dispose(disposing); }
    }

    private sealed class PopupCard : Panel
    {
        internal PopupCard() { SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true); }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if(Width<8 || Height<8)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(1,1,Width-3,Height-3),18))
            using(var pen=new Pen(Border))e.Graphics.DrawPath(pen,path);
            using(var gradient=new LinearGradientBrush(new Rectangle(24,66,Math.Max(1,Width-48),2),Blue,Purple,0f))
                e.Graphics.FillRectangle(gradient,24,66,Math.Max(1,Width-48),2);
        }
    }
}
