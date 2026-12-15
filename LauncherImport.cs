using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

/// <summary>
/// Detecta e copia (nunca move) instâncias do CurseForge App e do Modrinth App
/// para pastas isoladas do Nerd Launcher.
/// </summary>
internal static class LauncherImport
{
    private const long MetaLimit = 12L * 1024 * 1024;
    private const long TotalLimit = 12L * 1024 * 1024 * 1024;
    private const int MaxFiles = 250000;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly string[] IgnoredTops = {
        "logs", "crash-reports", "natives", "downloads", "debug", ".mixin.out",
        "dynamic-data-pack-cache", "dynamic-resource-pack-cache", "cache", "caches",
        "code cache", "gpuCache", "blob_storage", "webstorage"
    };
    private static readonly string[] IgnoredFiles = {
        "minecraftinstance.json", "manifest.json", "modlist.html", "profile.json",
        "usercache.json", "usernamecache.json", "launcher_profiles.json",
        "launcher_accounts.json", "installation.lock", "session.lock",
        "icon.png", "minecraftinstance.json.bak"
    };

    internal sealed class ExternalInstance
    {
        internal string SourcePath;
        internal string Name;
        internal string GameVersion;
        internal string Loader;
        internal string LoaderVersion;
        internal string Provider;
        internal string UnsupportedReason;

        internal bool Supported { get { return string.IsNullOrEmpty(UnsupportedReason); } }

        internal string Summary
        {
            get
            {
                string loader = Vanilla.LoaderName(Loader);
                string version = string.IsNullOrEmpty(LoaderVersion) ? "" : " " + LoaderVersion;
                string status = Supported ? "" : " · INCOMPATÍVEL";
                return Name + " · MC " + GameVersion + " · " + loader + version + " · " + ProviderLabel(Provider) + status;
            }
        }
    }

    internal static string ProviderLabel(string provider)
    {
        if (provider == "curseforge") return "CurseForge";
        if (provider == "modrinth") return "Modrinth App";
        return provider ?? "desconhecido";
    }

    internal static string DefaultCurseForgeHint()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "curseforge", "minecraft", "Instances");
    }

    internal static string DefaultModrinthHint()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModrinthApp", "profiles");
    }

    internal static ExternalInstance[] Discover(string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath)) throw new ArgumentException("Selecione uma pasta de instâncias.");
        string path = Path.GetFullPath(selectedPath.Trim());
        Vanilla.RejectLinkedPath(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Pasta não encontrada.");

        var found = new List<ExternalInstance>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<ExternalInstance> add = item =>
        {
            if (item == null || string.IsNullOrEmpty(item.SourcePath)) return;
            string key = Path.GetFullPath(item.SourcePath);
            if (!seen.Add(key)) return;
            found.Add(item);
        };

        ExternalInstance single = TryReadInstance(path);
        if (single != null) { add(single); return found.ToArray(); }

        foreach (string candidate in CandidateRoots(path))
        {
            Vanilla.RejectLinkedPath(candidate);
            if (!Directory.Exists(candidate)) continue;
            foreach (string child in Directory.EnumerateDirectories(candidate))
            {
                try
                {
                    Vanilla.RejectLinkedPath(child);
                    add(TryReadInstance(child));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (InvalidDataException) { }
            }
        }
        return found.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static IEnumerable<string> CandidateRoots(string path)
    {
        yield return path;
        string instances = Path.Combine(path, "Instances");
        if (Directory.Exists(instances)) yield return instances;
        string profiles = Path.Combine(path, "profiles");
        if (Directory.Exists(profiles)) yield return profiles;
        string minecraft = Path.Combine(path, "minecraft");
        if (Directory.Exists(minecraft))
        {
            yield return minecraft;
            string nested = Path.Combine(minecraft, "Instances");
            if (Directory.Exists(nested)) yield return nested;
        }
    }

    private static ExternalInstance TryReadInstance(string folder)
    {
        string cf = Path.Combine(folder, "minecraftinstance.json");
        if (File.Exists(cf)) return ReadCurseForge(folder, cf);
        string mr = Path.Combine(folder, "profile.json");
        if (File.Exists(mr)) return ReadModrinth(folder, mr);
        return null;
    }

    private static ExternalInstance ReadCurseForge(string folder, string metaPath)
    {
        Vanilla.RejectLinkedPath(metaPath);
        string name = new DirectoryInfo(folder).Name;
        string game = null, loader = null, loaderVersion = null;

        // minecraftinstance.json é a fonte da verdade do app (pode ter vários MiB por versionJson embutido).
        var json = ReadJsonFile(metaPath);
        string jsonName = OptionalString(json, "name");
        if (!string.IsNullOrWhiteSpace(jsonName)) name = jsonName;
        game = OptionalString(json, "gameVersion");
        object rawLoader;
        if (json.TryGetValue("baseModLoader", out rawLoader) && rawLoader != null)
        {
            var loaderObj = Vanilla.Object(rawLoader);
            string id = OptionalString(loaderObj, "name");
            if (string.IsNullOrEmpty(id)) id = OptionalString(loaderObj, "forgeVersion");
            string mc = OptionalString(loaderObj, "minecraftVersion");
            if (string.IsNullOrEmpty(game) && !string.IsNullOrEmpty(mc)) game = mc;
            ParseCurseLoaderId(id, game, out loader, out loaderVersion);
            if (string.IsNullOrEmpty(loaderVersion))
            {
                string alt = OptionalString(loaderObj, "forgeVersion");
                if (!string.IsNullOrEmpty(alt) && alt != id) loaderVersion = alt;
            }
        }

        if (string.IsNullOrEmpty(game))
        {
            string manifest = Path.Combine(folder, "manifest.json");
            if (File.Exists(manifest)) FillFromCurseManifest(manifest, ref game, ref loader, ref loaderVersion);
        }
        return BuildDetected(folder, name, game, loader, loaderVersion, "curseforge");
    }

    private static void FillFromCurseManifest(string path, ref string game, ref string loader, ref string loaderVersion)
    {
        Vanilla.RejectLinkedPath(path);
        var json = ReadJsonFile(path);
        object mcRaw;
        if (!json.TryGetValue("minecraft", out mcRaw) || mcRaw == null) return;
        var mc = Vanilla.Object(mcRaw);
        if (string.IsNullOrEmpty(game)) game = OptionalString(mc, "version");
        object loadersRaw;
        if ((!string.IsNullOrEmpty(loader) && !string.IsNullOrEmpty(loaderVersion)) || !mc.TryGetValue("modLoaders", out loadersRaw) || loadersRaw == null) return;
        var list = loadersRaw as object[];
        if (list == null || list.Length == 0) return;
        Dictionary<string, object> primary = null;
        foreach (var item in list)
        {
            var entry = Vanilla.Object(item);
            object primaryFlag;
            if (entry.TryGetValue("primary", out primaryFlag) && primaryFlag is bool && (bool)primaryFlag) { primary = entry; break; }
            if (primary == null) primary = entry;
        }
        if (primary == null) return;
        string id = OptionalString(primary, "id");
        ParseCurseLoaderId(id, game, out loader, out loaderVersion);
    }

    private static void ParseCurseLoaderId(string id, string game, out string loader, out string loaderVersion)
    {
        loader = null; loaderVersion = null;
        if (string.IsNullOrWhiteSpace(id)) return;
        int split = id.IndexOf('-');
        if (split < 1 || split >= id.Length - 1) return;
        string kind = id.Substring(0, split).ToLowerInvariant();
        string rest = id.Substring(split + 1);
        if (kind != "forge" && kind != "neoforge" && kind != "fabric" && kind != "quilt") return;
        loader = kind;
        if ((kind == "fabric" || kind == "quilt") && !string.IsNullOrEmpty(game) &&
            rest.EndsWith("-" + game, StringComparison.OrdinalIgnoreCase))
            rest = rest.Substring(0, rest.Length - (game.Length + 1));
        loaderVersion = rest;
    }

    private static ExternalInstance ReadModrinth(string folder, string metaPath)
    {
        Vanilla.RejectLinkedPath(metaPath);
        var json = ReadJsonFile(metaPath);
        string name = OptionalString(json, "name");
        if (string.IsNullOrWhiteSpace(name)) name = new DirectoryInfo(folder).Name;
        string game = OptionalString(json, "game_version");
        string loaderRaw = OptionalString(json, "loader");
        string loaderVersion = OptionalString(json, "loader_version");
        string loader = null;
        if (!string.IsNullOrEmpty(loaderRaw) && !loaderRaw.Equals("vanilla", StringComparison.OrdinalIgnoreCase) &&
            !loaderRaw.Equals("minecraft", StringComparison.OrdinalIgnoreCase))
        {
            loader = loaderRaw.ToLowerInvariant();
            if (loader != "fabric" && loader != "quilt" && loader != "forge" && loader != "neoforge")
                return BuildDetected(folder, name, game, loaderRaw, loaderVersion, "modrinth");
        }
        else loaderVersion = null;
        return BuildDetected(folder, name, game, loader, loaderVersion, "modrinth");
    }

    private static ExternalInstance BuildDetected(string folder, string name, string game, string loader, string loaderVersion, string provider)
    {
        name = SanitizeName(name);
        var item = new ExternalInstance
        {
            SourcePath = Path.GetFullPath(folder),
            Name = name,
            GameVersion = game ?? "",
            Loader = loader,
            LoaderVersion = string.IsNullOrEmpty(loader) ? null : loaderVersion,
            Provider = provider
        };
        item.UnsupportedReason = CompatibilityMessage(item.GameVersion, item.Loader, item.LoaderVersion);
        return item;
    }

    internal static string CompatibilityMessage(string game, string loader, string loaderVersion)
    {
        if (string.IsNullOrEmpty(game) || !Vanilla.Supports(game))
            return "Versão do Minecraft ausente ou não suportada (" + (game ?? "?") + ").";
        if (string.IsNullOrEmpty(loader)) return null;
        if (loader != "fabric" && loader != "quilt" && loader != "forge" && loader != "neoforge")
            return "Loader não reconhecido: " + loader + ".";
        if (!Vanilla.LoaderGameSupported(loader, game))
        {
            if (loader == "forge") return "Forge só é suportado em Minecraft 1.20.1 neste launcher (detectado: " + game + ").";
            if (loader == "neoforge") return "NeoForge só é suportado em Minecraft 1.21.1 neste launcher (detectado: " + game + ").";
            return "Combinação Minecraft/loader não suportada.";
        }
        if (!Vanilla.CompatibleLoader(loader, game, loaderVersion))
            return "Versão do " + Vanilla.LoaderName(loader) + " (" + (loaderVersion ?? "?") + ") não é compatível com o Nerd Launcher nesta etapa.";
        return null;
    }

    private static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Instância importada";
        name = Regex.Replace(name.Trim(), @"\s+", " ");
        if (name.Length > 48) name = name.Substring(0, 48);
        return name;
    }

    private static Dictionary<string, object> ReadJsonFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length <= 0 || info.Length > MetaLimit)
            throw new InvalidDataException("Metadados da instância inválidos ou muito grandes.");
        byte[] bytes;
        using (var stream = File.OpenRead(path))
        {
            bytes = new byte[checked((int)info.Length)];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read <= 0) throw new EndOfStreamException();
                offset += read;
            }
        }
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            var trimmed = new byte[bytes.Length - 3];
            Buffer.BlockCopy(bytes, 3, trimmed, 0, trimmed.Length);
            bytes = trimmed;
        }
        var serializer = new JavaScriptSerializer { MaxJsonLength = 24 * 1024 * 1024, RecursionLimit = 64 };
        return Vanilla.Object(serializer.DeserializeObject(Utf8.GetString(bytes)));
    }

    private static string OptionalString(Dictionary<string, object> data, string key)
    {
        object value;
        if (!data.TryGetValue(key, out value) || value == null) return null;
        var text = value as string;
        return text;
    }

    internal static Instance ImportInstance(string root, ExternalInstance source, int memory, Action<string> report, CancellationToken token)
    {
        if (source == null) throw new ArgumentNullException("source");
        if (!source.Supported) throw new InvalidOperationException(source.UnsupportedReason);
        if (!Preferences.MemoryValid(memory)) throw new ArgumentException("Memória inválida.");
        Vanilla.RejectLinkedPath(source.SourcePath);
        if (!Directory.Exists(source.SourcePath)) throw new DirectoryNotFoundException("Origem ausente.");

        string id = Guid.NewGuid().ToString("N");
        string parent = Vanilla.SafePath(root, "instances/" + source.GameVersion);
        string target = Vanilla.SafePath(root, "instances/" + source.GameVersion + "/" + id);
        string stage = target + ".import-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(parent);
        Vanilla.RejectLinkedPath(parent);
        Vanilla.RejectLinkedPath(stage);

        using (var gate = new FileStream(Vanilla.SafePath(root, "installation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            if (Directory.Exists(target) || File.Exists(target) || Directory.Exists(stage) || File.Exists(stage))
                throw new IOException("Destino de importação já existe.");
            try
            {
                Directory.CreateDirectory(stage);
                report("Copiando de " + ProviderLabel(source.Provider) + ": " + source.Name);
                CopyGameContent(source.SourcePath, stage, report, token);
                token.ThrowIfCancellationRequested();
                Directory.Move(stage, target);
            }
            catch
            {
                try { if (Directory.Exists(stage)) { Vanilla.RejectLinkedPath(stage); Directory.Delete(stage, true); } }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        return new Instance
        {
            Id = id,
            Name = source.Name,
            GameVersion = source.GameVersion,
            Loader = source.Loader,
            LoaderVersion = source.LoaderVersion,
            Memory = memory
        };
    }

    internal static void ImportWorlds(string sourcePath, string destinationGameDir, Action<string> report, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(destinationGameDir))
            throw new ArgumentException("Pastas de mundos inválidas.");
        string source = Path.GetFullPath(sourcePath.Trim());
        string destRoot = Path.GetFullPath(destinationGameDir.Trim());
        Vanilla.RejectLinkedPath(source);
        Vanilla.RejectLinkedPath(destRoot);
        if (!Directory.Exists(source) || !Directory.Exists(destRoot))
            throw new DirectoryNotFoundException("Pasta de origem ou destino ausente.");

        string savesSource = source;
        if (File.Exists(Path.Combine(source, "level.dat")))
            savesSource = Path.GetDirectoryName(source);
        else if (Directory.Exists(Path.Combine(source, "saves")))
            savesSource = Path.Combine(source, "saves");
        else if (!LooksLikeSavesFolder(source))
            throw new InvalidDataException("Selecione a pasta saves, uma pasta de mundo (com level.dat) ou uma instância com saves.");

        string savesDest = Path.Combine(destRoot, "saves");
        Directory.CreateDirectory(savesDest);
        Vanilla.RejectLinkedPath(savesDest);

        if (File.Exists(Path.Combine(source, "level.dat")))
        {
            string worldName = new DirectoryInfo(source).Name;
            CopyWorldFolder(source, Path.Combine(savesDest, UniqueWorldName(savesDest, worldName)), report, token);
            return;
        }

        int copied = 0;
        foreach (string world in Directory.EnumerateDirectories(savesSource))
        {
            token.ThrowIfCancellationRequested();
            Vanilla.RejectLinkedPath(world);
            if (!File.Exists(Path.Combine(world, "level.dat"))) continue;
            string name = UniqueWorldName(savesDest, new DirectoryInfo(world).Name);
            CopyWorldFolder(world, Path.Combine(savesDest, name), report, token);
            copied++;
        }
        if (copied == 0) throw new InvalidDataException("Nenhum mundo (level.dat) encontrado para importar.");
        report("Mundos importados: " + copied);
    }

    private static bool LooksLikeSavesFolder(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path).Any(dir => File.Exists(Path.Combine(dir, "level.dat")));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string UniqueWorldName(string savesDest, string desired)
    {
        string safe = SanitizeWorldFolderName(desired);
        string candidate = safe;
        int n = 2;
        while (Directory.Exists(Path.Combine(savesDest, candidate)) || File.Exists(Path.Combine(savesDest, candidate)))
        {
            string suffix = " (" + n + ")";
            candidate = safe.Length + suffix.Length > 64 ? safe.Substring(0, Math.Max(1, 64 - suffix.Length)) + suffix : safe + suffix;
            n++;
            if (n > 1000) throw new IOException("Não foi possível criar nome único para o mundo.");
        }
        return candidate;
    }

    private static string SanitizeWorldFolderName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "world";
        var builder = new StringBuilder();
        foreach (char c in name.Trim())
        {
            if (c < 32 || "<>:\"|?*".IndexOf(c) >= 0 || c == '/' || c == '\\') builder.Append('_');
            else builder.Append(c);
        }
        string result = builder.ToString().TrimEnd('.', ' ');
        if (result.Length == 0) result = "world";
        if (result.Length > 64) result = result.Substring(0, 64).TrimEnd('.', ' ');
        return result;
    }

    private static void CopyWorldFolder(string source, string dest, Action<string> report, CancellationToken token)
    {
        if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Destino de mundo já existe.");
        string stage = dest + ".part-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(stage);
            long bytes = 0;
            int files = 0;
            CopyTree(source, stage, report, token, ref bytes, ref files);
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, dest);
            report("Mundo copiado: " + Path.GetFileName(dest));
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static void CopyGameContent(string source, string stage, Action<string> report, CancellationToken token)
    {
        long bytes = 0;
        int files = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            token.ThrowIfCancellationRequested();
            Vanilla.RejectLinkedPath(entry);
            string name = Path.GetFileName(entry);
            if (ShouldIgnoreTop(name)) continue;
            if (Directory.Exists(entry))
            {
                string destDir = ImportPath(stage, name);
                Directory.CreateDirectory(destDir);
                CopyTree(entry, destDir, report, token, ref bytes, ref files);
            }
            else
            {
                string dest = ImportPath(stage, name);
                CopyOneFile(entry, dest, token, ref bytes);
                files++;
                if (files % 50 == 0) report("Importando arquivos: " + files);
            }
            if (files > MaxFiles || bytes > TotalLimit) throw new IOException("Instância excede o limite de importação.");
        }
        report("Importação: " + files + " arquivos copiados.");
    }

    private static bool ShouldIgnoreTop(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        if (name.StartsWith("nerd-", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".nerd-", StringComparison.OrdinalIgnoreCase))
            return true;
        if (IgnoredTops.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
        if (IgnoredFiles.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
        if (name.StartsWith("win_event", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static void CopyTree(string source, string dest, Action<string> report, CancellationToken token, ref long bytes, ref int files)
    {
        var stack = new Stack<KeyValuePair<string, string>>();
        stack.Push(new KeyValuePair<string, string>(source, dest));
        while (stack.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var pair = stack.Pop();
            Vanilla.RejectLinkedPath(pair.Key);
            Vanilla.RejectLinkedPath(pair.Value);
            foreach (string entry in Directory.EnumerateFileSystemEntries(pair.Key))
            {
                token.ThrowIfCancellationRequested();
                Vanilla.RejectLinkedPath(entry);
                string leaf = Path.GetFileName(entry);
                if (leaf == "session.lock") continue;
                string target = Path.Combine(pair.Value, leaf);
                EnsureUnder(dest, target);
                if (Directory.Exists(entry))
                {
                    if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Vínculo de pasta não autorizado na origem.");
                    Directory.CreateDirectory(target);
                    stack.Push(new KeyValuePair<string, string>(entry, target));
                }
                else
                {
                    CopyOneFile(entry, target, token, ref bytes);
                    files++;
                    if (files > MaxFiles || bytes > TotalLimit) throw new IOException("Instância excede o limite de importação.");
                    if (files % 100 == 0) report("Importando arquivos: " + files);
                }
            }
        }
    }

    private static void CopyOneFile(string source, string dest, CancellationToken token, ref long bytes)
    {
        Vanilla.RejectLinkedPath(source);
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Atalho/symlink de arquivo não autorizado.");
        var info = new FileInfo(source);
        if (info.Length < 0 || bytes > TotalLimit - info.Length) throw new IOException("Instância excede o limite de importação.");
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        string temp = dest + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            CopyFileExtended(source, temp, token);
            if (new FileInfo(temp).Length != info.Length) throw new IOException("Arquivo mudou durante a cópia: " + Path.GetFileName(source));
            token.ThrowIfCancellationRequested();
            if (File.Exists(dest)) throw new IOException("Conflito ao importar: " + Path.GetFileName(source));
            File.Move(temp, dest);
            bytes += info.Length;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CopyFileW(string sourceFile, string destinationFile, bool failIfExists);

    private static void CopyFileExtended(string source, string dest, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string from = Path.GetFullPath(source);
        string to = Path.GetFullPath(dest);
        // FileStream/.NET 4.8 rejeita \\?\ em caminhos curtos; use API nativa só quando necessário.
        if (from.Length < 240 && to.Length < 240)
        {
            using (var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                long copied = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    copied += read;
                    if (copied > TotalLimit) throw new IOException("Arquivo excede o limite de importação.");
                }
            }
            return;
        }
        token.ThrowIfCancellationRequested();
        if (!CopyFileW(Extended(from), Extended(to), true))
            throw new IOException("Falha ao copiar caminho longo: " + Path.GetFileName(source),
                Marshal.GetExceptionForHR(Marshal.GetHRForLastWin32Error()));
    }

    private static string Extended(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal)) return full;
        if (full.StartsWith(@"\\", StringComparison.Ordinal)) return @"\\?\UNC\" + full.Substring(2);
        return @"\\?\" + full;
    }

    private static void EnsureUnder(string root, string candidate)
    {
        string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        string full = Path.GetFullPath(candidate);
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(full, Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caminho fora da pasta de importação.");
    }

    internal static string ImportPath(string root, string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Length > 320 || relative.IndexOf('\\') >= 0)
            throw new InvalidDataException("Caminho de importação inválido.");
        var parts = relative.Replace('/', Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar);
        foreach (var part in parts)
        {
            if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
                part.Any(c => c < 32 || "<>:\"|?*".IndexOf(c) >= 0) ||
                Regex.IsMatch(part, @"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\.|\z)", RegexOptions.IgnoreCase))
                throw new InvalidDataException("Caminho de importação inseguro: " + relative);
        }
        if (parts[0].StartsWith("nerd-", StringComparison.OrdinalIgnoreCase) || parts[0].StartsWith(".nerd-", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Nome reservado do launcher.");
        string full = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
        string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caminho fora da pasta autorizada.");
        Vanilla.RejectLinkedPath(full);
        return full;
    }

    internal static void Test()
    {
        string root = Path.Combine(Path.GetTempPath(), "nl-import-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        string fixtures = Path.Combine(root, "fixtures");
        string storage = Path.Combine(root, "storage");
        Directory.CreateDirectory(fixtures);
        Directory.CreateDirectory(storage);
        try
        {
            string cfOk = Path.Combine(fixtures, "CF Fabric Ok");
            Directory.CreateDirectory(Path.Combine(cfOk, "mods"));
            Directory.CreateDirectory(Path.Combine(cfOk, "config"));
            Directory.CreateDirectory(Path.Combine(cfOk, "saves", "WorldA"));
            Directory.CreateDirectory(Path.Combine(cfOk, "logs"));
            Directory.CreateDirectory(Path.Combine(cfOk, "kubejs"));
            File.WriteAllText(Path.Combine(cfOk, "minecraftinstance.json"),
                "{\"name\":\"CF Fabric Ok\",\"gameVersion\":\"1.21.1\",\"baseModLoader\":{\"name\":\"fabric-0.16.10-1.21.1\"}}");
            File.WriteAllText(Path.Combine(cfOk, "mods", "demo.jar"), "mod-bytes");
            File.WriteAllText(Path.Combine(cfOk, "config", "demo.toml"), "x=1");
            File.WriteAllText(Path.Combine(cfOk, "options.txt"), "fov:70");
            File.WriteAllText(Path.Combine(cfOk, "saves", "WorldA", "level.dat"), "level");
            File.WriteAllText(Path.Combine(cfOk, "logs", "latest.log"), "should-ignore");
            File.WriteAllText(Path.Combine(cfOk, "kubejs", "server.js"), "console.log(1)");

            string cfBad = Path.Combine(fixtures, "CF Forge Unsupported");
            Directory.CreateDirectory(cfBad);
            File.WriteAllText(Path.Combine(cfBad, "minecraftinstance.json"),
                "{\"name\":\"CF Forge Bad\",\"gameVersion\":\"1.19.2\",\"baseModLoader\":{\"name\":\"forge-43.2.0\"}}");

            string mrRoot = Path.Combine(fixtures, "ModrinthApp", "profiles");
            string mrOk = Path.Combine(mrRoot, "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
            Directory.CreateDirectory(Path.Combine(mrOk, "mods"));
            Directory.CreateDirectory(Path.Combine(mrOk, "resourcepacks"));
            File.WriteAllText(Path.Combine(mrOk, "profile.json"),
                "{\"name\":\"MR Quilt\",\"game_version\":\"1.21.1\",\"loader\":\"quilt\",\"loader_version\":\"0.28.1\"}");
            File.WriteAllText(Path.Combine(mrOk, "mods", "quilt-demo.jar"), "q");
            File.WriteAllText(Path.Combine(mrOk, "servers.dat"), "servers");

            string mrVanilla = Path.Combine(mrRoot, "ffffffff-1111-2222-3333-444444444444");
            Directory.CreateDirectory(mrVanilla);
            File.WriteAllText(Path.Combine(mrVanilla, "profile.json"),
                "{\"name\":\"MR Vanilla\",\"game_version\":\"1.21.1\",\"loader\":\"vanilla\"}");

            var fromCfRoot = Discover(Path.Combine(fixtures));
            if (fromCfRoot.Length < 2) throw new IOException("Detecção CurseForge incompleta.");
            var fabric = fromCfRoot.FirstOrDefault(i => i.Provider == "curseforge" && i.Name == "CF Fabric Ok");
            var bad = fromCfRoot.FirstOrDefault(i => i.Provider == "curseforge" && i.Name == "CF Forge Bad");
            if (fabric == null || !fabric.Supported || fabric.Loader != "fabric" || fabric.LoaderVersion != "0.16.10" || fabric.GameVersion != "1.21.1")
                throw new IOException("Metadados Fabric CurseForge incorretos.");
            if (bad == null || bad.Supported || string.IsNullOrEmpty(bad.UnsupportedReason))
                throw new IOException("Instância Forge incompatível não foi bloqueada.");

            var fromMr = Discover(mrRoot);
            if (fromMr.Length != 2) throw new IOException("Detecção Modrinth incompleta.");
            var quilt = fromMr.First(i => i.Name == "MR Quilt");
            var vanilla = fromMr.First(i => i.Name == "MR Vanilla");
            if (!quilt.Supported || quilt.Loader != "quilt" || quilt.LoaderVersion != "0.28.1")
                throw new IOException("Metadados Quilt Modrinth incorretos.");
            if (!vanilla.Supported || vanilla.Loader != null)
                throw new IOException("Metadados Vanilla Modrinth incorretos.");

            bool rejected = false;
            try { ImportInstance(storage, bad, 4096, delegate { }, CancellationToken.None); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new IOException("Importação incompatível aceita.");

            var created = ImportInstance(storage, fabric, 4096, delegate { }, CancellationToken.None);
            string dest = Path.Combine(storage, "instances", created.GameVersion, created.Id);
            if (!File.Exists(Path.Combine(dest, "mods", "demo.jar")) ||
                !File.Exists(Path.Combine(dest, "config", "demo.toml")) ||
                !File.Exists(Path.Combine(dest, "options.txt")) ||
                !File.Exists(Path.Combine(dest, "kubejs", "server.js")) ||
                !File.Exists(Path.Combine(dest, "saves", "WorldA", "level.dat")))
                throw new IOException("Cópia de conteúdo incompleta.");
            if (Directory.Exists(Path.Combine(dest, "logs")) || File.Exists(Path.Combine(dest, "minecraftinstance.json")))
                throw new IOException("Arquivos ignorados foram copiados.");
            if (File.ReadAllText(Path.Combine(cfOk, "mods", "demo.jar")) != "mod-bytes" ||
                !File.Exists(Path.Combine(cfOk, "logs", "latest.log")))
                throw new IOException("A origem foi alterada durante a importação.");

            var createdMr = ImportInstance(storage, quilt, 2048, delegate { }, CancellationToken.None);
            string destMr = Path.Combine(storage, "instances", createdMr.GameVersion, createdMr.Id);
            if (!File.Exists(Path.Combine(destMr, "mods", "quilt-demo.jar")) || !File.Exists(Path.Combine(destMr, "servers.dat")))
                throw new IOException("Cópia Modrinth incompleta.");

            string worldTarget = Path.Combine(storage, "instances", "1.21.1", new string('e', 32));
            Directory.CreateDirectory(Path.Combine(worldTarget, "saves"));
            ImportWorlds(Path.Combine(cfOk, "saves"), worldTarget, delegate { }, CancellationToken.None);
            if (!File.Exists(Path.Combine(worldTarget, "saves", "WorldA", "level.dat")))
                throw new IOException("Importação de mundos falhou.");

            bool traversal = false;
            try { ImportPath(storage, "../outside"); }
            catch (InvalidDataException) { traversal = true; }
            if (!traversal) throw new IOException("Path traversal aceito.");

            string singleWorld = Path.Combine(cfOk, "saves", "WorldA");
            ImportWorlds(singleWorld, worldTarget, delegate { }, CancellationToken.None);
            if (!Directory.Exists(Path.Combine(worldTarget, "saves", "WorldA (2)")))
                throw new IOException("Mundo avulso não foi renomeado ao conflitar.");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
