using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

internal static partial class Vanilla
{
    internal static void TestRnInstall(string sweetSource,string potatoSource){
        string root=Path.Combine(Path.GetTempPath(),"nr-"+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(root);
        try{
            foreach(var server in PortalCatalog.Included().Servers){
                var pack=RnPackFor(server);if(pack==null)continue;
                string archive=RnArchive(root,pack,Console.WriteLine,CancellationToken.None);
                var source=pack.Slug=="potato2"?potatoSource:sweetSource;RejectLinkedPath(source);
                Dictionary<string,object>[] refs;
                using(var file=File.OpenRead(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    var manifest=Json(Utf8.GetBytes(ReadZipText(zip,"manifest.json")));
                    refs=CurseForgeCatalog.Array(manifest,"files").Select(Object).Where(x=>!string.Equals(CfValue(x,"required"),"False",StringComparison.OrdinalIgnoreCase)).ToArray();
                }
                var rows=CfBatch("mods/files","fileIds",refs.Select(x=>CfValue(x,"fileID")).ToArray(),CancellationToken.None);
                if(rows.Length!=refs.Length)throw new IOException("Incomplete metadata.");
                int reused=0;
                foreach(var row in rows){
                    string name=CfValue(row,"fileName"),hash=CfHash(row,1);
                    long size=Convert.ToInt64(row["fileLength"]);
                    if(string.IsNullOrEmpty(name)||name!=Path.GetFileName(name)||!System.Text.RegularExpressions.Regex.IsMatch(hash??"",@"\A[a-f0-9]{40}\z"))throw new IOException("Invalid test metadata.");
                    foreach(string folder in new[]{"mods","resourcepacks","shaderpacks"}){
                        string candidate=PackPath(source,folder+"/"+name);
                        if(!CfValid(candidate,size,hash))continue;
                        string cache=Path.Combine(root,"curseforge-cache",hash.Substring(0,2),hash);Directory.CreateDirectory(Path.GetDirectoryName(cache));
                        if(!File.Exists(cache))File.Copy(candidate,cache,false);
                        reused++;break;
                    }
                }
                Console.WriteLine("Verified local cache seed "+pack.Slug+" "+reused+"/"+rows.Length);
                var profile=InstallRnPack(root,pack,server.Name,4096,s=>{if(!s.StartsWith("Instalando pacote:"))Console.WriteLine(s);},CancellationToken.None);
                string target=Path.Combine(root,"instances",profile.GameVersion,profile.Id);
                foreach(var row in rows){
                    string name=CfValue(row,"fileName"),hash=CfHash(row,1);long size=Convert.ToInt64(row["fileLength"]);
                    if(!new[]{"mods","resourcepacks","shaderpacks"}.Any(folder=>CfValid(PackPath(target,folder+"/"+name),size,hash)))throw new IOException("Installed file missing: "+name);
                }
                if(Directory.Exists(Path.Combine(target,"config","redenerds-deviceguard","client")))throw new IOException("Private device identity extracted.");
                Console.WriteLine("PASS official installation "+server.Name+" "+rows.Length+"/"+rows.Length+" required files verified.");
            }
        }finally{Directory.Delete(root,true);}
    }
}
