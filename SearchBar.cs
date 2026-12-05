using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private SearchBar headerSearch;

    private sealed class SearchBar : Panel
    {
        private readonly TextBox input;
        private readonly Button submit;
        private readonly Label hint, shortcut;
        private readonly Button clear;
        private bool hover;
        internal SearchBar(TextBox input, Action search)
        {
            this.input=input;
            Size=new Size(552,40);
            MinimumSize=new Size(180,40);
            BackColor=Surface;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
            input.BorderStyle=BorderStyle.None;
            input.AutoSize=true;
            input.Margin=new Padding(0);
            input.BackColor=Surface;
            input.ForeColor=Ink;
            input.Font=new Font("Segoe UI",10);
            submit=Btn("Buscar",search,true);
            submit.Size=new Size(96,32);
            submit.Margin=new Padding(0);
            submit.AccessibleName="Buscar modpacks";
            clear=Btn("×",()=>{input.Clear();input.Focus();});
            clear.Size=new Size(28,28);
            clear.Margin=new Padding(0);
            clear.AccessibleName="Limpar pesquisa";
            clear.TabStop=false;
            hint=new Label { Text="Buscar modpacks por nome", AutoSize=false, Font=input.Font, BackColor=Surface, ForeColor=Muted, TextAlign=ContentAlignment.MiddleLeft, Cursor=Cursors.IBeam, TabStop=false };
            shortcut=new Label { Text="Ctrl+K", AutoSize=false, Font=new Font("Segoe UI",8), BackColor=Surface, ForeColor=Muted, TextAlign=ContentAlignment.MiddleCenter, Cursor=Cursors.IBeam, TabStop=false };
            Controls.AddRange(new Control[]{input,hint,shortcut,clear,submit});
            hint.Click+=(s,e)=>input.Focus();
            shortcut.Click+=(s,e)=>input.Focus();
            MouseDown+=(s,e)=>input.Focus();
            input.TextChanged+=(s,e)=>UpdateState();
            input.GotFocus+=(s,e)=>UpdateState();
            input.LostFocus+=(s,e)=>UpdateState();
            MouseEnter+=(s,e)=>{hover=true;Invalidate();};
            MouseLeave+=(s,e)=>{hover=false;Invalidate();};

            UpdateState();
        }
        private void UpdateState()
        {
            if(input==null||hint==null)return;
            bool empty=input.TextLength==0;
            hint.Visible=empty&&!input.Focused;
            clear.Visible=!empty;
            shortcut.Visible=empty&&Width>=430;
            LayoutParts();
            Invalidate();
        }
        private void LayoutParts()
        {
            if(submit==null||clear==null||shortcut==null||hint==null)return;
            int buttonWidth=Width>=340?96:64;
            submit.Bounds=new Rectangle(Width-buttonWidth-4,4,buttonWidth,32);
            clear.Location=new Point(submit.Left-34,6);
            shortcut.Bounds=new Rectangle(submit.Left-58,9,50,22);
            int edge=submit.Left-10;
            if(Width<430)edge=clear.Left-5;
            else if(Width>=430)edge=shortcut.Left-7;
            input.Location=new Point(38,(Height-input.PreferredHeight)/2);
            input.Width=Math.Max(16,edge-input.Left);
            hint.Bounds=new Rectangle(input.Left,6,input.Width,28);

        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);UpdateState();}
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics; if(Width<8||Height<8)return;
            g.Clear(Nav);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(1,1,Width-3,Height-3),10))
            using(var brush=new SolidBrush(Surface))
            using(var pen=new Pen(input.Focused?Blue:hover?Color.FromArgb(89,104,140):Border,1f)){
                g.FillPath(brush,path);g.DrawPath(pen,path);
            }
            using(var pen=new Pen(input.Focused?Blue:Muted,1.7f)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawEllipse(pen,13,12,11,11);
                g.DrawLine(pen,22,21,28,27);
            }
        }
    }

    internal void TestHeaderSearch()
    {
        if(headerSearch==null||global.Parent!=headerSearch||headerSearch.Height!=40)
            throw new InvalidOperationException("Barra de pesquisa inválida.");
        global.Text="Better MC";
        if(global.Text!="Better MC")throw new InvalidOperationException("Campo de pesquisa inválido.");
        global.Clear(); user.Focus();
        Application.DoEvents(); PerformLayout();
        using(var image=new Bitmap(Width,Height)){
            DrawToBitmap(image,new Rectangle(0,0,Width,Height));
            image.Save("nerd-search-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
