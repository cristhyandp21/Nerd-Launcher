using System.Security.Cryptography;
using System.Text;

namespace NerdLauncher.Core.Platform;

/// <summary>
/// Substituto do DPAPI (ProtectedData) no Linux: AES-256-GCM com uma chave aleatória por usuário,
/// guardada em $XDG_CONFIG_HOME/RN Team/Nerd Launcher/local.key com permissão 0600 (pasta 0700).
/// O "purpose" entra como dado associado (AAD), igual à entropia do DPAPI: um arquivo copiado
/// para outro propósito não abre. Assim como o DPAPI CurrentUser, isso protege contra outros
/// usuários e contra cópia dos dados para outra máquina, não contra código rodando como o próprio usuário.
/// </summary>
public sealed class LocalProtector
{
    static readonly byte[] Magic = "NLX1"u8.ToArray();
    readonly byte[] key;

    public LocalProtector(string configRoot)
    {
        LinuxPaths.EnsurePrivateDirectory(configRoot);
        var path = Path.Combine(configRoot, "local.key");
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            if (info.LinkTarget != null) throw new InvalidDataException("A chave local não pode ser um link simbólico.");
            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            key = File.ReadAllBytes(path);
            if (key.Length != 32) throw new InvalidDataException("Chave local inválida. Apague " + path + " para recriar (as sessões salvas serão perdidas).");
        }
        else
        {
            key = RandomNumberGenerator.GetBytes(32);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            using (var fs = new FileStream(temp, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            }))
            { fs.Write(key); fs.Flush(true); }
            File.Move(temp, path);
        }
    }

    public byte[] Protect(byte[] plain, string purpose)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(key, 16)) gcm.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(purpose));
        return [.. Magic, .. nonce, .. tag, .. cipher];
    }

    public byte[] Unprotect(byte[] data, string purpose)
    {
        if (data.Length < 32 || !data.AsSpan(0, 4).SequenceEqual(Magic)) throw new CryptographicException("Formato protegido desconhecido.");
        var nonce = data.AsSpan(4, 12); var tag = data.AsSpan(16, 16); var cipher = data.AsSpan(32);
        var plain = new byte[cipher.Length];
        using (var gcm = new AesGcm(key, 16)) gcm.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(purpose));
        return plain;
    }

    /// <summary>Grava bytes em arquivo novo com permissão 0600 e troca atômica.</summary>
    public static void WritePrivateFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using (var fs = new FileStream(temp, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                UnixCreateMode = OperatingSystem.IsWindows() ? null : UnixFileMode.UserRead | UnixFileMode.UserWrite
            }))
            { fs.Write(bytes); fs.Flush(true); }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
