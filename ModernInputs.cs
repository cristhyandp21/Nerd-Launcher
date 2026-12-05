using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private sealed class StyledNumber : NumericUpDown
    {
        private SpinPainter painter;
        internal StyledNumber() { BorderStyle=BorderStyle.FixedSingle; }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            foreach(Control child in Controls) {
                child.BackColor=Surface; child.ForeColor=Ink;
                if (child is TextBoxBase) continue;
                if (child.IsHandleCreated || child.Handle!=IntPtr.Zero) {
                    painter=new SpinPainter(child); break;
                }
            }
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if(painter!=null){painter.Dispose(); painter=null;}
            base.OnHandleDestroyed(e);
        }
    }

    private sealed class SpinPainter : NativeWindow, IDisposable
    {
        private readonly Control target;
        internal SpinPainter(Control target) { this.target=target; AssignHandle(target.Handle); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg!=0x000F || Handle==IntPtr.Zero || target.IsDisposed || target.Width<4 || target.Height<4)return;
            using(var g=Graphics.FromHwnd(Handle)) {
                g.Clear(Color.FromArgb(38,46,65)); g.SmoothingMode=SmoothingMode.AntiAlias;
                int x=target.Width/2, middle=target.Height/2;
                using(var pen=new Pen(Blue,1.5f)) {
                    g.DrawLines(pen,new[]{new Point(x-3,middle/2+1),new Point(x,middle/2-2),new Point(x+3,middle/2+1)});
                    g.DrawLines(pen,new[]{new Point(x-3,middle+middle/2-1),new Point(x,middle+middle/2+2),new Point(x+3,middle+middle/2-1)});
                }
                using(var pen=new Pen(Border))g.DrawLine(pen,0,middle,target.Width,middle);
            }
        }
        public void Dispose(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
    }

    private static void PaintComboArrow(ComboBox combo)
    {
        if(!combo.IsHandleCreated || combo.Width<30 || combo.Height<12)return;
        using(var g=Graphics.FromHwnd(combo.Handle)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var arrow=new Rectangle(combo.Width-29,1,28,combo.Height-2);
            using(var brush=new SolidBrush(Color.FromArgb(38,46,65)))g.FillRectangle(brush,arrow);
            int x=arrow.Left+arrow.Width/2,y=arrow.Top+arrow.Height/2;
            using(var pen=new Pen(Blue,1.6f))g.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
            using(var pen=new Pen(combo.Focused?Blue:Border))g.DrawRectangle(pen,0,0,combo.Width-1,combo.Height-1);
        }
    }
}
