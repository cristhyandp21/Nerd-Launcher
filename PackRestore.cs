using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static partial class Vanilla
{
    private static readonly JavaScriptSerializer BackupSerializer=new JavaScriptSerializer{MaxJsonLength=64*1024*1024,RecursionLimit=16};
    internal static BackupIndex ReadPackBackupIndex(ZipArchive zip){
        if(zip.Entries.Count>250001||zip.Entries.Count(x=>x.FullName=="index.json")!=1)throw new IOException("Indice de backup invalido.");
        var entry=zip.GetEntry("index.json");
        if(entry.Length>64L*1024*1024)throw new IOException("Indice muito grande.");
        BackupIndex index;
        using(var reader=new StreamReader(entry.Open(),Utf8))index=BackupSerializer.Deserialize<BackupIndex>(reader.ReadToEnd());
        if(index==null||index.Format!=1||!Regex.IsMatch(index.OriginalId??"", @"\A[a-f0-9]{32}\z")||!Regex.IsMatch(index.SuccessorId??"", @"\A[a-f0-9]{32}\z")||index.OriginalId==index.SuccessorId||index.Files==null||index.Files.Count>250000)throw new IOException("Backup invalido.");
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0,stored=0;
        foreach(var item in index.Files){
            if(item==null||!Regex.IsMatch(item.Hash??"", @"\A[a-f0-9]{64}\z")||item.Size<0||item.Size>PackTotalLimit||total>4*PackTotalLimit-item.Size)throw new IOException("Arquivo de backup invalido.");
            PackPath(Path.GetTempPath(),item.Path);
            if(!paths.Add(item.Path))throw new IOException("Arquivo duplicado no backup.");
            total+=item.Size;
            if(item.Stored){stored+=item.Size;if(stored>PackTotalLimit)throw new IOException("Backup excede limite.");}
        }
        var entries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expected=new HashSet<string>(index.Files.Where(f=>f.Stored).Select(f=>"files/"+f.Path),StringComparer.Ordinal);
        foreach(var e in zip.Entries){
            if(!entries.Add(e.FullName))throw new IOException("Entrada ZIP duplicada.");
            if(e.FullName!="index.json"&&!expected.Remove(e.FullName))throw new IOException("Entrada ZIP inesperada.");
        }
        if(expected.Count!=0)throw new IOException("Backup incompleto.");
        return index;
    }
    internal static BackupIndex GetPackBackupIndex(string path){
        RejectLinkedPath(path);
        using(var stream=File.OpenRead(path))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))return ReadPackBackupIndex(zip);
    }
    // Restore into a fresh directory; never replace an existing world or profile.
    internal static string RestoreCompactPackBackup(string root,string archive,Instance original,Instance successor,string newId,Action<string> report,CancellationToken token){
        if(!Regex.IsMatch(newId??"", @"\A[a-f0-9]{32}\z")||original==null||successor==null||!Supports(original.GameVersion)||!Supports(successor.GameVersion))throw new IOException("Perfil invalido.");
        string source=SafePath(root,"instances/"+successor.GameVersion+"/"+successor.Id);
        string fallback=SafePath(root,"instances/"+original.GameVersion+"/"+original.Id);
        string target=SafePath(root,"instances/"+original.GameVersion+"/"+newId);
        if(Directory.Exists(target)||File.Exists(target))throw new IOException("Instancia de destino ja existe.");
        string stage=target+".restore-"+Guid.NewGuid().ToString("N");
        RejectLinkedPath(archive);RejectLinkedPath(stage);
        using(var gate=new FileStream(SafePath(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        using(var input=File.OpenRead(archive))using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            var index=ReadPackBackupIndex(zip);
            if(index.OriginalId!=original.Id||index.SuccessorId!=successor.Id)throw new IOException("Backup pertence a outros perfis.");
            try{
                Directory.CreateDirectory(stage);int n=0;
                foreach(var item in index.Files){
                    token.ThrowIfCancellationRequested();
                    string dest=PackPath(stage,item.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if(item.Stored){
                        var entry=zip.GetEntry("files/"+item.Path);
                        if(entry==null||entry.Length!=item.Size)throw new IOException("Entrada de backup invalida.");
                        using(var from=entry.Open())using(var to=new FileStream(dest,FileMode.CreateNew))Copy(from,to,item.Size,token);
                    }else{
                        string from=PackPath(source,item.Path);
                        if(!File.Exists(from)||new FileInfo(from).Length!=item.Size||BackupHash(from,token)!=item.Hash)from=PackPath(fallback,item.Path);
                        if(!File.Exists(from)||new FileInfo(from).Length!=item.Size)throw new IOException("Arquivo compartilhado ausente: "+item.Path);
                        File.Copy(from,dest,false);
                    }
                    if(new FileInfo(dest).Length!=item.Size||BackupHash(dest,token)!=item.Hash)throw new IOException("Integridade invalida: "+item.Path);
                    if(++n%100==0||n==index.Files.Count)report("Restaurando backup: "+n+" / "+index.Files.Count);
                }
                token.ThrowIfCancellationRequested();Directory.Move(stage,target);return target;
            }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
        }
    }
    internal static void TestPackRestore(){
        string root=Path.Combine(Path.GetTempPath(),"nl-restore-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var old=new Instance{GameVersion="1.21.1",Id=new string('a',32)};
        var next=new Instance{GameVersion="1.21.1",Id=new string('b',32)};
        string a=Path.Combine(root,"instances",old.GameVersion,old.Id),b=Path.Combine(root,"instances",next.GameVersion,next.Id);
        try{
            Directory.CreateDirectory(a);Directory.CreateDirectory(b);
            File.WriteAllText(Path.Combine(a,"same.txt"),"same");File.WriteAllText(Path.Combine(b,"same.txt"),"same");
            File.WriteAllText(Path.Combine(a,"changed.txt"),"before");File.WriteAllText(Path.Combine(b,"changed.txt"),"after");
            string archive=CreateCompactPackBackup(root,old,next,x=>{},CancellationToken.None);
            File.WriteAllText(Path.Combine(b,"same.txt"),"modified");
            string restored=RestoreCompactPackBackup(root,archive,old,next,new string('c',32),x=>{},CancellationToken.None);
            if(File.ReadAllText(Path.Combine(restored,"same.txt"))!="same"||File.ReadAllText(Path.Combine(restored,"changed.txt"))!="before")throw new IOException("Restore mismatch.");
            File.Delete(Path.Combine(a,"same.txt"));
            bool rejected=false;try{RestoreCompactPackBackup(root,archive,old,next,new string('d',32),x=>{},CancellationToken.None);}catch(IOException){rejected=true;}
            if(!rejected||Directory.Exists(Path.Combine(root,"instances","1.21.1",new string('d',32))))throw new IOException("Missing shared file accepted.");
            if(File.ReadAllText(Path.Combine(b,"same.txt"))!="modified")throw new IOException("Successor was modified.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
