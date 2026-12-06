using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Net;

internal static class CurseForgeCatalog
{
    internal const string Base = "https://redenerds.com.br/api/curseforge/";
    private static readonly SemaphoreSlim Gate = new SemaphoreSlim(2,2);
    internal static string Value(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):"";}
    internal static object[] Array(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)?v as object[]??new object[0]:new object[0];}
    internal static bool Id(string s){return Regex.IsMatch(s??"",@"\A[1-9][0-9]{0,9}\z");}
    internal static Dictionary<string,object> Read(string route){
        Gate.Wait();
        try{return Vanilla.Json(Vanilla.Fetch(Base+route,new[]{"redenerds.com.br"},4*1024*1024));}
        finally{Gate.Release();}
    }
    internal static bool ValidPage(string url){Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.Host=="www.curseforge.com"&&u.IsDefaultPort&&u.UserInfo.Length==0&&u.AbsolutePath.StartsWith("/minecraft/",StringComparison.Ordinal)&&u.Query.Length==0&&u.Fragment.Length==0;}
    internal static int Loader(string s){switch(s){case "forge":return 1;case "fabric":return 4;case "quilt":return 5;case "neoforge":return 6;default:return 0;}}
    internal static Pack[] Search(string term,int category,string game,string loader,int sort=0){
        string q="mods/search?gameId=432&classId="+category+"&pageSize=24&sortField="+(sort==1?"3":sort==2?"11":"6")+"&sortOrder=desc&searchFilter="+Uri.EscapeDataString(term??"");
        if(!string.IsNullOrEmpty(game))q+="&gameVersion="+Uri.EscapeDataString(game);
        int l=Loader(loader);if(l>0)q+="&modLoaderType="+l;
        return Array(Read(q),"data").Select(Vanilla.Object).Where(d=>Value(d,"gameId")=="432"&&Value(d,"classId")==category.ToString()&&Id(Value(d,"id"))).Select(d=>{
            var authors=Array(d,"authors").Select(Vanilla.Object).Select(a=>Value(a,"name"));
            long count;long.TryParse(Value(d,"downloadCount"),out count);
            object logo,links; string icon=d.TryGetValue("logo",out logo)&&logo is Dictionary<string,object>?Value(Vanilla.Object(logo),"thumbnailUrl"):null; string page=d.TryGetValue("links",out links)&&links is Dictionary<string,object>?Value(Vanilla.Object(links),"websiteUrl"):null; return new Pack{Provider="curseforge",PageUrl=ValidPage(page)?page:null,IconUrl=icon,Id=Value(d,"id"),Title=Value(d,"name"),Description=Value(d,"summary"),Author=string.Join(", ",authors),Downloads=count};
        }).ToArray();
    }
    internal static Dictionary<string,object>[] Files(string id,string game,string loader){
        if(!Id(id))throw new IOException("Projeto CurseForge invalido.");
        string q="mods/"+id+"/files?pageSize=50";
        if(!string.IsNullOrEmpty(game))q+="&gameVersion="+Uri.EscapeDataString(game);
        int l=Loader(loader);if(l>0)q+="&modLoaderType="+l;
        return Array(Read(q),"data").Select(Vanilla.Object).Where(f=>Value(f,"modId")==id&&Id(Value(f,"id"))).ToArray();
    }
    internal static bool DownloadAllowed(Dictionary<string,object> f){
        Uri u;return string.Equals(Value(f,"isAvailable"),"True",StringComparison.OrdinalIgnoreCase)&&Uri.TryCreate(Value(f,"downloadUrl"),UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&(u.Host=="edge.forgecdn.net"||u.Host=="mediafilez.forgecdn.net")&&u.AbsolutePath.StartsWith("/files/",StringComparison.Ordinal)&&u.Fragment.Length==0;
    }
}
