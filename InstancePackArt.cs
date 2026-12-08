using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal static class InstancePackArt
{
    private static string PathFor(string root, Instance instance)
    {
        if (instance == null || !Regex.IsMatch(instance.Id ?? "", @"\A[a-f0-9]{32}\z"))
            throw new IOException("Invalid instance ID.");

        string path = Path.Combine(root, "instance-icons", instance.Id + ".png");
        Vanilla.RejectLinkedPath(path);
        return path;
    }

    internal static byte[] Read(string root, Instance instance)
    {
        try
        {
            string path = PathFor(root, instance);
            if (!File.Exists(path) || new FileInfo(path).Length > 512 * 1024)
                return null;

            byte[] bytes = File.ReadAllBytes(path);
            using (var stream = new MemoryStream(bytes))
            using (var img = Image.FromStream(stream, false, true))
                return img.RawFormat.Guid == ImageFormat.Png.Guid && img.Width > 0 &&
                    img.Height > 0 && img.Width <= 192 && img.Height <= 192 ? bytes : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static bool Save(string root, Instance instance, byte[] bytes)
    {
        if (bytes == null || bytes.Length > 4 * 1024 * 1024 || bytes.Length == 0 ||
            string.IsNullOrEmpty(instance.PackProjectId))
            return false;

        try
        {
            string path = PathFor(root, instance);
            byte[] png = PackIcons.ConvertIcon(bytes);
            if (png.Length > 512 * 1024)
                return false;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Vanilla.RejectLinkedPath(path);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(png, 0, png.Length);
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
                return true;
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static Pack FromCurseForge(Dictionary<string,object> meta,string id){
        if(CurseForgeCatalog.Value(meta,"id")!=id||CurseForgeCatalog.Value(meta,"gameId")!="432"||CurseForgeCatalog.Value(meta,"classId")!="4471")return null;
        object logo;var image=meta.TryGetValue("logo",out logo)?logo as Dictionary<string,object>:null;
        return new Pack{Id=id,Provider="curseforge",IconUrl=image==null?null:CurseForgeCatalog.Value(image,"thumbnailUrl")};
    }
    private static Pack Lookup(string root,Instance i){
        if(i.PackProvider=="curseforge"){
            if(!CurseForgeCatalog.Id(i.PackProjectId))return null;
            return FromCurseForge(Vanilla.Object(CurseForgeCatalog.Read("mods/"+i.PackProjectId)["data"]),i.PackProjectId);
        }
        if(!Regex.IsMatch(i.PackProjectId??"",@"\A[A-Za-z0-9]{8}\z"))return null;
        DateTime? cached;
        var d=Vanilla.Json(ModrinthCatalog.Read(root,"https://api.modrinth.com/v2/project/"+i.PackProjectId,1024*1024,out cached));
        if(CurseForgeCatalog.Value(d,"id")!=i.PackProjectId||CurseForgeCatalog.Value(d,"project_type")!="modpack")return null;
        return new Pack{Id=i.PackProjectId,IconUrl=CurseForgeCatalog.Value(d,"icon_url")};
    }
    internal static bool Ensure(string root,Instance i,Pack pack=null,NetworkServer server=null){
        if(i==null||string.IsNullOrEmpty(i.PackProjectId)||Read(root,i)!=null)return false;
        try{
            if(i.PackProvider=="curseforge"&&i.PackProjectId.StartsWith("rn-",StringComparison.Ordinal)){
                if(server==null)server=PortalCatalog.Load(root).Servers.FirstOrDefault(s=>{var official=Vanilla.RnPackFor(s);return official!=null&&"rn-"+official.Slug==i.PackProjectId;});
                if(server==null)return false;
                var rn=Vanilla.RnPackFor(server);if(rn==null||"rn-"+rn.Slug!=i.PackProjectId)return false;
                string thumbnail=PortalCatalog.Thumbnail(server.Thumbnail);
                if(thumbnail==null){var fallback=PortalImages.Snapshot().Servers.FirstOrDefault(s=>s.Page==server.Page);thumbnail=fallback==null?null:PortalCatalog.Thumbnail(fallback.Thumbnail);}
                if(thumbnail==null)return false;
                return Save(root,i,Convert.FromBase64String(thumbnail.Substring("data:image/jpeg;base64,".Length)));
            }
            bool matches=pack!=null&&pack.Id==i.PackProjectId&&(pack.Provider=="curseforge")== (i.PackProvider=="curseforge");
            if(matches&&Save(root,i,pack.IconBytes??PackIcons.Load(root,pack)))return true;
            var fetched=Lookup(root,i);return fetched!=null&&Save(root,i,PackIcons.Load(root,fetched));
        }catch(Exception){return false;}
    }
    internal static void Copy(string root,Instance from,Instance to){
        if(from.PackProjectId==to.PackProjectId&&from.PackProvider==to.PackProvider)Save(root,to,Read(root,from));
    }
    internal static void Test(){
        string root=Path.Combine(Path.GetTempPath(),"rn-art-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var a=new Instance{Id=new string('a',32),PackProjectId="abcdefgh"};
        var b=new Instance{Id=new string('b',32),PackProjectId=a.PackProjectId};
        try{
            byte[] image;using(var bmp=new Bitmap(300,200))using(var g=Graphics.FromImage(bmp))using(var stream=new MemoryStream()){g.Clear(Color.CornflowerBlue);bmp.Save(stream,ImageFormat.Png);image=stream.ToArray();}
            if(!Ensure(root,a,new Pack{Id=a.PackProjectId,IconBytes=image})||Read(root,a)==null||Ensure(root,a)||Save(root,a,new byte[]{1,2,3}))throw new IOException("Icon fixture failed.");
            Copy(root,a,b);if(Read(root,b)==null)throw new IOException("Icon copy failed.");
            if(Save(root,new Instance{Id="../bad",PackProjectId=a.PackProjectId},image)||Save(root,new Instance{Id=new string('c',32)},image))throw new IOException("Invalid icon target accepted.");
            foreach(var server in PortalImages.Snapshot().Servers){var rn=Vanilla.RnPackFor(server);if(rn==null)continue;var i=new Instance{Id=Guid.NewGuid().ToString("N"),PackProvider="curseforge",PackProjectId="rn-"+rn.Slug};if(!Ensure(root,i,null,server)||Read(root,i)==null)throw new IOException("Missing official icon: "+rn.Slug);}
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
internal sealed partial class Dashboard {
    private bool repairingPackArt;
    private readonly HashSet<string> attemptedPackArt=new HashSet<string>(StringComparer.Ordinal);
    private async void RepairMissingPackArt(){
        if(testing||repairingPackArt||!PrivacyAccepted||IsDisposed||inTray||busy||current!="Instâncias")return;
        var missing=data.Instances.Where(i=>!string.IsNullOrEmpty(i.PackProjectId)&&!attemptedPackArt.Contains(i.Id)&&InstancePackArt.Read(root,i)==null).Take(20).ToArray();
        if(missing.Length==0)return;repairingPackArt=true;
        foreach(var i in missing)attemptedPackArt.Add(i.Id);
        bool changed=false;
        try{changed=await Task.Run(()=>{bool saved=false;foreach(var i in missing)saved=InstancePackArt.Ensure(root,i)||saved;return saved;});}
        finally{repairingPackArt=false;}
        if(changed&&!IsDisposed&&!inTray&&!busy&&popups.Count==0&&current=="Instâncias"){var scroll=viewport.AutoScrollPosition;Go(current);viewport.AutoScrollPosition=new Point(-scroll.X,-scroll.Y);}
    }
}
