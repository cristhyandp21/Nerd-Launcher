using System.Text.Json;
using System.Text.RegularExpressions;
using NerdLauncher.Core.Game;

namespace NerdLauncher.Core.Profiles;

/// <summary>Instância isolada (mesmo formato do profiles.json do Windows).</summary>
public sealed class Instance
{
    public string GameVersion { get; set; } = ProductInfo.DefaultGameVersion;
    public string? Loader { get; set; }
    public string? LoaderVersion { get; set; }
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? PackProjectId { get; set; }
    public string? PackReleaseId { get; set; }
    public string? PackVersion { get; set; }
    public string? PackProvider { get; set; }
    public int SkippedClientVisuals { get; set; }
    public string Name { get; set; } = "";
    public int Memory { get; set; } = 4096;

    public override string ToString() => Name + "  ·  " + GameVersion + (string.IsNullOrEmpty(Loader) ? "" : "  ·  " + Versions.LoaderName(Loader) + " " + LoaderVersion);
}

public sealed class Server
{
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 25565;
}

/// <summary>
/// profiles.json com os mesmos nomes de campos do Windows (PascalCase do JavaScriptSerializer),
/// para que o arquivo possa ser copiado entre as duas edições. Mesmas validações do Preferences.Load.
/// </summary>
public sealed class Preferences
{
    public string Nickname { get; set; } = "NerdPlayer";
    public string? AccountMode { get; set; }
    public string CloseBehavior { get; set; } = "ask";
    public bool AutoUpdateCheck { get; set; }
    public bool PrivacyAcknowledged { get; set; }
    public int PrivacyRevision { get; set; }
    public bool BackgroundNetwork { get; set; }
    public bool AllowAvatarLookup { get; set; }
    public string? LastPlayedInstanceId { get; set; }
    public string Java { get; set; } = "";
    public int Memory { get; set; } = 4096;
    public List<Instance> Instances { get; set; } = new();
    public List<Server> Servers { get; set; } = new();

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = null, ReadCommentHandling = JsonCommentHandling.Disallow, MaxDepth = 16 };

    public static bool NicknameValid(string? name) => Regex.IsMatch(name ?? "", @"\A[A-Za-z0-9_]{3,16}\z");
    public static bool MemoryValid(int value) => value is >= 1024 and <= 16384 && value % 256 == 0;
    public static bool ValidServer(Server? s) => s != null && !string.IsNullOrWhiteSpace(s.Name) && s.Port is >= 1 and <= 65535 &&
        !string.IsNullOrWhiteSpace(s.Host) && s.Host.Length <= 253 && Uri.CheckHostName(s.Host) != UriHostNameType.Unknown;

    public static Preferences Load(string path)
    {
        if (!File.Exists(path)) return new Preferences();
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("O arquivo de configuração excede o limite.");
        var data = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path), Options);
        if (data == null || data.Instances == null || data.Servers == null ||
            data.Instances.Any(i => i == null || !Versions.Supports(i.GameVersion) || !Versions.CompatibleLoader(i.Loader, i.GameVersion, i.LoaderVersion) ||
                string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 48 || !Regex.IsMatch(i.Id ?? "", @"\A[a-f0-9]{32}\z") || !MemoryValid(i.Memory)) ||
            data.Instances.Select(i => i.Id).Distinct().Count() != data.Instances.Count ||
            data.Servers.Any(s => !ValidServer(s)) || !MemoryValid(data.Memory) || !NicknameValid(data.Nickname) ||
            data.AccountMode is not (null or "offline" or "microsoft"))
            throw new InvalidDataException("Há dados inválidos no arquivo de configuração.");
        if (data.CloseBehavior is not ("background" or "exit")) data.CloseBehavior = "ask";
        if (!data.Instances.Any(i => i.Id == data.LastPlayedInstanceId)) data.LastPlayedInstanceId = null;
        return data;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options), new System.Text.UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
