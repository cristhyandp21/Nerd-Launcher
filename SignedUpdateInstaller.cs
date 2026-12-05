using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static class SignedUpdateInstaller
{
    internal sealed class Package{
        internal UpdateSignature.Signed Metadata;
        internal byte[] Manifest,Signature;
        internal string Url;
    }
    private static readonly string[] Hosts={"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com","github-releases.githubusercontent.com"};
    private static void Fetch(string url,Stream output,long limit,Action<int> progress=null){
        for(int n=0;n<5;n++){
            Uri uri;
            if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||!Hosts.Contains(uri.Host,StringComparer.OrdinalIgnoreCase))
                throw new IOException("Origem de atualização não autorizada.");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect=false;request.UserAgent=Vanilla.UserAgent;request.Timeout=15000;request.ReadWriteTimeout=20000;
            using(var response=(HttpWebResponse)request.GetResponse()){
                int status=(int)response.StatusCode;
                if(status>=300&&status<400){url=new Uri(uri,response.Headers["Location"]).AbsoluteUri;continue;}
                if(status!=200)throw new IOException("Download recusado.");
                using(var input=response.GetResponseStream()){
                    byte[] buffer=new byte[65536];int read,last=-1;long total=0;var clock=Stopwatch.StartNew();
                    while((read=input.Read(buffer,0,buffer.Length))>0){
                        total+=read;if(total>limit||clock.Elapsed>TimeSpan.FromMinutes(10))throw new IOException("Download excedeu os limites.");
                        output.Write(buffer,0,read);
                        int percent=(int)(total*100/limit);if(progress!=null&&percent!=last){last=percent;progress(percent);}
                    }
                }
                return;
            }
        }
        throw new IOException("Redirecionamentos em excesso.");
    }
    private static byte[] Small(string url,int limit){
        using(var stream=new MemoryStream()){Fetch(url,stream,limit);return stream.ToArray();}
    }
    private static byte[] ReadSmall(string path,int limit){
        Vanilla.RejectLinkedPath(path);
        using(var stream=File.OpenRead(path)){
            if(stream.Length<1||stream.Length>limit)throw new IOException("Metadados inválidos.");
            byte[] result=new byte[(int)stream.Length];int count=0,n;
            while(count<result.Length&&(n=stream.Read(result,count,result.Length-count))>0)count+=n;
            if(count!=result.Length)throw new IOException("Metadados incompletos.");
            return result;
        }
    }
    internal static Package Authenticate(LauncherUpdates.Release release){
        if(!UpdateSignature.Enrolled)throw new IOException("Chave pública de produção ainda não cadastrada.");
        string number=release.Version.ToString(3),tag="v"+number;
        string prefix=LauncherUpdates.Repo+"/releases/download/"+tag+"/Nerd-Launcher-"+number;
        if(release.Tag!=tag||release.Name!="Nerd-Launcher-"+number+".zip"||release.Url!=prefix+".zip")
            throw new IOException("Identidade da release inválida.");
        byte[] manifest,signature;
        try{
            manifest=Small(prefix+".update-manifest.txt",4096);signature=Small(prefix+".update-signature.bin",512);
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)
                    throw new IOException("A release "+number+" ainda não possui os arquivos de assinatura da RN Team.",ex);
                if(response!=null&&((int)response.StatusCode==403||(int)response.StatusCode==429))
                    throw new IOException("O GitHub recusou temporariamente a consulta da assinatura.",ex);
            }
            throw new IOException("Não foi possível obter a assinatura da release.",ex);
        }
        var m=UpdateSignature.Authenticate(manifest,signature);
        if(m.Version!=number)throw new IOException("Manifesto assinado não corresponde à versão indicada pelo GitHub.");
        return new Package{Metadata=m,Manifest=manifest,Signature=signature,Url=release.Url};

    }
    private static string Hash(string path){
        Vanilla.RejectLinkedPath(path);
        using(var input=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    private static void VerifyFile(string path,string hash,long size){
        Vanilla.RejectLinkedPath(path);
        if(!File.Exists(path)||new FileInfo(path).Length!=size||Hash(path)!=hash)throw new IOException("Integridade do arquivo não confere.");
    }
    private static void VerifyCandidate(string path,UpdateSignature.Signed m){
        VerifyFile(path,m.ExeHash,m.ExeSize);
        var info=FileVersionInfo.GetVersionInfo(path);
        if(info.ProductName!="Nerd Launcher"||new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart)!=new Version(m.Version+".0"))
            throw new IOException("Identidade do executável divergente.");
    }
    private static void Extract(string archive,string target,UpdateSignature.Signed m){
        VerifyFile(archive,m.ZipHash,m.ZipSize);
        using(var file=File.OpenRead(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
            if(zip.Entries.Count!=1||zip.Entries[0].FullName!="Nerd-Launcher-"+m.Version+".exe"||zip.Entries[0].Length!=m.ExeSize)
                throw new IOException("Estrutura do ZIP inválida.");
            using(var source=zip.Entries[0].Open())using(var dest=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                byte[] buffer=new byte[65536];int n;long total=0;
                while((n=source.Read(buffer,0,buffer.Length))>0){total+=n;if(total>m.ExeSize)throw new IOException("ZIP excede tamanho assinado.");dest.Write(buffer,0,n);}
                if(total!=m.ExeSize)throw new IOException("ZIP incompleto.");dest.Flush(true);
            }
        }
        VerifyCandidate(target,m);
    }
    private static string ReadyEvent(string directory){return @"Local\RNTeam.NerdLauncher.Update."+Path.GetFileName(directory);}
    internal static void Stage(Package p,Action<int> progress){if(!UpdateSignature.InstallationEnabled)throw new IOException("Instalação bloqueada durante revisão.");
        var m=UpdateSignature.Authenticate(p.Manifest,p.Signature);
        if(new Version(m.Version+".0")<=LauncherUpdates.Current)throw new IOException("Versão não é mais recente.");
        string target=Assembly.GetExecutingAssembly().Location;
        Vanilla.RejectLinkedPath(target);
        string directory=Vanilla.SafePath(Path.GetDirectoryName(target),"nerd-update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string archive=Vanilla.SafePath(directory,"package.zip"),candidate=Vanilla.SafePath(directory,"new.exe"),helper=Vanilla.SafePath(directory,"updater.exe");
        using(var output=new FileStream(archive,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Fetch(p.Url,output,m.ZipSize,progress);output.Flush(true);}
        Extract(archive,candidate,m);
        File.WriteAllBytes(Vanilla.SafePath(directory,"manifest.txt"),p.Manifest);
        File.WriteAllBytes(Vanilla.SafePath(directory,"signature.bin"),p.Signature);
        File.Copy(target,helper);
        bool created;
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,ReadyEvent(directory),out created)){
            if(!created)throw new IOException("Evento de atualização já existe.");
            using(var proc=Process.Start(new ProcessStartInfo(helper,"--apply-signed-update "+Process.GetCurrentProcess().Id+" "+Vanilla.Quote(Path.GetFileName(target))){UseShellExecute=false,WorkingDirectory=directory})){
                if(proc==null||!ready.WaitOne(20000))throw new IOException("O instalador não confirmou a verificação. Nenhum encerramento solicitado.");
            }
        }
    }
    internal static void Test(){
        string dir=Path.Combine(Path.GetTempPath(),"nl-signed-update-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string self=Assembly.GetExecutingAssembly().Location,version=LauncherUpdates.Current.ToString(3);
            string archive=Vanilla.SafePath(dir,"test.zip"),candidate=Vanilla.SafePath(dir,"new.exe");
            using(var file=File.Create(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                using(var source=File.OpenRead(self))using(var dest=zip.CreateEntry("Nerd-Launcher-"+version+".exe").Open())source.CopyTo(dest);
            }
            var m=UpdateSignature.ParseManifest(UpdateSignature.Manifest(version,Hash(archive),new FileInfo(archive).Length,Hash(self),new FileInfo(self).Length));
            Extract(archive,candidate,m);
            VerifyCandidate(candidate,m);
            using(var stream=new FileStream(candidate,FileMode.Append))stream.WriteByte(0);
            bool rejected=false;try{VerifyCandidate(candidate,m);}catch(IOException){rejected=true;}
            if(!rejected)throw new IOException("Executável adulterado aceito.");
            File.Delete(candidate);
            using(var file=File.Open(archive,FileMode.Open))using(var zip=new ZipArchive(file,ZipArchiveMode.Update)){
                using(var dest=zip.CreateEntry("extra.txt").Open())dest.WriteByte(0);
            }
            m=UpdateSignature.ParseManifest(UpdateSignature.Manifest(version,Hash(archive),new FileInfo(archive).Length,Hash(self),new FileInfo(self).Length));
            rejected=false;try{Extract(archive,candidate,m);}catch(IOException){rejected=true;}
            if(!rejected||File.Exists(candidate))throw new IOException("ZIP com entrada adicional aceito.");
            if(ApplyCore(new[]{"--apply-signed-update","123","launcher.exe"})!=2)throw new IOException("Comando de atualização fora do instalador aceito.");
        }finally{Directory.Delete(dir,true);}
    }

    private static string HealthEvent(string id){return @"Local\RNTeam.NerdLauncher.Health."+id;}
    internal static void SignalHealthy(string[] args){
        if(args.Length!=2||args[0]!="--update-started"||!Regex.IsMatch(args[1],@"\Anerd-update-[a-f0-9]{32}\z"))return;
        try{using(var ready=EventWaitHandle.OpenExisting(HealthEvent(args[1])))ready.Set();}catch(WaitHandleCannotBeOpenedException){}
    }
    internal static int Apply(string[] args){
        if(!UpdateSignature.InstallationEnabled)return 2;
        try{return ApplyCore(args);}
        catch(Exception ex){
            System.Windows.Forms.MessageBox.Show("Atualização não concluída. "+ex.Message+"\nAbra o launcher manualmente após verificar o arquivo.","Nerd Launcher");
            return 1;
        }
    }
    internal static int ApplyCore(string[] args){
        if(!UpdateSignature.InstallationEnabled)return 2;
        string self=Assembly.GetExecutingAssembly().Location,dir=Path.GetDirectoryName(self),target=null,backup=null;
        bool replaced=false;
        string oldHash=null;
        try{
            int pid;
            if(args.Length!=3||!int.TryParse(args[1],out pid)||pid<=0||Path.GetFileName(self)!="updater.exe"||
                !Regex.IsMatch(Path.GetFileName(dir),@"\Anerd-update-[a-f0-9]{32}\z")||
                Path.GetFileName(args[2])!=args[2]||!args[2].EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return 2;
            Vanilla.RejectLinkedPath(self);
            target=Vanilla.SafePath(Path.GetDirectoryName(dir),args[2]);
            var m=UpdateSignature.Authenticate(ReadSmall(Vanilla.SafePath(dir,"manifest.txt"),4096),ReadSmall(Vanilla.SafePath(dir,"signature.bin"),512));
            if(new Version(m.Version+".0")<=LauncherUpdates.Current)throw new IOException("Versão não é mais recente.");
            string archive=Vanilla.SafePath(dir,"package.zip"),candidate=Vanilla.SafePath(dir,"new.exe");
            VerifyFile(archive,m.ZipHash,m.ZipSize);VerifyCandidate(candidate,m);
            oldHash=Hash(self);
            if(Hash(target)!=oldHash)throw new IOException("Launcher original não confere.");
            using(var parent=Process.GetProcessById(pid)){
                if(!string.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))throw new IOException("Processo de origem inválido.");
                using(var ready=EventWaitHandle.OpenExisting(ReadyEvent(dir)))ready.Set();
                if(!parent.WaitForExit(30000))throw new IOException("O launcher não encerrou.");
            }
            if(Hash(target)!=oldHash)throw new IOException("Launcher original alterado.");
            VerifyCandidate(candidate,m);
            backup=Vanilla.SafePath(Path.GetDirectoryName(target),Path.GetFileName(target)+".backup-"+Guid.NewGuid().ToString("N"));
            bool created;
            string id=Path.GetFileName(dir);
            using(var healthy=new EventWaitHandle(false,EventResetMode.ManualReset,HealthEvent(id),out created)){
                if(!created)throw new IOException("Evento de inicialização já existe.");
                File.Replace(candidate,target,backup);replaced=true;
                VerifyCandidate(target,m);
                using(var process=Process.Start(new ProcessStartInfo(target,"--update-started "+id){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)})){
                    if(process==null)throw new IOException("A nova versão não iniciou.");
                    bool initialized=false;
                    try{
                        var clock=Stopwatch.StartNew();
                        while(clock.Elapsed<TimeSpan.FromSeconds(45)){
                            if(process.HasExited)break;
                            if(healthy.WaitOne(200)){initialized=!process.WaitForExit(250);break;}
                        }
                        if(!initialized)throw new IOException("A nova versão não confirmou inicialização.");
                    }finally{
                        if(!initialized&&!process.HasExited){process.Kill();if(!process.WaitForExit(10000))throw new IOException("Não foi possível encerrar o processo iniciado pela atualização.");}
                    }
                }
            }
            return 0;
        }catch(Exception ex){
            if(replaced&&backup!=null){
                try{
                    Vanilla.RejectLinkedPath(target);Vanilla.RejectLinkedPath(backup);
                    if(Hash(backup)!=oldHash)throw new IOException("Backup não confere.");
                    File.Replace(backup,target,null);
                    if(Hash(target)!=oldHash)throw new IOException("Restauração não confere.");
                }catch(Exception rollback){throw new IOException("Falha ao restaurar. Preserve o backup "+backup+". "+rollback.Message,ex);}
                throw new IOException("Versão anterior restaurada. "+ex.Message,ex);
            }
            throw;
        }
    }
}
