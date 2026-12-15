using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;

namespace NerdLauncher.Core.Game;

/// <summary>
/// Porte do ForgeLoaders.cs (Windows) para Linux: Forge 1.20.1 (47.x) e NeoForge 1.21.1 (21.1.x).
/// Baixa o instalador oficial com SHA-1 do próprio Maven, confere install_profile.json/version.json,
/// pré-baixa e verifica as bibliotecas dos processors, executa o instalador oficial em modo texto
/// (--installClient) com o Java da Mojang para Linux numa pasta própria e monta classpath/JVM args
/// trocando ${classpath_separator} por ':' (Path.PathSeparator).
/// </summary>
public static class ForgeLoaders
{
    public const string BootstrapMain = "cpw.mods.bootstraplauncher.BootstrapLauncher";

    public static string Maven(string loader) => loader switch
    {
        "forge" => "https://maven.minecraftforge.net/net/minecraftforge/forge/",
        "neoforge" => "https://maven.neoforged.net/releases/net/neoforged/neoforge/",
        _ => throw new IOException("Loader inválido.")
    };

    static string[] Hosts(string loader) => new[] { new Uri(Maven(loader)).Host, "libraries.minecraft.net", "maven.minecraftforge.net", "maven.neoforged.net" };

    /// <summary>Id do perfil gerado pelo instalador (igual ao Windows).</summary>
    public static string ProfileId(string loader, string game, string version) => loader == "forge" ? game + "-forge-" + version : "neoforge-" + version;

    public static string InstallerUrl(string loader, string game, string version)
    {
        var artifact = loader == "forge" ? game + "-" + version : version;
        return Maven(loader) + artifact + "/" + loader + "-" + artifact + "-installer.jar";
    }

    /// <summary>Lê o maven-metadata.xml (sem DTD) e devolve as versões compatíveis, estáveis primeiro.</summary>
    public static string[] ParseVersions(string loader, string game, byte[] xml)
    {
        if (!Versions.LoaderGameSupported(loader, game) || !Versions.ForgeFamily(loader)) return Array.Empty<string>();
        var doc = new XmlDocument { XmlResolver = null };
        using (var ms = new MemoryStream(xml))
        using (var reader = XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 }))
        {
            try { doc.Load(reader); }
            catch (XmlException ex) { throw new InvalidDataException("maven-metadata.xml inválido.", ex); }
        }
        var list = new List<string>();
        foreach (XmlNode item in doc.SelectNodes("/metadata/versioning/versions/version")!)
        {
            var value = item.InnerText;
            if (loader == "forge")
            {
                if (!value.StartsWith(game + "-", StringComparison.Ordinal)) continue;
                value = value[(game.Length + 1)..];
            }
            if (Versions.CompatibleLoader(loader, game, value)) list.Add(value);
        }
        return list.Distinct().OrderBy(x => x.Contains('-') ? 1 : 0).ThenByDescending(Versions.Rank).ToArray();
    }

    public static async Task<string[]> AvailableVersions(string loader, string game, CancellationToken token = default)
    {
        if (!Versions.LoaderGameSupported(loader, game)) return Array.Empty<string>();
        var repo = Maven(loader);
        return ParseVersions(loader, game, await SafeHttp.Fetch(repo + "maven-metadata.xml", new[] { new Uri(repo).Host }, 4 * 1024 * 1024, token));
    }

    /// <summary>Caminho Maven, aceitando o sufixo @zip usado pelos processors (mcp_config/neoform).</summary>
    internal static string ProcessorPath(string coordinate)
        => coordinate.EndsWith("@zip", StringComparison.Ordinal)
            ? Path.ChangeExtension(LoaderProfiles.MavenPath(coordinate[..^4]), ".zip")
            : LoaderProfiles.MavenPath(coordinate);

    /// <summary>Expande as variáveis do version.json para Linux. Variável desconhecida = erro (nada passa cru para a JVM).</summary>
    public static List<string> ExpandJvm(JsonArray flags, string libraryDirectory, string versionName)
    {
        var result = new List<string>();
        foreach (var raw in flags)
        {
            if (raw is not JsonValue v || !v.TryGetValue<string>(out var flag)) throw new IOException("Argumento JVM Forge/NeoForge não suportado.");
            flag = flag.Replace("${library_directory}", libraryDirectory).Replace("${classpath_separator}", Path.PathSeparator.ToString()).Replace("${version_name}", versionName);
            if (flag.Contains("${")) throw new IOException("Argumento JVM com variável desconhecida: " + flag);
            result.Add(flag);
        }
        return result;
    }

    public static List<string> GameArguments(JsonArray values)
    {
        var result = new List<string>();
        foreach (var raw in values)
        {
            if (raw is not JsonValue v || !v.TryGetValue<string>(out var value) || value.Contains("${")) throw new IOException("Argumento de jogo Forge/NeoForge não suportado.");
            result.Add(value);
        }
        return result;
    }

    static string ReadZipText(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        if (entry == null || entry.Length < 1 || entry.Length > 8 * 1024 * 1024) throw new IOException("Metadados do instalador inválidos: " + name);
        using var reader = new StreamReader(entry.Open(), SafeFs.Utf8);
        return reader.ReadToEnd();
    }

    static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        return SafeFs.Hex(System.Security.Cryptography.SHA256.HashData(s));
    }

    internal static string GeneratedArtifact(JsonObject data, string name, string install)
    {
        var value = Json.Str(Json.Obj(data, name), "client");
        if (value.Length < 3 || value[0] != '[' || value[^1] != ']') throw new IOException("Saída do instalador inválida.");
        return SafeFs.SafePath(install, "libraries/" + LoaderProfiles.MavenPath(value[1..^1]));
    }

    static void VerifyGenerated(JsonObject data, string key, string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < 1024 || new FileInfo(path).Length > 256L * 1024 * 1024) throw new IOException("O instalador não gerou " + key + ".");
        if (data[key + "_SHA"] is JsonObject sha)
        {
            var hash = Json.Str(sha, "client").Trim('\'', '"').ToLowerInvariant();
            if (!Regex.IsMatch(hash, @"\A[a-f0-9]{40}\z") || !SafeFs.Valid(path, hash, null)) throw new IOException("Hash da saída " + key + " não confere.");
        }
    }

    static async Task DownloadLibraries(JsonArray libs, string install, string[] allowed, bool processor, Action<int>? progress, List<string>? output, CancellationToken token)
    {
        if (libs.Count < 1 || libs.Count > 250) throw new IOException("Lista de bibliotecas Forge/NeoForge inválida.");
        int done = 0;
        foreach (var raw in libs)
        {
            token.ThrowIfCancellationRequested();
            var lib = Json.Obj(raw);
            if (!GameInstaller.LinuxLibrary(lib)) continue;
            var spec = Json.Obj(Json.Obj(lib, "downloads"), "artifact");
            var coord = Json.Str(lib, "name"); var relative = Json.Str(spec, "path");
            if (relative != (processor ? ProcessorPath(coord) : LoaderProfiles.MavenPath(coord))) throw new IOException("Caminho de biblioteca não corresponde à coordenada: " + coord);
            var path = SafeFs.SafePath(install, "libraries/" + relative);
            await SafeHttp.Download(Json.Str(spec, "url"), path, Json.Str(spec, "sha1").ToLowerInvariant(), Json.Long(spec, "size"), allowed, 256L * 1024 * 1024, token);
            output?.Add(path);
            progress?.Invoke(++done);
        }
    }

    static bool ReceiptMatches(TrustedCache cache, string purpose, string installerDigest, string[] generated)
    {
        try
        {
            var bytes = cache.Read(purpose, 4096); if (bytes == null) return false;
            var lines = SafeFs.Utf8.GetString(bytes).Split('\n');
            return lines.Length == generated.Length + 1 && lines[0] == installerDigest && generated.Select((p, i) => File.Exists(p) && Sha256(p) == lines[i + 1]).All(x => x);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { return false; }
    }

    /// <summary>Linha de comando do instalador oficial (separada para teste): modo texto, sem GUI, pasta própria.</summary>
    public static IReadOnlyList<string> InstallerArguments(string installer, string install)
        => new[] { "-Djava.awt.headless=true", "-jar", installer, "--installClient", install };

    static void RunOfficialInstaller(string java, string installer, string install, Action<string> report, CancellationToken token)
    {
        var start = new ProcessStartInfo(java) { WorkingDirectory = install, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in InstallerArguments(installer, install)) start.ArgumentList.Add(a);
        foreach (var variable in new[] { "_JAVA_OPTIONS", "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS" }) start.Environment.Remove(variable);
        using var output = new StreamWriter(SafeFs.SafePath(install, "nerd-installer.log"), false, SafeFs.Utf8);
        using var process = new Process { StartInfo = start };
        long written = 0;
        DataReceivedEventHandler log = (_, e) =>
        {
            if (e.Data == null) return;
            lock (output) { if (written < 4 * 1024 * 1024) { output.WriteLine(e.Data); written += e.Data.Length + 1; } }
        };
        process.OutputDataReceived += log; process.ErrorDataReceived += log;
        if (!process.Start()) throw new IOException("Não foi possível iniciar o instalador oficial.");
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        var watch = Stopwatch.StartNew(); int last = -1;
        try
        {
            while (!process.WaitForExit(250))
            {
                token.ThrowIfCancellationRequested();
                int seconds = (int)watch.Elapsed.TotalSeconds;
                if (seconds > 900) throw new IOException("Tempo limite do instalador atingido.");
                if (seconds / 10 != last) { last = seconds / 10; report("Executando processadores oficiais do loader · " + seconds + "s"); }
            }
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException("Instalador encerrou com código " + process.ExitCode + ". Consulte " + Path.Combine(install, "nerd-installer.log") + ".");
        }
        catch
        {
            try { if (!process.HasExited) { process.Kill(true); process.WaitForExit(); } } catch (InvalidOperationException) { }
            throw;
        }
    }

    public static async Task<LoaderProfile> Prepare(string root, TrustedCache cache, string game, string loader, string version, string java,
        string client, string metadata, Action<string> report, CancellationToken token)
    {
        if (!Versions.ForgeFamily(loader) || !Versions.CompatibleLoader(loader, game, version)) throw new IOException("Versão Forge/NeoForge incompatível.");
        var install = SafeFs.SafePath(root, "loaders/" + loader + "/" + game + "/" + version);
        Directory.CreateDirectory(install);
        var id = ProfileId(loader, game, version);
        var url = InstallerUrl(loader, game, version);
        var allowed = Hosts(loader);
        var installer = SafeFs.SafePath(install, "installer.jar");
        // O SHA-1 vem do próprio Maven oficial por HTTPS (e fica selado no TrustedCache); recibo local não autoriza executar nada.
        var checksum = Regex.Match(System.Text.Encoding.ASCII.GetString(await cache.Fetch("forge-installer-sha1", url + ".sha1", allowed, 4096, token)).Trim(), @"\A([a-fA-F0-9]{40})(?:\s|$)");
        if (!checksum.Success) throw new IOException("Checksum do instalador ausente.");
        var hash = checksum.Groups[1].Value.ToLowerInvariant();
        report("Baixando o instalador oficial do " + Versions.LoaderName(loader) + " " + version + ".");
        await SafeHttp.Download(url, installer, hash, null, allowed, 128L * 1024 * 1024, token);
        JsonObject profile, data; JsonArray processorLibraries;
        using (var zip = ZipFile.OpenRead(installer))
        {
            profile = Json.Parse(SafeFs.Utf8.GetBytes(ReadZipText(zip, "version.json")));
            var meta = Json.Parse(SafeFs.Utf8.GetBytes(ReadZipText(zip, "install_profile.json")));
            if (Json.Str(meta, "minecraft") != game || Json.Str(meta, "version") != id) throw new IOException("Instalador não corresponde à versão do Minecraft.");
            data = Json.Obj(meta, "data"); processorLibraries = Json.Arr(meta, "libraries");
        }
        var main = Json.Str(profile, "mainClass");
        if (Json.Str(profile, "id") != id || Json.Str(profile, "inheritsFrom") != game || main != BootstrapMain) throw new IOException("Formato de perfil Forge/NeoForge não suportado.");
        string[] generated = { GeneratedArtifact(data, "PATCHED", install), GeneratedArtifact(data, "MC_EXTRA", install) };
        var receipt = "forge-generated:" + loader + ":" + game + ":" + version;
        var digest = Sha256(installer);
        report("Verificando bibliotecas dos processadores.");
        await DownloadLibraries(processorLibraries, install, allowed, true, null, null, token);
        if (!ReceiptMatches(cache, receipt, digest, generated))
        {
            var vanilla = SafeFs.SafePath(install, "versions/" + game);
            Directory.CreateDirectory(vanilla);
            File.Copy(client, SafeFs.SafePath(vanilla, game + ".jar"), true);
            File.Copy(metadata, SafeFs.SafePath(vanilla, game + ".json"), true);
            // Sandbox do instalador: sem perfis pessoais, só o que ele precisa para aceitar a pasta.
            SafeFs.AtomicText(SafeFs.SafePath(install, "launcher_profiles.json"), "{\"profiles\":{},\"settings\":{}}");
            report("Instalando " + Versions.LoaderName(loader) + " " + version + " em pasta própria.");
            if (!SafeFs.Valid(installer, hash, null)) throw new IOException("Integridade do instalador alterada.");
            await Task.Run(() => RunOfficialInstaller(java, installer, install, report, token), token);
            if (!File.Exists(SafeFs.SafePath(install, "versions/" + id + "/" + id + ".json"))) throw new IOException("O instalador não produziu o perfil do cliente.");
            VerifyGenerated(data, "PATCHED", generated[0]); VerifyGenerated(data, "MC_EXTRA", generated[1]);
            cache.Write(receipt, SafeFs.Utf8.GetBytes(string.Join("\n", new[] { digest }.Concat(generated.Select(Sha256)))), 4096);
        }
        VerifyGenerated(data, "PATCHED", generated[0]); VerifyGenerated(data, "MC_EXTRA", generated[1]);
        var result = new LoaderProfile { Main = main, Id = id };
        var libs = Json.Arr(profile, "libraries");
        await DownloadLibraries(libs, install, allowed, false, n => report(Versions.LoaderName(loader) + " · bibliotecas " + n + "/" + libs.Count), result.Libraries, token);
        var args = Json.Obj(profile, "arguments");
        result.Jvm.AddRange(ExpandJvm(Json.Arr(args, "jvm"), Path.Combine(install, "libraries"), game));
        result.Game.AddRange(GameArguments(Json.Arr(args, "game")));
        return result;
    }
}
