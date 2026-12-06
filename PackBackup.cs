using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal static partial class Vanilla
{
    // Compact differential backup: only files absent or changed in the successor.
    // The source is never deleted by this operation.
    internal sealed class BackupEntry {
        public string Path {get;set;}
        public string Hash {get;set;}
        public long Size {get;set;}
        public bool Stored {get;set;}
    }
    internal sealed class BackupIndex {
        public int Format {get;set;}
        public string OriginalId {get;set;}
        public string SuccessorId {get;set;}
        public List<BackupEntry> Files {get;set;}
    }
    private static string BackupHash(string path,CancellationToken token){
        RejectLinkedPath(path);
        using(var stream=File.OpenRead(path))using(var sha=SHA256.Create()){
            byte[] buffer=new byte[65536];int n;
            while((n=stream.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();sha.TransformBlock(buffer,0,n,buffer,0);}
            sha.TransformFinalBlock(new byte[0],0,0);return Hex(sha.Hash);
        }
    }
    private static IEnumerable<string> BackupFiles(string root,CancellationToken token){
        var stack=new Stack<string>();stack.Push(root);
        while(stack.Count>0){
            token.ThrowIfCancellationRequested();var dir=stack.Pop();RejectLinkedPath(dir);
            foreach(var path in Directory.EnumerateFileSystemEntries(dir)){
                token.ThrowIfCancellationRequested();RejectLinkedPath(path);
                if(Directory.Exists(path))stack.Push(path);else yield return path;
            }
        }
    }
    internal static string CreateCompactPackBackup(string root,Instance original,Instance successor,Action<string> report,CancellationToken token){
        string source=SafePath(root,"instances/"+original.GameVersion+"/"+original.Id);
        string target=SafePath(root,"instances/"+successor.GameVersion+"/"+successor.Id);
        if(source.Equals(target,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(source)||!Directory.Exists(target))throw new IOException("Instancias de backup invalidas.");
        string folder=SafePath(root,"pack-backups/"+original.Id);Directory.CreateDirectory(folder);
        string output=SafePath(folder,DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N")+".zip");
        string temporary=output+".part";
        var index=new BackupIndex{Format=1,OriginalId=original.Id,SuccessorId=successor.Id,Files=new List<BackupEntry>()};
        long bytes=0;
        try{
            using(var stream=new FileStream(temporary,FileMode.CreateNew))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
                foreach(var file in BackupFiles(source,token)){
                    if(index.Files.Count>=250000)throw new IOException("Muitos arquivos no backup.");
                    string relative=file.Substring(source.Length+1).Replace('\\','/');
                    // Launcher metadata and previous backups remain in the untouched original.
                    string top=relative.Split('/')[0];
                    if(top.StartsWith("nerd-",StringComparison.OrdinalIgnoreCase)||top.StartsWith(".nerd-",StringComparison.OrdinalIgnoreCase)||new[]{"logs","crash-reports","natives"}.Contains(top,StringComparer.OrdinalIgnoreCase))continue;
                    string other=PackPath(target,relative);
                    var info=new FileInfo(file);var hash=BackupHash(file,token);
                    bool same=File.Exists(other)&&new FileInfo(other).Length==info.Length&&BackupHash(other,token)==hash;
                    var item=new BackupEntry{Path=relative,Size=info.Length,Hash=hash,Stored=!same};
                    if(!same){
                        if(info.Length>PackTotalLimit||bytes>PackTotalLimit-info.Length)throw new IOException("Backup excede limite de 12 GiB.");
                        bytes+=info.Length;
                        string ext=Path.GetExtension(file);
                        bool packed=new[]{".jar",".zip",".gz",".png",".jpg",".mrpack"}.Contains(ext,StringComparer.OrdinalIgnoreCase);
                        using(var input=File.OpenRead(file))using(var dest=zip.CreateEntry("files/"+relative,packed?CompressionLevel.NoCompression:CompressionLevel.Fastest).Open()){
                            byte[] buffer=new byte[65536];int n;long copied=0;
                            while((n=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();copied+=n;if(copied>item.Size)throw new IOException("Arquivo mudou durante backup.");dest.Write(buffer,0,n);}
                            if(copied!=item.Size)throw new IOException("Arquivo mudou durante backup.");
                        }
                    }
                    index.Files.Add(item);
                    if(index.Files.Count%100==0)report("Backup diferencial: "+index.Files.Count+" arquivos verificados.");
                }
                var serializer=new JavaScriptSerializer{MaxJsonLength=64*1024*1024,RecursionLimit=16};
                using(var writer=new StreamWriter(zip.CreateEntry("index.json",CompressionLevel.Fastest).Open(),Utf8))writer.Write(serializer.Serialize(index));
            }
            using(var stream=File.OpenRead(temporary))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                foreach(var item in index.Files.Where(f=>f.Stored)){
                    token.ThrowIfCancellationRequested();var entry=zip.GetEntry("files/"+item.Path);
                    if(entry==null||entry.Length!=item.Size)throw new IOException("Backup incompleto.");
                    using(var input=entry.Open())using(var sha=SHA256.Create()){
                        byte[] buffer=new byte[65536];int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();sha.TransformBlock(buffer,0,n,buffer,0);}
                        sha.TransformFinalBlock(new byte[0],0,0);
                        if(Hex(sha.Hash)!=item.Hash)throw new IOException("Hash de backup invalido.");
                    }
                }
            }
            token.ThrowIfCancellationRequested();File.Move(temporary,output);return output;
        }finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    internal static void TestCompactPackBackup(){
        string root=Path.Combine(Path.GetTempPath(),"nl-backup-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var old=new Instance{GameVersion="1.21.1",Id=new string('a',32)};
        var next=new Instance{GameVersion="1.21.1",Id=new string('b',32)};
        string a=Path.Combine(root,"instances",old.GameVersion,old.Id),b=Path.Combine(root,"instances",next.GameVersion,next.Id);
        try{
            Directory.CreateDirectory(a);Directory.CreateDirectory(b);
            File.WriteAllText(Path.Combine(a,"same.txt"),new string('x',100000));File.Copy(Path.Combine(a,"same.txt"),Path.Combine(b,"same.txt"));
            File.WriteAllText(Path.Combine(a,"changed.txt"),new string('z',100000));File.WriteAllText(Path.Combine(b,"changed.txt"),"new");
            string zip=CreateCompactPackBackup(root,old,next,x=>{},CancellationToken.None);
            using(var stream=File.OpenRead(zip))using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)){
                if(archive.GetEntry("files/same.txt")!=null||archive.GetEntry("files/changed.txt")==null||archive.GetEntry("index.json")==null)throw new IOException("Backup diferencial invalido.");
            }
            if(new FileInfo(zip).Length>=100000||!File.Exists(Path.Combine(a,"same.txt")))throw new IOException("Backup nao compacto.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
