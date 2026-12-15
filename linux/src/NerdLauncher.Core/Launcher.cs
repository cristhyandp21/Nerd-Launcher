using System.Diagnostics;
using NerdLauncher.Core.Auth;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;
using NerdLauncher.Core.Platform;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Core;

/// <summary>Fachada usada pela UI e pela CLI: pastas, preferências, sessão, preparação e execução.</summary>
public sealed class Launcher
{
    public string Root { get; }
    public string ConfigRoot { get; }
    public LocalProtector Protector { get; }
    public TrustedCache Cache { get; }
    public GameInstaller Installer { get; }
    public SessionStore Sessions { get; }
    public string ProfilesPath => LinuxPaths.ProfilesFile(Root);

    public Launcher(string? root = null, string? configRoot = null)
    {
        Root = root ?? LinuxPaths.DataRoot;
        ConfigRoot = configRoot ?? LinuxPaths.ConfigRoot;
        LinuxPaths.EnsurePrivateDirectory(Root);
        Protector = new LocalProtector(ConfigRoot);
        Cache = new TrustedCache(Root, Protector);
        Installer = new GameInstaller(Root, Cache);
        Sessions = new SessionStore(Root, Protector);
    }

    public Preferences LoadPreferences() => Preferences.Load(ProfilesPath);
    public void SavePreferences(Preferences p) => p.Save(ProfilesPath);

    /// <summary>Remove a instância do perfil e move a pasta para "lixeira" (corrige a pasta órfã do Windows sem apagar mundos de forma irreversível).</summary>
    public string? RemoveInstance(Preferences p, Instance instance)
    {
        p.Instances.RemoveAll(i => i.Id == instance.Id);
        if (p.LastPlayedInstanceId == instance.Id) p.LastPlayedInstanceId = null;
        SavePreferences(p);
        var folder = Installer.InstanceDirectory(instance.GameVersion, instance.Id);
        if (!Directory.Exists(folder)) return null;
        var target = SafeFs.SafePath(Root, "lixeira/" + instance.Id + "-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.Move(folder, target);
        return target;
    }

    /// <summary>Inicia o jogo e repassa cada linha do stdout/stderr.</summary>
    public static Process Start(LaunchPlan plan, Action<string> output)
    {
        var process = new Process { StartInfo = plan.ToStartInfo(), EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
        if (!process.Start()) throw new IOException("Não foi possível iniciar o Java.");
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        return process;
    }

    /// <summary>Abre uma pasta no gerenciador de arquivos (xdg-open).</summary>
    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(path);
        try { Process.Start(start); } catch (Exception ex) { throw new IOException("xdg-open não encontrado. Instale xdg-utils.", ex); }
    }
}
