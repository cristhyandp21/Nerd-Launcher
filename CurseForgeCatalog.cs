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
    internal const string Host = "api.redenerds.com.br";
    internal const string Base = "https://" + Host + "/api/curseforge/";
    private static readonly SemaphoreSlim Gate = new SemaphoreSlim(2,2);
    internal static string Value(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):"";}
    internal static object[] Array(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)?v as object[]??new object[0]:new object[0];}
    internal static bool Id(string s){return Regex.IsMatch(s??"",@"\A[1-9][0-9]{0,9}\z");}
    internal static Dictionary<string,object> Read(string route){
        Gate.Wait();
        try
        {
            return Vanilla.Json(Vanilla.Fetch(Base + route, new[] { Host }, 4 * 1024 * 1024));
        }
        catch (WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            if (response != null && IsProxyFailure((int)response.StatusCode, route, response.ContentType))
            {
                int status = (int)response.StatusCode;
                response.Dispose();
                throw new ProxyUnavailable(status, ex);
            }
            throw;
        }
        finally{Gate.Release();}
    }
    internal sealed class ProxyUnavailable : IOException
    {
        internal ProxyUnavailable(int status, Exception inner)
            : base("Serviço CurseForge da RN Team indisponível (HTTP " + status + "). Tente novamente mais tarde.", inner) { }
    }

    internal static bool IsProxyFailure(int status, string route, string contentType)
    {
        return status == 502 || status == 503 || status == 504 ||
            status == 404 && (route.StartsWith("mods/search?", StringComparison.Ordinal) ||
            (contentType ?? "").StartsWith("text/html", StringComparison.OrdinalIgnoreCase));
    }

    internal sealed class SearchResult
    {
        internal Pack[] Packs;
        internal bool Modrinth;
        internal bool Fallback;
        internal DateTime? Cached;
    }

    private static SearchResult SearchProviders(bool modrinth, Func<Pack[]> curseforge, Func<SearchResult> other)
    {
        if (modrinth) return other();

        try
        {
            return new SearchResult { Packs = curseforge() };
        }
        catch (ProxyUnavailable)
        {
            var result = other();
            result.Fallback = true;
            return result;
        }
    }

    internal static SearchResult SearchModpacks(string term, string game, string loader, int sort, string root, bool modrinth, int limit = 24)
    {
        return SearchProviders(modrinth, () => Search(term, 4471, game, loader, sort), () =>
        {
            DateTime? cached;
            var packs = Pack.Search(term, loader, root, out cached, limit, game, sort);
            return new SearchResult { Packs = packs, Modrinth = true, Cached = cached };
        });
    }

    internal static void TestProviderFallback()
    {
        if (!IsProxyFailure(404, "mods/search?gameId=432", "text/html") ||
            !IsProxyFailure(503, "mods/search?gameId=432", "application/json") ||
            IsProxyFailure(404, "mods/123", "application/json") ||
            IsProxyFailure(403, "mods/search?gameId=432", "text/html"))
            throw new IOException("Proxy failure classification failed.");

        var cf = new Pack { Id = "123", Provider = "curseforge" };
        var mr = new Pack { Id = "abcdefgh" };
        Func<SearchResult> alternative = () => new SearchResult { Packs = new[] { mr }, Modrinth = true };
        var result = SearchProviders(false, () => new[] { cf }, alternative);
        if (result.Fallback || result.Modrinth || result.Packs[0] != cf)
            throw new IOException("Healthy provider changed.");
        result = SearchProviders(false, () => { throw new ProxyUnavailable(404, null); }, alternative);
        if (!result.Fallback || !result.Modrinth || result.Packs[0] != mr)
            throw new IOException("Provider fallback failed.");
        result = SearchProviders(true, () => { throw new IOException("Unexpected request."); }, alternative);
        if (result.Fallback || !result.Modrinth)
            throw new IOException("Explicit provider selection changed.");
        try
        {
            SearchProviders(false, () => { throw new InvalidDataException("Invalid data."); }, alternative);
            throw new IOException("Invalid catalog response was accepted.");
        }
        catch (InvalidDataException) { }
    }

    internal static void TestLiveCatalog()
    {
        string root = Path.Combine(Path.GetTempPath(), "rn-catalog-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = SearchModpacks("", null, null, 0, root, false, 5);
            if (result.Packs.Length == 0 || result.Packs.Any(p => result.Modrinth == (p.Provider == "curseforge")))
                throw new IOException("Unexpected catalog results.");
            Console.WriteLine("PASS live catalog: " + (result.Modrinth ? "Modrinth" : "CurseForge") +
                ", fallback=" + result.Fallback + ", results=" + result.Packs.Length);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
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
