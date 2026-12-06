using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Dashboard
{

    private readonly Timer windowMotion = new Timer { Interval = 16 };
    private readonly Stopwatch windowClock = new Stopwatch();
    private bool fadingOut, allowClose;
    private double startOpacity;

    private static bool MotionEnabled
    {
        get { return !SystemInformation.HighContrast; }
    }

    private void StartWindowAnimation(bool closing)
    {
        if (testing || !MotionEnabled) return;
        fadingOut = closing;
        startOpacity = Opacity;
        windowClock.Restart();
        windowMotion.Start();
    }

    private void WindowFrame(object sender, EventArgs args)
    {
        double p = Math.Min(1.0, windowClock.Elapsed.TotalMilliseconds / (fadingOut ? 280.0 : 340.0));
        double eased = 1 - Math.Pow(1-p, 3);
        Opacity = fadingOut ? startOpacity * (1-eased) : startOpacity + (1-startOpacity)*eased;
        if (p >= 1) {
            windowMotion.Stop();
            if (fadingOut) { allowClose = true; Close(); }
            else Opacity = 1;
        }
    }


    private static Button FindAction(Control owner, string name)
    {
        foreach (Control child in owner.Controls)
        {
            var candidate = child as Button;
            if (candidate != null && candidate.AccessibleName == name) return candidate;
            var nested = FindAction(child, name);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void ClipRounded(Control control, int radius)
    {
        if (control.Width < 2 || control.Height < 2) return;
        using (var path = Rounded(new Rectangle(0, 0, control.Width, control.Height), radius))
        {
            var old = control.Region;
            control.Region = new Region(path);
            if (old != null) old.Dispose();
        }
    }

    private sealed class RoundedCard : FlowLayoutPanel
    {
        internal RoundedCard() { DoubleBuffered = true; }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ClipRounded(this, 14);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if(HistoryKey(keyData))return true; if (popups.Count > 0 && popups.Peek().HandleKey(keyData)) return true; if(QuickSearchKey(keyData))return true; if (keyData == (Keys.Control | Keys.K))
        {
            global.Focus();
            global.SelectAll();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class AccentButton : Button
    {
        internal Image Cover; internal Image Avatar; internal bool ContainCover;
        internal Color? PopupActionAccent; internal string Caption, Glyph; internal int HistoryArrow;
        private readonly Timer animation = new Timer { Interval = 16 };
        private readonly Stopwatch watch = new Stopwatch();
        private bool over, down;
        private float amount, origin, goal;
        private static readonly Font IconFont = new Font("Segoe MDL2 Assets", 14);
        private static readonly Font CardFont = new Font("Segoe UI", 15, FontStyle.Bold);
        private static readonly Font DetailFont = new Font("Segoe UI", 9);

        internal AccentButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            animation.Tick += Frame;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ClipRounded(this, Cover == null ? 10 : 14);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { animation.Dispose(); if(Avatar!=null){Avatar.Dispose();Avatar=null;} }
            base.Dispose(disposing);
        }

        private void Respond()
        {
            float next = Enabled && (over || Focused) ? 1f : 0f; if(next==goal&&animation.Enabled)return; goal=next;
            origin = amount;
            if (!MotionEnabled || Math.Abs(goal - origin) < 0.001)
            {
                animation.Stop();
                amount = goal;
            }
            else { watch.Restart(); animation.Start(); }
            Invalidate();
        }

        private void Frame(object sender, EventArgs e)
        {
            double p = Math.Min(1, watch.Elapsed.TotalMilliseconds / 230);
            amount = origin + (goal - origin) * (float)(1 - Math.Pow(1 - p, 3));
            Invalidate();
            if (p >= 1) animation.Stop();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Respond(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Respond(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Respond(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); down = false; Respond(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) down = false; base.OnMouseCaptureChanged(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { down = true; Invalidate(); } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { down = false; Invalidate(); base.OnKeyUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); down = false; Respond(); } protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){animation.Stop();over=down=false;amount=origin=goal=0;}}

        private static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 8 || Height < 8) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PaintUnderButton(g);
            int inset = 0;
            var box = Rectangle.Inflate(new Rectangle(1, 1, Width - (HistoryArrow==0?3:2), Height - (HistoryArrow==0?3:2)), -inset, -inset);
            using (var shape = Rounded(box, Cover == null ? 10 : 14))
            {
                Color baseColor = Glyph == null ? Surface : Nav;
                Color left = PopupActionAccent.HasValue ? PopupActionAccent.Value : BackColor == Purple ? Color.FromArgb(49, 112, 224) : baseColor;
                Color right = PopupActionAccent.HasValue ? Color.FromArgb(143,48,76) : BackColor == Purple ? Purple : baseColor;
                using (var fill = new LinearGradientBrush(box, Mix(left, Color.FromArgb(62, 138, 205), (down ? .65f : amount * .48f)),
                    Mix(right, Color.FromArgb(106, 87, 194), (down ? .65f : amount * .48f)), 8f))
                    g.FillPath(fill, shape);
                if (Cover != null)
                {
                    var before = g.Save();
                    g.SetClip(shape);
                    DrawTile(g, box);
                    g.Restore(before);
                }
                else DrawLabel(g, box);
                bool focus = Focused && ShowFocusCues;
                using (var outline = new Pen(focus ? Blue : Mix(Glyph != null && BackColor == Nav ? Nav : Border, Blue, amount * .75f), focus ? 2 : 1))
                    g.DrawPath(outline, shape);
            }
        }

        // OnPaint also composites the four corners against the surface beneath this control.
        protected override void OnPaintBackground(PaintEventArgs e) { }

        private void PaintUnderButton(Graphics g)
        {
            // Always fill before sampling the parent: never leave stale corner pixels.
            g.Clear(Parent==null?Bg:Parent.BackColor.A==255?Parent.BackColor:Bg); var offset = Point.Empty;
            Control child = this;
            for (var parent = Parent; parent != null; parent = parent.Parent)
            {
                offset.Offset(child.Left, child.Top);
                var spotlight = parent as SpotlightCarousel;
                if (spotlight != null) {
                    var state = g.Save(); g.TranslateTransform(-offset.X,-offset.Y);
                    spotlight.PaintSurface(g); g.Restore(state); return;
                }
                var artPanel = parent as ArtPanel;
                if (artPanel != null)
                {
                    var state = g.Save();
                    g.TranslateTransform(-offset.X, -offset.Y);
                    artPanel.PaintSurface(g);
                    g.Restore(state);
                    return;
                }
                if (parent.BackColor.A == 255)
                {
                    using (var brush = new SolidBrush(parent.BackColor)) g.FillRectangle(brush, ClientRectangle);
                    return;
                }
                child = parent;
            }
        }

        private void DrawLabel(Graphics g, Rectangle box)
        {
            var align = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Color color = Enabled ? Ink : Muted;
            if (HistoryArrow!=0){
                // Use geometric strokes instead of font glyph metrics. Both arrows
                // have identical bounds and share the exact center of the button.
                float cx=(Width-1)*.5f,cy=(Height-1)*.5f;
                float unit=Math.Min(Width,Height)/40f;
                float dx=8f*unit,head=5f*unit,dir=HistoryArrow;
                using(var pen=new Pen(Enabled?Mix(Ink,Blue,amount*.65f):Muted,1.8f*unit)){
                    pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    g.DrawLine(pen,cx-dir*dx,cy,cx+dir*dx,cy);
                    g.DrawLines(pen,new[]{new PointF(cx+dir*(dx-head),cy-head),new PointF(cx+dir*dx,cy),new PointF(cx+dir*(dx-head),cy+head)});
                }
                return;
            }
            if (Avatar != null) {
                int size=32;
                var bounds=new Rectangle(box.X+9,box.Y+(box.Height-size)/2,size,size);
                var state=g.Save();
                g.InterpolationMode=InterpolationMode.NearestNeighbor; g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(Avatar,bounds,0,0,Avatar.Width,Avatar.Height,GraphicsUnit.Pixel);
                g.Restore(state);
                using(var pen=new Pen(Border))g.DrawRectangle(pen,bounds.X-1,bounds.Y-1,size+1,size+1);
                TextRenderer.DrawText(g,Text,Font,new Rectangle(box.X+50,box.Y,Math.Max(1,box.Width-78),box.Height),color,align|TextFormatFlags.Left);
                TextRenderer.DrawText(g,"▾",Font,new Rectangle(box.Right-25,box.Y,22,box.Height),Muted,align|TextFormatFlags.HorizontalCenter);
                return;
            }
            if (Glyph != null)
            {
                TextRenderer.DrawText(g, Glyph, IconFont, new Rectangle(box.X + 8, box.Y, 30, box.Height),
                    BackColor == Purple ? Ink : Mix(Muted, Blue, amount), align | TextFormatFlags.HorizontalCenter);
                box.X += 46;
                box.Width -= 53;
                align |= TextFormatFlags.Left;
            }
            else align |= TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g, Text, Font, box, color, align);
        }

        internal bool CompactTile;
        private void DrawCompactTile(Graphics g,Rectangle box)
        {
            var area=new Rectangle(box.X+8,box.Y+7,Math.Max(1,box.Width-16),68);
            float scale=Math.Min(area.Width/(float)Cover.Width,area.Height/(float)Cover.Height);
            int w=Math.Max(1,(int)Math.Round(Cover.Width*scale)),h=Math.Max(1,(int)Math.Round(Cover.Height*scale));
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(Cover,new Rectangle(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2,w,h),0,0,Cover.Width,Cover.Height,GraphicsUnit.Pixel);
            var title=new Rectangle(box.X+6,box.Y+79,Math.Max(1,box.Width-12),36);
            var flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis;
            for(int size=11;size>=9;size--)using(var font=new Font("Segoe UI",size,FontStyle.Bold)){
                if(size==9||TextRenderer.MeasureText(g,Text,font,new Size(title.Width,1000),flags).Height<=title.Height){
                    TextRenderer.DrawText(g,Text,font,title,Ink,flags|TextFormatFlags.VerticalCenter);break;
                }
            }
            using(var font=new Font("Segoe UI",9))
                TextRenderer.DrawText(g,Caption,font,new Rectangle(box.X+4,box.Y+116,Math.Max(1,box.Width-8),22),Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        private void DrawTile(Graphics g, Rectangle box)
        {
            if(CompactTile){DrawCompactTile(g,box);return;} var cover = new Rectangle(box.X, box.Y, box.Width, box.Height - 67);
            var save = g.Save();
            g.SetClip(cover, CombineMode.Intersect);
            float scale = ContainCover ? Math.Min(1f, Math.Min(Math.Min(96,cover.Width - 16) / (float)Cover.Width, Math.Min(96,cover.Height - 16) / (float)Cover.Height)) : Math.Max(cover.Width / (float)Cover.Width, cover.Height / (float)Cover.Height);
            float w = Cover.Width * scale, h = Cover.Height * scale;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(Cover, new Rectangle((int)Math.Round(cover.Left + (cover.Width - w) / 2), (int)Math.Round(cover.Top + (cover.Height - h) / 2), Math.Max(1,(int)Math.Round(w)), Math.Max(1,(int)Math.Round(h))), 0, 0, Cover.Width, Cover.Height, GraphicsUnit.Pixel);
            g.Restore(save);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                        var titleBox = new Rectangle(box.X + 10, cover.Bottom + 5, box.Width - 48, 29);
            for (int size = 15; size >= 10; size--) {
                using (var titleFont = new Font("Segoe UI", size, FontStyle.Bold)) {
                    if (size == 10 || TextRenderer.MeasureText(g, Text, titleFont).Width <= titleBox.Width) {
                        TextRenderer.DrawText(g, Text, titleFont, titleBox, Ink, flags); break;
                    }
                }
            }
            TextRenderer.DrawText(g, Caption, DetailFont, new Rectangle(box.X + 12, cover.Bottom + 34, box.Width - 20, 23), Muted, flags);
            TextRenderer.DrawText(g, "→", CardFont, new Rectangle(box.Right - 40, cover.Bottom + 8, 30, 30), Blue, flags);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SendMessageW")]
    private static extern IntPtr InputMessage(IntPtr handle, int msg, IntPtr key, IntPtr position);

    private void TestMenu()
    {
        var link = buttons["Instâncias"];
        var point = new IntPtr((12 << 16) | 12);
        InputMessage(link.Handle, 0x201, new IntPtr(1), point);
        InputMessage(link.Handle, 0x202, IntPtr.Zero, point);
        if (current != "Instâncias") throw new InvalidOperationException("Clique do menu falhou.");
        var destination = buttons["Conta"];
        destination.Focus();
        if (!destination.Focused || !ProcessDialogKey(Keys.Enter) || current != "Conta")
            throw new InvalidOperationException("Navegação por teclado falhou.");
        foreach (var page in Pages) if(page!="Skins"||CanManageSkins)
        {
            buttons[page].PerformClick();
            if (current != page) throw new InvalidOperationException("O menu não abriu " + page);
        }
        Go("Início");
        FindAction(viewport, "Próximo destaque").PerformClick();
        if (slide != 1) throw new InvalidOperationException("Avanço do destaque falhou.");
        FindAction(viewport, "Destaque anterior").PerformClick();
        if (slide != 0) throw new InvalidOperationException("Retorno do destaque falhou.");
        var originalPage = viewport.Controls[0];
        var originalBanner = carousel;
        int originalScroll = viewport.Position;
        originalBanner.RotateSlide(1,true);
        if (!originalBanner.Animating || originalBanner.Progress != 0) throw new InvalidOperationException("Transição do banner não iniciou.");
        var bannerWait = Stopwatch.StartNew(); bool intermediate = false;
        while (originalBanner.Animating && bannerWait.ElapsedMilliseconds < 1800) {
            Application.DoEvents();
            if (originalBanner.Progress > 0 && originalBanner.Progress < 1) intermediate = true;
            System.Threading.Thread.Sleep(16);
        }
        if (!intermediate || originalBanner.Animating || originalBanner.Index != 1 || originalPage != viewport.Controls[0] || originalBanner != carousel || originalScroll != viewport.Position)
            throw new InvalidOperationException("Transição do banner inválida.");
        originalBanner.RotateSlide(-1,false);
        var shortcut = new Message();
        if (!ProcessCmdKey(ref shortcut, Keys.Control | Keys.K) || !global.Focused)
            throw new InvalidOperationException("Atalho de busca falhou.");


        global.Focus();
        PerformLayout();
    }
}
