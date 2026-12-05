using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class NetworkArticle
{
    public string Title { get; set; }
    public string Category { get; set; }
    public string Date { get; set; }
    public string Author { get; set; }
    public string Url { get; set; }
    public string Thumbnail { get; set; } public string ImageUrl {get;set;}
}

public sealed class NetworkServer
{
    public string Name { get; set; }
    public string Page { get; set; }
    public string Address { get; set; }
    public string Pack { get; set; }
    public bool ComingSoon { get; set; }
    public long DetailsChecked { get; set; }
    public string Thumbnail { get; set; } public string ImageUrl {get;set;}
}

public sealed class PortalCatalog
{
    internal const string Site = "https://redenerds.com.br";
    internal const string NewsPage = Site + "/novidades/";
    private const string PotatoQuery = "?servidor=potatomaster2";
    private const string PotatoAddress = "xomaps.redenerds.com.br";
    private const int CacheLimit = 16 * 1024 * 1024;
    public NetworkArticle[] News { get; set; }
    public NetworkServer[] Servers { get; set; }
    public int ImageRevision { get; set; }
    public long NewsChecked { get; set; }
    public long ServersChecked { get; set; }

    internal static PortalCatalog Included()
    {
        return new PortalCatalog {
            News = new[] {
                new NetworkArticle { Title = "🚀 NOVO LAUNCHER OPEN SOURCE DA REDE NERD!", Category = "Geral", Date = "03/12/2026", Author = "agxTheK1ng", Url = Site + "/novidades/novidade-page/?id=71" },
                new NetworkArticle { Title = "🏆 PRÊMIO MAM 2026 | RUMO AO TOP 20!", Category = "Geral", Date = "27/11/2026", Author = "agxTheK1ng", Url = Site + "/novidades/novidade-page/?id=70" },
                new NetworkArticle { Title = "Manutenção nao programada!", Category = "Potato Master 2", Date = "27/11/2026", Author = "Pern4Long4", Url = Site + "/novidades/novidade-page/?id=69" }
            },
            Servers = new[] {
                new NetworkServer { Name = "DreFriends", Page = Site + "/servidores/?servidor=drefriends",
                    Address = "sweet.redenerds.com.br", Pack = "https://www.curseforge.com/minecraft/modpacks/sweetdrefriends" },
                PotatoMaster()
            }
        };
    }

    private static NetworkServer PotatoMaster()
    {
        return new NetworkServer { Name = "Potato Master 2", Page = Site + "/servidores/" + PotatoQuery, Address = PotatoAddress };
    }

    private static bool IsPotatoMaster(NetworkServer record)
    {
        return ServerPage(record.Page) && string.Equals(new Uri(record.Page).Query, PotatoQuery, StringComparison.OrdinalIgnoreCase);
    }

    internal static NetworkServer[] IncludeConfiguredServers(NetworkServer[] published)
    {
        return published.Any(IsPotatoMaster) ? published : published.Concat(new[] { PotatoMaster() }).ToArray();
    }

    internal static void SetConnection(NetworkServer record, string address, bool comingSoon)
    {
        // The RN Team supplied this address directly. The public page can still display "Em breve".
        if (IsPotatoMaster(record)) address = PotatoAddress;
        Server validated;
        record.Address = Endpoint(address, record.Name, out validated) ? address.Trim() : null;
        record.ComingSoon = comingSoon && record.Address == null;
    }

    internal static long Now { get { return DateTime.UtcNow.Ticks; } }

    internal static bool Recent(long ticks)
    {
        long age = Now - ticks;
        return ticks > 0 && age >= 0 && age < TimeSpan.FromMinutes(30).Ticks;
    }

    internal static bool IsOfficial(string url, string pathPattern)
    {
        Uri uri;
        return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https" &&
            uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host == "redenerds.com.br" && uri.Fragment.Length == 0 &&
            Regex.IsMatch(uri.PathAndQuery, pathPattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    }

    internal static bool ServerPage(string url)
    {
        return IsOfficial(url, @"\A/servidores/?\?servidor=[a-zA-Z0-9_-]{1,80}\z");
    }

    internal static bool ValidPack(string url)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || url.Length > 1200) return false;
        return (uri.Host == "curseforge.com" || uri.Host == "www.curseforge.com") && uri.AbsolutePath.StartsWith("/minecraft/modpacks/", StringComparison.Ordinal) ||
            uri.Host == "modrinth.com" && uri.AbsolutePath.StartsWith("/modpack/", StringComparison.Ordinal) ||
            uri.Host == "redenerds.com.br" && uri.AbsolutePath.StartsWith("/download", StringComparison.Ordinal);
    }

    internal static bool Endpoint(string input, string name, out Server server)
    {
        server = null;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 260) return false;
        var value = input.Trim();
        if (value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) || value.IndexOfAny(new[] {'/', '\\', '#', '?', '@', '%'}) >= 0)
            return false;
        Uri uri;
        if (!Uri.TryCreate("tcp://" + value, UriKind.Absolute, out uri) || uri.AbsolutePath != "/" && uri.AbsolutePath.Length != 0)
            return false;
        string host = uri.Host.Trim('[', ']').TrimEnd('.');
        int port = uri.Port < 0 ? 25565 : uri.Port;
        if (Uri.CheckHostName(host) == UriHostNameType.Dns && !host.Contains(".")) return false;
        var candidate = new Server { Name = name, Host = host, Port = port };
        if (!Preferences.ValidServer(candidate)) return false;
        server = candidate;
        return true;
    }

    internal static string AddressKey(Server server)
    {
        return server.Host.Trim('[', ']').TrimEnd('.').ToLowerInvariant() + "|" + server.Port.ToString(CultureInfo.InvariantCulture);
    }

    internal static string Text(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string value = Regex.Replace(text.Length > max * 4 ? text.Substring(0, max * 4) : text, @"[\p{Cc}\s]+", " ").Trim();
        return value.Length <= max ? value : value.Substring(0, max);
    }

    internal static string Thumbnail(string image)
    {
        if (string.IsNullOrEmpty(image) || image.Length > 550000 || !image.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal)) return null;
        return image;
    }

    internal static NetworkArticle[] Articles(IEnumerable<NetworkArticle> news)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var articles = new List<NetworkArticle>();
        foreach (var item in (news ?? Enumerable.Empty<NetworkArticle>()).Take(12))
        {
            if (item == null || !IsOfficial(item.Url, @"\A/novidades/novidade-page/?\?id=[1-9][0-9]{0,12}\z") || !seen.Add(item.Url)) continue;
            item.Title = Text(item.Title, 180);
            if (item.Title.Length == 0) continue;
            item.Category = Text(item.Category, 48); item.Author = Text(item.Author, 50);
            DateTime date;
            item.Date = DateTime.TryParseExact(item.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ? item.Date : "";
            item.Thumbnail = Thumbnail(item.Thumbnail);item.ImageUrl=PortalImages.Source(item.ImageUrl);
            articles.Add(item);
            if (articles.Count == 3) break;
        }
        return articles.ToArray();
    }

    internal static NetworkServer[] DirectoryEntries(IEnumerable<NetworkServer> entries)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<NetworkServer>();
        foreach (var item in (entries ?? Enumerable.Empty<NetworkServer>()).Take(24))
        {
            if (item == null || !ServerPage(item.Page) || !seen.Add(item.Page)) continue;
            item.Name = Text(item.Name, 64);
            if (item.Name.Length == 0) continue;
            SetConnection(item, item.Address, item.ComingSoon);
            if (item.DetailsChecked < 0 || item.DetailsChecked > Now) item.DetailsChecked = 0;
            if (!ValidPack(item.Pack)) item.Pack = null;
            item.Thumbnail = Thumbnail(item.Thumbnail);item.ImageUrl=PortalImages.Source(item.ImageUrl);
            result.Add(item);
        }
        return result.ToArray();
    }

    internal static PortalCatalog Load(string root)
    {
        try
        {
            string path=Vanilla.SafePath(root,"rede-nerds.json");
            var file = new FileInfo(path);
            if (file.Exists && file.Length <= CacheLimit)
            {
                var cached = Serializer().Deserialize<PortalCatalog>(File.ReadAllText(path, Encoding.UTF8));
                if (cached != null && cached.News != null && cached.Servers != null)
                {
                    cached.News = Articles(cached.News);
                                        cached.Servers = DirectoryEntries(cached.Servers);
                    if(cached.ImageRevision!=PortalImages.Revision){cached.NewsChecked=cached.ServersChecked=0;cached.ImageRevision=PortalImages.Revision;}
                    var snapshot=PortalImages.Snapshot();
                    foreach(var item in cached.News){var prior=snapshot.News.FirstOrDefault(x=>x.Url==item.Url);if(item.Thumbnail==null&&prior!=null)item.Thumbnail=prior.Thumbnail;}
                    foreach(var item in cached.Servers){var prior=snapshot.Servers.FirstOrDefault(x=>x.Page==item.Page);if(item.Thumbnail==null&&prior!=null)item.Thumbnail=prior.Thumbnail;}
                    if (cached.NewsChecked < 0 || cached.NewsChecked > Now) cached.NewsChecked = 0;
                    if (cached.ServersChecked < 0 || cached.ServersChecked > Now) cached.ServersChecked = 0;
                    if (cached.News.Length == 0 && cached.NewsChecked == 0) cached.News = PortalImages.Snapshot().News;
                    if (cached.Servers.Length == 0 && cached.ServersChecked == 0) cached.Servers = PortalImages.Snapshot().Servers;
                    cached.Servers = IncludeConfiguredServers(cached.Servers);
                    return cached;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return PortalImages.Snapshot();
    }

    internal void Save(string root)
    {
        Directory.CreateDirectory(root);
        string path = Vanilla.SafePath(root, "rede-nerds.json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            var json = Serializer().Serialize(this);
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static JavaScriptSerializer Serializer()
    {
        return new JavaScriptSerializer { MaxJsonLength = CacheLimit, RecursionLimit = 12 };
    }
}
