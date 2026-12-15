namespace NerdLauncher.Core.Platform;

/// <summary>
/// Pastas do launcher seguindo a XDG Base Directory Specification.
/// Dados (instâncias, bibliotecas, assets, runtime Java, profiles.json): $XDG_DATA_HOME/RN Team/Nerd Launcher
/// (padrão ~/.local/share/RN Team/Nerd Launcher). Chave local: $XDG_CONFIG_HOME/RN Team/Nerd Launcher.
/// NERD_LAUNCHER_HOME sobrescreve tudo (útil em testes e instalações portáteis).
/// </summary>
public static class LinuxPaths
{
    public const string Vendor = "RN Team";
    public const string App = "Nerd Launcher";

    public static string Home => Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } h
        ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    static string Xdg(string variable, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        // A especificação XDG manda ignorar caminhos relativos.
        return !string.IsNullOrWhiteSpace(value) && Path.IsPathRooted(value) ? value : Path.Combine(Home, fallback);
    }

    public static string DataRoot
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("NERD_LAUNCHER_HOME");
            if (!string.IsNullOrWhiteSpace(custom) && Path.IsPathRooted(custom)) return Path.GetFullPath(Path.Combine(custom, "data"));
            return Path.GetFullPath(Path.Combine(Xdg("XDG_DATA_HOME", Path.Combine(".local", "share")), Vendor, App));
        }
    }

    public static string ConfigRoot
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("NERD_LAUNCHER_HOME");
            if (!string.IsNullOrWhiteSpace(custom) && Path.IsPathRooted(custom)) return Path.GetFullPath(Path.Combine(custom, "config"));
            return Path.GetFullPath(Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), Vendor, App));
        }
    }

    public static string ProfilesFile(string root) => Path.Combine(root, "profiles.json");

    /// <summary>Cria a pasta com permissão 0700 (somente o usuário).</summary>
    public static void EnsurePrivateDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
