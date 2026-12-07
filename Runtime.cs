using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Vanilla
{
    private const string RuntimeCatalog = "https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";
    private static readonly string[] RuntimeHosts = { "piston-meta.mojang.com", "piston-data.mojang.com", "launcher.mojang.com", "launchermeta.mojang.com" };

    private sealed class RuntimeEntry
    {
        internal string Path, Type, Hash, Url, Source;
        internal long Size;
    }

    private static bool ManagedJavaPath(string root,string java)
    {
        if(string.IsNullOrWhiteSpace(java))return false;
        return Path.GetFullPath(java).StartsWith(Path.GetFullPath(Path.Combine(root,"runtime")).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string,RuntimeEntry> RuntimeEntries(string folder,Dictionary<string,object> files)
    {
        if(files.Count==0||files.Count>15000)throw new InvalidDataException("Manifesto de runtime inválido.");
        var entries=new Dictionary<string,RuntimeEntry>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(var file in files){
            var spec=Object(file.Value);
            var entry=new RuntimeEntry{Path=SafePath(folder,file.Key),Type=Field(spec,"type")};
            if(entries.ContainsKey(entry.Path))throw new InvalidDataException("Entrada duplicada no runtime.");
            if(entry.Type=="file"){
                var raw=Object(Object(spec["downloads"])["raw"]);
                entry.Size=Convert.ToInt64(raw["size"],CultureInfo.InvariantCulture);
                entry.Hash=Field(raw,"sha1");entry.Url=Field(raw,"url");
                if(entry.Size<0||entry.Size>256L*1024*1024||!Regex.IsMatch(entry.Hash,@"\A[0-9a-f]{40}\z"))throw new InvalidDataException("Arquivo de runtime inválido.");
                total+=entry.Size;if(total>1200L*1024*1024)throw new InvalidDataException("Runtime excede o limite de tamanho.");
            }else if(entry.Type=="link"){
                string relative=Field(spec,"target");
                if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.Contains(":")||relative.Contains("\\"))throw new InvalidDataException("Link de runtime inválido.");
                entry.Source=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(entry.Path),relative));
                if(!entry.Source.StartsWith(Path.GetFullPath(folder).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Link fora do runtime.");
            }else if(entry.Type!="directory")throw new InvalidDataException("Entrada de runtime desconhecida.");
            entries.Add(entry.Path,entry);
        }
        foreach(var entry in entries.Values){
            string parent=Path.GetDirectoryName(entry.Path);
            while(!string.Equals(parent,Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase)){
                RuntimeEntry ancestor;
                if(entries.TryGetValue(parent,out ancestor)&&ancestor.Type!="directory")throw new InvalidDataException("Conflito de caminho no runtime.");
                parent=Path.GetDirectoryName(parent);
            }
            if(entry.Type=="link"){
                RuntimeEntry source;
                if(!entries.TryGetValue(entry.Source,out source)||source.Type!="file")throw new InvalidDataException("Link não referencia arquivo oficial direto.");
                entry.Hash=source.Hash;entry.Size=source.Size;
            }
        }
        RuntimeEntry executable;
        if(!entries.TryGetValue(SafePath(folder,"bin/java.exe"),out executable)||executable.Type!="file")throw new InvalidDataException("Java ausente no manifesto oficial.");
        return entries;
    }

    private static void CheckRuntimeTree(string folder,Dictionary<string,RuntimeEntry> entries)
    {
        RejectLinkedPath(folder);
        var expected=new HashSet<string>(entries.Keys,StringComparer.OrdinalIgnoreCase);
        foreach(var entry in entries.Values){
            string parent=Path.GetDirectoryName(entry.Path);
            while(!string.Equals(parent,Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase)){
                expected.Add(parent);parent=Path.GetDirectoryName(parent);
            }
        }
        var pending=new Stack<string>();pending.Push(folder);
        int count=0;
        while(pending.Count>0){
            foreach(var path in Directory.EnumerateFileSystemEntries(pending.Pop())){
                if(++count>30000)throw new InvalidDataException("Runtime contém entradas demais.");
                var attributes=File.GetAttributes(path);
                if((attributes&FileAttributes.ReparsePoint)!=0||!expected.Contains(path))
                    throw new InvalidDataException("Runtime contém arquivo ou vínculo não previsto. Verifique a instalação antes de continuar.");
                RuntimeEntry entry;bool directory=(attributes&FileAttributes.Directory)!=0;
                if(entries.TryGetValue(path,out entry)&&directory!=(entry.Type=="directory"))
                    throw new InvalidDataException("Tipo de entrada do runtime divergente.");
                if(directory)pending.Push(path);
            }
        }
    }
    private static void VerifyRuntime(string folder,Dictionary<string,RuntimeEntry> entries,CancellationToken token)
    {
        CheckRuntimeTree(folder,entries);
        foreach(var entry in entries.Values){
            token.ThrowIfCancellationRequested();RejectLinkedPath(entry.Path);
            if(entry.Type=="directory"){
                if(!Directory.Exists(entry.Path))throw new InvalidDataException("Diretório oficial ausente.");
            }else if(!Valid(entry.Path,entry.Hash,entry.Size))throw new InvalidDataException("Integridade do runtime não confere: "+Path.GetFileName(entry.Path));
        }
    }

    private static string ManagedJava(string root,string component,int major,Action<string> report,CancellationToken token)
    {
        if(!Regex.IsMatch(component,@"\A[a-z0-9-]{1,48}\z")||major<8||major>99)throw new InvalidDataException("Ambiente Java desconhecido.");
        var dir=SafePath(root,"runtime/"+component);
        Directory.CreateDirectory(dir);
        token.ThrowIfCancellationRequested();
        // A protected official catalog anchors the manifest; legacy local receipts do not authorize code execution.
        report("Verificando manifesto oficial do Java "+major+" x64.");
        var catalog=Object(Json(TrustedFetch(root,"java-runtime:"+component,RuntimeCatalog,RuntimeHosts,4*1024*1024,token))["windows-x64"]);
        object items;
        if(!catalog.TryGetValue(component,out items)||((object[])items).Length==0)throw new IOException("Runtime Java não disponível no catálogo oficial.");
        var manifest=Object(Object(((object[])items)[0])["manifest"]);
        string hash=Field(manifest,"sha1");
        if(!Regex.IsMatch(hash,@"\A[0-9a-f]{40}\z"))throw new InvalidDataException("Identificador de runtime inválido.");
        string json=SafePath(dir,hash+".json");
        Download(Field(manifest,"url"),json,hash,Convert.ToInt64(manifest["size"],CultureInfo.InvariantCulture),RuntimeHosts,8*1024*1024,null,token);
        byte[] verified=ReadVerifiedMetadata(json,hash,8*1024*1024,token);
        var files=Object(Json(verified)["files"]);
        var destination=SafePath(dir,hash);
        var staging=Directory.Exists(destination)?destination:SafePath(dir,hash+".partial");
        var entries=RuntimeEntries(staging,files);
        Directory.CreateDirectory(staging);
        CheckRuntimeTree(staging,entries);
        foreach(var entry in entries.Values.Where(x=>x.Type=="directory"))Directory.CreateDirectory(entry.Path);
        int finished=0;
        var jobs=entries.Values.Where(x=>x.Type=="file").ToArray();
        Parallel.ForEach(jobs,new ParallelOptions{MaxDegreeOfParallelism=5,CancellationToken=token},entry=>{
            Download(entry.Url,entry.Path,entry.Hash,entry.Size,RuntimeHosts,256L*1024*1024,null,token);
            int count=Interlocked.Increment(ref finished);
            if(count%80==0||count==jobs.Length)report("Java "+major+" · "+count+"/"+jobs.Length+" arquivos verificados.");
        });
        foreach(var entry in entries.Values.Where(x=>x.Type=="link")){
            token.ThrowIfCancellationRequested();
            RejectLinkedPath(entry.Source);RejectLinkedPath(entry.Path);
            if(!Valid(entry.Source,entry.Hash,entry.Size))throw new InvalidDataException("Origem de link inválida.");
            if(!Valid(entry.Path,entry.Hash,entry.Size)){
                Directory.CreateDirectory(Path.GetDirectoryName(entry.Path));
                File.Copy(entry.Source,entry.Path,true);
            }
        }
        VerifyRuntime(staging,entries,token);
        int detected=JavaMajor(SafePath(staging,"bin/java.exe"));if(detected!=major)throw new IOException("Java oficial: esperado Java "+major+" x64; "+(detected==0?"arquitetura ou metadados não reconhecidos.":"detectado Java "+detected+"."));
        if(staging!=destination)Directory.Move(staging,destination);
        return SafePath(destination,"bin/java.exe");
    }

    internal static void TestRuntimeIntegrity()
    {
        string folder=Path.Combine(Path.GetTempPath(),"nerd-runtime-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder,"bin"));
        try{
            string file=Path.Combine(folder,"bin","java.exe");
            byte[] fixture=System.Text.Encoding.UTF8.GetBytes("not an executable; integrity fixture");
            File.WriteAllBytes(file,fixture);
            string hash;using(var sha=System.Security.Cryptography.SHA1.Create())hash=Hex(sha.ComputeHash(fixture));
            var raw=new Dictionary<string,object>{{"sha1",hash},{"size",fixture.Length},{"url","https://piston-data.mojang.com/fixture"}};
            var files=new Dictionary<string,object>{{"bin",new Dictionary<string,object>{{"type","directory"}}},{"bin/java.exe",new Dictionary<string,object>{{"type","file"},{"downloads",new Dictionary<string,object>{{"raw",raw}}}}}};
            var entries=RuntimeEntries(folder,files);
            VerifyRuntime(folder,entries,CancellationToken.None);
            File.WriteAllText(file,"changed");
            ExpectInvalidRuntime(()=>VerifyRuntime(folder,entries,CancellationToken.None));
            File.WriteAllBytes(file,fixture);
            string extra=Path.Combine(folder,"bin","unexpected.dll");File.WriteAllText(extra,"fixture");
            ExpectInvalidRuntime(()=>VerifyRuntime(folder,entries,CancellationToken.None));
            File.Delete(extra);VerifyRuntime(folder,entries,CancellationToken.None);
            files.Add("bin/link",new Dictionary<string,object>{{"type","link"},{"target","../../outside"}});
            ExpectInvalidRuntime(()=>RuntimeEntries(folder,files));
            files.Remove("bin/link");
            if(!ManagedJavaPath(folder,Path.Combine(folder,"runtime","bin","java.exe"))||ManagedJavaPath(folder,file))throw new IOException("Identificação de runtime incorreta.");
        }finally{Directory.Delete(folder,true);}
    }
    private static void ExpectInvalidRuntime(Action action){
        bool rejected=false;try{action();}catch(InvalidDataException){rejected=true;}
        if(!rejected)throw new IOException("A verificação de segurança aceitou uma entrada inválida.");
    }
}
