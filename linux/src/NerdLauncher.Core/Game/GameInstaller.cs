using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NerdLauncher.Core.Auth;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;

namespace NerdLauncher.Core.Game;

/// <summary>Pedido de preparação de uma instância.</summary>
public sealed class LaunchRequest
{
    public required string Nickname { get; init; }
    public int Memory { get; init; } = 4096;
    public string? Java { get; init; }
    public string? InstanceId { get; init; }
    public string GameVersion { get; init; } = ProductInfo.DefaultGameVersion;
    public string? Loader { get; init; }
    public string? LoaderVersion { get; init; }
    public MinecraftAccount? Account { get; init; }
}

/// <summary>
/// Porte do Vanilla.Prepare do Windows para Linux: manifesto oficial, cliente, bibliotecas com regras
/// "os: linux", natives .so, assets, runtime Java Mojang linux, loaders Fabric/Quilt/Forge/NeoForge e montagem do
/// comando com classpath separado por ':' (Path.PathSeparator).
/// </summary>
public sealed partial class GameInstaller
{
    const string Manifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    static readonly string[] MojangMeta = { "piston-meta.mojang.com" };
    static readonly string[] MojangData = { "piston-meta.mojang.com", "piston-data.mojang.com", "libraries.minecraft.net", "resources.download.minecraft.net" };

    public string Root { get; }
    readonly TrustedCache cache;

    public GameInstaller(string root, TrustedCache cache)
    {
        if (root.Contains(Path.PathSeparator)) throw new IOException("A pasta do launcher não pode conter ':' (separador do classpath no Linux).");
        Root = Path.GetFullPath(root);
        this.cache = cache;
    }

    public static string OfflineId(string name)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        bytes[6] = (byte)((bytes[6] & 15) | 48);
        bytes[8] = (byte)((bytes[8] & 63) | 128);
        return SafeFs.Hex(bytes);
    }

    public string InstanceDirectory(string gameVersion, string instanceId) => SafeFs.SafePath(Root, "instances/" + gameVersion + "/" + instanceId);

    // ---------- regras de bibliotecas ----------

    /// <summary>Avalia "rules" do manifesto para Linux x86_64 (equivale ao WindowsLibrary do Windows).</summary>
    internal static bool LinuxLibrary(JsonObject library)
    {
        if (library["rules"] is not JsonArray rules) return true;
        bool allowed = false;
        foreach (var item in rules)
        {
            var rule = Json.Obj(item);
            if (rule.ContainsKey("features")) continue;
            if (rule["os"] is JsonObject os)
            {
                var name = Json.OptStr(os, "name");
                if (name != null && name != "linux") continue;
                var arch = Json.OptStr(os, "arch");
                if (arch != null && arch != "x86_64" && arch != "amd64") continue;
                if (os.ContainsKey("version")) continue;
            }
            allowed = Json.Str(rule, "action") == "allow";
        }
        return allowed;
    }

    /// <summary>Natives de outras arquiteturas (arm64/arm32/x86) que o manifesto lista para Linux.</summary>
    internal static bool ForeignNative(string coordinate)
        => Regex.IsMatch(coordinate, @":natives-(linux|windows|macos|osx)-(arm64|aarch_64|arm32|x86|i386|riscv64|ppc64le)\z")
           || Regex.IsMatch(coordinate, @":natives-(windows|macos|osx)\z");

    // ---------- metadados ----------

    async Task<JsonObject> ReadMetadata(string version, CancellationToken token)
    {
        var path = SafeFs.SafePath(Root, "versions/" + version + "/" + version + ".json");
        string hash, url;
        if (Versions.OfflineMetadata.TryGetValue(version, out var known) && SafeFs.Valid(path, known, null))
        {
            hash = known; url = "https://piston-meta.mojang.com/v1/packages/" + hash + "/" + version + ".json";
        }
        else
        {
            var bytes = await cache.Fetch("vanilla-version:" + version, Manifest, MojangMeta, 8 * 1024 * 1024, token);
            var record = Json.Arr(Json.Parse(bytes), "versions").Select(Json.Obj)
                .FirstOrDefault(i => Json.Str(i, "id") == version && Json.Str(i, "type") == "release")
                ?? throw new IOException("Versão ausente no catálogo oficial da Mojang.");
            hash = Json.Str(record, "sha1"); url = Json.Str(record, "url");
            SafeFs.AtomicText(SafeFs.SafePath(Root, "release-catalog.json"), SafeFs.Utf8.GetString(bytes));
        }
        await SafeHttp.Download(url, path, hash, null, MojangMeta, 2 * 1024 * 1024, token);
        var verified = File.ReadAllBytes(path);
        if (SafeFs.Hex(System.Security.Cryptography.SHA1.HashData(verified)) != hash) throw new InvalidDataException("Manifesto alterado após verificação.");
        var details = Json.Parse(verified);
        if (Json.Str(details, "id") != version || Json.Str(details, "type") != "release" || Json.Str(details, "mainClass") != "net.minecraft.client.main.Main")
            throw new InvalidDataException("O manifesto não corresponde ao Minecraft Vanilla " + version + ".");
        return details;
    }

    public async Task<string[]> Releases(bool update, CancellationToken token = default)
    {
        var path = Path.Combine(Root, "release-catalog.json");
        byte[] bytes;
        if (update) bytes = await SafeHttp.Fetch(Manifest, MojangMeta, 8 * 1024 * 1024, token);
        else if (File.Exists(path) && new FileInfo(path).Length <= 8 * 1024 * 1024) bytes = File.ReadAllBytes(path);
        else return (string[])Versions.IncludedReleases.Clone();
        var list = Json.Arr(Json.Parse(bytes), "versions").Select(Json.Obj).Where(i => Json.Str(i, "type") == "release")
            .Select(i => Json.Str(i, "id")).Where(Versions.Supports).Distinct().ToArray();
        if (list.Length == 0) throw new InvalidDataException("O catálogo não contém versões compatíveis.");
        if (update) SafeFs.AtomicText(path, SafeFs.Utf8.GetString(bytes));
        return list;
    }

    async Task Artifact(JsonObject spec, string path, CancellationToken token)
        => await SafeHttp.Download(Json.Str(spec, "url"), path, Json.Str(spec, "sha1"), Json.Long(spec, "size"), MojangData, 256L * 1024 * 1024, token);

    async Task<List<string>> PrepareLibraries(JsonObject details, string natives, CancellationToken token)
    {
        var files = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var classpath = new List<string>();
        var archives = new List<(string Path, string[] Exclude)>();
        foreach (var item in Json.Arr(details, "libraries"))
        {
            var library = Json.Obj(item);
            if (!LinuxLibrary(library)) continue;
            var coordinate = Json.Str(library, "name");
            if (ForeignNative(coordinate)) continue;
            if (library["downloads"] is not JsonObject downloads) continue;
            if (downloads["artifact"] is JsonObject artifact)
            {
                var relative = "libraries/" + Json.Str(artifact, "path");
                files[relative] = artifact;
                var path = SafeFs.SafePath(Root, relative);
                if (!classpath.Contains(path)) classpath.Add(path);
            }
            // Versões antigas (LWJGL 2 / 3 até 1.18) trazem os natives num "classifier" separado.
            if (library["natives"] is not JsonObject nativeMap || Json.OptStr(nativeMap, "linux") is not { } classifier) continue;
            var key = classifier.Replace("${arch}", "64");
            if (downloads["classifiers"] is not JsonObject classifiers || classifiers[key] is not JsonObject zip) continue;
            var zipRelative = "libraries/" + Json.Str(zip, "path");
            files[zipRelative] = zip;
            var exclude = library["extract"] is JsonObject ex && ex["exclude"] is JsonArray ea ? ea.Select(x => x?.GetValue<string>() ?? "").ToArray() : Array.Empty<string>();
            archives.Add((SafeFs.SafePath(Root, zipRelative), exclude));
        }
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = token },
            async (item, t) => await Artifact(item.Value, SafeFs.SafePath(Root, item.Key), t));
        foreach (var archive in archives.DistinctBy(a => a.Path)) ExtractNatives(archive.Path, natives, token);
        return classpath;
    }

    /// <summary>Extrai somente bibliotecas nativas Linux (.so) — no Windows eram .dll.</summary>
    internal static void ExtractNatives(string archive, string destination, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(archive);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.FullName.StartsWith("META-INF/", StringComparison.Ordinal) || !entry.Name.EndsWith(".so", StringComparison.Ordinal)) continue;
            total += entry.Length;
            if (entry.Length > 64 * 1024 * 1024L || total > 256 * 1024 * 1024L) throw new IOException("Pacote de bibliotecas nativas inválido.");
            var path = SafeFs.SafePath(destination, entry.Name);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var source = entry.Open())
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) source.CopyTo(file);
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    // ---------- preparação completa ----------

    public async Task<LaunchPlan> Prepare(LaunchRequest r, Action<string> report, CancellationToken token = default)
    {
        if (!Regex.IsMatch(r.Nickname, @"\A[A-Za-z0-9_]{3,16}\z") || r.Memory < 1024 || r.Memory > 16384)
            throw new ArgumentException("Escolha um apelido válido e RAM entre 1024 e 16384 MiB.");
        if (!Versions.Supports(r.GameVersion) || !Versions.CompatibleLoader(r.Loader, r.GameVersion, r.LoaderVersion))
            throw new ArgumentException("Versão ou loader incompatível.");
        if (!Versions.LinuxSupportsLoader(r.Loader))
            throw new NotSupportedException(Versions.LoaderName(r.Loader) + " não está disponível na edição Linux.");
        if (!Environment.Is64BitOperatingSystem || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("Esta versão requer Linux x86-64.");
        if (r.InstanceId != null && !Regex.IsMatch(r.InstanceId, @"\A[a-f0-9]{32}\z")) throw new ArgumentException("Identificador de instância inválido.");
        Directory.CreateDirectory(Root);
        // Lock de instalação: equivalente ao installation.lock do Windows (flock exclusivo).
        using var gate = new FileStream(SafeFs.SafePath(Root, "installation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        return await PrepareLocked(r, report, token);
    }

    async Task<LaunchPlan> PrepareLocked(LaunchRequest r, Action<string> report, CancellationToken token)
    {
        var gameVersion = r.GameVersion;
        report("Lendo a versão " + gameVersion + ".");
        var details = await ReadMetadata(gameVersion, token);
        var runtime = Json.Obj(details, "javaVersion");
        int major = (int)Json.Long(runtime, "majorVersion");
        string? java = r.Java;
        if (JavaRuntime.IsManaged(Root, java) || JavaRuntime.JavaMajor(java) != major) java = null;
        if (string.IsNullOrEmpty(java)) java = await JavaRuntime.Managed(Root, cache, Json.Str(runtime, "component"), major, report, token);
        else report("Usando Java externo selecionado. O runtime externo não é validado pelo manifesto Mojang.");

        var id = r.Account?.Id ?? OfflineId(r.Nickname);
        var game = InstanceDirectory(gameVersion, r.InstanceId ?? id);
        Directory.CreateDirectory(game);
        var natives = SafeFs.SafePath(Root, "natives/" + gameVersion);
        Directory.CreateDirectory(natives);
        report("Verificando o cliente e as bibliotecas de " + gameVersion + ".");
        var client = SafeFs.SafePath(Root, "versions/" + gameVersion + "/" + gameVersion + ".jar");
        await Artifact(Json.Obj(Json.Obj(details, "downloads"), "client"), client, token);
        var classpath = await PrepareLibraries(details, natives, token);
        LoaderProfile? modded = null;
        if (!string.IsNullOrEmpty(r.Loader))
        {
            modded = Versions.ForgeFamily(r.Loader)
                ? await ForgeLoaders.Prepare(Root, cache, gameVersion, r.Loader, r.LoaderVersion!, java, client,
                    SafeFs.SafePath(Root, "versions/" + gameVersion + "/" + gameVersion + ".json"), report, token)
                : await new LoaderProfiles(Root, cache).Prepare(gameVersion, r.Loader, r.LoaderVersion!, report, token);
            classpath = LoaderProfiles.MergeLibraries(classpath, modded.Libraries);
            Directory.CreateDirectory(Path.Combine(game, "mods"));
        }
        classpath.Add(client);

        var assets = SafeFs.SafePath(Root, "assets");
        var index = Json.Obj(details, "assetIndex");
        var indexId = Json.Str(index, "id");
        var relativeIndex = "assets/indexes/" + indexId + ".json";
        var indexPath = SafeFs.SafePath(Root, relativeIndex);
        if (Json.Long(index, "size") > 16 * 1024 * 1024) throw new IOException("O índice de recursos é grande demais.");
        await Artifact(index, indexPath, token);
        var objects = Json.Obj(Json.Parse(File.ReadAllBytes(indexPath)), "objects").Select(kv => Json.Obj(kv.Value))
            .GroupBy(s => Json.Str(s, "hash")).Select(g => g.First()).ToArray();
        int done = 0;
        report("Verificando recursos do jogo (0/" + objects.Length + ").");
        await Parallel.ForEachAsync(objects, new ParallelOptions { MaxDegreeOfParallelism = 12, CancellationToken = token }, async (spec, t) =>
        {
            var hash = Json.Str(spec, "hash");
            if (!Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z")) throw new IOException("Identificador de recurso inválido.");
            var suffix = hash[..2] + "/" + hash;
            await SafeHttp.Download("https://resources.download.minecraft.net/" + suffix, SafeFs.SafePath(Root, "assets/objects/" + suffix), hash,
                Json.Long(spec, "size"), MojangData, 64L * 1024 * 1024, t);
            int c = Interlocked.Increment(ref done);
            if (c % 250 == 0 || c == objects.Length) report("Recursos verificados: " + c + "/" + objects.Length + ".");
        });

        var args = new List<string> { "-Xmx" + r.Memory + "M", "-Dlog4j2.formatMsgNoLookups=true",
            "-Dminecraft.launcher.brand=" + ProductInfo.Brand, "-Dminecraft.launcher.version=" + ProductInfo.Version,
            "-Djava.library.path=" + natives, "-Djna.tmpdir=" + natives,
            "-Dorg.lwjgl.system.SharedLibraryExtractPath=" + natives, "-Dio.netty.native.workdir=" + natives };
        if (major >= 25) { args.Add("--enable-native-access=ALL-UNNAMED"); args.Add("--sun-misc-unsafe-memory-access=allow"); }
        if (details["logging"] is JsonObject logging && logging["client"] is JsonObject lc)
        {
            var log = Json.Obj(lc, "file");
            var target = SafeFs.SafePath(Root, "assets/log_configs/" + Json.Str(log, "id"));
            await Artifact(log, target, token);
            args.Add("-Dlog4j.configurationFile=" + target);
        }
        if (modded != null) args.AddRange(modded.Jvm);
        var cp = string.Join(Path.PathSeparator, classpath);
        var main = modded?.Main ?? "net.minecraft.client.main.Main";
        args.AddRange(new[] { "-cp", cp, main,
            "--username", r.Account?.Name ?? r.Nickname, "--version", modded?.Id ?? gameVersion, "--gameDir", game, "--assetsDir", assets,
            "--assetIndex", indexId, "--uuid", id, "--accessToken", r.Account?.AccessToken ?? "0", "--versionType", "release" });
        var modern = details["arguments"] is JsonObject a && a["game"] is JsonArray g ? g.Where(x => x is JsonValue).Select(x => x!.GetValue<string>()).ToArray() : Array.Empty<string>();
        if (modern.Length == 0 || modern.Contains("--userType")) args.AddRange(new[] { "--userType", r.Account == null ? "legacy" : "msa" });
        if (modern.Contains("--clientId")) args.AddRange(new[] { "--clientId", r.Account == null ? "" : MicrosoftAuth.ClientId });
        if (modern.Contains("--xuid")) args.AddRange(new[] { "--xuid", "" });
        if (modded != null) args.AddRange(modded.Game);
        token.ThrowIfCancellationRequested();
        SafeFs.AtomicText(Path.Combine(game, "nerd-installed.txt"), gameVersion + (modded == null ? "" : "|" + r.Loader + "|" + r.LoaderVersion));
        return new LaunchPlan { Java = java, Arguments = args, GameDirectory = game, Classpath = cp, MainClass = main, JavaMajor = major };
    }
}
