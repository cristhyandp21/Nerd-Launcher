using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal static partial class Vanilla
{
    // A local Windows-user trust boundary, not protection against code running as that user.
    private static byte[] CacheBinding(string root,string purpose){
        return Utf8.GetBytes("RNTeam.NerdLauncher.TrustedCache.v1\n"+Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant()+"\n"+purpose);
    }
    private static string CachePath(string root,string purpose){
        string name;using(var sha=SHA256.Create())name=Hex(sha.ComputeHash(Utf8.GetBytes(purpose)));
        return SafePath(root,"trusted-cache/"+name+".dat");
    }
    private static byte[] ReadTrusted(string root,string purpose,int maximum){
        string path=CachePath(root,purpose);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>maximum+65536L)throw new InvalidDataException("Cache protegido excede o limite.");
        byte[] bytes;
        try{bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),CacheBinding(root,purpose),DataProtectionScope.CurrentUser);}
        catch(CryptographicException ex){throw new InvalidDataException("Cache protegido adulterado. Refaça a instalação por uma fonte oficial.",ex);}
        if(bytes.Length==0||bytes.Length>maximum)throw new InvalidDataException("Cache protegido inválido.");
        return bytes;
    }
    private static void WriteTrusted(string root,string purpose,byte[] bytes,int maximum){
        if(bytes==null||bytes.Length==0||bytes.Length>maximum)throw new InvalidDataException("Metadados fora dos limites.");
        string path=CachePath(root,purpose);Directory.CreateDirectory(Path.GetDirectoryName(path));
        byte[] protectedBytes=ProtectedData.Protect(bytes,CacheBinding(root,purpose),DataProtectionScope.CurrentUser);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(protectedBytes,0,protectedBytes.Length);stream.Flush(true);}
            RejectLinkedPath(path);Commit(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    // Cache only exact request identities obtained through the existing HTTPS allowlist.
    // Never import a legacy JSON or checksum receipt into this protected cache.
    private static byte[] TrustedFetch(string root,string scope,string url,string[] hosts,int maximum,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var key="https:"+scope+"\n"+url;
        var cached=ReadTrusted(root,key,maximum);
        if(cached!=null)return cached;
        var bytes=Fetch(url,hosts,maximum);token.ThrowIfCancellationRequested();
        WriteTrusted(root,key,bytes,maximum);return bytes;
    }
    internal static bool ResetTrustedCache(string root){
        string path=SafePath(root,"trusted-cache");
        if(!Directory.Exists(path))return false;
        using(var gate=new FileStream(SafePath(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            RejectLinkedPath(path);
            Directory.Move(path,SafePath(root,"trusted-cache-backup-"+Guid.NewGuid().ToString("N")));
        }
        return true;
    }
    internal static void TestTrustedCache(){
        string root=Path.Combine(Path.GetTempPath(),"nl-cache-test-"+Guid.NewGuid().ToString("N"));
        try{
            const string key="https:fixture\nhttps://piston-meta.mojang.com/fixture";
            byte[] data=Utf8.GetBytes("fixture");
            WriteTrusted(root,key,data,1024);
            if(!ReadTrusted(root,key,1024).SequenceEqual(data))throw new IOException("Cache protegido não recuperado.");
            if(!TrustedFetch(root,"fixture","https://piston-meta.mojang.com/fixture",new[]{"piston-meta.mojang.com"},1024,CancellationToken.None).SequenceEqual(data))throw new IOException("Cache offline não reutilizado.");
            string source=CachePath(root,key),other=CachePath(root,"other");
            File.Copy(source,other);
            ExpectInvalidRuntime(()=>ReadTrusted(root,"other",1024));
            var corrupt=File.ReadAllBytes(source);corrupt[corrupt.Length/2]^=1;File.WriteAllBytes(source,corrupt);
            ExpectInvalidRuntime(()=>ReadTrusted(root,key,1024));
            if(ReadTrusted(root,"absent",1024)!=null)throw new IOException("Cache ausente incorreto.");if(!ResetTrustedCache(root)||ReadTrusted(root,key,1024)!=null)throw new IOException("Revalidação de cache inválida.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
