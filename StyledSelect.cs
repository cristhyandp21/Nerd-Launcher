using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    // The closed field is entirely owner-painted, not a themed Windows ComboBox.
    private sealed class StyledComboBox : Control
    {
        internal sealed class SelectItems : Collection<object>
        {
            private readonly StyledComboBox owner;
            internal SelectItems(StyledComboBox owner){this.owner=owner;}
            internal void AddRange(object[] values){
                if(values==null)throw new ArgumentNullException("values");
                foreach(var value in values)base.InsertItem(Count,value);
                owner.ItemsChanged(false);
            }
            protected override void InsertItem(int index,object item){
                base.InsertItem(index,item);
                if(owner.selected>=index)owner.selected++;
                owner.ItemsChanged(false);
            }
            protected override void SetItem(int index,object item){base.SetItem(index,item);owner.ItemsChanged(index==owner.selected);}
            protected override void RemoveItem(int index){
                base.RemoveItem(index);
                bool changed=owner.selected==index;
                if(changed)owner.selected=-1;else if(owner.selected>index)owner.selected--;
                owner.ItemsChanged(changed);
            }
            protected override void ClearItems(){
                bool changed=owner.selected!=-1;
                base.ClearItems();owner.selected=-1;owner.ItemsChanged(changed);
            }
        }
        private int selected=-1;
        private bool over,pressed;
        private Form listHost; private SelectOutsideFilter outside;
        private SelectList list;
        internal SelectItems Items {get;private set;}
        internal event EventHandler SelectedIndexChanged;
        internal int ItemHeight {get;set;}
        internal int DropDownHeight {get;set;}
        internal StyledComboBox()
        {
            Items=new SelectItems(this);
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            Size=new Size(220,40);MinimumSize=new Size(72,36);
            Font=new Font("Segoe UI",11);BackColor=Surface;ForeColor=Ink;
            Margin=new Padding(0,0,8,8);TabStop=true;Cursor=Cursors.Hand;
            AccessibleRole=AccessibleRole.ComboBox;ItemHeight=32;DropDownHeight=288;
        }
        internal int SelectedIndex
        {
            get{return selected;}
            set{
                if(value<-1||value>=Items.Count)throw new ArgumentOutOfRangeException("value");
                if(selected==value)return;
                selected=value;
                if(list!=null&&list.SelectedIndex!=value)list.SelectedIndex=value;
                Invalidate();NotifySelection();
            }
        }
        internal object SelectedItem
        {
            get{return selected>=0&&selected<Items.Count?Items[selected]:null;}
            set{SelectedIndex=value==null?-1:Items.IndexOf(value);}
        }
        internal bool DroppedDown
        {
            get{return list!=null&&!list.IsDisposed&&list.Visible;}
            set{if(value)OpenList();else CloseList();}
        }
        private void NotifySelection(){
            AccessibilityNotifyClients(AccessibleEvents.ValueChange,-1);
            if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
        }
        private void ItemsChanged(bool changed){
            CloseList();Invalidate();if(changed)NotifySelection();
        }
        private string SelectionText {get{return SelectedItem==null?"":Convert.ToString(SelectedItem);}}
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<4||Height<4)return;
            var g=e.Graphics;
            g.Clear(Parent==null?Bg:Parent.BackColor.A==255?Parent.BackColor:Bg);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool active=Focused||DroppedDown;
            var bounds=new RectangleF(1,1,Width-3,Height-3);
            var fill=Enabled?(pressed?Color.FromArgb(43,51,73):over||active?Color.FromArgb(32,40,57):Surface):Color.FromArgb(22,27,39);
            using(var shape=Rounded(bounds,10)){
                using(var b=new SolidBrush(fill))g.FillPath(b,shape);
                var state=g.Save();g.SetClip(shape);
                using(var b=new SolidBrush(Enabled?Color.FromArgb(37,45,64):fill))g.FillRectangle(b,Width-35,1,34,Height-3);
                g.Restore(state);
                using(var p=new Pen(!Enabled?Color.FromArgb(42,49,65):active?Blue:over?Color.FromArgb(98,125,162):Border,active&&Enabled?1.6f:1f))g.DrawPath(p,shape);
            }
            using(var p=new Pen(Enabled?Border:Color.FromArgb(42,49,65)))g.DrawLine(p,Width-35,9,Width-35,Height-10);
            int x=Width-18,y=Height/2;
            using(var p=new Pen(Enabled?Blue:Muted,1.7f)){
                p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                g.DrawLines(p,DroppedDown?new[]{new Point(x-4,y+2),new Point(x,y-2),new Point(x+4,y+2)}:new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
            }
            TextRenderer.DrawText(g,SelectionText,Font,new Rectangle(12,1,Math.Max(1,Width-53),Height-2),Enabled?Ink:Muted,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);pressed=false;Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);if(!Enabled){pressed=false;CloseList();}Invalidate();}
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible)CloseList();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left&&Enabled){Focus();pressed=true;Invalidate();}}
        protected override void OnMouseUp(MouseEventArgs e){
            bool click=pressed&&e.Button==MouseButtons.Left&&ClientRectangle.Contains(e.Location);
            pressed=false;base.OnMouseUp(e);Invalidate();
            if(click&&Enabled)DroppedDown=!DroppedDown;
        }
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture&&pressed){pressed=false;Invalidate();}}
        protected override bool IsInputKey(Keys keys){
            switch(keys&Keys.KeyCode){case Keys.Up:case Keys.Down:case Keys.Left:case Keys.Right:case Keys.Home:case Keys.End:case Keys.PageUp:case Keys.PageDown:case Keys.Enter:case Keys.Space:case Keys.F4:return true;}
            return base.IsInputKey(keys);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            if(keyData==(Keys.Alt|Keys.Down)||keyData==(Keys.Alt|Keys.Up)){DroppedDown=!DroppedDown;return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(!Enabled||Items.Count==0){base.OnKeyDown(e);return;}
            switch(e.KeyCode){
                case Keys.F4:case Keys.Enter:case Keys.Space:DroppedDown=!DroppedDown;break;
                case Keys.Up:case Keys.Left:SelectedIndex=Math.Max(0,selected-1);break;
                case Keys.Down:case Keys.Right:SelectedIndex=Math.Min(Items.Count-1,selected+1);break;
                case Keys.Home:SelectedIndex=0;break;
                case Keys.End:SelectedIndex=Items.Count-1;break;
                case Keys.PageUp:SelectedIndex=Math.Max(0,selected-8);break;
                case Keys.PageDown:SelectedIndex=Math.Min(Items.Count-1,selected+8);break;
                default:base.OnKeyDown(e);return;
            }
            e.Handled=true;e.SuppressKeyPress=true;
        }
        protected override void OnKeyPress(KeyPressEventArgs e){
            if(!char.IsControl(e.KeyChar)&&Items.Count>0){
                for(int n=1;n<=Items.Count;n++){
                    int i=(selected+n)%Items.Count;
                    if(Convert.ToString(Items[i]).StartsWith(e.KeyChar.ToString(),StringComparison.CurrentCultureIgnoreCase)){SelectedIndex=i;e.Handled=true;break;}
                }
            }
            base.OnKeyPress(e);
        }
        private void CommitSelection(int index){
            if(index<0||index>=Items.Count)return;
            CloseList();
            SelectedIndex=index;
            if(CanFocus)Focus();
        }
        private void CloseList(){
            var old=list;if(old==null)return;
            list=null;
            if(outside!=null){Application.RemoveMessageFilter(outside);outside=null;}
            if(listHost!=null){listHost.Deactivate-=HostChanged;listHost.SizeChanged-=HostChanged;listHost=null;}
            old.Visible=false;
            if(old.Parent!=null)old.Parent.Controls.Remove(old);
            old.Dispose();
            Invalidate();
        }
        private void HostChanged(object sender,EventArgs e){CloseList();}
        private void OpenList(){
            if(!Enabled||!Visible||Items.Count==0||list!=null||IsDisposed)return;
            var host=FindForm();if(host==null||host.IsDisposed||!host.Visible)return;
            var anchor=host.RectangleToClient(RectangleToScreen(ClientRectangle));
            var area=host.ClientRectangle;
            int row=Math.Max(24,ItemHeight);
            int below=area.Bottom-anchor.Bottom-6,above=anchor.Top-area.Top-6;
            int desired=Math.Min(DropDownHeight,row*Items.Count);
            bool down=below>=desired||below>=above;
            int available=down?below:above;
            if(available<row)return;
            int height=Math.Min(desired,Math.Max(row,(available/row)*row));
            int width=Math.Min(Math.Max(Width,120),area.Width-12);
            list=new SelectList(this){Font=Font,ItemHeight=row,Size=new Size(width,height)};
            list.Items.AddRange(Items);
            list.SelectedIndex=selected;
            list.Location=new Point(Math.Max(6,Math.Min(anchor.Left,area.Right-width-6)),down?anchor.Bottom+3:anchor.Top-height-3);
            listHost=host;
            host.Controls.Add(list);
            list.BringToFront();list.Show();list.Focus();
            outside=new SelectOutsideFilter(this);Application.AddMessageFilter(outside);
            host.Deactivate+=HostChanged;host.SizeChanged+=HostChanged;
            Invalidate();
        }
        private sealed class SelectOutsideFilter : IMessageFilter
        {
            private readonly StyledComboBox owner;
            internal SelectOutsideFilter(StyledComboBox owner){this.owner=owner;}
            public bool PreFilterMessage(ref Message m){
                if(owner.list==null)return false;
                if(m.Msg!=0x0201&&m.Msg!=0x0204&&m.Msg!=0x0207&&m.Msg!=0x00A1&&m.Msg!=0x020A)return false;
                var target=Control.FromChildHandle(m.HWnd);
                if(target==owner.list||target!=null&&owner.list.Contains(target))return false;
                bool field=target==owner;
                owner.CloseList();
                return field&&m.Msg==0x0201;
            }
        }
        protected override void Dispose(bool disposing){if(disposing)CloseList();base.Dispose(disposing);}

        internal void TestKey(Keys key){OnKeyDown(new KeyEventArgs(key));}
        internal void TestListKey(Keys key){if(list==null)throw new InvalidOperationException("Lista fechada.");list.TestKey(key);}
        internal void TestChooseRow(int index){
            if(list==null)throw new InvalidOperationException("Lista fechada.");
            var item=list;int y=(index-item.TopIndex)*item.ItemHeight+item.ItemHeight/2;
            var point=new IntPtr((y<<16)|16);
            InputMessage(item.Handle,0x0201,new IntPtr(1),point);
            if(!item.IsDisposed)InputMessage(item.Handle,0x0202,IntPtr.Zero,point);
        }
        internal void TestSaveList(string filename){
            if(list==null)throw new InvalidOperationException("Lista fechada.");
            using(var image=new Bitmap(list.Width,list.Height)){list.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(filename,System.Drawing.Imaging.ImageFormat.Png);}
        }
        internal sealed class SelectList : Control
        {
            private readonly StyledComboBox owner;
            internal readonly System.Collections.Generic.List<object> Items=new System.Collections.Generic.List<object>();
            private int selected=-1,top,hover=-1;
            private bool dragging;
            private int dragOffset;
            internal int ItemHeight {get;set;}
            internal int SelectedIndex{
                get{return selected;}
                set{selected=value;EnsureSelectedVisible();Invalidate();}
            }
            internal int TopIndex{get{return top;}set{top=Math.Max(0,Math.Min(MaxTop,value));Invalidate();}}
            private int VisibleRows{get{return Math.Max(1,Height/Math.Max(1,ItemHeight));}}
            private int MaxTop{get{return Math.Max(0,Items.Count-VisibleRows);}}
            private int RailWidth{get{return MaxTop>0?14:0;}}
            private Rectangle Rail{get{return new Rectangle(Math.Max(0,Width-12),4,8,Math.Max(1,Height-8));}}
            private Rectangle Thumb{
                get{
                    var track=Rail;int height=Math.Max(20,(int)(track.Height*VisibleRows/(double)Math.Max(1,Items.Count)));
                    height=Math.Min(track.Height,height);
                    int y=track.Top+(MaxTop==0?0:(int)((track.Height-height)*top/(double)MaxTop));
                    return new Rectangle(track.X,y,track.Width,height);
                }
            }
            internal SelectList(StyledComboBox owner){
                this.owner=owner;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
                BackColor=Surface;ForeColor=Ink;Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.List;
                ItemHeight=32;
            }
            private void EnsureSelectedVisible(){
                if(selected<0)return;
                if(selected<top)top=selected;else if(selected>=top+VisibleRows)top=selected-VisibleRows+1;
                top=Math.Max(0,Math.Min(MaxTop,top));
            }
            protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);EnsureSelectedVisible();}
            private int Hit(Point point){
                if(point.X<0||point.X>=Width-RailWidth||point.Y<0||point.Y>=Height)return -1;
                int i=top+point.Y/Math.Max(1,ItemHeight);return i<Items.Count?i:-1;
            }
            protected override void OnPaintBackground(PaintEventArgs e){}
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;g.Clear(Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
                int rowHeight=Math.Max(1,ItemHeight),rowWidth=Math.Max(1,Width-RailWidth);
                for(int i=top;i<Items.Count&&(i-top)*rowHeight<Height;i++){
                    var bounds=new Rectangle(0,(i-top)*rowHeight,rowWidth,rowHeight);
                    bool active=i==selected,hot=i==hover;
                    if(active||hot){
                        using(var shape=Rounded(new RectangleF(1,bounds.Top+1,Math.Max(1,rowWidth-2),Math.Max(1,rowHeight-2)),6))
                        using(var b=new SolidBrush(active?Color.FromArgb(55,62,105):Color.FromArgb(37,45,64)))g.FillPath(b,shape);
                    }
                    if(active){using(var b=new SolidBrush(Blue))g.FillRectangle(b,3,bounds.Top+6,2,Math.Max(1,rowHeight-12));}
                    TextRenderer.DrawText(g,Convert.ToString(Items[i]),Font,new Rectangle(11,bounds.Top,Math.Max(1,rowWidth-20),rowHeight),Ink,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                }
                if(RailWidth>0){
                    using(var p=Rounded(Rail,4))using(var b=new SolidBrush(Color.FromArgb(30,37,52)))g.FillPath(b,p);
                    using(var p=Rounded(Thumb,4))using(var b=new SolidBrush(dragging?Blue:Color.FromArgb(85,101,131)))g.FillPath(b,p);
                }
                using(var outline=new Pen(Border))g.DrawRectangle(outline,0,0,Width-1,Height-1);
            }
            protected override void OnMouseDown(MouseEventArgs e){
                base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
                if(RailWidth>0&&e.X>=Width-RailWidth){
                    if(Thumb.Contains(e.Location)){dragOffset=e.Y-Thumb.Top;dragging=true;Capture=true;}
                    else TopIndex+=e.Y<Thumb.Top?-VisibleRows:VisibleRows;
                }else{int i=Hit(e.Location);if(i>=0)SelectedIndex=i;}
            }
            protected override void OnMouseMove(MouseEventArgs e){
                base.OnMouseMove(e);
                if(dragging){
                    int travel=Rail.Height-Thumb.Height;
                    if(travel>0)TopIndex=(int)Math.Round((e.Y-dragOffset-Rail.Top)*MaxTop/(double)travel);
                }else{
                    int i=Hit(e.Location);if(i!=hover){hover=i;Invalidate();}
                }
            }
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
            protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){dragging=false;Invalidate();}}
            protected override void OnMouseUp(MouseEventArgs e){
                bool wasDragging=dragging;dragging=false;Capture=false;base.OnMouseUp(e);
                int i=Hit(e.Location);if(!wasDragging&&e.Button==MouseButtons.Left&&i>=0)owner.CommitSelection(i);
            }
            protected override void OnMouseWheel(MouseEventArgs e){TopIndex-=Math.Sign(e.Delta)*Math.Max(1,SystemInformation.MouseWheelScrollLines);base.OnMouseWheel(e);}
            protected override bool IsInputKey(Keys keys){
                switch(keys&Keys.KeyCode){case Keys.Up:case Keys.Down:case Keys.Home:case Keys.End:case Keys.PageUp:case Keys.PageDown:return true;}
                return base.IsInputKey(keys);
            }
            protected override void OnKeyDown(KeyEventArgs e){
                if(Items.Count==0)return;
                switch(e.KeyCode){
                    case Keys.Up:SelectedIndex=Math.Max(0,selected-1);break;
                    case Keys.Down:SelectedIndex=Math.Min(Items.Count-1,selected+1);break;
                    case Keys.Home:SelectedIndex=0;break;
                    case Keys.End:SelectedIndex=Items.Count-1;break;
                    case Keys.PageUp:SelectedIndex=Math.Max(0,selected-VisibleRows);break;
                    case Keys.PageDown:SelectedIndex=Math.Min(Items.Count-1,selected+VisibleRows);break;
                    default:base.OnKeyDown(e);return;
                }
                e.Handled=true;e.SuppressKeyPress=true;
            }
            protected override void OnKeyPress(KeyPressEventArgs e){
                if(!char.IsControl(e.KeyChar)&&Items.Count>0){
                    for(int n=1;n<=Items.Count;n++){
                        int i=(selected+n)%Items.Count;
                        if(Convert.ToString(Items[i]).StartsWith(e.KeyChar.ToString(),StringComparison.CurrentCultureIgnoreCase)){SelectedIndex=i;e.Handled=true;break;}
                    }
                }
                base.OnKeyPress(e);
            }
            internal void TestKey(Keys key){
                Message m=new Message();if(!ProcessCmdKey(ref m,key))OnKeyDown(new KeyEventArgs(key));
            }
            protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
                if(keyData==Keys.Enter||keyData==Keys.Space){owner.CommitSelection(SelectedIndex);return true;}
                if(keyData==Keys.Escape||keyData==Keys.F4||keyData==(Keys.Alt|Keys.Up)){owner.CloseList();if(owner.CanFocus)owner.Focus();return true;}
                if((keyData&Keys.KeyCode)==Keys.Tab){owner.CloseList();if(owner.CanFocus){owner.Focus();owner.Parent.SelectNextControl(owner,(keyData&Keys.Shift)==0,true,true,true);}return true;}
                return base.ProcessCmdKey(ref msg,keyData);
            }
        }
    }
}
