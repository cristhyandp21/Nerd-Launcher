using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private enum PopupTone { General, Info, Confirm, Warning, Error, Success, Privacy, Account, Download }
    private static PopupTone ToneFor(string title){
        string t=(title??"").ToLowerInvariant();
        if(t.Contains("privacidade"))return PopupTone.Privacy;
        if(t.Contains("instância")||t.Contains("instancia"))return PopupTone.Download;
        if(t.Contains("microsoft")||t.Contains("conta")||t.Contains("bem-vindo"))return PopupTone.Account;
        if(t.Contains("erro")||t.Contains("falha"))return PopupTone.Error;
        if(t.Contains("remover")||t.Contains("excluir"))return PopupTone.Warning;
        if(t.Contains("instala")||t.Contains("vers")||t.Contains("modpack")||t.Contains("curseforge")||t.Contains("download")||t.Contains("atualiza"))return PopupTone.Download;
        return PopupTone.General;
    }
    private static Color PopupAccent(PopupTone tone){
        switch(tone){case PopupTone.Error:return Color.FromArgb(248,113,133);case PopupTone.Warning:return Color.FromArgb(247,188,100);case PopupTone.Success:return Color.FromArgb(89,205,158);case PopupTone.Privacy:return Color.FromArgb(83,211,197);case PopupTone.Account:return Color.FromArgb(168,149,255);default:return Blue;}
    }
    private static string PopupKicker(PopupTone tone){
        switch(tone){case PopupTone.Confirm:return "CONFIRMAÇÃO";case PopupTone.Warning:return "ATENÇÃO";case PopupTone.Error:return "ALGO NÃO SAIU COMO ESPERADO";case PopupTone.Success:return "CONCLUÍDO";case PopupTone.Privacy:return "PRIVACIDADE E SEGURANÇA";case PopupTone.Account:return "PERFIL E AUTENTICAÇÃO";case PopupTone.Download:return "BIBLIOTECA E INSTALAÇÃO";case PopupTone.Info:return "INFORMAÇÃO";default:return "NERD LAUNCHER  /  RN TEAM";}
    }
    private sealed class PopupHeader:Panel{
        private readonly string title;private readonly PopupTone tone;
        private static readonly Font TitleFont=new Font("Segoe UI Semibold",17);
        private static readonly Font SmallFont=new Font("Segoe UI Semibold",8);
        internal PopupHeader(string text,PopupTone style){title=text;tone=style;AccessibleName=text;BackColor=Surface;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);}
        protected override void OnPaint(PaintEventArgs e){
            if(Width<8||Height<8)return;var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var accent=PopupAccent(tone);
            using(var brush=new LinearGradientBrush(ClientRectangle,Color.FromArgb(34,43,63),Surface,0f))g.FillRectangle(brush,ClientRectangle);
            var box=new Rectangle(22,20,48,48);
            using(var path=Rounded(box,14))using(var fill=new SolidBrush(Color.FromArgb(38,accent)))using(var border=new Pen(Color.FromArgb(110,accent))){g.FillPath(fill,path);g.DrawPath(border,path);}
            DrawPopupGlyph(g,box,tone,accent);
            TextRenderer.DrawText(g,PopupKicker(tone),SmallFont,new Rectangle(84,18,Math.Max(1,Width-144),18),accent,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g,title,TitleFont,new Rectangle(84,36,Math.Max(1,Width-144),34),Ink,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            using(var line=new LinearGradientBrush(new Rectangle(22,Height-2,Math.Max(1,Width-44),2),accent,Purple,0f))g.FillRectangle(line,22,Height-2,Math.Max(1,Width-44),2);
        }
    }
    private static void DrawPopupGlyph(Graphics g,Rectangle b,PopupTone tone,Color accent){
        var state=g.Save();g.TranslateTransform(b.X+b.Width/2f,b.Y+b.Height/2f);
        using(var p=new Pen(accent,2.3f)){p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
            switch(tone){
                case PopupTone.Warning: g.DrawPolygon(p,new[]{new Point(-12,10),new Point(0,-12),new Point(12,10)});g.DrawLine(p,0,-4,0,2);g.DrawLine(p,0,6,0,6.5f);break;
                case PopupTone.Error:g.DrawEllipse(p,-12,-12,24,24);g.DrawLine(p,-5,-5,5,5);g.DrawLine(p,5,-5,-5,5);break;
                case PopupTone.Success:g.DrawEllipse(p,-12,-12,24,24);g.DrawLines(p,new[]{new Point(-6,0),new Point(-1,5),new Point(7,-5)});break;
                case PopupTone.Privacy:g.DrawPolygon(p,new[]{new Point(0,-13),new Point(11,-8),new Point(10,3),new Point(0,12),new Point(-10,3),new Point(-11,-8)});g.DrawLines(p,new[]{new Point(-5,0),new Point(-1,4),new Point(5,-4)});break;
                case PopupTone.Account:g.DrawEllipse(p,-5,-11,10,10);g.DrawArc(p,-11,2,22,17,180,180);break;
                case PopupTone.Download:g.DrawLine(p,0,-12,0,5);g.DrawLines(p,new[]{new Point(-6,-1),new Point(0,5),new Point(6,-1)});g.DrawLines(p,new[]{new Point(-12,5),new Point(-12,11),new Point(12,11),new Point(12,5)});break;
                case PopupTone.Confirm:g.DrawEllipse(p,-12,-12,24,24);g.DrawArc(p,-5,-7,10,9,180,230);g.DrawLine(p,0,2,0,4);g.DrawLine(p,0,8,0,8.5f);break;
                default:g.DrawEllipse(p,-12,-12,24,24);g.DrawLine(p,0,-6,0,-5.5f);g.DrawLine(p,0,-1,0,7);break;
            }
        }g.Restore(state);
    }
    private static void StylePopupFields(Control parent){
        foreach(Control c in parent.Controls.Cast<Control>().ToArray()){
            if(c is FlowLayoutPanel){var flow=(FlowLayoutPanel)c;flow.BackColor=Surface;if(flow.FlowDirection==FlowDirection.LeftToRight){flow.WrapContents=true;flow.Margin=new Padding(0,3,0,7);}}
            var button=c as AccentButton;if(button!=null){button.Height=Math.Max(40,button.Height);button.Font=new Font("Segoe UI Semibold",10);button.Margin=new Padding(0,3,8,8);}
            var label=c as Label;if(label!=null)label.Margin=new Padding(0,3,8,9);
            if(c is NumericUpDown||c is TextBox){FramePopupInput(parent,c);continue;}if(c.HasChildren)StylePopupFields(c);
        }
    }
    private static void FitPopupFields(FlowLayoutPanel panel,int width){
        int available=Math.Max(100,width-panel.Padding.Horizontal);
        foreach(Control c in panel.Controls){
            if(c is FlowLayoutPanel){var row=(FlowLayoutPanel)c;if(row.FlowDirection==FlowDirection.LeftToRight||row.FlowDirection==FlowDirection.RightToLeft){if(row.MinimumSize.Width>available)row.MinimumSize=new Size(available,0);row.MaximumSize=new Size(available,0);row.WrapContents=true;}else if(row.MinimumSize.Width>available){row.MinimumSize=new Size(available,0);row.MaximumSize=new Size(available,0);}continue;}
            if(c is Label){var l=(Label)c;if(l.AutoSize){int max=l.MaximumSize.Width;l.MaximumSize=new Size(max==0?available:Math.Min(max,available),0);}continue;}
            var frame=c as PopupInputFrame;if(frame!=null){frame.Fit(available);continue;}if(c.Width>available&&!(c is Button))c.Width=available;
        }
    }
    internal static void StandaloneNotice(string title,string message,bool error=false){
        using(var window=new Form{Text=title,FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(540,280),BackColor=Surface,ShowInTaskbar=true,MaximizeBox=false,MinimizeBox=false}){
            var header=new PopupHeader(title,error?PopupTone.Error:PopupTone.Info){Dock=DockStyle.Top,Height=88};
            var content=new Panel{Dock=DockStyle.Fill,Padding=new Padding(24,18,24,8),BackColor=Surface};
            var label=new Label{Text=message,Font=new Font("Segoe UI",11),ForeColor=Ink,Dock=DockStyle.Fill,AutoEllipsis=false};
            var footer=new Panel{Dock=DockStyle.Bottom,Height=62,Padding=new Padding(20,8,20,12),BackColor=Surface};
            var close=Btn("Entendi",()=>window.Close(),true);close.Dock=DockStyle.Right;footer.Controls.Add(close);content.Controls.Add(label);
            window.Controls.Add(content);window.Controls.Add(footer);window.Controls.Add(header);window.AcceptButton=close;window.CancelButton=close;
            window.Shown+=(s,e)=>ClipRounded(window,18);window.ShowDialog();
        }
    }
}
