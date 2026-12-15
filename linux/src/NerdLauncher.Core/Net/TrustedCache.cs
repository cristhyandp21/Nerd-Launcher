using System.Security.Cryptography;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Platform;

namespace NerdLauncher.Core.Net;

/// <summary>
/// Porte do TrustedCache.cs: metadados oficiais baixados por HTTPS ficam selados localmente
/// (AES-GCM via LocalProtector, no lugar do DPAPI) e só esse cache autoriza uso offline.
/// </summary>
public sealed class TrustedCache
{
    readonly string root;
    readonly LocalProtector protector;

    public TrustedCache(string root, LocalProtector protector) { this.root = root; this.protector = protector; }

    string Binding(string purpose) => "RNTeam.NerdLauncher.TrustedCache.v1\n" + Path.GetFullPath(root) + "\n" + purpose;

    string CachePath(string purpose) => SafeFs.SafePath(root, "trusted-cache/" + SafeFs.Hex(SHA256.HashData(SafeFs.Utf8.GetBytes(purpose))) + ".dat");

    internal byte[]? Read(string purpose, int maximum)
    {
        var path = CachePath(purpose);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > maximum + 65536L) throw new InvalidDataException("Cache protegido excede o limite.");
        byte[] bytes;
        try { bytes = protector.Unprotect(File.ReadAllBytes(path), Binding(purpose)); }
        catch (CryptographicException ex) { throw new InvalidDataException("Cache protegido adulterado. Refaça a instalação por uma fonte oficial.", ex); }
        if (bytes.Length == 0 || bytes.Length > maximum) throw new InvalidDataException("Cache protegido inválido.");
        return bytes;
    }

    internal void Write(string purpose, byte[] bytes, int maximum)
    {
        if (bytes.Length == 0 || bytes.Length > maximum) throw new InvalidDataException("Metadados fora dos limites.");
        LocalProtector.WritePrivateFile(CachePath(purpose), protector.Protect(bytes, Binding(purpose)));
    }

    public async Task<byte[]> Fetch(string scope, string url, string[] hosts, int maximum, CancellationToken token)
    {
        var key = "https:" + scope + "\n" + url;
        var cached = Read(key, maximum);
        if (cached != null) return cached;
        var bytes = await SafeHttp.Fetch(url, hosts, maximum, token).ConfigureAwait(false);
        Write(key, bytes, maximum);
        return bytes;
    }

    public bool Reset()
    {
        var path = SafeFs.SafePath(root, "trusted-cache");
        if (!Directory.Exists(path)) return false;
        Directory.Move(path, SafeFs.SafePath(root, "trusted-cache-backup-" + Guid.NewGuid().ToString("N")));
        return true;
    }
}
