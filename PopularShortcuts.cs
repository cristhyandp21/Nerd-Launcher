using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private Pack[] popularPacks=new Pack[0];
    private DateTime nextPopularCheck;
    private bool loadingPopular;
    private FlowLayoutPanel shortcutRow;
    private int shortcutWidth;
    private Label popularNote;

    private void QuickAccess(FlowLayoutPanel parent,int width)
    {
        parent.Controls.Add(Row(LabelText("Acesso rápido",17,Ink,true),Btn("Ver servidores →",()=>Go("Servidores")),Btn("Explorar modpacks →",()=>Go("Explorar"))));
        shortcutRow=Row();
        shortcutWidth=width;
        shortcutRow.WrapContents=true;
        shortcutRow.MaximumSize=new Size(width,0);
        parent.Controls.Add(shortcutRow);
        popularNote=LabelText("",9,Muted,false,width-12);
        parent.Controls.Add(popularNote);
        PopulateShortcuts();
    }
    private void PopulateShortcuts()
    {
        if(shortcutRow==null||shortcutRow.IsDisposed)return;
        var row=shortcutRow;
        int slots=Math.Max(4,Math.Min(10,shortcutWidth/144));
        int size=Math.Min(144,Math.Max(104,shortcutWidth/slots-8));
        row.SuspendLayout();
        try{
            foreach(Control old in row.Controls.Cast<Control>().ToArray())old.Dispose();
            NetworkShortcuts(row,size);
            int remaining=Math.Max(1,slots-row.Controls.Count);
            foreach(var pack in popularPacks.Take(remaining)){
                Image picture=null;
                if(pack.IconBytes!=null)try{using(var stream=new MemoryStream(pack.IconBytes))using(var image=Image.FromStream(stream))picture=new Bitmap(image);}catch(ArgumentException){}
                var tile=QuickTile(pack.Title,"Modrinth",picture??grass,size,()=>ChoosePackRelease(pack));
                if(picture!=null){var owned=picture;tile.Disposed+=(s,e)=>owned.Dispose();}
                row.Controls.Add(tile);
            }
        }finally{row.ResumeLayout(true);}
        if(popularNote!=null&&!popularNote.IsDisposed){
            popularNote.Text=popularPacks.Length>0?"Modpacks populares · mais baixados no Modrinth":loadingPopular?"Carregando modpacks populares…":"Modpacks populares indisponíveis no momento.";
            popularNote.Visible=true;
        }
    }
    private static AccentButton QuickTile(string title,string caption,Image image,int width,Action action)
    {
        var tile=(AccentButton)Feature(title,caption,image,width,action,"Abrir",144);
        tile.CompactTile=true;return tile;
    }
    private async void RefreshPopular()
    {
        if(testing||loadingPopular||IsDisposed||Disposing||DateTime.UtcNow<nextPopularCheck)return;
        loadingPopular=true;nextPopularCheck=DateTime.UtcNow.AddMinutes(10);
        if(current=="Início"&&popularNote!=null&&!popularNote.IsDisposed&&popularPacks.Length==0)popularNote.Text="Carregando modpacks populares…";
        try{
            DateTime? cached=null;
            var result=await Task.Run(()=>Pack.Search("","",root,out cached,12));
            await Task.Run(()=>Parallel.ForEach(result.Take(8),new ParallelOptions{MaxDegreeOfParallelism=4},pack=>pack.IconBytes=PackIcons.Load(root,pack)));
            if(IsDisposed||Disposing)return;
            if(result.Length>0){popularViewPending=!popularPacks.Select(p=>p.Id+"|"+p.Title+"|"+p.IconUrl).SequenceEqual(result.Select(p=>p.Id+"|"+p.Title+"|"+p.IconUrl));popularPacks=result;nextPopularCheck=DateTime.UtcNow.AddHours(1);}
        }catch(Exception){}
        finally{
            loadingPopular=false;
            if(!IsDisposed&&!Disposing&&current=="Início"){
                if(popularViewPending)QueueNetworkView();else if(popularNote!=null&&!popularNote.IsDisposed)popularNote.Text=popularPacks.Length>0?"Modpacks populares · mais baixados no Modrinth":"Modpacks populares indisponíveis no momento.";
            }
        }
    }

    internal void TestPopularShortcuts()
    {
        var old=popularPacks;var size=ClientSize;
        try{
            popularPacks=Enumerable.Range(1,8).Select(i=>new Pack{Id=i.ToString("D8"),Title="Modpack popular "+i,Downloads=100000-i}).ToArray();
            foreach(int w in new[]{1040,1280,1600,1920}){
                ClientSize=new Size(w,900);PerformLayout();Go("Início");Application.DoEvents();PerformLayout();
                var tiles=shortcutRow.Controls.OfType<AccentButton>().ToArray();
                if(tiles.Length<4||tiles.Any(t=>!t.CompactTile||t.Height!=144||t.Width>144||t.Width!=tiles[0].Width)||!tiles.Any(t=>t.Caption=="Modrinth"))
                    throw new InvalidOperationException("Atalhos populares não se adaptaram.");
                if(tiles.Sum(t=>t.Width+t.Margin.Horizontal)>shortcutWidth)
                    throw new InvalidOperationException("Atalhos ultrapassaram a largura disponível.");
                if(w==1600){
                    using(var bitmap=new Bitmap(Width,Height)){
                        DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
                        bitmap.Save("nerd-popular-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
        }finally{popularPacks=old;ClientSize=size;Go("Início");}
    }
}
