using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static partial class Vanilla
{
    internal static DateTimeOffset Published(string date){
        DateTimeOffset value;
        return DateTimeOffset.TryParse(date,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out value)?value:DateTimeOffset.MinValue;
    }
    internal static PackRelease LatestModrinth(IEnumerable<PackRelease> releases,string game,string loader){
        return releases.Where(r=>r.Channel=="release"&&r.Games.Any(g=>(string.IsNullOrEmpty(game)||g==game)&&
            (r.Loaders.Length==0?string.IsNullOrEmpty(loader)&&Supports(g):r.Loaders.Any(l=>(string.IsNullOrEmpty(loader)||l==loader)&&new[]{"minecraft","fabric","quilt","forge","neoforge"}.Contains(l)&&LoaderGameSupported(l,g)))))
            .OrderByDescending(r=>r.Published).ThenByDescending(r=>r.Id,StringComparer.Ordinal).FirstOrDefault();
    }
    internal static Dictionary<string,object> LatestCurseForge(IEnumerable<Dictionary<string,object>> files,string game,string loader){
        return files.Where(f=>CfValue(f,"releaseType")=="1"&&CfValue(f,"isAvailable").Equals("True",StringComparison.OrdinalIgnoreCase)&&CfValue(f,"fileName").EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
            .Where(f=>{
                var tags=CurseForgeCatalog.Array(f,"gameVersions").OfType<string>().ToArray();
                var loaders=tags.Select(t=>t.ToLowerInvariant()).Where(t=>new[]{"forge","neoforge","fabric","quilt"}.Contains(t)).ToArray();
                return tags.Any(g=>Supports(g)&&(string.IsNullOrEmpty(game)||g==game)&&
                    (loaders.Length==0?string.IsNullOrEmpty(loader):loaders.Any(l=>(string.IsNullOrEmpty(loader)||l==loader)&&LoaderGameSupported(l,g))));
            }).OrderByDescending(f=>Published(CfValue(f,"fileDate"))).ThenByDescending(f=>long.Parse(CfValue(f,"id"),CultureInfo.InvariantCulture)).FirstOrDefault();
    }
    internal static Instance FindExploreInstance(IEnumerable<Instance> instances,Pack pack,string release){
        bool cf=pack.Provider=="curseforge";
        return instances.FirstOrDefault(i=>(i.PackProvider=="curseforge")==cf&&i.PackProjectId==pack.Id&&i.PackReleaseId==release);
    }
    internal static void TestExplorePlay(){
        var old=new PackRelease{Id="old",Channel="release",Games=new[]{"1.21.1"},Loaders=new[]{"neoforge"},Published=Published("2026-01-01T00:00:00Z")};
        var newest=new PackRelease{Id="new",Channel="release",Games=old.Games,Loaders=old.Loaders,Published=Published("2026-02-01T00:00:00Z")};
        var beta=new PackRelease{Id="beta",Channel="beta",Games=old.Games,Loaders=old.Loaders,Published=Published("2026-03-01T00:00:00Z")};
        if(LatestModrinth(new[]{old,beta,newest},"1.21.1","neoforge")!=newest||LatestModrinth(new[]{old},"1.20.1","forge")!=null)throw new IOException("Latest Modrinth selection failed.");
        Func<string,string,int,Dictionary<string,object>> file=(id,date,channel)=>new Dictionary<string,object>{{"id",id},{"fileDate",date},{"releaseType",channel},{"isAvailable",true},{"fileName","pack.zip"},{"gameVersions",new object[]{"1.21.1","NeoForge"}}};
        var a=file("10","2026-01-01",1);var b=file("11","2026-02-01",1);var c=file("12","2026-03-01",2);
        if(LatestCurseForge(new[]{a,c,b},"1.21.1","neoforge")!=b||LatestCurseForge(new[]{a},"1.21.1","fabric")!=null)throw new IOException("Latest CurseForge selection failed.");
        var cf=new Instance{PackProvider="curseforge",PackProjectId="12345678",PackReleaseId="11111111"};
        var mr=new Instance{PackProjectId=cf.PackProjectId,PackReleaseId=cf.PackReleaseId};
        if(FindExploreInstance(new[]{mr,cf},new Pack{Id=cf.PackProjectId,Provider="curseforge"},cf.PackReleaseId)!=cf||FindExploreInstance(new[]{cf,mr},new Pack{Id=cf.PackProjectId},cf.PackReleaseId)!=mr)throw new IOException("Provider isolation failed.");
    }
}

internal sealed partial class Dashboard
{
    internal void TestExplorePlayCards(){var previous=packs;var previousProvider=exploreModrinth;try{foreach(bool mr in new[]{false,true}){exploreModrinth=mr;packs=new[]{new Pack{Id=mr?"abcdefgh":"12345678",Provider=mr?null:"curseforge",Title="Fixture pack",Author="RN",Description="Test"}};Go("Explorar");Application.DoEvents();var buttons=Descendants(viewport).OfType<Button>().Where(b=>b.Text=="Jogar").ToArray();if(buttons.Length!=1||!buttons[0].Enabled)throw new IOException("Explore play card missing");}}finally{packs=previous;exploreModrinth=previousProvider;Go("Início");}}
    private async void PlayLatestPack(Pack pack,string game,string loader){
        if(busy||signingIn||!PrivacyAccepted||!ReadyToLaunch())return;
        var operation=new CancellationTokenSource();
        preparation=operation;busy=canCancel=true;
        activity="Consultando a versao estavel mais recente de "+pack.Title+"...";
        BeginHomeTransfer(pack.Title);UpdateActivityView();
        Instance created=null;PackRelease modrinth=null;
        try{
            if(pack.Provider=="curseforge"){
                var file=await Task.Run(()=>Vanilla.LatestCurseForge(CurseForgeCatalog.Files(pack.Id,game,loader),game,loader));
                operation.Token.ThrowIfCancellationRequested();
                if(file==null)throw new IOException("Nenhuma versao estavel compativel. Confira os filtros ou use Ver versoes.");
                string release=CurseForgeCatalog.Value(file,"id");
                var installed=Vanilla.FindExploreInstance(data.Instances,pack,release);
                if(installed!=null&&Directory.Exists(Path.Combine(root,"instances",installed.GameVersion,installed.Id))){created=installed;}
                else{
                    if(!Vanilla.CfPackAvailable(file))throw new IOException("A ultima versao estavel nao possui download autorizado. Consulte as versoes publicadas.");
                    if(PopupMessage(this,"Instalar e jogar "+pack.Title+" - "+CurseForgeCatalog.Value(file,"displayName")+"? Mods executam codigo de terceiros.","Instalar e jogar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                    int memory=data.Memory;
                    var progress=new Progress<string>(s=>{if(preparation==operation&&!IsDisposed){activity=s;UpdateActivityView();}});
                    created=await Task.Run(()=>Vanilla.CfInstallCatalogPack(root,pack,file,memory,((IProgress<string>)progress).Report,operation.Token));
                    data.Instances.Insert(0,created);
                    try{PersistTrayPreferences();}catch{data.Instances.Remove(created);created=null;throw;}
                    try{byte[] icon=pack.IconBytes;if(icon!=null&&icon.Length<=512*1024){string dir=Path.Combine(root,"instance-icons");Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,created.Id+".png"),icon);}}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }else{
                DateTime? cached=null;
                modrinth=await Task.Run(()=>Vanilla.LatestModrinth(ModrinthCatalog.Versions(root,pack.Id,out cached),game,loader));
                operation.Token.ThrowIfCancellationRequested();
                if(cached.HasValue)throw new IOException("Nao foi possivel confirmar a ultima versao online. Tente novamente.");
                if(modrinth==null)throw new IOException("Nenhuma versao estavel compativel. Confira os filtros ou use Ver versoes.");
                var installed=Vanilla.FindExploreInstance(data.Instances,pack,modrinth.Id);
                if(installed!=null&&Directory.Exists(Path.Combine(root,"instances",installed.GameVersion,installed.Id))){created=installed;modrinth=null;}
                else if(PopupMessage(this,"Instalar e jogar "+pack.Title+" - "+modrinth.Number+"? Mods executam codigo de terceiros.","Instalar e jogar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){modrinth=null;return;}
            }
            activity="Versao selecionada.";
        }catch(OperationCanceledException){activity="Instalacao cancelada.";created=null;modrinth=null;}
        catch(Exception ex){activity=ErrorText(ex);created=null;modrinth=null;if(!IsDisposed)PopupMessage(this,activity,"Jogar modpack");}
        finally{busy=canCancel=false;preparation=null;operation.Dispose();EndHomeTransfer(true);if(!IsDisposed)Go(current);}
        if(!IsDisposed){if(created!=null)Play(created);else if(modrinth!=null)InstallModpack(pack,modrinth,true);}
    }
}
