using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static partial class Vanilla
{
    internal sealed class RnPack {
        internal string Slug,Version,Hash,Host,Game;
        internal long Size;
    }
    // Reviewed archive digests for this test build; future versions require signed metadata.
    internal static RnPack RnPackFor(NetworkServer server){
        if(server==null)return null;
        string slug;try{slug=OfficialPackSlug(server);}catch(IOException){return null;}
        if(slug=="potatomaster2"&&server.Address=="xomaps.redenerds.com.br")return new RnPack{Slug="potato2",Version="1.4",Hash="d2f3f18470d78b479b8b799dc85c92c88ad277e1b1366d3a402c13ce19e10946",Host=server.Address,Game="1.21.1",Size=9946400};
        if(slug=="drefriends"&&server.Address=="sweet.redenerds.com.br")return new RnPack{Slug="sweetdrefriends",Version="1.3",Hash="083415a2004d0367d6b666ae16be404657cf5ae68014df7857ffc5a308accf67",Host=server.Address,Game="1.20.1",Size=34327228};
        return null;
    }
    private static bool RnArchiveValid(string path,RnPack pack){
        RejectLinkedPath(path);
        if(!File.Exists(path)||new FileInfo(path).Length!=pack.Size)return false;
        using(var f=File.OpenRead(path))using(var sha=SHA256.Create())return Hex(sha.ComputeHash(f))==pack.Hash;
    }
    internal static void RnQuickPlay(System.Diagnostics.ProcessStartInfo process,string host,string game){if((host=="xomaps.redenerds.com.br"&&game=="1.21.1")||(host=="sweet.redenerds.com.br"&&game=="1.20.1"))process.Arguments+=" --quickPlayMultiplayer "+host;else throw new IOException("Servidor oficial invalido.");}
    internal static string RnArchive(string root,RnPack pack,Action<string> report,CancellationToken token){
        string folder=Path.Combine(root,"downloads","official");Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,pack.Slug+"-"+pack.Version+".zip");
        if(RnArchiveValid(path,pack))return path;
        string temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            report("Baixando pacote oficial "+pack.Version+"...");
            using(var response=Request("https://redenerds.com.br/api/modpacks/"+pack.Slug+"/download",new[]{"redenerds.com.br"}))
            using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew))Copy(input,output,pack.Size,token);
            if(!RnArchiveValid(temp,pack))throw new IOException("A versao oficial mudou ou o arquivo diverge do SHA-256 aprovado. Atualize o launcher.");
            token.ThrowIfCancellationRequested();Commit(temp,path);return path;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static void TestRnOfficial(){string root=Path.Combine(Path.GetTempPath(),"nerd-official-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{foreach(var server in PortalCatalog.Included().Servers){var pack=RnPackFor(server);if(pack==null)continue;var archive=RnArchive(root,pack,Console.WriteLine,CancellationToken.None);CfInstallPackArchive(root,archive,"rn-"+pack.Slug,pack.Hash,server.Name,pack.Version,4096,Console.WriteLine,CancellationToken.None,pack.Game,true);var start=new System.Diagnostics.ProcessStartInfo("java.exe");RnQuickPlay(start,pack.Host,pack.Game);if(!start.Arguments.EndsWith(pack.Host,StringComparison.Ordinal))throw new IOException("QuickPlay failed");}}finally{Directory.Delete(root,true);}}
    internal static Instance InstallRnPack(string root,RnPack pack,string name,int memory,Action<string> report,CancellationToken token,Func<CfManualFile[],CancellationToken,bool> manual=null){
        var profile=CfInstallPackArchive(root,RnArchive(root,pack,report,token),"rn-"+pack.Slug,pack.Hash,name,pack.Version,memory,report,token,pack.Game,false,manual);InstancePackArt.Ensure(root,profile);return profile;
    }
}
internal sealed partial class Dashboard
{
    private Instance RnInstalled(NetworkServer server){
        var pack=Vanilla.RnPackFor(server);
        return pack==null?null:data.Instances.FirstOrDefault(i=>i.PackProvider=="curseforge"&&i.PackProjectId=="rn-"+pack.Slug&&i.PackReleaseId==pack.Hash&&i.GameVersion==pack.Game&&System.IO.Directory.Exists(System.IO.Path.Combine(root,"instances",i.GameVersion,i.Id)));
    }
    private async void PlayOfficialServer(NetworkServer server){
        if(busy||signingIn||!PrivacyAccepted)return;
        var pack=Vanilla.RnPackFor(server);
        if(pack==null){OpenOfficialPack(server);return;}
        var existing=RnInstalled(server);if(existing!=null){Play(existing,true,pack.Host);return;}
        if(!ReadyToLaunch())return;
        if(PopupMessage(this,"Instalar o modpack oficial "+server.Name+" "+pack.Version+"? Mods executam codigo de terceiros.","Instalar e jogar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        var operation=new CancellationTokenSource();preparation=operation;busy=canCancel=true;
        activity="Consultando pacote oficial...";BeginHomeTransfer(server.Name);UpdateActivityView();
        Instance created=null;
        try{
            var progress=new Progress<string>(s=>{if(preparation==operation&&!IsDisposed){activity=s;UpdateActivityView();}});
            created=await Task.Run(()=>Vanilla.InstallRnPack(root,pack,server.Name,data.Memory,((IProgress<string>)progress).Report,operation.Token,RequestCfManual));
            data.Instances.Insert(0,created);
            try{PersistTrayPreferences();}catch{data.Instances.Remove(created);created=null;throw;}
            activity="Modpack instalado e verificado.";
        }catch(OperationCanceledException){activity="Instalacao cancelada.";}
        catch(Exception ex){activity=ErrorText(ex);PopupMessage(this,activity,"Instalacao oficial");}
        finally{busy=canCancel=false;preparation=null;operation.Dispose();EndHomeTransfer(true);if(!IsDisposed)Go(current);}
        if(created!=null&&!IsDisposed)Play(created,true,pack.Host);
    }
}
