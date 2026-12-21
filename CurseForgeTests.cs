using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

internal static partial class Vanilla
{
    internal static void TestCfPackOverrides()
    {
        string root=Path.Combine(Path.GetTempPath(),"nerd-cf-overrides-"+Guid.NewGuid().ToString("N"));
        string stage=Path.Combine(root,"stage"),cache=Path.Combine(root,"cache.jar");
        Directory.CreateDirectory(Path.Combine(stage,"mods"));
        try{
            var original=Utf8.GetBytes("verified manifest file");
            File.WriteAllBytes(cache,original);
            File.Copy(cache,Path.Combine(stage,"mods","fixture.jar"));
            string archive=Path.Combine(root,"pack.zip");
            using(var stream=File.Create(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
                using(var writer=new StreamWriter(zip.CreateEntry("overrides/mods/FIXTURE.jar").Open(),Utf8))writer.Write("pack replacement");
                using(var writer=new StreamWriter(zip.CreateEntry("overrides/config/fixture.txt").Open(),Utf8))writer.Write("common");
                using(var writer=new StreamWriter(zip.CreateEntry("client-overrides/config/fixture.txt").Open(),Utf8))writer.Write("client");
                using(var writer=new StreamWriter(zip.CreateEntry("overrides/config/redenerds-deviceguard/client/private.txt").Open(),Utf8))writer.Write("blocked");
            }
            using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                if(ExtractPackOverrides(zip,stage,CancellationToken.None)!=2)throw new IOException("Override replacement count invalid.");
            }
            if(File.ReadAllText(Path.Combine(stage,"mods","fixture.jar"))!="pack replacement"||
                File.ReadAllText(Path.Combine(stage,"config","fixture.txt"))!="client"||
                !File.ReadAllBytes(cache).SequenceEqual(original)||
                File.Exists(Path.Combine(stage,"config","redenerds-deviceguard","client","private.txt")))
                throw new IOException("Override precedence, cache preservation or private path protection failed.");

            foreach(var names in new[]{
                new[]{"overrides/../outside.txt"},
                new[]{"overrides/nerd-installed.txt"},
                new[]{"overrides/config/duplicate.txt","overrides/config/DUPLICATE.txt"}
            }){
                using(var stream=File.Create(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
                    foreach(var name in names)using(var writer=new StreamWriter(zip.CreateEntry(name).Open(),Utf8))writer.Write("rejected");
                }
                bool rejected=false;
                using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                    try{ExtractPackOverrides(zip,stage,CancellationToken.None);}
                    catch(InvalidDataException){rejected=true;}
                }
                if(!rejected||File.Exists(Path.Combine(root,"outside.txt"))||File.Exists(Path.Combine(stage,"nerd-installed.txt")))
                    throw new IOException("Unsafe override accepted.");
            }

            using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
            using(var cancelled=new CancellationTokenSource()){
                cancelled.Cancel();
                bool rejected=false;
                try{ExtractPackOverrides(zip,stage,cancelled.Token);}catch(OperationCanceledException){rejected=true;}
                if(!rejected)throw new IOException("Override cancellation ignored.");
            }
            Console.WriteLine("PASS CurseForge override precedence, cache, unsafe paths, duplicates and cancellation");
        }finally{Directory.Delete(root,true);}
    }

    internal static void TestCurseForgeLive(){
        TestCfPackOverrides();
        string root=Path.Combine(Path.GetTempPath(),"nerd-cf-test-"+Guid.NewGuid().ToString("N"));
        var i=new Instance{Id=Guid.NewGuid().ToString("N"),GameVersion="1.21.1",Loader="neoforge",LoaderVersion="21.1.265",Memory=4096,Name="Test"};
        Directory.CreateDirectory(root);
        try{
            var f=CurseForgeCatalog.Files("324717",i.GameVersion,i.Loader).First(x=>CfCanInstall(x,i,6));
            CfInstallResolved(root,i,6,f,Console.WriteLine,CancellationToken.None);
            string dir=Path.Combine(ModFolder(root,i),"mods"), name=CfValue(f,"fileName"),target=Path.Combine(dir,name),hash=CfHash(f,1);
            long size=Convert.ToInt64(f["fileLength"]);
            if(!CfValid(target,size,hash))throw new IOException("Downloaded file invalid");
            Console.WriteLine("PASS download and SHA1");
            File.Delete(target);
            CfInstallResolved(root,i,6,f,Console.WriteLine,CancellationToken.None);
            if(!CfValid(target,size,hash))throw new IOException("Cache reinstall failed");
            Console.WriteLine("PASS cache reinstall");
            CfInstallResolved(root,i,6,f,Console.WriteLine,CancellationToken.None);
            Console.WriteLine("PASS existing file reuse");
            File.WriteAllText(target,"conflict");
            bool rejected=false;try{CfInstallResolved(root,i,6,f,Console.WriteLine,CancellationToken.None);}catch(IOException){rejected=true;}
            if(!rejected||File.ReadAllText(target)!="conflict")throw new IOException("Conflict overwritten");
            Console.WriteLine("PASS conflict preservation");
            var dep=new Dictionary<string,object>(f);dep["modId"]=999999;dep["id"]=999998;dep["dependencies"]=new object[0];
            var selected=new Dictionary<string,object>(f);selected["dependencies"]=new object[]{new Dictionary<string,object>{{"modId",999999},{"relationType",3}}};
            var plan=CfResolve(i,6,selected,id=>new[]{dep},CancellationToken.None);
            if(plan.Count!=2||CfValue(plan[0],"modId")!="999999")throw new IOException("Dependency order invalid");
            Console.WriteLine("PASS dependency fixture");
            rejected=false;try{CfResolve(i,6,selected,id=>new Dictionary<string,object>[0],CancellationToken.None);}catch(IOException){rejected=true;}
            if(!rejected)throw new IOException("Missing dependency accepted");
            Console.WriteLine("PASS missing dependency rejection");
            var search=CurseForgeCatalog.Search("Jade",6,null,null);
            if(!search.Take(5).Any(x=>x.Id=="324717"))throw new IOException("Search relevance failed");
            Console.WriteLine("PASS search relevance"); var explore=CurseForgeCatalog.Search("",4471,null,null); if(explore.Length==0||explore.Any(x=>x.Provider!="curseforge"||!CurseForgeCatalog.ValidPage(x.PageUrl)))throw new IOException("Catalog provider invalid"); if(PackIcons.Load(root,explore[0])==null)throw new IOException("CurseForge icon failed"); Console.WriteLine("PASS CurseForge Explore catalog and icon");
            foreach(int sort in new[]{0,1,2})if(CurseForgeCatalog.Search("",4471,"1.21.1","neoforge",sort).Length==0)throw new IOException("CurseForge filter failed: "+sort);
            DateTime? saved; if(Pack.Search("Fabulously Optimized","fabric",root,out saved,24,"1.21.1",0).Length==0)throw new IOException("Modrinth version/loader filter failed");
            Console.WriteLine("PASS Explore both providers, Minecraft version, loader and sorting");
            foreach(var item in new[]{new{Id="664719",Category=12},new{Id="627557",Category=6552}}){
                var v=CurseForgeCatalog.Files(item.Id,i.GameVersion,null).First(x=>CfCanInstall(x,i,item.Category));
                CfInstallResolved(root,i,item.Category,v,Console.WriteLine,CancellationToken.None);
                var path=Path.Combine(VisualDirectory(root,i,item.Category==12?"resourcepack":"shader"),CfValue(v,"fileName"));
                if(!CfValid(path,Convert.ToInt64(v["fileLength"]),CfHash(v,1)))throw new IOException("Visual verification failed");
                Console.WriteLine("PASS visual category "+item.Category);
            }
            var jei=CurseForgeCatalog.Files("238222",i.GameVersion,i.Loader).First(x=>CfCanInstall(x,i,6)&&CurseForgeCatalog.Array(x,"dependencies").Select(Object).Any(d=>CfValue(d,"relationType")=="3"));
            var actual=CfResolve(i,6,jei,id=>CurseForgeCatalog.Files(id,i.GameVersion,i.Loader),CancellationToken.None);
            if(actual.Count<2)throw new IOException("Real dependency missing");
            CfInstallResolved(root,i,6,jei,Console.WriteLine,CancellationToken.None);
            foreach(var v in actual)if(!CfValid(Path.Combine(dir,CfValue(v,"fileName")),Convert.ToInt64(v["fileLength"]),CfHash(v,1)))throw new IOException("Dependency verification failed");
            Console.WriteLine("PASS real dependency chain");
            var rollbackRoot=Path.Combine(root,"rollback");Directory.CreateDirectory(rollbackRoot);
            var cancelled=new CancellationTokenSource();bool rolled=false;
            try{CfInstallResolved(rollbackRoot,i,6,jei,msg=>{if(msg.StartsWith("Instalando dependencias: 2/"))cancelled.Cancel();},cancelled.Token);}catch(OperationCanceledException){rolled=true;}
            if(!rolled||Directory.GetFiles(Path.Combine(ModFolder(rollbackRoot,i),"mods"),"*.jar").Length!=0)throw new IOException("Rollback failed");
            Console.WriteLine("PASS cancellation and rollback");
            var denied=new Dictionary<string,object>(f);denied["downloadUrl"]="https://example.com/files/test.jar";
            if(CfCanInstall(denied,i,6))throw new IOException("Untrusted CDN accepted");
            denied=new Dictionary<string,object>(f);denied["fileName"]="../test.jar";
            if(CfCanInstall(denied,i,6))throw new IOException("Unsafe path accepted");
            Console.WriteLine("PASS unsafe path and CDN rejection");
            var fixture=Path.Combine(root,"pack.zip");
            using(var stream=File.Create(fixture))using(var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create)){
                var manifest=new {minecraft=new{version=i.GameVersion,modLoaders=new[]{new{id="neoforge-"+i.LoaderVersion,primary=true}}},manifestType="minecraftModpack",manifestVersion=1,overrides="overrides",files=new[]{new{projectID=324717,fileID=long.Parse(CfValue(f,"id")),required=true}}};
                using(var w=new StreamWriter(zip.CreateEntry("manifest.json").Open(),Utf8))w.Write(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(manifest));
                using(var w=new StreamWriter(zip.CreateEntry("overrides/config/test.txt").Open(),Utf8))w.Write("fixture override");
            }
            var pack=CfInstallPackArchive(root,fixture,"12345","12346","Fixture","1.0",4096,Console.WriteLine,CancellationToken.None);
            var packdir=Path.Combine(root,"instances",pack.GameVersion,pack.Id);
            if(pack.PackProvider!="curseforge"||!CfValid(Path.Combine(packdir,"mods",name),size,hash)||File.ReadAllText(Path.Combine(packdir,"config","test.txt"))!="fixture override")throw new IOException("Pack fixture failed");
            Console.WriteLine("PASS pack manifest, batch metadata, install and override");
            // A second archive overlays the verified manifest JAR with different content.
            using(var stream=File.Open(fixture,FileMode.Open,FileAccess.ReadWrite))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Update)){
                using(var w=new StreamWriter(zip.CreateEntry("overrides/mods/"+name).Open(),Utf8))w.Write("publisher override");
            }
            var overlaid=CfInstallPackArchive(root,fixture,"12345","12346","Override fixture","1.0",4096,Console.WriteLine,CancellationToken.None);
            var overlaidPath=Path.Combine(root,"instances",overlaid.GameVersion,overlaid.Id,"mods",name);
            string originalCache=Path.Combine(root,"curseforge-cache",hash.Substring(0,2),hash);
            if(File.ReadAllText(overlaidPath)!="publisher override"||!CfValid(originalCache,size,hash)||
                !CfValid(Path.Combine(packdir,"mods",name),size,hash))
                throw new IOException("Manifest collision override or cache preservation failed.");
            Console.WriteLine("PASS manifest collision replacement and verified cache preservation");
            var alternatives=CfBatch("mods/files","fileIds",new[]{"8312220","8842741","9594031","4584380","5296814","6692943","7670377","8121633","9040438","9100267"},CancellationToken.None);
            if(alternatives.Length!=10)throw new IOException("Missing alternative metadata");
            foreach(var alternative in alternatives){
                var source=CfModrinthSource(alternative);
                if(source==null||source.Host!="cdn.modrinth.com")throw new IOException("Missing exact Modrinth source: "+CfValue(alternative,"fileName"));
                string downloaded=CfCacheFromSource(root,alternative,source,CancellationToken.None);
                if(!CfStrongValid(downloaded,Convert.ToInt64(alternative["fileLength"]),CfHash(alternative,1),source.Sha512))throw new IOException("Alternative verification failed");
                Console.WriteLine("PASS Modrinth alternative "+CfValue(alternative,"id")+" "+CfValue(alternative,"fileName"));
            }
            var publicPack=LatestCurseForge(CurseForgeCatalog.Files("1280117","1.21.1",null),"1.21.1","neoforge"); if(publicPack==null||!CfPackAvailable(publicPack))throw new IOException("Live latest CF selection failed"); Console.WriteLine("PASS live latest CurseForge "+CfValue(publicPack,"displayName")); DateTime? liveCache; var mrProject=Pack.Search("Fabulously Optimized","fabric",root,out liveCache,24,"1.21.1",0).First();var mrLatest=LatestModrinth(ModrinthCatalog.Versions(root,mrProject.Id,out liveCache),"1.21.1","fabric");if(mrLatest==null||liveCache.HasValue)throw new IOException("Live latest Modrinth selection failed");Console.WriteLine("PASS live latest Modrinth "+mrLatest.Number);
            var publicProfile=CfInstallCatalogPack(root,new Pack{Id="1280117",Title="Vanilla + JEI"},publicPack,4096,Console.WriteLine,CancellationToken.None);
            var publicDir=Path.Combine(root,"instances",publicProfile.GameVersion,publicProfile.Id);
            if(publicProfile.PackProvider!="curseforge"||publicProfile.Loader!="neoforge"||!Directory.Exists(publicDir)||Directory.GetFiles(Path.Combine(publicDir,"mods"),"*.jar").Length<1)throw new IOException("Public pack install failed");
            if(InstancePackArt.Read(root,publicProfile)==null)throw new IOException("Missing installed CurseForge icon"); Console.WriteLine("PASS installed CurseForge icon"); var mrArt=new Instance{Id=Guid.NewGuid().ToString("N"),PackProjectId=mrProject.Id}; if(!InstancePackArt.Ensure(root,mrArt)||InstancePackArt.Read(root,mrArt)==null)throw new IOException("Missing Modrinth icon");Console.WriteLine("PASS recovered Modrinth icon");Console.WriteLine("PASS real public CurseForge modpack ("+Directory.GetFiles(Path.Combine(publicDir,"mods"),"*.jar").Length+" mods)");
        }finally{Directory.Delete(root,true);}
    }
}
