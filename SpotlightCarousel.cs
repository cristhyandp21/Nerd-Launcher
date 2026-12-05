using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private int slide;
    private SpotlightCarousel carousel;

    private Control Spotlight(int width)
    {
        carousel = new SpotlightCarousel(this, width, slide);
        return carousel;
    }

    private sealed class SpotlightCarousel : Panel
    {
        private static readonly string[] Names = { "Minecraft Vanilla", "Explorar modpacks", "Servidores da Rede Nerds" };
        private static readonly string[] Descriptions = { "Crie uma instância e entre no seu mundo local.", "Encontre modpacks por nome e loader no Modrinth.", "Consulte o endereço, o modpack e o status de cada servidor." };
        private static readonly string[] Actions = { "Criar instância", "Buscar modpacks", "Ver servidores" };
        private static readonly string[] Tags = { "MINECRAFT JAVA EDITION", "MODRINTH", "MINECRAFT JAVA" };
        private readonly Dashboard owner;
        private readonly Image[] covers;
        private readonly Button action, previous, next;
        private readonly Timer motion = new Timer { Interval = 16 };
        private readonly Timer automatic = new Timer { Interval = 250 };
        private readonly Stopwatch watch = new Stopwatch();
        private Bitmap oldFrame, newFrame;
        private int index, direction = 1;
        private float progress = 1;
        private DateTime nextRotation;
        internal bool Animating { get { return motion.Enabled; } }
        internal float Progress { get { return progress; } }
        internal int Index { get { return index; } }

        internal SpotlightCarousel(Dashboard owner, int width, int initial)
        {
            this.owner = owner;
            covers = new[] { owner.art[0], owner.art[2], owner.art[3] };
            index = initial;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            BackColor = Bg;
            Size = new Size(width,264);
            Margin = new Padding(0,0,0,24);
            action = Btn(Actions[index], () => {
                if (index == 0) owner.Edit(null);
                else owner.Go(index == 1 ? "Explorar" : "Servidores");
            }, true);
            previous = Btn("‹", () => RotateSlide(-1, !owner.testing && MotionEnabled));
            next = Btn("›", () => RotateSlide(1, !owner.testing && MotionEnabled));
            previous.Size = next.Size = new Size(40,40);
            previous.AccessibleName = "Destaque anterior";
            next.AccessibleName = "Próximo destaque";
            Controls.AddRange(new Control[]{action,previous,next});
            LayoutActions();
            ClipRounded(this,14);
            motion.Tick += (s,e) => {
                float raw = Math.Min(1f,(float)(watch.Elapsed.TotalMilliseconds/520.0));
                progress = raw*raw*(3-2*raw);
                Invalidate(true);
                if (raw >= 1) Finish();
            };
            automatic.Tick += (s,e) => {
                if (!Visible || owner.WindowState == FormWindowState.Minimized || owner.current != "Início" || !owner.ContainsFocus ||
                    RectangleToScreen(ClientRectangle).Contains(Cursor.Position) || owner.viewport.Position >= Bottom) {
                    ResetRotation(); return;
                }
                if (DateTime.UtcNow >= nextRotation && !Animating) RotateSlide(1, MotionEnabled);
            };
            ResetRotation();
            if (!owner.testing) automatic.Start();
        }

        private void ResetRotation() { nextRotation = DateTime.UtcNow.AddSeconds(6); }
        private void LayoutActions()
        {
            if (action == null) return;
            action.Location = new Point(32,160);
            next.Location = new Point(Width-58,Height-54);
            previous.Location = new Point(Width-154,Height-54);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (covers == null || Width < 2 || Height < 2) return;
            Finish();
            if (newFrame != null) { newFrame.Dispose(); newFrame = null; }
            LayoutActions(); ClipRounded(this,14);
        }

        internal void RotateSlide(int step, bool animate)
        {
            ResetRotation();
            if (Width < 2 || Height < 2) return;
            // Finish an interrupted transition before starting another. Never recreate the page.
            Finish();
            EnsureFrame();
            int nextIndex = (index+step+Names.Length)%Names.Length;
            if (nextIndex == index) return;
            oldFrame = newFrame;
            index = nextIndex; owner.slide = index;
            direction = step < 0 ? -1 : 1;
            newFrame = BuildFrame(index);
            action.Text = Actions[index];
            if (!animate) { Finish(); Invalidate(true); return; }
            progress = 0;
            watch.Restart();
            motion.Start();
            Invalidate(true);
        }

        private void Finish()
        {
            motion.Stop();
            progress = 1;
            if (oldFrame != null) { oldFrame.Dispose(); oldFrame = null; }
            Invalidate(true);
        }

        private void EnsureFrame()
        {
                        if(newFrame!=null && newFrame.Size!=ClientSize){newFrame.Dispose();newFrame=null;}
            if (newFrame == null && Width > 1 && Height > 1) newFrame = BuildFrame(index);
        }

        private Bitmap BuildFrame(int number)
        {
            var bitmap = new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Bg);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                var cover = covers[number];
                var baseColor = Color.FromArgb(10,17,32);
                g.Clear(baseColor);
                if (cover != null) {
                    int imageWidth=Math.Min(cover.Width,Math.Max(1,(int)Math.Round(Width*.76)));
                    var imageArea=new Rectangle(Width-imageWidth,0,imageWidth,Height);
                    float zoom=Math.Max(imageWidth/(float)cover.Width,Height/(float)cover.Height);
                    int w=Math.Max(1,(int)Math.Round(cover.Width*zoom)), h=Math.Max(1,(int)Math.Round(cover.Height*zoom));
                    var state=g.Save();
                    g.SetClip(imageArea,CombineMode.Intersect);
                    g.DrawImage(cover,new Rectangle(Width-w,(Height-h)/2,w,h),0,0,cover.Width,cover.Height,GraphicsUnit.Pixel);
                    using(var shade=new LinearGradientBrush(imageArea,baseColor,Color.FromArgb(10,66,39,116),0f)){
                        shade.InterpolationColors=new ColorBlend{
                            Colors=new[]{baseColor,baseColor,Color.FromArgb(174,10,17,32),Color.FromArgb(55,10,17,32),Color.FromArgb(10,66,39,116)},
                            Positions=new[]{0f,.025f,.25f,.68f,1f}};
                        g.FillRectangle(shade,imageArea);
                    }
                    g.Restore(state);
                }
                int textWidth = Math.Max(160,Width-64);
                var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                using (var tag = new Font("Segoe UI",11,FontStyle.Bold))
                using (var desc = new Font("Segoe UI",11)) {
                    TextRenderer.DrawText(g,Tags[number],tag,new Rectangle(32,32,textWidth,24),Blue,flags);
                    for(int size=28;size>=18;size--) using(var title=new Font("Segoe UI",size,FontStyle.Bold)) {
                        if (TextRenderer.MeasureText(g,Names[number],title).Width <= textWidth || size==18) {
                            TextRenderer.DrawText(g,Names[number],title,new Rectangle(32,65,textWidth,54),Ink,flags); break;
                        }
                    }
                    TextRenderer.DrawText(g,Descriptions[number],desc,new Rectangle(32,122,textWidth,28),Muted,flags);
                }
            }
            return bitmap;
        }

        internal void PaintSurface(Graphics g)
        {
            EnsureFrame();
            if (newFrame == null) return;
            // Crossfade rendered artwork and typography, with subtle directional motion.
            // The actual action buttons remain live and anchored to their original positions.
            if (oldFrame != null && progress < 1) {
                g.DrawImageUnscaled(oldFrame,0,0);
                using (var attrs = new ImageAttributes()) {
                    var matrix = new ColorMatrix(); matrix.Matrix33=progress; attrs.SetColorMatrix(matrix);
                    int shift = (int)Math.Round(direction*22*(1-progress));
                    g.DrawImage(newFrame,new Rectangle(shift,0,Width,Height),0,0,Width,Height,GraphicsUnit.Pixel,attrs);
                }
            } else g.DrawImageUnscaled(newFrame,0,0);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            using (var font = new Font("Segoe UI",10,FontStyle.Bold))
                TextRenderer.DrawText(g,(index+1)+" / "+Names.Length,font,new Rectangle(Width-110,Height-54,48,40),Ink,flags);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int dotsX=32, dotsY=Height-25;
            for (int i=0;i<Names.Length;i++) {
                int w=i==index ? 20 : 6;
                using(var shape=Rounded(new Rectangle(dotsX,dotsY,w,5),3))
                using(var brush=new SolidBrush(i==index ? Blue : Color.FromArgb(102,114,140))) g.FillPath(brush,shape);
                dotsX+=w+7;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { PaintSurface(e.Graphics); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                automatic.Stop(); automatic.Dispose(); motion.Stop(); motion.Dispose();
                if (oldFrame != null) oldFrame.Dispose();
                if (newFrame != null) newFrame.Dispose();
                oldFrame = newFrame = null;
            }
            base.Dispose(disposing);
        }
    }
}
