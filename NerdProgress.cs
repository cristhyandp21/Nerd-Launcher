using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private Label activityLabel;
    private NerdProgress activityProgress;
    private Button cancelActivityButton;

    private void UpdateActivityView()
    {
        RefreshHomeTransfer(); if (current != "Downloads") return;
        if (activityLabel == null || activityLabel.IsDisposed || activityProgress == null || activityProgress.IsDisposed) { Go(current); return; }
        activityLabel.Text = activity;
        activityProgress.SetStatus(activity);
        if (cancelActivityButton != null && !cancelActivityButton.IsDisposed)
            cancelActivityButton.Enabled = canCancel && preparation != null;
    }

    private sealed class NerdProgress : Control
    {
        private readonly Timer timer = new Timer { Interval = 16 };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private float shown, target, origin;
        private long changedAt;
        private bool determinate;
        private string status = "", stage = "";
        internal bool HasPercentage { get { return determinate; } }
        internal float Fraction { get { return target; } }
        internal NerdProgress(int width)
        {
            Size = new Size(width,42);
            Margin = new Padding(0,4,0,8);
            BackColor = Surface;
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "Progresso da operação";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            timer.Tick += (s,e) => {
                if (determinate) {
                    float p = Math.Min(1f,(clock.ElapsedMilliseconds-changedAt)/240f);
                    shown = origin+(target-origin)*(p*p*(3-2*p));
                    if (p >= 1) timer.Stop();
                }
                Invalidate();
            };
        }
        internal void SetStatus(string value)
        {
            status = value ?? "";
            Match match = Regex.Match(status, @"(?:\s·\s)(\d{1,3})%\s*$");
            float fraction = 0;
            string kind = "";
            if ((status.StartsWith("Baixando ",StringComparison.Ordinal)||status.StartsWith("Instalando arquivos do modpack",StringComparison.Ordinal)||status.StartsWith("Verificando mods originais",StringComparison.Ordinal)) && match.Success) {
                fraction = Math.Min(100,int.Parse(match.Groups[1].Value))/100f; kind = "Download";
            } else {
                match = Regex.Match(status, @"^Java \d+ · (\d+)/(\d+) arquivos$");
                if (match.Success) kind = "Java";
                else {
                    match = Regex.Match(status, @"^(?:Recursos verificados: |Verificando recursos do jogo \()(\d+)/(\d+)(?:\))?\.?$");
                    if (match.Success) kind = "Recursos do jogo"; else { match=Regex.Match(status,@"^(?:Instalando pacote: |Instalando dependencias: |Verificando fontes: )(\d+)/(\d+)(?:\s.*)?$");if(match.Success)kind=status.StartsWith("Verificando fontes:")?"Verificando fontes":"Arquivos do modpack"; }
                }
                long done, total;
                if (kind.Length != 0 && long.TryParse(match.Groups[1].Value,out done) && long.TryParse(match.Groups[2].Value,out total) && total > 0)
                    fraction = (float)Math.Max(0,Math.Min(1,done/(double)total));
                else kind = "";
            }
            bool same = determinate && kind == stage && kind.Length != 0;
            determinate = kind.Length != 0;
            stage = kind;
            origin = same ? shown : 0;
            target = fraction;
            changedAt = clock.ElapsedMilliseconds;
            if (!same) shown = 0;
            AccessibleDescription = determinate ? stage + ": " + Math.Round(target*100) + "%" : status;
            if (MotionEnabled && Visible && IsHandleCreated) timer.Start();
            else { timer.Stop(); shown = target; }
            Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && MotionEnabled) timer.Start(); else timer.Stop();
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible && MotionEnabled) timer.Start();
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Surface : Parent.BackColor);
            if (Width < 24 || Height < 30) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            string title = determinate ? stage : status == "Minecraft em execução." ? "Jogo em execução" : "Em andamento";
            using (var font = new Font("Segoe UI",9,FontStyle.Regular)) {
                TextRenderer.DrawText(g,title,font,new Rectangle(0,0,Math.Max(1,Width-70),22),Muted,flags);
                if (determinate) TextRenderer.DrawText(g,Math.Round(target*100)+"%",font,new Rectangle(Width-64,0,64,22),Blue,flags | TextFormatFlags.Right);
            }
            var track = new Rectangle(0,26,Width,10);
            using (var path = Rounded(track,5))
            {
                using (var brush = new SolidBrush(Color.FromArgb(38,46,65))) g.FillPath(brush,path);
                var save = g.Save();
                g.SetClip(path);
                int x, length;
                if (determinate) { x=0; length=(int)Math.Round(track.Width*shown); }
                else {
                    length = Math.Max(18,track.Width/3);
                    double t = MotionEnabled ? (clock.ElapsedMilliseconds%1700)/1700.0 : .5;
                    x = (int)Math.Round(-length + (track.Width+length)*t);
                }
                if (length>0) {
                    var rect = new Rectangle(x,track.Y,length,track.Height);
                    using (var fill = new LinearGradientBrush(rect,Color.FromArgb(48,174,242),Color.FromArgb(125,77,229),0f))
                    using (var shape = Rounded(rect,5)) g.FillPath(fill,shape);
                }
                g.Restore(save);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) { timer.Stop(); timer.Dispose(); } base.Dispose(disposing); }
    }
}
