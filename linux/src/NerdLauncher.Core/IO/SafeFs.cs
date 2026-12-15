using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NerdLauncher.Core.IO;

/// <summary>
/// Versão portável de Vanilla.SafePath/RejectLinkedPath do Windows. Usa o separador do sistema
/// (Path.DirectorySeparatorChar) em vez de '\' fixo e compara caminhos com diferenciação de
/// maiúsculas (ext4/btrfs diferenciam). Links simbólicos são recusados apenas DENTRO da pasta do
/// launcher: em distros como Fedora Silverblue o próprio /home é um link, e isso é legítimo.
/// </summary>
public static partial class SafeFs
{
    public static readonly UTF8Encoding Utf8 = new(false, true);

    [GeneratedRegex(@"\A[A-Za-z0-9_.+@-]+\z")] private static partial Regex PartRegex();
    [GeneratedRegex(@"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|\z)", RegexOptions.IgnoreCase)] private static partial Regex ReservedRegex();

    static string Prefix(string root) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

    public static string SafePath(string root, string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Length > 1024 || Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Contains(':'))
            throw new InvalidDataException("Caminho inválido nos metadados.");
        var parts = relative.Split('/');
        foreach (var part in parts)
            if (part == "." || part == ".." || !PartRegex().IsMatch(part) || part.EndsWith('.') || ReservedRegex().IsMatch(part))
                throw new InvalidDataException("Caminho inválido nos metadados.");
        var prefix = Prefix(root);
        var result = Path.GetFullPath(Path.Combine(prefix, Path.Combine(parts)));
        if (!result.StartsWith(prefix, StringComparison.Ordinal) || result.Length <= prefix.Length)
            throw new InvalidDataException("Caminho fora da pasta autorizada.");
        RejectLinkedPath(result, root);
        return result;
    }

    /// <summary>Recusa links simbólicos entre a raiz autorizada e o caminho.</summary>
    public static void RejectLinkedPath(string path, string root)
    {
        var full = Path.GetFullPath(path);
        var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!full.StartsWith(top, StringComparison.Ordinal)) throw new InvalidDataException("Caminho fora da pasta autorizada.");
        for (var current = full; current != null && current.Length > top.Length; current = Path.GetDirectoryName(current))
        {
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.LinkTarget != null) throw new InvalidDataException("Vínculo de sistema de arquivos não autorizado.");
        }
    }

    public static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);

    public static string Sha1File(string path)
    {
        using var stream = File.OpenRead(path);
        return Hex(SHA1.HashData(stream));
    }

    public static bool Valid(string path, string hash, long? size)
    {
        if (!File.Exists(path)) return false;
        var info = new FileInfo(path);
        if (info.LinkTarget != null) return false;
        if (info.Length > 256L * 1024 * 1024 || size.HasValue && info.Length != size.Value) return false;
        return Sha1File(path) == hash;
    }

    public static void AtomicText(string path, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try { File.WriteAllText(temp, value, Utf8); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
