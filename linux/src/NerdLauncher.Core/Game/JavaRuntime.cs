using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;

namespace NerdLauncher.Core.Game;

/// <summary>
/// Java no Linux: usa o runtime oficial da Mojang (chave "linux" do catálogo java-runtime), verificado
/// arquivo a arquivo por SHA-1, igual ao Runtime.cs do Windows. Também detecta Java do sistema
/// (JAVA_HOME, PATH, /usr/lib/jvm) lendo o cabeçalho ELF x86-64 + arquivo "release", sem executar nada.
/// </summary>
public static partial class JavaRuntime
{
    const string RuntimeCatalog = "https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";
    static readonly string[] RuntimeHosts = { "piston-meta.mojang.com", "piston-data.mojang.com", "launcher.mojang.com", "launchermeta.mojang.com" };
    public const string Platform = "linux";

    sealed class Entry { public string Path = "", Type = "", Hash = "", Url = "", Source = ""; public long Size; public bool Executable; }

    public static bool IsManaged(string root, string? java)
        => !string.IsNullOrWhiteSpace(java) && Path.GetFullPath(java).StartsWith(Path.Combine(Path.GetFullPath(root), "runtime") + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    /// <summary>Confere se o arquivo é um executável ELF 64-bit x86-64 (equivale ao teste de PE x64 do Windows).</summary>
    internal static bool ElfX64(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < 64) return false;
        Span<byte> h = stackalloc byte[20];
        if (stream.Read(h) != 20) return false;
        return h[0] == 0x7f && h[1] == (byte)'E' && h[2] == (byte)'L' && h[3] == (byte)'F' && h[4] == 2 && h[5] == 1 &&
               (h[16] == 2 || h[16] == 3) && h[18] == 0x3e && h[19] == 0;
    }

    [GeneratedRegex(@"(?m)^JAVA_VERSION=""(?:1\.)?([0-9]{1,2})(?:[._+\-][A-Za-z0-9._+\-]+)?""\r?$")] private static partial Regex VersionRegex();
    [GeneratedRegex(@"(?mi)^OS_ARCH\s*=[^\r\n]*")] private static partial Regex ArchRegex();

    internal static int ParseRelease(string text)
    {
        var versions = VersionRegex().Matches(text);
        if (versions.Count != 1) return 0;
        var arch = ArchRegex().Matches(text);
        if (arch.Count > 1 || arch.Count == 1 && !Regex.IsMatch(arch[0].Value.TrimEnd('\r'), @"\AOS_ARCH=""(?:x86_64|amd64|x64)""\z", RegexOptions.IgnoreCase)) return 0;
        return int.TryParse(versions[0].Groups[1].Value, out var major) && major is >= 8 and <= 99 ? major : 0;
    }

    /// <summary>Versão principal de um java (0 se não reconhecido). Aceita links do sistema (ex.: /usr/bin/java → alternatives).</summary>
    public static int JavaMajor(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || Path.GetFileName(path) != "java" || !File.Exists(path)) return 0;
            var real = new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(path);
            var parent = Directory.GetParent(Path.GetDirectoryName(real)!);
            if (parent == null) return 0;
            var release = Path.Combine(parent.FullName, "release");
            if (!File.Exists(release) || new FileInfo(release).Length > 65536 || !ElfX64(real)) return 0;
            return ParseRelease(File.ReadAllText(release));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return 0; }
    }

    public static IEnumerable<string> Candidates()
    {
        var dirs = new List<string>();
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(home)) dirs.Add(Path.Combine(home, "bin"));
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries));
        foreach (var baseDir in new[] { "/usr/lib/jvm", "/usr/lib64/jvm", "/opt/java", Path.Combine(Platform == "linux" ? Environment.GetEnvironmentVariable("HOME") ?? "/" : "/", ".sdkman/candidates/java") })
        {
            try { if (Directory.Exists(baseDir)) dirs.AddRange(Directory.GetDirectories(baseDir).Select(d => Path.Combine(d, "bin"))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return dirs.Where(Path.IsPathRooted).Select(d => Path.Combine(d, "java")).Distinct();
    }

    public static string FindJava(int major = 0)
    {
        foreach (var path in Candidates())
        {
            int actual = JavaMajor(path);
            if (actual >= 8 && (major == 0 || major == actual)) return path;
        }
        return "";
    }

    static Dictionary<string, Entry> Entries(string folder, JsonObject files)
    {
        if (files.Count == 0 || files.Count > 15000) throw new InvalidDataException("Manifesto de runtime inválido.");
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        long total = 0;
        var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        foreach (var file in files)
        {
            var spec = Json.Obj(file.Value);
            var entry = new Entry { Path = SafeFs.SafePath(folder, file.Key), Type = Json.Str(spec, "type") };
            if (entries.ContainsKey(entry.Path)) throw new InvalidDataException("Entrada duplicada no runtime.");
            if (entry.Type == "file")
            {
                var raw = Json.Obj(Json.Obj(spec, "downloads"), "raw");
                entry.Size = Json.Long(raw, "size"); entry.Hash = Json.Str(raw, "sha1"); entry.Url = Json.Str(raw, "url");
                entry.Executable = Json.Bool(spec, "executable");
                if (entry.Size < 0 || entry.Size > 256L * 1024 * 1024 || !Regex.IsMatch(entry.Hash, @"\A[0-9a-f]{40}\z")) throw new InvalidDataException("Arquivo de runtime inválido.");
                total += entry.Size; if (total > 1200L * 1024 * 1024) throw new InvalidDataException("Runtime excede o limite de tamanho.");
            }
            else if (entry.Type == "link")
            {
                var relative = Json.Str(spec, "target");
                if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':') || relative.Contains('\\')) throw new InvalidDataException("Link de runtime inválido.");
                entry.Source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(entry.Path)!, relative));
                if (!entry.Source.StartsWith(top, StringComparison.Ordinal)) throw new InvalidDataException("Link fora do runtime.");
            }
            else if (entry.Type != "directory") throw new InvalidDataException("Entrada de runtime desconhecida.");
            entries.Add(entry.Path, entry);
        }
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        foreach (var entry in entries.Values)
        {
            for (var parent = Path.GetDirectoryName(entry.Path); parent != null && parent != rootPath; parent = Path.GetDirectoryName(parent))
                if (entries.TryGetValue(parent, out var ancestor) && ancestor.Type != "directory") throw new InvalidDataException("Conflito de caminho no runtime.");
            if (entry.Type == "link")
            {
                if (!entries.TryGetValue(entry.Source, out var source) || source.Type != "file") throw new InvalidDataException("Link não referencia arquivo oficial direto.");
                entry.Hash = source.Hash; entry.Size = source.Size; entry.Executable = source.Executable;
            }
        }
        if (!entries.TryGetValue(SafeFs.SafePath(folder, "bin/java"), out var exe) || exe.Type != "file") throw new InvalidDataException("Java ausente no manifesto oficial.");
        return entries;
    }

    static void CheckTree(string folder, Dictionary<string, Entry> entries)
    {
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var expected = new HashSet<string>(entries.Keys, StringComparer.Ordinal);
        foreach (var entry in entries.Values)
            for (var parent = Path.GetDirectoryName(entry.Path); parent != null && parent != rootPath; parent = Path.GetDirectoryName(parent)) expected.Add(parent);
        var pending = new Stack<string>(); pending.Push(folder); int count = 0;
        while (pending.Count > 0)
            foreach (var path in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                if (++count > 30000) throw new InvalidDataException("Runtime contém entradas demais.");
                var directory = Directory.Exists(path);
                FileSystemInfo info = directory ? new DirectoryInfo(path) : new FileInfo(path);
                if (info.LinkTarget != null || !expected.Contains(path))
                    throw new InvalidDataException("Runtime contém arquivo ou vínculo não previsto: " + path);
                if (entries.TryGetValue(path, out var entry) && directory != (entry.Type == "directory")) throw new InvalidDataException("Tipo de entrada do runtime divergente.");
                if (directory) pending.Push(path);
            }
    }

    static void Verify(string folder, Dictionary<string, Entry> entries, CancellationToken token)
    {
        CheckTree(folder, entries);
        foreach (var entry in entries.Values)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Type == "directory") { if (!Directory.Exists(entry.Path)) throw new InvalidDataException("Diretório oficial ausente."); }
            else if (!SafeFs.Valid(entry.Path, entry.Hash, entry.Size)) throw new InvalidDataException("Integridade do runtime não confere: " + Path.GetFileName(entry.Path));
        }
    }

    const UnixFileMode Exec = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    public static async Task<string> Managed(string root, TrustedCache cache, string component, int major, Action<string> report, CancellationToken token)
    {
        if (!Regex.IsMatch(component, @"\A[a-z0-9-]{1,48}\z") || major is < 8 or > 99) throw new InvalidDataException("Ambiente Java desconhecido.");
        var dir = SafeFs.SafePath(root, "runtime/" + component);
        Directory.CreateDirectory(dir);
        report("Verificando manifesto oficial do Java " + major + " (linux x64).");
        var catalog = Json.Obj(Json.Parse(await cache.Fetch("java-runtime:" + component, RuntimeCatalog, RuntimeHosts, 4 * 1024 * 1024, token)), Platform);
        if (catalog[component] is not JsonArray items || items.Count == 0) throw new IOException("Runtime Java não disponível no catálogo oficial para Linux.");
        var manifest = Json.Obj(Json.Obj(items[0]), "manifest");
        var hash = Json.Str(manifest, "sha1");
        if (!Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z")) throw new InvalidDataException("Identificador de runtime inválido.");
        var json = SafeFs.SafePath(dir, hash + ".json");
        await SafeHttp.Download(Json.Str(manifest, "url"), json, hash, Json.Long(manifest, "size"), RuntimeHosts, 8 * 1024 * 1024, token);
        var verified = File.ReadAllBytes(json);
        if (SafeFs.Hex(System.Security.Cryptography.SHA1.HashData(verified)) != hash) throw new InvalidDataException("Manifesto alterado após verificação.");
        var files = Json.Obj(Json.Parse(verified), "files");
        var destination = SafeFs.SafePath(dir, hash);
        var staging = Directory.Exists(destination) ? destination : SafeFs.SafePath(dir, hash + ".partial");
        var entries = Entries(staging, files);
        Directory.CreateDirectory(staging);
        CheckTree(staging, entries);
        foreach (var e in entries.Values.Where(x => x.Type == "directory")) Directory.CreateDirectory(e.Path);
        int finished = 0;
        var jobs = entries.Values.Where(x => x.Type == "file").ToArray();
        await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = token }, async (e, t) =>
        {
            await SafeHttp.Download(e.Url, e.Path, e.Hash, e.Size, RuntimeHosts, 256L * 1024 * 1024, t);
            int c = Interlocked.Increment(ref finished);
            if (c % 80 == 0 || c == jobs.Length) report("Java " + major + " · " + c + "/" + jobs.Length + " arquivos verificados.");
        });
        foreach (var e in entries.Values.Where(x => x.Type == "link"))
        {
            // Links viram cópias verificadas: dentro da pasta do launcher não aceitamos links simbólicos.
            if (!SafeFs.Valid(e.Source, e.Hash, e.Size)) throw new InvalidDataException("Origem de link inválida.");
            if (!SafeFs.Valid(e.Path, e.Hash, e.Size)) { Directory.CreateDirectory(Path.GetDirectoryName(e.Path)!); File.Copy(e.Source, e.Path, true); }
        }
        foreach (var e in entries.Values.Where(x => x.Type != "directory"))
            File.SetUnixFileMode(e.Path, e.Executable ? Exec : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        Verify(staging, entries, token);
        var java = SafeFs.SafePath(staging, "bin/java");
        int detected = JavaMajor(java);
        if (detected != major) throw new IOException("Java oficial: esperado Java " + major + " x64; " + (detected == 0 ? "arquitetura ou metadados não reconhecidos." : "detectado Java " + detected + "."));
        if (staging != destination) Directory.Move(staging, destination);
        return SafeFs.SafePath(destination, "bin/java");
    }

    // Exposto para os testes automatizados (fixture sintética, nada é executado).
    internal static void VerifyFixture(string folder, JsonObject files)
    {
        var entries = Entries(folder, files);
        Verify(folder, entries, CancellationToken.None);
    }
}
