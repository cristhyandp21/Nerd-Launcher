using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private SearchResults searchResults;
    private SearchFilter searchFilter;
    private readonly Timer searchDelay=new Timer{Interval=350};
    private int searchRevision;
    private bool quickSearching, quickPending, iconsWorking;
    private string quickTerm="";
    private void InitQuickSearch()
    {
        searchResults=new SearchResults(this){Visible=false};
        Controls.Add(searchResults);
        searchFilter=new SearchFilter(this);Application.AddMessageFilter(searchFilter);
        searchDelay.Tick+=(s,e)=>{searchDelay.Stop();RequestQuickSearch();};
        global.TextChanged+=(s,e)=>QueueQuickSearch();
        global.GotFocus+=(s,e)=>{if(global.Text.Trim().Length>=2)QueueQuickSearch();};
        ClientSizeChanged+=(s,e)=>PositionResults();
        Deactivate+=(s,e)=>CloseQuickSearch();
    }
    private void DisposeQuickSearch()
    {
        ++searchRevision;
        searchDelay.Stop();searchDelay.Dispose();
        if(searchFilter!=null)Application.RemoveMessageFilter(searchFilter);
    }
    private void QueueQuickSearch()
    {
        if(searchResults==null||testing||IsDisposed)return;
        ++searchRevision;searchDelay.Stop();quickPending=false;
        if(global.Text.Trim().Length<2){CloseQuickSearch();return;}
        if(!global.Focused||popups.Count>0)return;
        quickTerm=global.Text.Trim();ShowResults(new Pack[0],"Buscando modpacks…");
        searchDelay.Start();
    }
    private void StartQuickSearch()
    {
        if(searchResults==null||popups.Count>0)return;
        if(global.Text.Trim().Length<2){CloseQuickSearch();return;}
        ++searchRevision;searchDelay.Stop();quickTerm=global.Text.Trim();
        ShowResults(new Pack[0],"Buscando modpacks…");RequestQuickSearch();
    }
    private async void RequestQuickSearch()
    {
        if(IsDisposed||testing||!searchResults.Visible)return;
        if(quickSearching){quickPending=true;return;}
        quickSearching=true;quickPending=false;
        int version=searchRevision;string term=quickTerm;
        try{

            var result = await Task.Run(() => CurseForgeCatalog.SearchModpacks(term, null, null, 0, root, false, 5));
            var matches = result.Packs;
            if(!IsDisposed&&searchResults.Visible&&version==searchRevision){
                string source = result.Modrinth ? "Resultados do Modrinth" : "Resultados do CurseForge";
                if (result.Fallback) source = "CurseForge indisponível · Modrinth";
                ShowResults(matches, matches.Length == 0 ? "Nenhum modpack encontrado · " + source : source);
                LoadVisibleIcons();
            }
        }catch(Exception ex){
            if(!IsDisposed&&searchResults.Visible&&version==searchRevision)ShowResults(new Pack[0],ErrorText(ex));
        }finally{
            quickSearching=false;
            if(!IsDisposed&&quickPending&&searchResults.Visible){quickPending=false;RequestQuickSearch();}
        }
    }
    private async void LoadVisibleIcons()
    {
        if(iconsWorking||testing||IsDisposed||!searchResults.Visible)return;
        var items=searchResults.NeedIcons();
        if(items.Length==0)return;
        iconsWorking=true;
        try{
            await Task.Run(()=>System.Threading.Tasks.Parallel.ForEach(items,new ParallelOptions{MaxDegreeOfParallelism=4},pack=>pack.IconBytes=PackIcons.Load(root,pack)));
        }finally{
            iconsWorking=false;
            if(!IsDisposed&&searchResults.Visible){searchResults.Invalidate();LoadVisibleIcons();}
        }
    }
    private void ShowResults(Pack[] items,string text)
    {
        searchResults.SetResults(items,text);
        searchResults.Visible=true;PositionResults();searchResults.BringToFront();
    }
    private void PositionResults()
    {
        if(searchResults==null||!searchResults.Visible||!headerSearch.IsHandleCreated)return;
        var position=PointToClient(headerSearch.PointToScreen(new Point(0,headerSearch.Height+6)));
        int width=Math.Min(headerSearch.Width,ClientSize.Width-position.X-12);
        int maxHeight=Math.Max(126,ClientSize.Height-position.Y-12);
        searchResults.SetBounds(position.X,position.Y,Math.Max(180,width),Math.Min(maxHeight,searchResults.DesiredHeight));
        searchResults.FitRows();searchResults.BringToFront();
    }
    private void CloseQuickSearch()
    {
        ++searchRevision;searchDelay.Stop();quickPending=false;
        if(searchResults!=null){searchResults.Visible=false;searchResults.SetResults(new Pack[0],"");}
    }
    private void OpenQuickPack(Pack pack)
    {
        CloseQuickSearch();
        if(!testing&&pack!=null){if(pack.Provider=="curseforge")ChooseCurseForgePack(pack);else ChoosePackRelease(pack);}
    }
    private bool QuickSearchKey(Keys key)
    {
        if(searchResults==null||!global.Focused||popups.Count>0)return false;
        if(key==Keys.Escape){if(searchResults.Visible){CloseQuickSearch();return true;}if(global.TextLength>0){global.Clear();return true;}return false;}
        if(key==Keys.Enter){if(searchResults.Visible&&searchResults.Selected!=null)OpenQuickPack(searchResults.Selected);else StartQuickSearch();return true;}
        if(searchResults.Visible&&(key==Keys.Down||key==Keys.Up||key==Keys.PageDown||key==Keys.PageUp)){
            searchResults.MoveSelection(key==Keys.Down?1:key==Keys.Up?-1:key==Keys.PageDown?5:-5);return true;
        }
        return false;
    }

    private sealed class SearchFilter:IMessageFilter
    {
        private readonly Dashboard owner;
        internal SearchFilter(Dashboard owner){this.owner=owner;}
        public bool PreFilterMessage(ref Message m)
        {
            var list=owner.searchResults;
            if(list==null||list.IsDisposed||!list.Visible)return false;
            if(m.Msg==0x0201||m.Msg==0x0204||m.Msg==0x00A1){
                Point point=Cursor.Position;
                if(!list.RectangleToScreen(list.ClientRectangle).Contains(point)&&!owner.headerSearch.RectangleToScreen(owner.headerSearch.ClientRectangle).Contains(point))
                    owner.CloseQuickSearch();
            }
            if(m.Msg==0x020A&&list.RectangleToScreen(list.ClientRectangle).Contains(Cursor.Position)){
                list.Wheel(unchecked((short)((m.WParam.ToInt64()>>16)&0xffff)));return true;
            }
            return false;
        }
    }

    private sealed class SearchResults:Control
    {
        private const int RowHeight=60, Header=36, Footer=30;
        private readonly Dashboard owner;
        private Pack[] items=new Pack[0];
        private readonly System.Collections.Generic.HashSet<Pack> requested=new System.Collections.Generic.HashSet<Pack>();
        private readonly System.Collections.Generic.Dictionary<Pack,Bitmap> pictures=new System.Collections.Generic.Dictionary<Pack,Bitmap>();
        private string status="";
        private int offset, selected=-1, visibleRows=5, hover=-1, grab;
        private bool dragging;
        internal SearchResults(Dashboard owner)
        {
            this.owner=owner;BackColor=Surface;TabStop=false;
            AccessibleName="Resultados de modpacks";AccessibleRole=AccessibleRole.List;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque|ControlStyles.ResizeRedraw,true);
            SetStyle(ControlStyles.Selectable,false);
        }
        internal int DesiredHeight {get{return Header+Footer+Math.Max(1,Math.Min(5,items.Length))*RowHeight;}}
        internal int Offset{get{return offset;}}
        internal int VisibleRows{get{return visibleRows;}}
        internal Pack Selected{get{return selected>=0&&selected<items.Length?items[selected]:null;}}
        internal void SetResults(Pack[] value,string message)
        {
            foreach(var picture in pictures.Values)picture.Dispose();
            pictures.Clear();requested.Clear();items=value;status=message;offset=0;selected=hover=-1;dragging=false;Capture=false;
            AccessibleDescription=items.Length+" resultados. Use as setas para selecionar e Enter para abrir.";
            Invalidate();
        }
        internal void FitRows(){visibleRows=Math.Max(1,Math.Min(5,(Height-Header-Footer)/RowHeight));SetOffset(offset);ClipRounded(this,12);}
        private int MaximumOffset{get{return Math.Max(0,items.Length-visibleRows);}}
        private void SetOffset(int value){offset=Math.Max(0,Math.Min(MaximumOffset,value));hover=-1;Invalidate();if(Visible)owner.LoadVisibleIcons();}
        internal Pack[] NeedIcons()
        {
            var result=items.Skip(offset).Take(visibleRows).Where(p=>p.IconBytes==null&&requested.Add(p)).ToArray();return result;
        }
        internal void Wheel(int delta){if(delta!=0)SetOffset(offset-(delta>0?1:-1)*Math.Max(1,Math.Abs(delta)/120)*2);}
        internal void MoveSelection(int direction)
        {
            if(items.Length==0)return;
            selected=selected<0?(direction<0?items.Length-1:0):Math.Max(0,Math.Min(items.Length-1,selected+direction));
            if(selected<offset)SetOffset(selected);else if(selected>=offset+visibleRows)SetOffset(selected-visibleRows+1);
            Invalidate();
        }
        private Rectangle Track{get{return new Rectangle(Width-10,Header+4,5,Math.Max(1,Math.Min(visibleRows,items.Length)*RowHeight-8));}}
        private Rectangle Thumb
        {
            get{
                if(MaximumOffset==0)return Rectangle.Empty;
                var t=Track;int h=Math.Min(t.Height,Math.Max(22,t.Height*visibleRows/items.Length));
                return new Rectangle(t.X,t.Y+(t.Height-h)*offset/MaximumOffset,t.Width,h);
            }
        }
        private int Hit(Point p)
        {
            if(p.X<8||p.X>=Width-16||p.Y<Header||p.Y>=Header+visibleRows*RowHeight)return -1;
            int index=offset+(p.Y-Header)/RowHeight;return index<items.Length?index:-1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(dragging){int travel=Track.Height-Thumb.Height;if(travel>0)SetOffset((int)Math.Round((e.Y-Track.Top-grab)*(double)MaximumOffset/travel));return;}
            int item=Hit(e.Location);if(hover!=item){hover=item;Invalidate();}
            Cursor=item>=0||e.X>=Width-16&&MaximumOffset>0?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            if(e.X>=Width-16&&MaximumOffset>0&&e.Y>=Track.Top&&e.Y<=Track.Bottom){
                var thumb=Thumb;grab=thumb.Contains(thumb.X,e.Y)?e.Y-thumb.Top:thumb.Height/2;dragging=true;Capture=true;OnMouseMove(e);return;
            }
            int item=Hit(e.Location);if(item>=0)owner.OpenQuickPack(items[item]);
        }
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;Capture=false;}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)dragging=false;}
        protected override void OnMouseWheel(MouseEventArgs e){Wheel(e.Delta);}
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(Surface);if(Width<20||Height<20)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(1,1,Width-3,Height-3),11))
            using(var pen=new Pen(Border))g.DrawPath(pen,path);
            var flags=TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
            using(var normal=new Font("Segoe UI",9))
            using(var bold=new Font("Segoe UI",10,FontStyle.Bold)){
                TextRenderer.DrawText(g,status,normal,new Rectangle(12,4,Width-24,28),Muted,flags);
                if(items.Length==0)TextRenderer.DrawText(g,status, bold,new Rectangle(12,Header,Width-24,RowHeight),Ink,flags|TextFormatFlags.HorizontalCenter);
                for(int i=0;i<visibleRows&&offset+i<items.Length;i++){
                    int index=offset+i,y=Header+i*RowHeight;var pack=items[index];
                    var row=new Rectangle(6,y+2,Width-24,RowHeight-4);
                    using(var path=Rounded(row,8))
                    using(var brush=new SolidBrush(index==selected||index==hover?Color.FromArgb(43,51,78):Nav))g.FillPath(brush,path);
                    var icon=new Rectangle(14,y+10,40,40);Bitmap pic;
                    if(!pictures.TryGetValue(pack,out pic)&&pack.IconBytes!=null){
                        try{using(var stream=new MemoryStream(pack.IconBytes))using(var image=Image.FromStream(stream))pic=new Bitmap(image);pictures[pack]=pic;}catch(Exception){}
                    }
                    using(var path=Rounded(icon,7))
                    using(var brush=new SolidBrush(Border)){
                        g.FillPath(brush,path);
                        if(pic==null)pic=(Bitmap)owner.grass; if(pic!=null){
                            var saved=g.Save();g.SetClip(path);
                            float scale=Math.Min(icon.Width/(float)pic.Width,icon.Height/(float)pic.Height);
                            int w=Math.Max(1,(int)(pic.Width*scale)),h=Math.Max(1,(int)(pic.Height*scale));
                            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            g.DrawImage(pic,new Rectangle(icon.X+(icon.Width-w)/2,icon.Y+(icon.Height-h)/2,w,h),0,0,pic.Width,pic.Height,GraphicsUnit.Pixel);g.Restore(saved);
                        }
                    }
                    TextRenderer.DrawText(g,pack.Title,bold,new Rectangle(64,y+6,Width-104,25),Ink,flags);
                    TextRenderer.DrawText(g,"Por "+pack.Author+" · "+pack.Downloads.ToString("N0")+" downloads",normal,new Rectangle(64,y+30,Width-104,22),Muted,flags);
                    TextRenderer.DrawText(g,"›",bold,new Rectangle(Width-38,y+6,20,48),Blue,flags|TextFormatFlags.HorizontalCenter);
                }
                if(MaximumOffset>0){
                    using(var brush=new SolidBrush(Border))using(var path=Rounded(Track,3))g.FillPath(brush,path);
                    using(var brush=new LinearGradientBrush(Thumb,Blue,Purple,90f))using(var path=Rounded(Thumb,3))g.FillPath(brush,path);
                }
                string footer=items.Length==0?"CurseForge · pesquisa de modpacks":(offset+1)+"–"+Math.Min(items.Length,offset+visibleRows)+" de "+items.Length+" resultados";
                TextRenderer.DrawText(g,footer,normal,new Rectangle(12,Height-Footer,Width-24,Footer),Muted,flags);
            }
        }
        protected override void Dispose(bool disposing){if(disposing){foreach(var picture in pictures.Values)picture.Dispose();pictures.Clear();}base.Dispose(disposing);}
    }
    internal void TestQuickSearch()
    {
        Go("Início");var page=viewport.Controls[0];int scroll=viewport.Position;
        var mock=Enumerable.Range(1,12).Select(i=>new Pack{Id=i.ToString("D8"),Title="Better MC "+i,Author="Equipe de teste",Downloads=i*100}).ToArray();
        ShowResults(mock,"Resultados do CurseForge");
        if(searchResults.VisibleRows!=5||searchResults.Offset!=0||current!="Início"||viewport.Controls[0]!=page)throw new InvalidOperationException("Lista de pesquisa inválida.");
        using(var preview=new Bitmap(searchResults.Width,searchResults.Height)){
            searchResults.DrawToBitmap(preview,searchResults.ClientRectangle);
            preview.Save("nerd-search-results.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        searchResults.Wheel(-120);
        if(searchResults.Offset!=2||viewport.Position!=scroll)throw new InvalidOperationException("Rolagem de resultados inválida.");
        for(int i=0;i<12;i++)searchResults.MoveSelection(1);
        if(searchResults.Selected!=mock[11]||searchResults.Offset!=7)throw new InvalidOperationException("Navegação da lista inválida.");
        CloseQuickSearch();
        if(searchResults.Visible||viewport.Controls[0]!=page)throw new InvalidOperationException("Fechamento de resultados inválido.");
    }
}
