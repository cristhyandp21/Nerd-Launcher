using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

internal static partial class Vanilla
{
    private static bool ForgeFamily(string loader){return loader=="forge"||loader=="neoforge";}
    internal static bool LoaderGameSupported(string loader,string game)
    {
        if(loader=="forge")return game=="1.20.1";
        if(loader=="neoforge")return game=="1.21.1";
        return Supports(game);
    }
    internal static bool CompatibleLoader(string loader,string game,string version)
    {
        return LoaderSelection(loader,version)&&LoaderGameSupported(loader,game)&&
            (loader!="forge"||Regex.IsMatch(version??"",@"\A47\.\d+\.\d+\z"))&&
            (loader!="neoforge"||Regex.IsMatch(version??"",@"\A21\.1\.\d+(?:-beta)?\z"));
    }
    private static string ForgeMaven(string loader)
    {
        if(loader=="forge")return "https://maven.minecraftforge.net/net/minecraftforge/forge/";
        if(loader=="neoforge")return "https://maven.neoforged.net/releases/net/neoforged/neoforge/";
        throw new IOException("Loader inválido.");
    }
    private static string[] ForgeVersions(string loader,string game)
    {
        if(!LoaderGameSupported(loader,game))return new string[0];
        string repo=ForgeMaven(loader);
        var bytes=Fetch(repo+"maven-metadata.xml",new[]{new Uri(repo).Host},4*1024*1024);
        var doc=new XmlDocument{XmlResolver=null};
        using(var ms=new MemoryStream(bytes))
        using(var reader=XmlReader.Create(ms,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024}))doc.Load(reader);
        var versions=new List<string>();
        foreach(XmlNode item in doc.SelectNodes("/metadata/versioning/versions/version")){
            var value=item.InnerText;
            if(loader=="forge"){
                if(!value.StartsWith(game+"-",StringComparison.Ordinal))continue;
                value=value.Substring(game.Length+1);
            }
            if(CompatibleLoader(loader,game,value))versions.Add(value);
        }
        return versions.Distinct().OrderBy(x=>x.Contains("-")?1:0).ThenByDescending(VersionRank).ToArray();
    }
    private static string ReadZipText(ZipArchive zip,string name)
    {
        var entry=zip.GetEntry(name);
        if(entry==null||entry.Length<1||entry.Length>8*1024*1024)throw new IOException("Metadados do instalador inválidos: "+name);
        using(var stream=entry.Open())using(var buffer=new MemoryStream()){Copy(stream,buffer,entry.Length);return Utf8.GetString(buffer.ToArray());}
    }
    private static string FileSha256(string path)
    {
        using(var s=File.OpenRead(path))using(var sha=System.Security.Cryptography.SHA256.Create())return Hex(sha.ComputeHash(s));
    }
    private static string GeneratedArtifact(Dictionary<string,object> data,string name,string install)
    {
        string value=Field(Object(data[name]),"client");
        if(value.Length<3||value[0]!='['||value[value.Length-1]!=']')throw new IOException("Saída do instalador inválida.");
        return SafePath(install,"libraries/"+MavenPath(value.Substring(1,value.Length-2)));
    }
    private static void VerifyGenerated(Dictionary<string,object> data,string key,string path)
    {
        if(!File.Exists(path)||new FileInfo(path).Length<1024||new FileInfo(path).Length>256L*1024*1024)throw new IOException("O instalador não gerou "+key+".");
        object raw;
        if(data.TryGetValue(key+"_SHA",out raw)){
            var hash=Field(Object(raw),"client").Trim('\'','"').ToLowerInvariant();
            if(!Regex.IsMatch(hash,@"\A[a-f0-9]{40}\z")||!Valid(path,hash,null))throw new IOException("Hash da saída "+key+" não confere.");
        }
    }
    private static bool ReceiptMatches(string root,string purpose,string jarHash,string[] generated)
    {
        try{
            var bytes=ReadTrusted(root,purpose,4096);if(bytes==null)return false;
            var lines=Utf8.GetString(bytes).Split('\n');
            return lines.Length==generated.Length+1&&lines[0]==jarHash&&generated.Select((p,i)=>File.Exists(p)&&FileSha256(p)==lines[i+1]).All(x=>x);
        }catch(IOException){return false;}
    }
    private static void RunOfficialInstaller(string java,string installer,string install,Action<string> report,CancellationToken token)
    {
        var start=new ProcessStartInfo(java,"-jar "+Quote(installer)+" --installClient "+Quote(install)){
            WorkingDirectory=install,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        foreach(string variable in new[]{"_JAVA_OPTIONS","JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS"})start.EnvironmentVariables.Remove(variable);
        using(var output=new StreamWriter(SafePath(install,"nerd-installer.log"),false,Utf8))
        using(var process=new Process{StartInfo=start}){
            long written=0;
            DataReceivedEventHandler log=(s,e)=>{
                if(e.Data==null)return;
                lock(output){if(written<4*1024*1024){output.WriteLine(e.Data);written+=e.Data.Length+2;}}
            };
            process.OutputDataReceived+=log;process.ErrorDataReceived+=log;
            if(!process.Start())throw new IOException("Não foi possível iniciar o instalador oficial.");
            process.BeginOutputReadLine();process.BeginErrorReadLine();
            var watch=Stopwatch.StartNew();int last=-1;
            try{
                while(!process.WaitForExit(250)){
                    token.ThrowIfCancellationRequested();
                    int seconds=(int)watch.Elapsed.TotalSeconds;
                    if(seconds>600)throw new IOException("Tempo limite do instalador atingido.");
                    if(seconds/10!=last){last=seconds/10;report("Executando processadores oficiais do loader · "+seconds+"s");}
                }
                process.WaitForExit();if(process.ExitCode!=0)throw new IOException("Instalador encerrou com código "+process.ExitCode+". Consulte nerd-installer.log.");
            }catch{try{if(!process.HasExited){process.Kill();process.WaitForExit();}}catch(InvalidOperationException){}throw;}
        }
    }
    private static void VerifyProcessorLibraries(object[] processorLibraries,string install,string[] allowed,CancellationToken token)
    {
        if(processorLibraries.Length>250)throw new IOException("Lista de processadores inválida.");
        foreach(var raw in processorLibraries){
            token.ThrowIfCancellationRequested();
            var lib=Object(raw);var spec=Object(Object(lib["downloads"])["artifact"]);
            string coord=Field(lib,"name"),relative=Field(spec,"path");
            string expected=coord.EndsWith("@zip",StringComparison.Ordinal)?Path.ChangeExtension(MavenPath(coord.Substring(0,coord.Length-4)),".zip").Replace('\\','/'):MavenPath(coord);
            if(relative!=expected)throw new IOException("Caminho de biblioteca de processador inválido.");
            Download(Field(spec,"url"),SafePath(install,"libraries/"+relative),Field(spec,"sha1"),Convert.ToInt64(spec["size"]),allowed,256L*1024*1024,null,token);
        }
    }
    internal static LoaderProfile PrepareForgeLoader(string root,string game,string loader,string version,string java,string client,string metadata,Action<string> report,CancellationToken token)
    {
        if(!ForgeFamily(loader)||!CompatibleLoader(loader,game,version))throw new IOException("Versão Forge/NeoForge incompatível com esta etapa.");
        string install=SafePath(root,"loaders/"+loader+"/"+game+"/"+version);
        Directory.CreateDirectory(install);
        string id=loader=="forge"?game+"-forge-"+version:"neoforge-"+version;
        string artifact=loader=="forge"?game+"-"+version:version;
        string repo=ForgeMaven(loader),url=repo+artifact+"/"+loader+"-"+artifact+"-installer.jar";
        var allowed=new[]{new Uri(repo).Host,"libraries.minecraft.net","maven.minecraftforge.net","maven.neoforged.net"};
        string installer=SafePath(install,"installer.jar"),receipt=SafePath(install,"installer.sha1");
        // Never trust an unsigned local receipt to authorize an installer executable.
        var checksum=Regex.Match(Encoding.ASCII.GetString(TrustedFetch(root,"forge-installer-sha1",url+".sha1",allowed,4096,token)).Trim(),@"\A([a-fA-F0-9]{40})(?:\s|$)");
        if(!checksum.Success)throw new IOException("Checksum do instalador ausente.");
        string hash=checksum.Groups[1].Value.ToLowerInvariant();
        Download(url,installer,hash,null,allowed,128L*1024*1024,null,token);AtomicText(receipt,hash);
        Dictionary<string,object> profile,installData;object[] processorLibraries;
        using(var stream=File.OpenRead(installer))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            profile=Json(Utf8.GetBytes(ReadZipText(zip,"version.json")));
            var metadataJson=Json(Utf8.GetBytes(ReadZipText(zip,"install_profile.json")));
            if(Field(metadataJson,"minecraft")!=game||Field(metadataJson,"version")!=id)throw new IOException("Instalador não corresponde à versão do Minecraft.");
            installData=Object(metadataJson["data"]);processorLibraries=(object[])metadataJson["libraries"];
        }
        string main=Field(profile,"mainClass");
        if(Field(profile,"id")!=id||Field(profile,"inheritsFrom")!=game||main!="cpw.mods.bootstraplauncher.BootstrapLauncher")throw new IOException("Formato de perfil Forge/NeoForge não suportado.");
        string[] generated={GeneratedArtifact(installData,"PATCHED",install),GeneratedArtifact(installData,"MC_EXTRA",install)};
        string outputReceipt="forge-generated:"+loader+":"+game+":"+version;
        string installerDigest=FileSha256(installer);
        // Verify every declared processor dependency before allowing the installer to run.
        VerifyProcessorLibraries(processorLibraries,install,allowed,token);
        if(!ReceiptMatches(root,outputReceipt,installerDigest,generated)){
            string vanilla=SafePath(install,"versions/"+game);
            Directory.CreateDirectory(vanilla);
            File.Copy(client,SafePath(vanilla,game+".jar"),true);
            File.Copy(metadata,SafePath(vanilla,game+".json"),true);
            // This is a separate installer sandbox with no personal launcher profiles.
            AtomicText(SafePath(install,"launcher_profiles.json"),"{\"profiles\":{},\"settings\":{}}");
            report("Instalando "+LoaderName(loader)+" "+version+" em pasta própria.");
            if(!Valid(installer,hash,null))throw new IOException("Integridade do instalador alterada.");
            RunOfficialInstaller(java,installer,install,report,token);
            if(!File.Exists(SafePath(install,"versions/"+id+"/"+id+".json")))throw new IOException("O instalador não produziu o perfil do cliente.");
            VerifyGenerated(installData,"PATCHED",generated[0]);VerifyGenerated(installData,"MC_EXTRA",generated[1]);
            WriteTrusted(root,outputReceipt,Utf8.GetBytes(string.Join("\n",new[]{installerDigest}.Concat(generated.Select(FileSha256)))),4096);
        }
        VerifyGenerated(installData,"PATCHED",generated[0]);VerifyGenerated(installData,"MC_EXTRA",generated[1]);
        VerifyProcessorLibraries(processorLibraries,install,allowed,token);
        var result=new LoaderProfile{Main=main,Id=id};
        var libs=(object[])profile["libraries"];
        if(libs.Length<1||libs.Length>160)throw new IOException("Bibliotecas Forge/NeoForge inválidas.");
        int done=0;
        foreach(var raw in libs){
            token.ThrowIfCancellationRequested();
            var lib=Object(raw);if(!WindowsLibrary(lib))continue;
            var spec=Object(Object(lib["downloads"])["artifact"]);
            string relative=Field(spec,"path");
            if(relative!=MavenPath(Field(lib,"name")))throw new IOException("Caminho de biblioteca não corresponde à coordenada.");
            string path=SafePath(install,"libraries/"+relative);
            Download(Field(spec,"url"),path,Field(spec,"sha1"),Convert.ToInt64(spec["size"]),allowed,128L*1024*1024,null,token);
            result.Libraries.Add(path);report(LoaderName(loader)+" · bibliotecas "+(++done)+"/"+libs.Length);
        }
        var args=Object(profile["arguments"]);
        // The profile comes from the checksum-verified official installer, not arbitrary local JSON.
        foreach(var raw in (object[])args["jvm"]){
            var flag=raw as string;if(flag==null)throw new IOException("Argumento JVM Forge/NeoForge não suportado.");
            flag=flag.Replace("\u0024{library_directory}",Path.Combine(install,"libraries")).Replace("\u0024{classpath_separator}",";").Replace("\u0024{version_name}",game);
            if(flag.Contains("\u0024{"))throw new IOException("Argumento JVM com variável desconhecida.");
            result.Jvm.Add(flag);
        }
        foreach(var raw in (object[])args["game"]){
            var value=raw as string;if(value==null||value.Contains("\u0024{"))throw new IOException("Argumento de jogo Forge/NeoForge não suportado.");
            result.Game.Add(value);
        }
        return result;
    }
}
