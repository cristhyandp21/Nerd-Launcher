using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal static partial class Vanilla
{
    internal sealed class VisualVersion
    {
        internal string Project,Id,Number,Channel;
        internal string[] Loaders;
        internal int Required;
        internal PackFile File;
        public override string ToString(){return Number+" · "+Channel+(Loaders.Length==0?"":" · "+string.Join(", ",Loaders));}
    }
    internal sealed class LocalVisual
    {
        internal string Name,Path;
        internal bool Enabled;
        public override string ToString(){return (Enabled?"[Disponível] ":"[Desativado] ")+Name;}
    }
    private static string VisualFolder(string kind)
    {
        if(kind=="resourcepack")return "resourcepacks";
        if(kind=="shader")return "shaderpacks";
        throw new IOException("Tipo de recurso inválido.");
    }
    private static string VisualDirectory(string root,Instance i,string kind)
    {
        if(i==null||!Regex.IsMatch(i.Id??"",@"\A[a-f0-9]{32}\z")||!Supports(i.GameVersion))throw new IOException("Instância inválida.");
        string path=root;
        foreach(var part in new[]{"instances",i.GameVersion,i.Id,VisualFolder(kind)}){
            path=Path.Combine(path,part);
            if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Pastas vinculadas não são aceitas.");
        }
        Directory.CreateDirectory(path);return path;
    }
    private static bool VisualFilename(string s)
    {
        if(string.IsNullOrEmpty(s)||s.Length>180||!s.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||s.Contains("/")||s.Contains("\\"))return false;
        try{PackPath(Path.GetTempPath(),"resourcepacks/"+s);return true;}catch(InvalidDataException){return false;}catch(IOException){return false;}
    }
    internal static List<LocalVisual> ListVisuals(string root,Instance i,string kind)
    {
        string folder=VisualDirectory(root,i,kind);var paths=Directory.GetFiles(folder);
        if(paths.Length>3000)throw new IOException("Muitos arquivos.");
        var result=new List<LocalVisual>();
        foreach(var p in paths){
            string f=Path.GetFileName(p);bool on=f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
            string name=on?f:f.EndsWith(".zip.disabled",StringComparison.OrdinalIgnoreCase)?f.Substring(0,f.Length-9):null;
            if(!VisualFilename(name)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)continue;
            result.Add(new LocalVisual{Name=name,Path=p,Enabled=on});
        }
        return result.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static Pack[] SearchVisuals(string term,Instance i,string kind)
    {
        VisualFolder(kind);
        string facets=new JavaScriptSerializer().Serialize(new[]{new[]{"project_type:"+kind},new[]{"versions:"+i.GameVersion}});
        var json=Object(ModApi("search?limit=30&index="+(string.IsNullOrWhiteSpace(term)?"downloads":"relevance")+"&query="+Uri.EscapeDataString(term??"")+"&facets="+Uri.EscapeDataString(facets)));
        return ((object[])json["hits"]).Select(Object).Select(x=>new Pack{Id=Field(x,"project_id"),Title=Field(x,"title"),Author=Field(x,"author"),Description=Field(x,"description"),IconUrl=ModMaybe(x,"icon_url"),Downloads=Convert.ToInt64(x["downloads"])}).Where(x=>ModId(x.Id)).ToArray();
    }
    internal static VisualVersion[] VisualVersions(string project,Instance i,string kind)
    {
        string folder=VisualFolder(kind);
        if(!ModId(project))throw new IOException("Projeto inválido.");
        var j=new JavaScriptSerializer();
        var meta=Object(ModApi("project/"+project));
        if(Field(meta,"id")!=project||Field(meta,"project_type")!=kind)throw new IOException("Categoria divergente.");
        var list=new List<VisualVersion>();
        foreach(var raw in (object[])ModApi("project/"+project+"/version?include_changelog=false&game_versions="+Uri.EscapeDataString(j.Serialize(new[]{i.GameVersion})))){
            var row=Object(raw);string id=Field(row,"id");
            if(!ModId(id)||Field(row,"project_id")!=project||!((object[])row["game_versions"]).Contains(i.GameVersion))continue;
            var files=((object[])row["files"]).Select(Object).Where(x=>VisualFilename(ModMaybe(x,"filename"))).ToArray();
            var f=files.FirstOrDefault(x=>x.ContainsKey("primary")&&object.Equals(x["primary"],true));if(f==null&&files.Length==1)f=files[0];if(f==null)continue;
            string url=Field(f,"url"),name=Field(f,"filename");var h=Object(f["hashes"]);
            string sha1=Field(h,"sha1").ToLowerInvariant(),sha512=Field(h,"sha512").ToLowerInvariant();long size=Convert.ToInt64(f["size"]);
            if(!PackUrl(url)||!new Uri(url).AbsolutePath.StartsWith("/data/"+project+"/",StringComparison.Ordinal)||!Regex.IsMatch(sha1,@"\A[a-f0-9]{40}\z")||!Regex.IsMatch(sha512,@"\A[a-f0-9]{128}\z")||size<=0||size>PackFileLimit)continue;
            list.Add(new VisualVersion{Project=project,Id=id,Number=Field(row,"version_number"),Channel=Field(row,"version_type"),Loaders=((object[])row["loaders"]).OfType<string>().ToArray(),
                Required=((object[])row["dependencies"]).Select(Object).Count(x=>Field(x,"dependency_type")=="required"),File=new PackFile{Path=folder+"/"+name,Size=size,Sha1=sha1,Sha512=sha512,Urls=new[]{url}}});
        }
        return list.OrderBy(v=>v.Channel=="release"?0:v.Channel=="beta"?1:2).ToArray();
    }
    internal static void InstallVisual(string root,Instance i,string kind,VisualVersion version,Action<string> report,CancellationToken token)
    {
        string dir=VisualDirectory(root,i,kind);
        if(version==null||version.File==null||!version.File.Path.StartsWith(VisualFolder(kind)+"/",StringComparison.Ordinal)||!VisualFilename(Path.GetFileName(version.File.Path)))throw new IOException("Arquivo de recurso inválido.");
        string name=Path.GetFileName(version.File.Path),target=Path.Combine(dir,name);
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            if(File.Exists(target)||File.Exists(target+".disabled"))throw new IOException("Já existe um arquivo com esse nome; nada foi sobrescrito.");
            var cache=Path.Combine(root,"pack-cache",version.File.Sha512.Substring(0,2),version.File.Sha512);
            report("Baixando recurso verificado…");
            PackFileDownload(cache,version.File,token);
            string temp=Path.Combine(dir,".nerd-"+Guid.NewGuid().ToString("N")+".part");
            try{File.Copy(cache,temp,false);token.ThrowIfCancellationRequested();File.Move(temp,target);}finally{if(File.Exists(temp))File.Delete(temp);}
            report("Baixando recurso verificado · 100%");
        }
    }
    internal static void ChangeVisual(string root,Instance i,string kind,LocalVisual chosen,bool remove)
    {
        string dir=VisualDirectory(root,i,kind);
        using(var gate=new FileStream(Path.Combine(root,"installation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            var item=ListVisuals(root,i,kind).FirstOrDefault(x=>x.Path==chosen.Path);
            if(item==null)throw new IOException("Arquivo não encontrado.");
            if(remove){
                string backup=Path.Combine(Path.GetDirectoryName(dir),"nerd-visual-backup-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(backup);File.Move(item.Path,Path.Combine(backup,Path.GetFileName(item.Path)));
            }else File.Move(item.Path,item.Enabled?item.Path+".disabled":item.Path.Substring(0,item.Path.Length-9));
        }
    }
}
