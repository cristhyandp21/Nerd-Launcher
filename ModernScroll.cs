using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    // The page is a live control, clipped by this viewport. No native scrollbar
    // or screenshot layer is used, so scrolling and entrance motion share one offset.
    private sealed class BufferedViewport : Panel
    {
        internal const int EntranceDistance=18, EntranceDuration=240; private Control page;
        private int position, slideOffset;
        private bool updating;
        private readonly Timer motion = new Timer { Interval = 16 };
        private readonly Stopwatch watch = new Stopwatch();
        internal readonly NerdScrollBar Rail;
        internal BufferedViewport()
        {
            AutoScroll = false;
            BackColor = Bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Rail = new NerdScrollBar(this);
            motion.Tick += (s,e) => {
                double p = Math.Min(1, watch.Elapsed.TotalMilliseconds / EntranceDuration);
                slideOffset = (int)Math.Round(EntranceDistance * Math.Pow(1-p,3));
                PlacePage();
                if (p >= 1) { slideOffset = 0; motion.Stop(); PlacePage(); }
            };
        }
        internal int ScrollRange { get { return page == null ? 0 : Math.Max(0, page.Height - ClientSize.Height); } }
        internal int Position { get { return position; } }
        internal int ContentHeight { get { return page == null ? 0 : page.Height; } }
        internal bool Animating { get { return motion.Enabled; } }
        public new Point AutoScrollPosition
        {
            get { return new Point(0,-position); }
            set { ScrollTo(Math.Max(0,value.Y)); }
        }
        internal void AttachPage(Control next, bool animate,bool defer=false)
        {
            motion.Stop();
            if (page != null) page.SizeChanged -= PageSizeChanged;
            page = next;
            position = 0;
            slideOffset = animate ? EntranceDistance : 0;
            next.Dock = DockStyle.None;
            next.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            next.MinimumSize = new Size(Math.Max(1,ClientSize.Width),0);
            next.MaximumSize = new Size(Math.Max(1,ClientSize.Width),0);
            next.Width = Math.Max(1,ClientSize.Width);
            next.Location = new Point(0,slideOffset);
                        next.SizeChanged += PageSizeChanged;
            foreach (var child in Descendants(next)) {
                if (child is ButtonBase || child is TextBoxBase || child is StyledComboBox || child is NumericUpDown) {
                    var focusTarget = child;
                    focusTarget.Enter += (s,e) => { if (page == next && !motion.Enabled) ScrollControlIntoView(focusTarget); };
                }
            }
            RefreshMetrics();
            if (animate&&!defer) BeginEntrance();
        }
        internal void BeginEntrance(){
            if(slideOffset==0||page==null||page.IsDisposed)return;
            watch.Restart();motion.Start();
        }
        private void PageSizeChanged(object sender, EventArgs e) { RefreshMetrics(); }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (page == null || page.IsDisposed) return;
            int width = Math.Max(1,ClientSize.Width);
            page.MinimumSize = new Size(width,0);
            page.MaximumSize = new Size(width,0);
            page.Width = width;
            RefreshMetrics();
        }
        private void PlacePage()
        {
            if (page == null || page.IsDisposed) return;
            var target = new Point(0,slideOffset-position);
            if (page.Location != target) page.Location = target;
            // Only the moved page and exposed area need repainting.
            if (Rail != null && !motion.Enabled) Rail.Invalidate();
        }
        internal void RefreshMetrics()
        {
            if (updating || page == null || page.IsDisposed) return;
            updating = true;
            try { position = Math.Max(0, Math.Min(position,ScrollRange)); PlacePage(); }
            finally { updating = false; }
        }
        internal void FinishEntrance(){
            if(!motion.Enabled&&slideOffset==0)return;
            motion.Stop();slideOffset=0;PlacePage();
        }
        internal void RestoreScroll(int value){
            position=Math.Max(0,Math.Min(ScrollRange,value));PlacePage();Rail.Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);if(!Visible)FinishEntrance();
        }
        internal void ScrollTo(int value)
        {
            if (motion.Enabled) { motion.Stop(); slideOffset = 0; }
            position = Math.Max(0,Math.Min(ScrollRange,value));
            PlacePage();
        }
        internal void ScrollBy(int amount) { ScrollTo(position+amount); }
        public new void ScrollControlIntoView(Control child)
        {
            if (page == null || child == null || child.IsDisposed) return;
            int y = 0;
            var c = child;
            while (c != null && c != page) { y += c.Top; c = c.Parent; }
            if (c != page) return;
            if (y < position) ScrollTo(y);
            else if (y+child.Height > position+ClientSize.Height) ScrollTo(y+child.Height-ClientSize.Height);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-e.Delta * 56 / 120);
            var handled = e as HandledMouseEventArgs; if (handled != null) handled.Handled = true;
        }
        protected override void Dispose(bool disposing) { if (disposing) { motion.Stop(); motion.Dispose(); } base.Dispose(disposing); }
    }

    private sealed class NerdScrollBar : Control
    {
        private readonly BufferedViewport owner;
        private bool hover, dragging;
        private int grab;
        internal NerdScrollBar(BufferedViewport owner)
        {
            this.owner = owner;
            Width = 14;
            Dock = DockStyle.Right;
            BackColor = Bg;
            AccessibleName = "Rolagem vertical";
            AccessibleRole = AccessibleRole.ScrollBar;
            TabStop = true;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        private Rectangle Track { get { return new Rectangle(4,8,6,Math.Max(1,Height-16)); } }
        private Rectangle Thumb
        {
            get {
                var track = Track;
                if (owner.ScrollRange <= 0 || owner.ContentHeight <= 0) return Rectangle.Empty;
                int h = Math.Min(track.Height,Math.Max(32,(int)((long)track.Height*owner.ClientSize.Height/owner.ContentHeight)));
                int travel = track.Height-h;
                int y = track.Top+(int)((long)travel*owner.Position/owner.ScrollRange);
                return new Rectangle(hover || dragging ? 3 : 4,y,hover || dragging ? 8 : 6,h);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (owner.ScrollRange <= 0) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var t=Track;
            if (t.Height>1) using (var path=Rounded(t,3)) using (var brush=new SolidBrush(Color.FromArgb(27,33,47))) e.Graphics.FillPath(brush,path);
            var thumb=Thumb;
            if (thumb.Height>1) using (var path=Rounded(thumb,4))
            using (var brush=new LinearGradientBrush(thumb,hover||dragging ? Blue : Color.FromArgb(78,105,161),hover||dragging ? Purple : Color.FromArgb(77,65,143),90f))
                e.Graphics.FillPath(brush,path);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Cursor=Cursors.Hand; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button!=MouseButtons.Left || owner.ScrollRange<=0) return;
            Focus();
            var thumb=Thumb;
            if (e.Y>=thumb.Top && e.Y<=thumb.Bottom) grab=e.Y-thumb.Top;
            else { grab=thumb.Height/2; MoveThumb(e.Y); }
            dragging=true; Capture=true; Invalidate();
        }
        private void MoveThumb(int y)
        {
            int travel=Track.Height-Thumb.Height;
            if (travel>0) owner.ScrollTo((int)Math.Round((y-Track.Top-grab)*(double)owner.ScrollRange/travel));
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) MoveThumb(e.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging=false; Capture=false; Invalidate(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { dragging=false; Invalidate(); } }
        protected override void OnMouseWheel(MouseEventArgs e) { owner.ScrollBy(-e.Delta*56/120); }
        protected override bool IsInputKey(Keys keyData)
        {
            var k=keyData & Keys.KeyCode;
            return k==Keys.Up || k==Keys.Down || k==Keys.PageUp || k==Keys.PageDown || k==Keys.Home || k==Keys.End || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch(e.KeyCode) {
                case Keys.Up: owner.ScrollBy(-56); break;
                case Keys.Down: owner.ScrollBy(56); break;
                case Keys.PageUp: owner.ScrollBy(-owner.ClientSize.Height); break;
                case Keys.PageDown: owner.ScrollBy(owner.ClientSize.Height); break;
                case Keys.Home: owner.ScrollTo(0); break;
                case Keys.End: owner.ScrollTo(owner.ScrollRange); break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled=true; e.SuppressKeyPress=true;
        }
    }

    private sealed class ViewportWheel : IMessageFilter
    {
        private readonly BufferedViewport target;
        internal ViewportWheel(BufferedViewport target) { this.target=target; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg!=0x020A || target.IsDisposed || !target.Enabled || !target.Visible || !target.IsHandleCreated) return false;
            var child=Control.FromChildHandle(m.HWnd);
            if (child==null || child.FindForm()!=target.FindForm()) return false;
            if (child is StyledComboBox || child is StyledComboBox.SelectList || child is NumericUpDown || child.Parent is NumericUpDown) return false;
            var dashboard=target.FindForm() as Dashboard;
            if(dashboard!=null&&dashboard.searchResults!=null&&dashboard.searchResults.Visible&&dashboard.searchResults.RectangleToScreen(dashboard.searchResults.ClientRectangle).Contains(Cursor.Position))return false;
            if (!target.RectangleToScreen(target.ClientRectangle).Contains(Cursor.Position)) return false;
            int delta=unchecked((short)((m.WParam.ToInt64()>>16)&0xffff));
            target.ScrollBy(-delta*56/120);
            return true;
        }
    }
}
