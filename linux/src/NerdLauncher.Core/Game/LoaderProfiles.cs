using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;

namespace NerdLauncher.Core.Game;

public sealed class LoaderProfile
{
    public string Main = "", Id = "";
    public List<string> Libraries = new(), Jvm = new(), Game = new();
}

/// <summary>Porte do LoaderProfiles.cs (Fabric e Quilt), com as mesmas validações de perfil e repositórios.
/// Forge/NeoForge ficam em ForgeLoaders.cs (instalador oficial).</summary>
public sealed class LoaderProfiles
{
    readonly string root; readonly TrustedCache cache;
    public LoaderProfiles(string root, TrustedCache cache) { this.root = root; this.cache = cache; }

    static string Meta(string loader) => loader switch
    {
        "fabric" => "https://meta.fabricmc.net/v2",
        "quilt" => "https://meta.quiltmc.org/v3",
        _ => throw new IOException("Este loader ainda não está disponível na edição Linux.")
    };

    public static async Task<string[]> Versions(string loader, string game, CancellationToken token = default)
    {
        if (Game.Versions.ForgeFamily(loader)) return await ForgeLoaders.AvailableVersions(loader, game, token);
        if (!Game.Versions.Supports(game)) throw new IOException("Versão do Minecraft inválida.");
        var meta = Meta(loader);
        var rows = Json.ParseArray(await SafeHttp.Fetch(meta + "/versions/loader/" + game, new[] { new Uri(meta).Host }, 16 * 1024 * 1024, token));
        return rows.Select(Json.Obj).Select(x => Json.Obj(x, "loader")).Select(x => Json.Str(x, "version"))
            .Where(x => Game.Versions.LoaderSelection(loader, x)).Distinct()
            .OrderBy(x => x.Contains('-') ? 1 : 0).ThenByDescending(Game.Versions.Rank).ThenByDescending(x => x, StringComparer.Ordinal).ToArray();
    }

    internal static string MavenPath(string coordinate)
    {
        var parts = coordinate.Split(':');
        if (parts.Length is not (3 or 4)) throw new IOException("Coordenada Maven inválida.");
        if (parts.Any(x => !Regex.IsMatch(x, @"\A[A-Za-z0-9_+-][A-Za-z0-9_.+-]{0,159}\z") || x.EndsWith('.') || x.Contains("..")))
            throw new IOException("Coordenada Maven inválida.");
        return parts[0].Replace('.', '/') + "/" + parts[1] + "/" + parts[2] + "/" + parts[1] + "-" + parts[2] + (parts.Length == 4 ? "-" + parts[3] : "") + ".jar";
    }

    internal static string LibraryKey(string path)
    {
        var file = new FileInfo(path);
        if (file.Directory?.Parent == null) return path;
        var parent = file.Directory.Parent.FullName;
        var marker = Path.DirectorySeparatorChar + "libraries" + Path.DirectorySeparatorChar;
        int cut = parent.LastIndexOf(marker, StringComparison.Ordinal);
        var key = cut < 0 ? parent : parent[(cut + marker.Length)..];
        var prefix = file.Directory.Parent.Name + "-" + file.Directory.Name;
        var classifier = file.Name.StartsWith(prefix, StringComparison.Ordinal) ? file.Name[prefix.Length..] : file.Name;
        return key + "|" + classifier;
    }

    public static List<string> MergeLibraries(List<string> vanilla, List<string> extra)
    {
        var keys = new HashSet<string>(extra.Select(LibraryKey), StringComparer.Ordinal);
        return extra.Concat(vanilla.Where(x => !keys.Contains(LibraryKey(x)))).Distinct(StringComparer.Ordinal).ToList();
    }

    public async Task<LoaderProfile> Prepare(string game, string loader, string version, Action<string> report, CancellationToken token)
    {
        if (!Game.Versions.LoaderSelection(loader, version) || string.IsNullOrEmpty(loader) || !Game.Versions.Supports(game)) throw new IOException("Loader ou versão inválida.");
        var meta = Meta(loader);
        var folder = SafeFs.SafePath(root, "loader-profiles/" + loader + "/" + game + "/" + version);
        Directory.CreateDirectory(folder);
        var bytes = await cache.Fetch("loader-profile", meta + "/versions/loader/" + game + "/" + Uri.EscapeDataString(version) + "/profile/json", new[] { new Uri(meta).Host }, 2 * 1024 * 1024, token);
        var json = Json.Parse(bytes);
        string main = Json.Str(json, "mainClass"), id = Json.Str(json, "id");
        var expected = loader == "fabric" ? "net.fabricmc.loader.impl.launch.knot.KnotClient" : "org.quiltmc.loader.impl.launch.knot.KnotClient";
        var legacy = loader == "fabric" ? "net.fabricmc.loader.launch.knot.KnotClient" : expected;
        if (Json.Str(json, "inheritsFrom") != game || id != loader + "-loader-" + version + "-" + game || main != expected && main != legacy)
            throw new IOException("Perfil do loader não corresponde à seleção.");
        var result = new LoaderProfile { Main = main, Id = id };
        var args = Json.Obj(json, "arguments");
        if (Json.Arr(args, "game").Count != 0) throw new IOException("Argumentos de jogo do loader ainda não suportados.");
        foreach (var item in Json.Arr(args, "jvm"))
        {
            var flag = item?.GetValue<string>();
            if (flag is not ("-XX:+UnlockDiagnosticVMOptions" or "-XX:-UseBASE64Intrinsics" or "-DFabricMcEmu= net.minecraft.client.main.Main "))
                throw new IOException("Argumento JVM do loader não reconhecido: " + flag);
            result.Jvm.Add(flag);
        }
        var libs = Json.Arr(json, "libraries");
        if (libs.Count == 0 || libs.Count > 150) throw new IOException("Lista de bibliotecas do loader inválida.");
        var allowed = new[] { "maven.fabricmc.net", "maven.quiltmc.org", "libraries.minecraft.net", "repo.maven.apache.org" };
        int count = 0;
        foreach (var item in libs)
        {
            token.ThrowIfCancellationRequested();
            var lib = Json.Obj(item); var coord = Json.Str(lib, "name");
            var relative = MavenPath(coord); var repo = Json.Str(lib, "url");
            if (!Uri.TryCreate(repo, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.Query.Length != 0 || uri.Fragment.Length != 0 || !allowed.Contains(uri.Host, StringComparer.OrdinalIgnoreCase) || !repo.EndsWith('/'))
                throw new IOException("Repositório de bibliotecas não autorizado.");
            var url = repo + relative; var path = SafeFs.SafePath(root, "libraries/" + relative);
            var hash = Json.OptStr(lib, "sha1");
            if (string.IsNullOrEmpty(hash))
            {
                var content = System.Text.Encoding.ASCII.GetString(await cache.Fetch("maven-sha1", url + ".sha1", allowed, 4096, token)).Trim();
                var m = Regex.Match(content, @"\A([a-fA-F0-9]{40})(?:\s|$)");
                if (!m.Success) throw new IOException("Checksum Maven inválido: " + coord);
                hash = m.Groups[1].Value;
            }
            hash = hash.ToLowerInvariant();
            long? size = lib["size"] is JsonValue ? Json.Long(lib, "size") : null;
            await SafeHttp.Download(url, path, hash, size, allowed, 128L * 1024 * 1024, token);
            result.Libraries.Add(path);
            report(Game.Versions.LoaderName(loader) + " · bibliotecas " + (++count) + "/" + libs.Count);
        }
        SafeFs.AtomicText(Path.Combine(folder, "profile.json"), SafeFs.Utf8.GetString(bytes));
        return result;
    }
}
