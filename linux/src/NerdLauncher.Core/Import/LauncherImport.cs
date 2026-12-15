using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Platform;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Core.Import;

/// <summary>Instância encontrada em outro launcher (CurseForge App ou Modrinth App).</summary>
public sealed class ExternalInstance
{
    /// <summary>Pasta real da instância (links simbólicos já resolvidos).</summary>
    public string SourcePath { get; init; } = "";
    /// <summary>Pasta de onde o conteúdo é copiado (igual a SourcePath, ou "overrides" em exportações do CurseForge).</summary>
    public string ContentPath { get; init; } = "";
    public string Name { get; init; } = "";
    public string GameVersion { get; init; } = "";
    public string? Loader { get; init; }
    public string? LoaderVersion { get; init; }
    public string Provider { get; init; } = "";
    /// <summary>De onde vieram os metadados (ex.: "minecraftinstance.json", "app.db").</summary>
    public string MetadataSource { get; init; } = "";
    /// <summary>Preenchido quando a instância não pode ser importada.</summary>
    public string? UnsupportedReason { get; init; }
    /// <summary>Importa, mas há um aviso (ex.: exportação sem os arquivos dos mods).</summary>
    public string? Warning { get; init; }

    public bool Supported => UnsupportedReason == null;
    public bool RunsOnLinux => Supported && Versions.LinuxSupportsLoader(Loader);

    public string Summary => Name + " · MC " + (GameVersion.Length == 0 ? "?" : GameVersion) + " · " + Versions.LoaderName(Loader) +
        (string.IsNullOrEmpty(LoaderVersion) ? "" : " " + LoaderVersion) + " · " + LauncherImport.ProviderLabel(Provider);

    public override string ToString() => Summary;
}

/// <summary>Atalho para uma pasta padrão de outro launcher encontrada neste computador.</summary>
public sealed record ImportShortcut(string Label, string Path);

/// <summary>Progresso da cópia (contagem real: os arquivos são listados antes de copiar).</summary>
public sealed record ImportProgress(int Files, int TotalFiles, long Bytes, long TotalBytes, string Message)
{
    public double Fraction => TotalBytes > 0 ? Math.Min(1, (double)Bytes / TotalBytes) : TotalFiles > 0 ? (double)Files / TotalFiles : 1;
}

public sealed class ImportResult
{
    public Instance Instance { get; init; } = new();
    public string Directory { get; init; } = "";
    public int Files { get; init; }
    public long Bytes { get; init; }
    /// <summary>Itens do topo que não foram trazidos de propósito (logs, caches, metadados do launcher de origem).</summary>
    public List<string> Ignored { get; init; } = new();
    /// <summary>Itens pulados por segurança (links para fora da origem, links de pasta, conflitos de maiúsculas).</summary>
    public List<string> Skipped { get; init; } = new();
}

/// <summary>
/// Porta para Linux do LauncherImport.cs da edição Windows (PR #1): detecta instâncias do CurseForge App e do
/// Modrinth App e as COPIA (nunca move; a origem é só leitura) para uma instância isolada do Nerd Launcher.
/// Diferenças do Linux: caminhos com Path.Combine, busca de nomes sem diferenciar maiúsculas (pastas vindas de
/// NTFS/Wine), links simbólicos tratados sem sair da origem e leitura do app.db (SQLite) do Modrinth App atual.
/// </summary>
public static partial class LauncherImport
{
    public const long MetaLimit = 12L * 1024 * 1024;
    public const long DatabaseLimit = 256L * 1024 * 1024;
    public const long TotalLimit = 64L * 1024 * 1024 * 1024;
    public const int MaxFiles = 400_000;

    /// <summary>Pastas/arquivos do topo que nunca são copiados (mesma lista do Windows + metadados do Modrinth).</summary>
    public static readonly string[] IgnoredTops =
    {
        "logs", "crash-reports", "natives", "downloads", "debug", ".mixin.out", ".fabric", ".quilt", ".cache",
        "dynamic-data-pack-cache", "dynamic-resource-pack-cache", "cache", "caches", "code cache", "gpucache",
        "blob_storage", "webstorage", "screenshots-cache", ".curseclient", "profileImage",
        "minecraftinstance.json", "minecraftinstance.json.bak", "manifest.json", "modlist.html", "profile.json",
        "usercache.json", "usernamecache.json", "launcher_profiles.json", "launcher_accounts.json",
        "installation.lock", "session.lock", "icon.png", "instance.cfg", "mmc-pack.json", ".ds_store", "thumbs.db", "desktop.ini"
    };

    /// <summary>Nomes que o Minecraft espera em minúsculas: pastas vindas do Windows com outra caixa são normalizadas.</summary>
    public static readonly string[] KnownContent =
    {
        "mods", "config", "defaultconfigs", "kubejs", "scripts", "datapacks", "saves", "resourcepacks", "shaderpacks",
        "options.txt", "servers.dat", "optionsof.txt", "optionsshaders.txt", "global_packs", "openloader", "schematics",
        "journeymap", "xaero", "patchouli_books", "fancymenu_data", "packmenu", "emotes"
    };

    public static string ProviderLabel(string? provider) => provider switch
    {
        "curseforge" => "CurseForge", "modrinth" => "Modrinth App", _ => provider ?? "desconhecido"
    };

    // ---------------- atalhos para pastas padrão ----------------

    /// <summary>Pastas padrão de outros launchers que existem neste computador (só leitura; nada é criado).</summary>
    public static List<ImportShortcut> DefaultShortcuts(string? home = null)
    {
        home ??= LinuxPaths.Home;
        string Env(string name, string fallback)
        {
            var v = Environment.GetEnvironmentVariable(name);
            return !string.IsNullOrWhiteSpace(v) && Path.IsPathRooted(v) ? v : Path.Combine(home, fallback);
        }
        var data = Env("XDG_DATA_HOME", Path.Combine(".local", "share"));
        var config = Env("XDG_CONFIG_HOME", ".config");
        var user = Environment.UserName;
        var list = new List<(string, string)>
        {
            ("Modrinth App", Path.Combine(data, "ModrinthApp")),
            ("Modrinth App (Flatpak)", Path.Combine(home, ".var", "app", "com.modrinth.ModrinthApp", "data", "ModrinthApp")),
            ("Modrinth App (versão antiga)", Path.Combine(config, "com.modrinth.theseus")),
            ("CurseForge (pasta pessoal)", Path.Combine(home, "curseforge", "minecraft", "Instances")),
            ("CurseForge (Wine)", Path.Combine(home, ".wine", "drive_c", "users", user, "curseforge", "minecraft", "Instances")),
        };
        // Discos do Windows montados (ex.: G:\CurseForge\Instances aparece como /media/<usuário>/<disco>/CurseForge/Instances).
        foreach (var mountBase in new[] { Path.Combine("/media", user), "/mnt", Path.Combine("/run/media", user) })
        {
            foreach (var disk in SafeDirectories(mountBase).Take(16))
            {
                foreach (var rel in new[] { new[] { "CurseForge", "Instances" }, new[] { "curseforge", "minecraft", "Instances" } })
                {
                    var found = FindRelative(disk, rel);
                    if (found != null) list.Add(("CurseForge (" + Path.GetFileName(disk) + ")", found));
                }
                var users = FindRelative(disk, new[] { "Users" });
                if (users != null)
                    foreach (var u in SafeDirectories(users).Take(16))
                    {
                        var found = FindRelative(u, new[] { "curseforge", "minecraft", "Instances" });
                        if (found != null) list.Add(("CurseForge (" + Path.GetFileName(disk) + ", " + Path.GetFileName(u) + ")", found));
                    }
            }
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return list.Where(x => Directory.Exists(x.Item2) && seen.Add(Path.GetFullPath(x.Item2)))
                   .Select(x => new ImportShortcut(x.Item1, Path.GetFullPath(x.Item2))).ToList();
    }

    static IEnumerable<string> SafeDirectories(string path)
    {
        try { return Directory.Exists(path) ? Directory.GetDirectories(path) : Array.Empty<string>(); }
        catch (IOException) { return Array.Empty<string>(); }
        catch (UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    static string? FindRelative(string start, string[] parts)
    {
        var current = start;
        foreach (var part in parts) { current = Child(current, part, directory: true)!; if (current == null) return null; }
        return current;
    }

    // ---------------- caminhos ----------------

    /// <summary>Encontra um filho pelo nome sem diferenciar maiúsculas (prefere o nome exato).</summary>
    public static string? Child(string folder, string name, bool directory)
    {
        var exact = Path.Combine(folder, name);
        if (directory ? Directory.Exists(exact) : File.Exists(exact)) return exact;
        try
        {
            if (!Directory.Exists(folder)) return null;
            var items = directory ? Directory.EnumerateDirectories(folder) : Directory.EnumerateFiles(folder);
            return items.FirstOrDefault(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    static bool IsLink(string path)
    {
        try { return new FileInfo(path).LinkTarget != null; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Equivalente ao realpath(3): resolve todos os links simbólicos do caminho.</summary>
    public static string RealPath(string path)
    {
        var full = Path.GetFullPath(path);
        for (int hops = 0; hops < 40; hops++)
        {
            var root = Path.GetPathRoot(full) ?? "/";
            var parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            var current = root;
            bool changed = false;
            for (int i = 0; i < parts.Length; i++)
            {
                var next = Path.Combine(current, parts[i]);
                string? target = null;
                try { target = new FileInfo(next).LinkTarget; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (target != null)
                {
                    var resolved = Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(current, target));
                    full = parts.Length > i + 1 ? Path.GetFullPath(Path.Combine(resolved, Path.Combine(parts[(i + 1)..]))) : resolved;
                    changed = true;
                    break;
                }
                current = next;
            }
            if (!changed) return full;
        }
        throw new IOException("Links simbólicos demais (possível ciclo): " + path);
    }

    static bool Inside(string root, string candidate)
    {
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.Ordinal) || candidate == Path.TrimEndingDirectorySeparator(root);
    }

    static string ExpandHome(string path)
    {
        path = path.Trim();
        if (path == "~") return LinuxPaths.Home;
        if (path.StartsWith("~/", StringComparison.Ordinal)) return Path.Combine(LinuxPaths.Home, path[2..]);
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) return Uri.UnescapeDataString(new Uri(path).LocalPath);
        return path;
    }

    // ---------------- detecção ----------------

    sealed record ModrinthMeta(string Name, string? Game, string? Loader, string? LoaderVersion, string Source);

    sealed class DiscoverContext
    {
        public string? ProfilesDir;   // pasta "profiles" ao lado do app.db (caminho real)
        public Dictionary<string, ModrinthMeta> Modrinth = new(StringComparer.Ordinal);
        public string? DatabaseError;
    }

    /// <summary>
    /// Aceita a pasta da instância, a raiz do launcher (ex.: ~/.local/share/ModrinthApp, G:\CurseForge) ou a pasta
    /// Instances/profiles. Não altera nada na origem.
    /// </summary>
    public static ExternalInstance[] Discover(string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath)) throw new ArgumentException("Selecione uma pasta de instâncias.");
        var path = Path.GetFullPath(ExpandHome(selectedPath));
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Pasta não encontrada: " + path);
        // A pasta escolhida pode ser um link (ex.: /home no Fedora Silverblue, disco montado): resolve e trabalha no caminho real.
        path = RealPath(path);

        var context = LoadModrinthContext(path);
        var found = new List<ExternalInstance>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(ExternalInstance? item) { if (item != null && seen.Add(item.SourcePath)) found.Add(item); }

        var single = TryReadInstance(path, context);
        if (single != null) return new[] { single };

        foreach (var candidate in CandidateRoots(path))
        {
            IEnumerable<string> children;
            try { children = Directory.EnumerateDirectories(candidate).ToList(); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            foreach (var child in children)
            {
                if (IsLink(child)) continue; // instâncias não são links nos dois launchers; evita sair da pasta escolhida
                try { Add(TryReadInstance(child, context)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (InvalidDataException ex) { Add(Broken(child, ex.Message)); }
                catch (JsonException) { Add(Broken(child, "Metadados JSON inválidos.")); }
            }
        }
        return found.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Provider, StringComparer.Ordinal).ToArray();
    }

    static ExternalInstance Broken(string folder, string reason) => new()
    {
        SourcePath = folder, ContentPath = folder, Name = SanitizeName(Path.GetFileName(folder)), Provider = "desconhecido",
        MetadataSource = "?", UnsupportedReason = "Não foi possível ler os metadados: " + reason
    };

    static IEnumerable<string> CandidateRoots(string path)
    {
        yield return path;
        foreach (var name in new[] { "Instances", "profiles" })
        {
            var sub = Child(path, name, true);
            if (sub != null && !IsLink(sub)) yield return sub;
        }
        var minecraft = Child(path, "minecraft", true);
        if (minecraft != null && !IsLink(minecraft))
        {
            yield return minecraft;
            var nested = Child(minecraft, "Instances", true);
            if (nested != null && !IsLink(nested)) yield return nested;
        }
    }

    static ExternalInstance? TryReadInstance(string folder, DiscoverContext context)
    {
        var cf = Child(folder, "minecraftinstance.json", false);
        if (cf != null && !IsLink(cf)) return ReadCurseForge(folder, cf);

        if (context.ProfilesDir != null && Path.GetDirectoryName(folder) == context.ProfilesDir &&
            context.Modrinth.TryGetValue(Path.GetFileName(folder), out var meta))
            return FromModrinth(folder, meta);

        var mr = Child(folder, "profile.json", false);
        if (mr != null && !IsLink(mr)) return ReadModrinthLegacy(folder, mr);

        var manifest = Child(folder, "manifest.json", false);
        if (manifest != null && !IsLink(manifest))
        {
            var json = ReadJsonFile(manifest);
            if (json["minecraft"] is JsonObject) return ReadCurseForgeManifestOnly(folder, manifest, json);
        }

        // Pasta de perfil do Modrinth App sem registro no app.db (perfil apagado no app, ou banco ilegível).
        if (context.ProfilesDir != null && Path.GetDirectoryName(folder) == context.ProfilesDir && LooksLikeGameFolder(folder))
            return new ExternalInstance
            {
                SourcePath = folder, ContentPath = folder, Name = SanitizeName(Path.GetFileName(folder)), Provider = "modrinth", MetadataSource = "app.db",
                UnsupportedReason = context.DatabaseError != null ? "Não foi possível ler o app.db do Modrinth App: " + context.DatabaseError
                                                                  : "Perfil não registrado no app.db do Modrinth App (versão do Minecraft desconhecida). Use \"Importar só mundos…\"."
            };
        return null;
    }

    static bool LooksLikeGameFolder(string folder)
        => new[] { "mods", "saves", "config", "options.txt" }.Any(n => Child(folder, n, n.Contains('.') ? false : true) != null);

    static ExternalInstance ReadCurseForge(string folder, string metaPath)
    {
        var json = ReadJsonFile(metaPath);
        var name = Json.OptStr(json, "name");
        if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(folder);
        var game = Json.OptStr(json, "gameVersion");
        string? loader = null, loaderVersion = null;
        if (json["baseModLoader"] is JsonObject baseLoader)
        {
            var id = Json.OptStr(baseLoader, "name");
            var mc = Json.OptStr(baseLoader, "minecraftVersion");
            if (string.IsNullOrEmpty(game)) game = mc;
            ParseCurseLoaderId(id, game, out loader, out loaderVersion);
            if (loader != null && string.IsNullOrEmpty(loaderVersion))
                loaderVersion = NormalizeLoaderVersion(loader, Json.OptStr(baseLoader, "forgeVersion"), game);
        }
        var source = "minecraftinstance.json";
        if (string.IsNullOrEmpty(game) || (loader == null && json["baseModLoader"] is JsonObject))
        {
            var manifest = Child(folder, "manifest.json", false);
            if (manifest != null && !IsLink(manifest))
            {
                FillFromCurseManifest(ReadJsonFile(manifest), ref game, ref loader, ref loaderVersion);
                source += " + manifest.json";
            }
        }
        return Build(folder, folder, name, game, loader, loaderVersion, "curseforge", source);
    }

    static ExternalInstance ReadCurseForgeManifestOnly(string folder, string metaPath, JsonObject json)
    {
        string? game = null, loader = null, loaderVersion = null;
        FillFromCurseManifest(json, ref game, ref loader, ref loaderVersion);
        var name = Json.OptStr(json, "name");
        if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(folder);
        // Exportação/zip de modpack: o conteúdo fica em "overrides" (os mods listados por ID não vêm no pacote).
        var overrides = Child(folder, Json.OptStr(json, "overrides") ?? "overrides", true);
        var content = overrides != null && !IsLink(overrides) ? overrides : folder;
        var item = Build(folder, content, name, game, loader, loaderVersion, "curseforge", "manifest.json");
        if (item.Supported && json["files"] is JsonArray { Count: > 0 } files)
            return Clone(item, warning: Join(item.Warning, files.Count + " mods do manifest.json são referências do CurseForge e não são baixados; só o conteúdo de overrides é copiado."));
        return item;
    }

    static void FillFromCurseManifest(JsonObject json, ref string? game, ref string? loader, ref string? loaderVersion)
    {
        if (json["minecraft"] is not JsonObject mc) return;
        if (string.IsNullOrEmpty(game)) game = Json.OptStr(mc, "version");
        if (loader != null && !string.IsNullOrEmpty(loaderVersion)) return;
        if (mc["modLoaders"] is not JsonArray list || list.Count == 0) return;
        JsonObject? primary = null;
        foreach (var node in list)
        {
            if (node is not JsonObject entry) continue;
            if (entry["primary"] is JsonValue p && p.TryGetValue<bool>(out var isPrimary) && isPrimary) { primary = entry; break; }
            primary ??= entry;
        }
        if (primary != null) ParseCurseLoaderId(Json.OptStr(primary, "id"), game, out loader, out loaderVersion);
    }

    /// <summary>"forge-47.3.0", "neoforge-21.1.77", "fabric-0.16.14-1.21.1", "quilt-0.26.4" → loader e versão.</summary>
    public static void ParseCurseLoaderId(string? id, string? game, out string? loader, out string? loaderVersion)
    {
        loader = null; loaderVersion = null;
        if (string.IsNullOrWhiteSpace(id)) return;
        int split = id.IndexOf('-');
        if (split < 1 || split >= id.Length - 1) return;
        var kind = id[..split].ToLowerInvariant();
        if (kind is not ("forge" or "neoforge" or "fabric" or "quilt")) { loader = kind; loaderVersion = id[(split + 1)..]; return; }
        loader = kind;
        loaderVersion = NormalizeLoaderVersion(kind, id[(split + 1)..], game);
    }

    /// <summary>Remove o prefixo/sufixo da versão do Minecraft que alguns launchers colocam (ex.: "1.20.1-47.3.0", "0.16.14-1.21.1").</summary>
    public static string? NormalizeLoaderVersion(string? loader, string? version, string? game)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        var v = version.Trim();
        if (loader != null && v.StartsWith(loader + "-", StringComparison.OrdinalIgnoreCase)) v = v[(loader.Length + 1)..];
        if (!string.IsNullOrEmpty(game))
        {
            if (v.StartsWith(game + "-", StringComparison.Ordinal)) v = v[(game.Length + 1)..];
            if (v.EndsWith("-" + game, StringComparison.Ordinal)) v = v[..^(game.Length + 1)];
        }
        return v.Length == 0 ? null : v;
    }

    static ExternalInstance ReadModrinthLegacy(string folder, string metaPath)
    {
        // Modrinth App até 0.7 (profile.json com "metadata"); aceita também o formato plano usado nos testes do PR #1.
        var json = ReadJsonFile(metaPath);
        var meta = json["metadata"] as JsonObject ?? json;
        var name = Json.OptStr(meta, "name");
        var game = Json.OptStr(meta, "game_version");
        var loader = Json.OptStr(meta, "loader");
        string? lv = meta["loader_version"] is JsonObject lvo ? Json.OptStr(lvo, "id") : Json.OptStr(meta, "loader_version");
        return FromModrinth(folder, new ModrinthMeta(name ?? Path.GetFileName(folder), game, loader, lv, "profile.json"));
    }

    static ExternalInstance FromModrinth(string folder, ModrinthMeta meta)
    {
        string? loader = meta.Loader?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(loader) || loader is "vanilla" or "minecraft") loader = null;
        var lv = loader == null ? null : NormalizeLoaderVersion(loader, meta.LoaderVersion, meta.Game);
        if (lv is "stable" or "latest") lv = null;
        return Build(folder, folder, meta.Name, meta.Game, loader, lv, "modrinth", meta.Source);
    }

    static DiscoverContext LoadModrinthContext(string path)
    {
        var context = new DiscoverContext();
        // app.db fica na raiz do Modrinth App; aceita escolher a raiz, a pasta profiles ou um perfil.
        foreach (var dir in new[] { path, Path.GetDirectoryName(path), Path.GetDirectoryName(Path.GetDirectoryName(path) ?? "") })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            var db = Child(dir, "app.db", false);
            if (db == null || IsLink(db)) continue;
            var profiles = Child(dir, "profiles", true);
            context.ProfilesDir = profiles != null && !IsLink(profiles) ? profiles : Path.Combine(dir, "profiles");
            try { context.Modrinth = ReadModrinthDatabase(db); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            { context.DatabaseError = ex.Message; }
            break;
        }
        return context;
    }

    /// <summary>
    /// Lê o app.db do Modrinth App com o leitor SQLite gerenciado (SqliteReader): arquivo e WAL abertos só para
    /// leitura, sem biblioteca nativa e sem nenhum lock/escrita na origem, mesmo com o app aberto.
    /// Suporta o esquema "instances + instance_content_sets" (2026+) e a tabela "profiles" (2024–2026).
    /// </summary>
    static Dictionary<string, ModrinthMeta> ReadModrinthDatabase(string dbPath)
    {
        var result = new Dictionary<string, ModrinthMeta>(StringComparer.Ordinal);
        var reader = SqliteReader.Open(dbPath, DatabaseLimit);
        var tables = reader.Tables();
        static string? S(Dictionary<string, object?> row, string column) => row.TryGetValue(column, out var v) ? v?.ToString() : null;
        void Add(string? relative, string? name, string? game, string? loader, string? lv, string source)
        {
            if (string.IsNullOrEmpty(relative) || relative.Contains('/') || relative is "." or ".." || result.Count >= 10_000) return;
            result[relative] = new ModrinthMeta(name ?? relative, game, loader, lv, source);
        }
        if (tables.TryGetValue("instances", out var instances) && tables.TryGetValue("instance_content_sets", out var sets))
        {
            var byId = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
            foreach (var set in reader.Table(sets)) if (S(set, "id") is { } id) byId[id] = set;
            foreach (var row in reader.Table(instances))
            {
                var applied = S(row, "applied_content_set_id");
                var set = applied != null && byId.TryGetValue(applied, out var s) && S(s, "instance_id") == S(row, "id") ? s : null;
                Add(S(row, "path"), S(row, "name"), set == null ? null : S(set, "game_version"), set == null ? null : S(set, "loader"), set == null ? null : S(set, "loader_version"), "app.db (instances)");
            }
        }
        else if (tables.TryGetValue("profiles", out var profiles))
        {
            foreach (var row in reader.Table(profiles))
                Add(S(row, "path"), S(row, "name"), S(row, "game_version"), S(row, "mod_loader"), S(row, "mod_loader_version"), "app.db (profiles)");
        }
        else throw new InvalidDataException("app.db sem tabela de instâncias conhecida.");
        return result;
    }

    static ExternalInstance Build(string folder, string content, string? name, string? game, string? loader, string? loaderVersion, string provider, string source)
    {
        loader = string.IsNullOrWhiteSpace(loader) ? null : loader.Trim().ToLowerInvariant();
        loaderVersion = loader == null ? null : loaderVersion;
        game = game?.Trim() ?? "";
        var unsupported = CompatibilityMessage(game, loader, loaderVersion);
        string? warning = null;
        if (unsupported == null && !Versions.LinuxSupportsLoader(loader))
            warning = Versions.LoaderName(loader) + " não roda na edição Linux: a instância é importada (mods, configs e mundos ficam prontos), mas o botão Jogar fica desativado.";
        return new ExternalInstance
        {
            SourcePath = folder, ContentPath = content, Name = SanitizeName(name), GameVersion = game, Loader = loader, LoaderVersion = loaderVersion,
            Provider = provider, MetadataSource = source, UnsupportedReason = unsupported, Warning = warning
        };
    }

    static ExternalInstance Clone(ExternalInstance s, string? warning) => new()
    {
        SourcePath = s.SourcePath, ContentPath = s.ContentPath, Name = s.Name, GameVersion = s.GameVersion, Loader = s.Loader, LoaderVersion = s.LoaderVersion,
        Provider = s.Provider, MetadataSource = s.MetadataSource, UnsupportedReason = s.UnsupportedReason, Warning = warning
    };

    static string? Join(string? a, string b) => string.IsNullOrEmpty(a) ? b : a + " " + b;

    /// <summary>Mesmas regras do Windows (Versions.CompatibleLoader), com mensagens para a lista.</summary>
    public static string? CompatibilityMessage(string? game, string? loader, string? loaderVersion)
    {
        if (string.IsNullOrEmpty(game) || !Versions.Supports(game))
            return "Versão do Minecraft ausente ou não suportada (" + (string.IsNullOrEmpty(game) ? "?" : game) + "). O launcher aceita releases a partir da 1.12.2.";
        if (loader == null) return null;
        if (loader is not ("fabric" or "quilt" or "forge" or "neoforge")) return "Loader não reconhecido: " + loader + ".";
        if (!Versions.LoaderGameSupported(loader, game))
            return loader == "forge" ? "Forge só é suportado no Minecraft 1.20.1 neste launcher (detectado: " + game + ")."
                 : "NeoForge só é suportado no Minecraft 1.21.1 neste launcher (detectado: " + game + ").";
        if (string.IsNullOrEmpty(loaderVersion)) return "Versão do " + Versions.LoaderName(loader) + " ausente nos metadados.";
        if (!Versions.CompatibleLoader(loader, game, loaderVersion))
            return "Versão do " + Versions.LoaderName(loader) + " (" + loaderVersion + ") não é compatível com o Nerd Launcher nesta etapa.";
        return null;
    }

    public static string SanitizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Instância importada";
        var clean = new string(name.Where(c => !char.IsControl(c)).ToArray());
        clean = WhitespaceRegex().Replace(clean.Trim(), " ");
        if (clean.Length == 0) clean = "Instância importada";
        if (clean.Length > 48) clean = clean[..48].TrimEnd();
        return clean;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex WhitespaceRegex();

    /// <summary>Evita duas instâncias com o mesmo nome: "Survival", "Survival (2)", ...</summary>
    public static string UniqueName(string desired, IEnumerable<string> existing)
    {
        var used = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        var name = SanitizeName(desired);
        if (!used.Contains(name)) return name;
        for (int n = 2; n < 10_000; n++)
        {
            var suffix = " (" + n + ")";
            var candidate = (name.Length + suffix.Length > 48 ? name[..(48 - suffix.Length)].TrimEnd() : name) + suffix;
            if (!used.Contains(candidate)) return candidate;
        }
        throw new IOException("Não foi possível criar um nome único para a instância.");
    }

    static JsonObject ReadJsonFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length <= 0 || info.Length > MetaLimit) throw new InvalidDataException("Metadados da instância inválidos ou muito grandes.");
        var bytes = File.ReadAllBytes(path);
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var text = SafeFs.Utf8.GetString(bytes, offset, bytes.Length - offset);
        return JsonNode.Parse(text, null, new JsonDocumentOptions { MaxDepth = 64, AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject
            ?? throw new InvalidDataException("Metadados sem objeto JSON.");
    }

    // ---------------- cópia ----------------

    sealed class CopyPlan
    {
        public readonly List<string> Directories = new();
        public readonly List<(string Source, string Relative, long Size)> Files = new();
        public readonly List<string> Ignored = new();
        public readonly List<string> Skipped = new();
        public long Bytes;
    }

    public static bool ShouldIgnoreTop(string name)
        => string.IsNullOrEmpty(name) || name.StartsWith("nerd-", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".nerd-", StringComparison.OrdinalIgnoreCase) ||
           name.StartsWith("win_event", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
           IgnoredTops.Contains(name, StringComparer.OrdinalIgnoreCase);

    static string CanonicalTop(string name) => KnownContent.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name;

    /// <summary>
    /// Lista tudo o que será copiado antes de copiar (progresso real e limites checados antes de escrever).
    /// Links simbólicos: um link de ARQUIVO cujo destino real fica dentro da origem é copiado como arquivo comum;
    /// links de pasta e links que apontam para fora da origem são pulados e relatados.
    /// </summary>
    static CopyPlan BuildPlan(string contentRoot, string boundary, bool topLevelFilter, CancellationToken token)
    {
        var plan = new CopyPlan();
        var destinations = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<(string Dir, string Rel)>();

        void Visit(string entry, string relative)
        {
            token.ThrowIfCancellationRequested();
            var leaf = Path.GetFileName(entry);
            if (string.Equals(leaf, "session.lock", StringComparison.OrdinalIgnoreCase)) return;
            FileSystemInfo info = new FileInfo(entry);
            string? link = null;
            try { link = info.LinkTarget; } catch (IOException) { }
            string source = entry;
            if (link != null)
            {
                string real;
                try { real = RealPath(entry); } catch (IOException) { plan.Skipped.Add(relative + " (link simbólico quebrado ou em ciclo)"); return; }
                if (!Inside(boundary, real)) { plan.Skipped.Add(relative + " (link simbólico para fora da origem)"); return; }
                if (Directory.Exists(real)) { plan.Skipped.Add(relative + " (link simbólico de pasta)"); return; }
                if (!File.Exists(real)) { plan.Skipped.Add(relative + " (link simbólico quebrado)"); return; }
                source = real;
            }
            if (link == null && Directory.Exists(entry))
            {
                if (!destinations.Add(relative + "/")) { plan.Skipped.Add(relative + " (conflito de maiúsculas/minúsculas, mesclado)"); }
                else plan.Directories.Add(relative);
                stack.Push((entry, relative));
                return;
            }
            var file = new FileInfo(source);
            if (!file.Exists) return;
            if ((file.UnixFileMode & UnixFileMode.None) != 0) return;
            if (!destinations.Add(relative)) { plan.Skipped.Add(relative + " (conflito de maiúsculas/minúsculas, mantido o primeiro)"); return; }
            plan.Files.Add((source, relative, file.Length));
            plan.Bytes += file.Length;
            if (plan.Files.Count > MaxFiles || plan.Bytes > TotalLimit) throw new IOException("A instância excede o limite de importação (" + MaxFiles + " arquivos ou " + (TotalLimit >> 30) + " GiB).");
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(contentRoot).OrderBy(e => e, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(entry);
            if (topLevelFilter && ShouldIgnoreTop(name)) { plan.Ignored.Add(name); continue; }
            Visit(entry, topLevelFilter ? CanonicalTop(name) : name);
        }
        while (stack.Count > 0)
        {
            var (dir, rel) = stack.Pop();
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir).OrderBy(e => e, StringComparer.Ordinal))
                Visit(entry, rel + "/" + Path.GetFileName(entry));
        }
        return plan;
    }

    static string DestinationPath(string destRoot, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(destRoot, Path.Combine(relative.Split('/'))));
        if (!Inside(destRoot, full) || full == Path.TrimEndingDirectorySeparator(destRoot)) throw new InvalidDataException("Caminho fora da pasta de importação: " + relative);
        return full;
    }

    static void CopyReadOnly(string source, string dest)
    {
        // Origem aberta só para leitura e compartilhada (o outro launcher pode estar aberto).
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
        input.CopyTo(output, 1 << 20);
    }

    static (int Files, long Bytes) Execute(CopyPlan plan, string destRoot, Action<ImportProgress>? progress, CancellationToken token)
    {
        foreach (var dir in plan.Directories) Directory.CreateDirectory(DestinationPath(destRoot, dir));
        int files = 0; long bytes = 0; var last = DateTime.MinValue;
        foreach (var (source, relative, size) in plan.Files)
        {
            token.ThrowIfCancellationRequested();
            var dest = DestinationPath(destRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            var temp = dest + "." + Guid.NewGuid().ToString("N")[..8] + ".part";
            try
            {
                CopyReadOnly(source, temp);
                if (new FileInfo(temp).Length != size) throw new IOException("O arquivo mudou durante a cópia: " + relative + " (feche o outro launcher e tente de novo).");
                try { File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(source)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                File.Move(temp, dest, false);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            files++; bytes += size;
            if (progress != null && (DateTime.UtcNow - last).TotalMilliseconds > 100 || files == plan.Files.Count)
            {
                last = DateTime.UtcNow;
                progress?.Invoke(new ImportProgress(files, plan.Files.Count, bytes, plan.Bytes, "Copiando " + files + " de " + plan.Files.Count + " arquivos"));
            }
        }
        return (files, bytes);
    }

    /// <summary>Lista o que seria copiado, sem copiar nada (usado por --import --dry-run e pela tela).</summary>
    public static (int Files, long Bytes, List<string> Ignored, List<string> Skipped) Preview(ExternalInstance source, CancellationToken token = default)
    {
        var plan = BuildPlan(source.ContentPath, source.SourcePath, true, token);
        return (plan.Files.Count, plan.Bytes, plan.Ignored, plan.Skipped);
    }

    /// <summary>
    /// Copia a instância para root/instances/&lt;versão&gt;/&lt;novo id&gt; (pasta temporária + rename atômico) e devolve a
    /// Instance pronta para o profiles.json. A origem só é lida.
    /// </summary>
    public static ImportResult ImportInstance(string root, ExternalInstance source, int memory, IEnumerable<string> existingNames,
        Action<ImportProgress>? progress = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Supported) throw new InvalidOperationException(source.UnsupportedReason);
        if (!Preferences.MemoryValid(memory)) throw new ArgumentException("Memória inválida (1024 a 16384 MiB, passos de 256).");
        if (!Directory.Exists(source.ContentPath)) throw new DirectoryNotFoundException("A pasta de origem não existe mais: " + source.ContentPath);

        progress?.Invoke(new ImportProgress(0, 0, 0, 0, "Listando arquivos de " + source.Name + "..."));
        var plan = BuildPlan(source.ContentPath, source.SourcePath, true, token);

        var id = Guid.NewGuid().ToString("N");
        var parent = SafeFs.SafePath(root, "instances/" + source.GameVersion);
        var target = SafeFs.SafePath(root, "instances/" + source.GameVersion + "/" + id);
        var stage = SafeFs.SafePath(root, "instances/" + source.GameVersion + "/" + id + ".import-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(parent);
        SafeFs.RejectLinkedPath(parent, root);
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("Destino de importação já existe.");
        (int Files, long Bytes) copied;
        try
        {
            Directory.CreateDirectory(stage);
            copied = Execute(plan, stage, progress, token);
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, target);
        }
        catch
        {
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
        var instance = new Instance
        {
            Id = id, Name = UniqueName(source.Name, existingNames), GameVersion = source.GameVersion, Loader = source.Loader,
            LoaderVersion = source.LoaderVersion, Memory = memory
        };
        progress?.Invoke(new ImportProgress(copied.Files, plan.Files.Count, copied.Bytes, plan.Bytes, "Importada: " + instance.Name));
        return new ImportResult { Instance = instance, Directory = target, Files = copied.Files, Bytes = copied.Bytes, Ignored = plan.Ignored, Skipped = plan.Skipped };
    }

    // ---------------- só mundos ----------------

    /// <summary>
    /// Copia mundos para uma instância existente. Aceita a pasta saves, uma pasta de mundo (com level.dat) ou uma
    /// instância inteira (usa a saves dela). Nomes repetidos ganham " (2)". Devolve os nomes criados.
    /// </summary>
    public static List<string> ImportWorlds(string sourcePath, string destinationGameDir, Action<string>? report = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(destinationGameDir)) throw new ArgumentException("Pastas de mundos inválidas.");
        var source = RealPath(Path.GetFullPath(ExpandHome(sourcePath)));
        var destRoot = Path.GetFullPath(destinationGameDir);
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Pasta de origem não encontrada: " + source);
        Directory.CreateDirectory(destRoot);

        var worlds = new List<string>();
        if (Child(source, "level.dat", false) != null) worlds.Add(source);
        else
        {
            var saves = Child(source, "saves", true) ?? source;
            foreach (var dir in Directory.EnumerateDirectories(saves).OrderBy(d => d, StringComparer.Ordinal))
                if (!IsLink(dir) && Child(dir, "level.dat", false) != null) worlds.Add(dir);
        }
        if (worlds.Count == 0) throw new InvalidDataException("Nenhum mundo (level.dat) encontrado. Selecione a pasta saves, uma pasta de mundo ou uma instância.");

        var savesDest = Child(destRoot, "saves", true) ?? Path.Combine(destRoot, "saves");
        Directory.CreateDirectory(savesDest);
        if (IsLink(savesDest)) throw new InvalidDataException("A pasta saves de destino é um link simbólico.");
        var created = new List<string>();
        foreach (var world in worlds)
        {
            token.ThrowIfCancellationRequested();
            var name = UniqueWorldName(savesDest, Path.GetFileName(world));
            var dest = Path.Combine(savesDest, name);
            var stage = Path.Combine(savesDest, "." + Guid.NewGuid().ToString("N")[..8] + ".part");
            try
            {
                Directory.CreateDirectory(stage);
                var plan = BuildPlan(world, world, false, token);
                Execute(plan, stage, null, token);
                Directory.Move(stage, dest);
            }
            finally { if (Directory.Exists(stage)) try { Directory.Delete(stage, true); } catch (IOException) { } }
            created.Add(name);
            report?.Invoke("Mundo copiado: " + name);
        }
        report?.Invoke("Mundos importados: " + created.Count);
        return created;
    }

    public static string UniqueWorldName(string savesDest, string desired)
    {
        var safe = SanitizeWorldFolderName(desired);
        var candidate = safe;
        for (int n = 2; Directory.Exists(Path.Combine(savesDest, candidate)) || File.Exists(Path.Combine(savesDest, candidate)); n++)
        {
            if (n > 1000) throw new IOException("Não foi possível criar um nome único para o mundo.");
            var suffix = " (" + n + ")";
            candidate = (safe.Length + suffix.Length > 64 ? safe[..Math.Max(1, 64 - suffix.Length)] : safe) + suffix;
        }
        return candidate;
    }

    /// <summary>Mantém acentos e espaços; troca só caracteres inválidos no Windows, para a pasta continuar portátil.</summary>
    public static string SanitizeWorldFolderName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "world";
        var b = new StringBuilder();
        foreach (var c in name.Trim()) b.Append(c < 32 || "<>:\"|?*/\\".Contains(c) ? '_' : c);
        var result = b.ToString().TrimEnd('.', ' ');
        if (result.Length == 0 || result.StartsWith('.')) result = "world" + result;
        if (result.Length > 64) result = result[..64].TrimEnd('.', ' ');
        return result;
    }
}
