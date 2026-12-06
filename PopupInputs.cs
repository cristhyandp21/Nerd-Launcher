using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private sealed class PopupInputFrame:Panel
    {
        private readonly Control editor;
        private readonly Button minus,plus;
        private readonly NumericUpDown number;
        private readonly int originalWidth;
        private static readonly Color FieldFill=Color.FromArgb(19,25,39);
        internal PopupInputFrame(Control input){
            editor=input;number=input as NumericUpDown;originalWidth=number==null?input.Width:Math.Max(220,input.Width);
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            Margin=input.Margin;Size=new Size(Math.Max(150,originalWidth),42);BackColor=Surface;TabStop=false;
            AccessibleName=input.AccessibleName;
            input.Margin=Padding.Empty;input.BackColor=FieldFill;input.ForeColor=Ink;
            var text=input as TextBox;if(text!=null){text.BorderStyle=BorderStyle.None;text.AutoSize=true;}
            if(number!=null){
                number.BorderStyle=BorderStyle.None;
                minus=Btn("−",()=>Step(-1));plus=Btn("+",()=>Step(1));
                minus.Size=plus.Size=new Size(32,32);minus.AccessibleName="Diminuir "+input.AccessibleName;plus.AccessibleName="Aumentar "+input.AccessibleName;
                Controls.Add(minus);Controls.Add(plus);
                number.EnabledChanged+=(s,e)=>minus.Enabled=plus.Enabled=number.Enabled;
            }
            Controls.Add(input);input.GotFocus+=(s,e)=>Invalidate();input.LostFocus+=(s,e)=>Invalidate();input.EnabledChanged+=(s,e)=>Invalidate();
            if(number!=null){number.Enter+=(s,e)=>Invalidate();number.Leave+=(s,e)=>Invalidate();}
            LayoutEditor();
        }
        private void Step(int direction){if(number==null||!number.Enabled)return;if(direction>0)number.UpButton();else number.DownButton();}
        internal void Fit(int available){Width=Math.Min(Math.Max(100,available),Math.Max(150,originalWidth));}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(editor!=null)LayoutEditor();}
        private void LayoutEditor(){
            if(editor==null)return;
            int reserved=number==null?0:72;
            editor.Width=Math.Max(32,Width-24-reserved);
            editor.Location=new Point(12,(Height-editor.Height)/2);
            if(number!=null&&minus!=null&&plus!=null){minus.Location=new Point(Width-72,5);plus.Location=new Point(Width-37,5);
                foreach(Control child in number.Controls)if(!(child is TextBoxBase)){child.Visible=false;child.TabStop=false;}
                foreach(Control child in number.Controls)if(child is TextBoxBase){child.BackColor=FieldFill;child.ForeColor=Ink;}
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);if(Width<8||Height<8)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(1,1,Width-3,Height-3),10))
            using(var fill=new SolidBrush(FieldFill))using(var pen=new Pen(editor.ContainsFocus?Blue:Border,editor.ContainsFocus?1.5f:1)){
                g.FillPath(fill,path);g.DrawPath(pen,path);
            }
        }
    }
    private static void FramePopupInput(Control parent,Control child){
        if(!(parent is FlowLayoutPanel)||!(child is NumericUpDown)&&(!(child is TextBox)||((TextBox)child).Multiline))return;
        int index=parent.Controls.GetChildIndex(child);int tab=child.TabIndex;
        parent.Controls.Remove(child);
        var frame=new PopupInputFrame(child){TabIndex=tab};parent.Controls.Add(frame);parent.Controls.SetChildIndex(frame,index);
    }
}
