using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Vanilla
{
    // Known byte-for-byte Vanilla manifests. File hashes in these manifests cover the game, libraries and resources.
    private static readonly Dictionary<string, string> OfflineMetadata = new Dictionary<string, string> {
        { "1.12.2", "832d95b9f40699d4961394dcf6cf549e65f15dc5" },
        { "1.13.2", "fa3ddc22146c46bfeb0e9d322c6f83b937e25005" },
        { "1.16.5", "fba9f7833e858a1257d810d21a3a9e3c967f9077" },
        { "1.20.1", "3ecf2cab995685d345a257326ba72192b7911250" },
        { "1.21.1", "ff28881989ffb510d0a02b605b0aeff6aebc314b" },
        { "1.21.11", "c31ecfe312733cd148b29153a67639c60c640b0f" },
        { "26.1", "b8f6498ca1d64b8bdec8f9fa2c639b910121e574" },
        { "26.2", "d367f3dfbc0b3e14688df2311359deb609b234e3" }
    };

    private static string[] LocalInstalls()
    {
        return new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "curseforge", "minecraft", "Install")
        }.Where(Directory.Exists).ToArray();
    }

    private static void Commit(string temp, string path)
    {
        if (!File.Exists(path))
        {
            try { File.Move(temp, path); return; }
            catch (IOException) { if (!File.Exists(path)) throw; }
        }
        File.Replace(temp, path, null);
    }

    private static void AtomicText(string path, string value)
    {
        RejectLinkedPath(path); var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try { File.WriteAllText(temp, value, Utf8); Commit(temp, path); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static Dictionary<string, object> ReadMetadata(string root, string version, string[] existing, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var path=SafePath(root,version+".json");
        var candidates=existing.Select(dir=>SafePath(dir,"versions/"+version+"/"+version+".json")).ToArray();
        string hash,url;
        // Only an immutable built-in hash or an official catalog sealed for this Windows user authorizes a manifest.
        // The display cache and old local .sha1 receipts are never trust roots.
        if(OfflineMetadata.TryGetValue(version,out hash)&&(Valid(path,hash,null)||candidates.Any(candidate=>Valid(candidate,hash,null)))){
            url="https://piston-meta.mojang.com/v1/packages/"+hash+"/"+version+".json";
        }else{
            var bytes=TrustedFetch(root,"vanilla-version:"+version,Manifest,MojangMeta,8*1024*1024,token);
            var record=ReleaseRecord(bytes,version);
            if(record==null)throw new IOException("Versão ausente no catálogo oficial da Mojang.");
            hash=Field(record,"sha1");url=Field(record,"url");
            AtomicText(SafePath(root,"release-catalog.json"),Utf8.GetString(bytes));
        }
        Download(url,path,hash,null,MojangMeta,2*1024*1024,candidates,token);
        byte[] verified=ReadVerifiedMetadata(path,hash,2*1024*1024,token);
        var details=Json(verified);
        if(Field(details,"id")!=version||Field(details,"type")!="release"||Field(details,"mainClass")!="net.minecraft.client.main.Main")
            throw new InvalidDataException("O manifesto não corresponde ao Minecraft Vanilla "+version+".");
        return details;
    }

    private static byte[] ReadVerifiedMetadata(string path,string hash,int limit,CancellationToken token)
    {
        RejectLinkedPath(path);byte[] bytes;
        using(var stream=File.OpenRead(path)){
            if(stream.Length>limit)throw new InvalidDataException("Manifesto muito grande.");
            using(var memory=new MemoryStream()){Copy(stream,memory,limit,token);bytes=memory.ToArray();}
        }
        using(var sha=System.Security.Cryptography.SHA1.Create())
            if(Hex(sha.ComputeHash(bytes))!=hash)throw new InvalidDataException("Manifesto alterado após verificação.");
        return bytes;
    }

    private static Dictionary<string, object> ReleaseRecord(byte[] bytes, string version)
    {
        return ((object[])Json(bytes)["versions"]).Select(Object)
            .FirstOrDefault(item => Field(item, "id") == version && Field(item, "type") == "release");
    }

    private static List<string> PrepareLibraries(Dictionary<string, object> details, string root, string natives, string[] existing, CancellationToken token)
    {
        var files = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
        var classpath = new List<string>();
        var archives = new List<string>();
        foreach (var item in (object[])details["libraries"])
        {
            var library = Object(item);
            if (!WindowsLibrary(library)) continue;
            string coordinate = Field(library, "name");
            if (coordinate.EndsWith(":natives-windows-arm64", StringComparison.Ordinal) ||
                coordinate.EndsWith(":natives-windows-x86", StringComparison.Ordinal)) continue;
            var downloads = Object(library["downloads"]);
            object raw;
            if (downloads.TryGetValue("artifact", out raw))
            {
                var artifact = Object(raw);
                var relative = "libraries/" + Field(artifact, "path");
                files[relative] = artifact;
                var path = SafePath(root, relative);
                if (!classpath.Contains(path)) classpath.Add(path);
            }
            if (!library.TryGetValue("natives", out raw)) continue;
            object classifier;
            if (!Object(raw).TryGetValue("windows", out classifier)) continue;
            var key = ((string)classifier).Replace("$" + "{arch}", "64");
            var zip = Object(Object(downloads["classifiers"])[key]);
            var zipRelative = "libraries/" + Field(zip, "path");
            files[zipRelative] = zip;
            archives.Add(SafePath(root, zipRelative));
        }
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = token }, item =>
            Artifact(item.Value, SafePath(root, item.Key), existing, item.Key, token));
        foreach (var archive in archives.Distinct()) ExtractNatives(archive, natives, token);
        return classpath;
    }

    private static void ExtractNatives(string archive, string destination, CancellationToken token)
    {
        using (var stream = File.OpenRead(archive))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (!entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                total += entry.Length;
                if (entry.Length > 64 * 1024 * 1024L || total > 256 * 1024 * 1024L) throw new IOException("Pacote de bibliotecas nativas inválido.");
                string path = SafePath(destination, entry.Name);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    using (var source = entry.Open())
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        Copy(source, file, entry.Length, token);
                    Commit(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }
}
