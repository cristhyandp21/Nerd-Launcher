using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq; using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Vanilla
{
    private const long PackFileLimit=512L*1024*1024, PackTotalLimit=12L*1024*1024*1024;
    internal sealed class PackFile
    {
        internal string Path,Sha1,Sha512;
        internal long Size;
        internal string[] Urls;
    }
    internal sealed class PackManifest
    {
        internal string Game,Loader,Version;
        internal List<PackFile> Files=new List<PackFile>();
        internal int Optional,ServerOnly;
    }
    // Windows-safe paths, including spaces in normal Minecraft resource/config names.
    internal static string PackPath(string root,string relative)
    {
        if(string.IsNullOrEmpty(relative)||relative.Length>220||relative.IndexOf('\\')>=0)throw new InvalidDataException("Caminho de modpack inválido.");
        var parts=relative.Split('/');
        foreach(var part in parts)
            if(part.Length==0||part=="."||part==".."||part.EndsWith(".")||part.EndsWith(" ")||
                part.Any(c=>c<32||"<>:\"|?*".IndexOf(c)>=0)||
                Regex.IsMatch(part,@"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\.|\z)",RegexOptions.IgnoreCase))
                throw new InvalidDataException("Caminho de modpack inseguro: "+relative);
        if(parts[0].StartsWith("nerd-",StringComparison.OrdinalIgnoreCase)||parts[0].StartsWith(".nerd-",StringComparison.OrdinalIgnoreCase)||
            new[]{"launcher_profiles.json","launcher_accounts.json","installation.lock"}.Contains(parts[0],StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("O pacote tenta escrever metadados reservados.");
        string full=Path.GetFullPath(Path.Combine(root,Path.Combine(parts)));
        if(!full.StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Caminho fora da instância.");
        RejectLinkedPath(full); return full;
    }
    private static bool PackUrl(string value)
    {
        Uri u;
        return Uri.TryCreate(value,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&
            u.Host.Equals("cdn.modrinth.com",StringComparison.OrdinalIgnoreCase)&&u.AbsolutePath.StartsWith("/data/",StringComparison.Ordinal)&&u.Fragment.Length==0;
    }
    internal static PackManifest ReadPackManifest(byte[] bytes,PackRelease release)
    {
        var index=Json(bytes);
        if(Convert.ToInt32(index["formatVersion"])!=1||Field(index,"game")!="minecraft")throw new InvalidDataException("Formato .mrpack não suportado.");
        var deps=Object(index["dependencies"]);
        var result=new PackManifest{Game=Field(deps,"minecraft")};
        foreach(var dep in deps){
            if(dep.Key=="minecraft")continue;
            string loader=dep.Key=="fabric-loader"?"fabric":dep.Key=="quilt-loader"?"quilt":dep.Key=="forge"||dep.Key=="neoforge"?dep.Key:null;
            if(loader==null||result.Loader!=null)throw new InvalidDataException("Dependência de loader não suportada: "+dep.Key);
            result.Loader=loader;result.Version=dep.Value as string;
        }
        if(!CompatibleLoader(result.Loader,result.Game,result.Version))throw new InvalidDataException("O Minecraft/loader exigido pelo pacote ainda não é suportado.");
        if(release!=null&&(!release.Games.Contains(result.Game)||!(result.Loader==null?release.Loaders.Contains("minecraft")||release.Loaders.Length==0:release.Loaders.Contains(result.Loader))))
            throw new InvalidDataException("O manifesto não corresponde à versão anunciada pelo Modrinth.");
        var items=(object[])index["files"];
        if(items.Length>5000)throw new InvalidDataException("Quantidade de arquivos acima do limite.");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var raw in items){
            var f=Object(raw);string path=Field(f,"path");PackPath(Path.GetTempPath(),path);
            if(!seen.Add(path))throw new InvalidDataException("Arquivo duplicado no manifesto: "+path);
            object env,side;
            if(f.TryGetValue("env",out env)&&Object(env).TryGetValue("client",out side)){
                string client=side as string;
                if(client=="unsupported"){result.ServerOnly++;continue;}
                if(client=="optional"){result.Optional++;continue;}
                if(client!="required")throw new InvalidDataException("Ambiente de arquivo inválido.");
            }
            var hashes=Object(f["hashes"]);string sha1=Field(hashes,"sha1").ToLowerInvariant(),sha512=Field(hashes,"sha512").ToLowerInvariant();
            long size=Convert.ToInt64(f["fileSize"]);
            if(!Regex.IsMatch(sha1,@"\A[a-f0-9]{40}\z")||!Regex.IsMatch(sha512,@"\A[a-f0-9]{128}\z")||size<0||size>PackFileLimit||total+size>PackTotalLimit)
                throw new InvalidDataException("Hash ou tamanho inválido: "+path);
            total+=size;
            var urls=((object[])f["downloads"]).OfType<string>().Where(PackUrl).Distinct().ToArray();
            if(urls.Length==0)throw new InvalidDataException("Arquivo sem download permitido no CDN Modrinth: "+path);
            result.Files.Add(new PackFile{Path=path,Sha1=sha1,Sha512=sha512,Size=size,Urls=urls});
        }
        return result;
    }
    private static bool PackFileValid(string path,PackFile f)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=f.Size)return false;
        using(var stream=File.OpenRead(path))using(var sha=SHA512.Create()){
            if(Hex(sha.ComputeHash(stream))!=f.Sha512)return false;
            stream.Position=0;using(var one=SHA1.Create())return Hex(one.ComputeHash(stream))==f.Sha1;
        }
    }
    private static void PackFileDownload(string cache,PackFile f,CancellationToken token)
    {
        if(PackFileValid(cache,f))return;
        Directory.CreateDirectory(Path.GetDirectoryName(cache));
        Exception last=null;
        foreach(var url in f.Urls){
            for(int attempt=0;attempt<2;attempt++){
                token.ThrowIfCancellationRequested();
                string temp=Path.Combine(Path.GetDirectoryName(cache),".nerd-"+Guid.NewGuid().ToString("N")+".part");
                try{
                    using(var response=Request(url,new[]{"cdn.modrinth.com"}))
                    using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew))
                        Copy(input,output,f.Size,token);
                    if(!PackFileValid(temp,f))throw new InvalidDataException("Integridade inválida: "+f.Path);
                    token.ThrowIfCancellationRequested();Commit(temp,cache);return;
                }catch(WebException ex){last=ex;}catch(IOException ex){last=ex;}
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
        throw new IOException("Não foi possível verificar o arquivo "+f.Path,last);
    }
    private static bool PackPrivateOverride(string relative){string normalized=(relative??"").Replace((char)92,(char)47).TrimEnd((char)47);return normalized.Equals("config/redenerds-deviceguard/client",StringComparison.OrdinalIgnoreCase)||normalized.StartsWith("config/redenerds-deviceguard/client/",StringComparison.OrdinalIgnoreCase)||normalized.EndsWith("/installation-private.pk8",StringComparison.OrdinalIgnoreCase)||normalized.EndsWith("/installation-public.der",StringComparison.OrdinalIgnoreCase);}
    private static int ExtractPackOverrides(ZipArchive zip,string stage,CancellationToken token)
    {
        long total=0;int count=0,replaced=0;
        foreach(var prefix in new[]{"overrides/","client-overrides/"}){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in zip.Entries.Where(e=>e.FullName.StartsWith(prefix,StringComparison.Ordinal))){
                token.ThrowIfCancellationRequested();
                string relative=entry.FullName.Substring(prefix.Length);
                if(relative.Length==0)continue; if(PackPrivateOverride(relative))continue;
                // ZIP directory entries have no file data; validate their names as well.
                string path=PackPath(stage,relative.TrimEnd('/'));
                if(relative.EndsWith("/")){if(entry.Length!=0)throw new InvalidDataException("Diretório ZIP inválido.");continue;}
                if(!seen.Add(relative)||++count>10000||entry.Length>PackFileLimit||total+entry.Length>PackTotalLimit)
                    throw new InvalidDataException("Overrides excedem limites ou contêm duplicatas.");
                total+=entry.Length;
                // Only the staged instance is changed; verified cache files are never overwritten.
                if(File.Exists(path))replaced++;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var source=entry.Open())using(var dest=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None)){
                    Copy(source,dest,entry.Length,token);
                    if(dest.Length!=entry.Length)throw new InvalidDataException("Override incompleto.");
                }
            }
        }
        return replaced;
    }
    internal static Instance InstallPackFiles(string root,string archive,Pack pack,PackRelease release,string id,int memory,Action<string> report,CancellationToken token)
    {
        if(!Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z")||!Preferences.MemoryValid(memory))throw new InvalidDataException("Perfil inválido.");
        using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            if(zip.Entries.Count>15000||zip.Entries.Count(e=>e.FullName=="modrinth.index.json")!=1)throw new InvalidDataException("Índice .mrpack ausente ou duplicado.");
            var manifest=ReadPackManifest(Utf8.GetBytes(ReadZipText(zip,"modrinth.index.json")),release);
            string parent=Path.Combine(root,"instances",manifest.Game),target=Path.Combine(parent,id);
            Directory.CreateDirectory(parent);
            if(Directory.Exists(target)||File.Exists(target))throw new IOException("A instância já existe; não será sobrescrita.");
            string stage=Path.Combine(parent,".nerd-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try{
                report("Instalando arquivos do modpack · 0%");
                int done=0,lastPercent=-1;var progressGate=new object();
                var groups=manifest.Files.GroupBy(f=>f.Sha512).ToArray();
                Parallel.ForEach(groups,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=token},group=>{
                    var first=group.First();
                    string cache=Path.Combine(root,"pack-cache",first.Sha512.Substring(0,2),first.Sha512);
                    PackFileDownload(cache,first,token);
                    foreach(var f in group){
                        token.ThrowIfCancellationRequested();
                        if(f.Size!=first.Size||f.Sha1!=first.Sha1)throw new InvalidDataException("Hashes conflitantes.");
                        string path=PackPath(stage,f.Path);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));File.Copy(cache,path,false);
                        lock(progressGate){int n=++done;
                        int percent=n*100/Math.Max(1,manifest.Files.Count);if(percent!=lastPercent){lastPercent=percent;report("Instalando arquivos do modpack · "+percent+"%");}}
                    }
                });
                // Reject conflicts with the remote file manifest before applying overlays.
                var downloaded=new HashSet<string>(manifest.Files.Select(f=>f.Path),StringComparer.OrdinalIgnoreCase);
                foreach(var entry in zip.Entries){
                    string prefix=entry.FullName.StartsWith("overrides/",StringComparison.Ordinal)?"overrides/":entry.FullName.StartsWith("client-overrides/",StringComparison.Ordinal)?"client-overrides/":null;
                    if(prefix!=null&&downloaded.Contains(entry.FullName.Substring(prefix.Length)))throw new InvalidDataException("Override conflita com arquivo verificado.");
                }
                report("Aplicando configurações e recursos do cliente.");
                ExtractPackOverrides(zip,stage,token);
                token.ThrowIfCancellationRequested();
                Directory.Move(stage,target);
                string title=pack.Title??"Modpack";
                if(title.Length>48)title=title.Substring(0,48);
                return new Instance{Id=id,Name=title,GameVersion=manifest.Game,Loader=manifest.Loader,LoaderVersion=manifest.Version,Memory=memory,PackProjectId=pack.Id,PackReleaseId=release.Id,PackVersion=release.Number};
            }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
        }
    }
    internal static void TestPackInstall()
    {
        string root=Path.Combine(Path.GetTempPath(),"nl-pack-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(root);
        try{
            var invalid=new[]{"../outside","mods/../../x","C:/x","mods\\x","mods/a:stream","mods/CON.jar","nerd-installed.txt","mods/a. "};
            foreach(var p in invalid){bool rejected=false;try{PackPath(root,p);}catch(InvalidDataException){rejected=true;}if(!rejected)throw new IOException("Caminho inseguro aceito.");}
            var bytes=Utf8.GetBytes("test mod content");
            string sha1,sha512;using(var s=SHA1.Create())sha1=Hex(s.ComputeHash(bytes));using(var s=SHA512.Create())sha512=Hex(s.ComputeHash(bytes));
            string cache=Path.Combine(root,"pack-cache",sha512.Substring(0,2),sha512);Directory.CreateDirectory(Path.GetDirectoryName(cache));File.WriteAllBytes(cache,bytes);
            string index="{\"formatVersion\":1,\"game\":\"minecraft\",\"dependencies\":{\"minecraft\":\"1.21.1\",\"fabric-loader\":\"0.16.10\"},\"files\":[{\"path\":\"mods/test mod.jar\",\"fileSize\":"+bytes.Length+",\"hashes\":{\"sha1\":\""+sha1+"\",\"sha512\":\""+sha512+"\"},\"downloads\":[\"https://cdn.modrinth.com/data/test/file.jar\"]},{\"path\":\"mods/server.jar\",\"env\":{\"client\":\"unsupported\"}},{\"path\":\"mods/optional.jar\",\"env\":{\"client\":\"optional\"}}]}";
            string archive=Path.Combine(root,"test.mrpack");
            using(var stream=File.Create(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
                foreach(var item in new[]{new KeyValuePair<string,string>("modrinth.index.json",index),new KeyValuePair<string,string>("overrides/config/test.txt","common"),new KeyValuePair<string,string>("client-overrides/config/test.txt","client"),new KeyValuePair<string,string>("server-overrides/config/server.txt","server")}){
                    using(var writer=new StreamWriter(zip.CreateEntry(item.Key).Open(),Utf8))writer.Write(item.Value);
                }
            }
            var release=new PackRelease{Id="abcdefgh",Number="1.0",Games=new[]{"1.21.1"},Loaders=new[]{"fabric"}};
            var profile=InstallPackFiles(root,archive,new Pack{Id="12345678",Title="Test pack"},release,new string('a',32),4096,s=>{},CancellationToken.None);
            string game=Path.Combine(root,"instances",profile.GameVersion,profile.Id);
            if(profile.LoaderVersion!="0.16.10"||File.ReadAllText(Path.Combine(game,"config","test.txt"))!="client"||
                !File.ReadAllBytes(Path.Combine(game,"mods","test mod.jar")).SequenceEqual(bytes)||File.Exists(Path.Combine(game,"mods","server.jar"))||
                File.Exists(Path.Combine(game,"mods","optional.jar"))||File.Exists(Path.Combine(game,"config","server.txt")))throw new IOException("Instalação de fixture inválida.");
            var repaired=Path.Combine(game,"mods","test mod.jar");
            File.WriteAllText(repaired,"corrupted");
            File.WriteAllText(Path.Combine(game,"config","test.txt"),"user config");
            if(RepairPackFiles(root,profile,archive,release,s=>{},CancellationToken.None)!=1||!File.ReadAllBytes(repaired).SequenceEqual(bytes)||File.ReadAllText(Path.Combine(game,"config","test.txt"))!="user config"||Directory.GetDirectories(game,"nerd-mod-backup-*").Length!=1)throw new IOException("Reparo de modpack inválido.");
            File.Move(repaired,repaired+".disabled");
            if(RepairPackFiles(root,profile,archive,release,s=>{},CancellationToken.None)!=0||File.Exists(repaired))throw new IOException("Reparo não preservou mod desativado.");
            bool existing=false;try{InstallPackFiles(root,archive,new Pack{Title="test"},release,profile.Id,4096,s=>{},CancellationToken.None);}catch(IOException){existing=true;}if(!existing)throw new IOException("Instância existente foi sobrescrita.");
        }finally{Directory.Delete(root,true);}
    }
}
