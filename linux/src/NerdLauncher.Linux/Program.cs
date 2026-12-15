using Avalonia;
using NerdLauncher.Core;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.Import;
using NerdLauncher.Core.Platform;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Linux;

public static class Program
{
    public static Launcher? Core;
    public static SingleInstanceLock? Lock;
    /// <summary>Pasta passada em --import-ui: a interface abre direto na tela de importação (usado no smoke test em Xvfb).</summary>
    public static string? ImportUiPath;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--version")) { Console.WriteLine("Nerd Launcher " + ProductInfo.Version); return 0; }
        if (args.Contains("--self-test")) return SelfTest.Run(Console.WriteLine) == 0 ? 0 : 1;
        if (args.Contains("--import-self-test")) return ImportSelfTest.Run(Console.WriteLine) == 0 ? 0 : 1;
        if (args.Contains("--paths")) { Console.WriteLine("Dados:  " + LinuxPaths.DataRoot); Console.WriteLine("Config: " + LinuxPaths.ConfigRoot); return 0; }
        if (args.Length > 0 && args[0] == "--prepare") return Cli.Prepare(args).GetAwaiter().GetResult();
        if (args.Length > 0 && args[0] == "--import") return Cli.Import(args);
        if (args.Length > 0 && args[0] == "--import-worlds") return Cli.ImportWorlds(args);
        if (args.Length > 0 && args[0] == "--import-shortcuts") { foreach (var s in LauncherImport.DefaultShortcuts()) Console.WriteLine(s.Label + "\t" + s.Path); return 0; }
        if (args.Length > 1 && args[0] == "--make-import-fixtures") { ImportFixtures.Create(Path.GetFullPath(args[1])); Console.WriteLine("Fixtures criadas em " + Path.GetFullPath(args[1])); return 0; }
        if (args.Contains("--help") || args.Contains("-h")) { Cli.Help(); return 0; }
        int ui = Array.IndexOf(args, "--import-ui");
        if (ui >= 0) ImportUiPath = ui + 1 < args.Length ? args[ui + 1] : "";

        Core = new Launcher();
        Lock = SingleInstanceLock.TryAcquire(Core.Root);
        var app = BuildAvaloniaApp();
        return app.StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}

/// <summary>Modo texto: útil para testes em Docker/CI local e diagnóstico no Ubuntu.</summary>
static class Cli
{
    public static void Help()
    {
        Console.WriteLine("""
            Nerd Launcher (Linux) — uso:
              nerd-launcher                      abre a interface
              nerd-launcher --self-test          roda os autotestes offline (inclui os da importação)
              nerd-launcher --paths              mostra as pastas de dados/configuração
              nerd-launcher --prepare <versão> [--loader fabric|quilt|forge|neoforge] [--loader-version X] [--nick Nome] [--memory 4096] [--launch]
              nerd-launcher --prepare --instance <id> [--nick Nome] [--launch]
                                                 baixa/verifica tudo e mostra o comando de lançamento (token mascarado);
                                                 com --instance usa versão/loader/memória da instância do profiles.json;
                                                 com --launch, inicia o jogo em modo offline

            Importar de outros launchers (CurseForge App e Modrinth App; a origem nunca é alterada):
              nerd-launcher --import <pasta> [--dry-run] [--only "Nome"] [--include-forge] [--memory 4096]
                                                 <pasta>: a instância, a raiz do launcher ou a pasta Instances/profiles
                                                 --dry-run só lista o que seria copiado
                                                 --include-forge mantido por compatibilidade (Forge 1.20.1/NeoForge 1.21.1 já vêm marcados)
              nerd-launcher --import-worlds <origem> --instance <id>
                                                 copia só os mundos (pasta saves, um mundo ou uma instância)
              nerd-launcher --import-shortcuts   lista as pastas padrão encontradas (ex.: ~/.local/share/ModrinthApp)
              nerd-launcher --import-self-test   roda só os testes da importação (gera fixtures temporárias)
              nerd-launcher --import-ui <pasta>  abre a interface já na tela de importação com a pasta escolhida
            """);
    }

    static string? Opt(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    static string Size(long bytes) => bytes >= 1 << 30 ? (bytes / (double)(1 << 30)).ToString("0.0") + " GiB" : bytes >= 1 << 20 ? (bytes / (double)(1 << 20)).ToString("0.0") + " MiB" : (bytes / 1024.0).ToString("0.0") + " KiB";

    public static int Import(string[] a)
    {
        try
        {
            if (a.Length < 2 || a[1].StartsWith("--")) { Console.Error.WriteLine("Informe a pasta: --import <pasta>"); return 2; }
            var found = LauncherImport.Discover(a[1]);
            var only = Opt(a, "--only");
            bool dry = a.Contains("--dry-run"), forge = a.Contains("--include-forge");
            int memory = int.Parse(Opt(a, "--memory") ?? "4096");
            Console.WriteLine("[importar] " + found.Length + " instância(s) em " + a[1]);
            foreach (var i in found)
                Console.WriteLine("  " + (i.Supported ? (i.RunsOnLinux ? "[ok]     " : "[aviso]  ") : "[recusa] ") + i.Summary + "  ← " + i.MetadataSource +
                    (i.UnsupportedReason != null ? "\n           motivo: " + i.UnsupportedReason : i.Warning != null ? "\n           aviso: " + i.Warning : ""));
            var chosen = found.Where(i => i.Supported && (forge || i.RunsOnLinux) && (only == null || string.Equals(i.Name, only, StringComparison.OrdinalIgnoreCase))).ToList();
            if (dry)
            {
                foreach (var i in chosen)
                {
                    var p = LauncherImport.Preview(i);
                    Console.WriteLine("[simulação] " + i.Name + ": " + p.Files + " arquivos, " + Size(p.Bytes) + "; ignorados: " + string.Join(", ", p.Ignored) +
                        (p.Skipped.Count > 0 ? "; pulados: " + string.Join(" | ", p.Skipped) : ""));
                }
                return 0;
            }
            if (chosen.Count == 0) { Console.WriteLine("[importar] nada para importar."); return found.Length == 0 ? 3 : 0; }
            var core = new Launcher();
            using var lockFile = SingleInstanceLock.TryAcquire(core.Root);
            if (lockFile == null) { Console.Error.WriteLine("Erro: feche a interface do Nerd Launcher antes de importar pelo terminal."); return 2; }
            var prefs = core.LoadPreferences();
            foreach (var i in chosen)
            {
                var r = LauncherImport.ImportInstance(core.Root, i, memory, prefs.Instances.Select(x => x.Name), null);
                prefs.Instances.Add(r.Instance);
                prefs.LastPlayedInstanceId ??= r.Instance.Id;
                core.SavePreferences(prefs);
                Console.WriteLine("[importada] " + r.Instance.Name + " → id " + r.Instance.Id + " (" + r.Files + " arquivos, " + Size(r.Bytes) + ") em " + r.Directory);
                if (r.Skipped.Count > 0) Console.WriteLine("            pulados por segurança: " + string.Join(" | ", r.Skipped));
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("Erro: " + ex.Message); return 2; }
    }

    public static int ImportWorlds(string[] a)
    {
        try
        {
            var id = Opt(a, "--instance");
            if (a.Length < 2 || a[1].StartsWith("--") || id == null) { Console.Error.WriteLine("Uso: --import-worlds <origem> --instance <id>"); return 2; }
            var core = new Launcher();
            var instance = core.LoadPreferences().Instances.FirstOrDefault(i => i.Id == id) ?? throw new IOException("Instância não encontrada: " + id);
            LauncherImport.ImportWorlds(a[1], core.Installer.InstanceDirectory(instance.GameVersion, instance.Id), Console.WriteLine);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("Erro: " + ex.Message); return 2; }
    }

    public static async Task<int> Prepare(string[] a)
    {
        try
        {
            var core = new Launcher();
            var instanceId = Opt(a, "--instance");
            Instance? saved = instanceId == null ? null : core.LoadPreferences().Instances.FirstOrDefault(i => i.Id == instanceId);
            bool explicitVersion = a.Length > 1 && !a[1].StartsWith("--");
            var version = explicitVersion ? a[1] : saved?.GameVersion ?? ProductInfo.DefaultGameVersion;
            var loader = Opt(a, "--loader") ?? (explicitVersion ? null : saved?.Loader);
            var loaderVersion = Opt(a, "--loader-version") ?? (explicitVersion ? null : saved?.LoaderVersion);
            if (saved != null) Console.WriteLine("[instância] " + saved.Name + " · " + version + " · " + Versions.LoaderName(loader) + " " + loaderVersion);
            if (!Versions.LinuxSupportsLoader(loader)) throw new IOException(Versions.LoaderName(loader) + " não roda na edição Linux.");
            if (loader != null && loaderVersion == null) loaderVersion = (await LoaderProfiles.Versions(loader, version))[0];
            var plan = await core.Installer.Prepare(new LaunchRequest
            {
                Nickname = Opt(a, "--nick") ?? "NerdPlayer", GameVersion = version, Loader = loader, LoaderVersion = loaderVersion,
                Memory = int.Parse(Opt(a, "--memory") ?? saved?.Memory.ToString() ?? "4096"), InstanceId = instanceId ?? "c11c11c11c11c11c11c11c11c11c11c1"
            }, m => Console.WriteLine("[preparo] " + m));
            Console.WriteLine("[java] " + plan.Java + " (Java " + plan.JavaMajor + ")");
            Console.WriteLine("[classpath] " + plan.Classpath.Split(':').Length + " entradas, separador ':'");
            Console.WriteLine("[gameDir] " + plan.GameDirectory);
            Console.WriteLine("[comando] " + plan.Display());
            if (!a.Contains("--launch")) return 0;
            var process = Launcher.Start(plan, line => Console.WriteLine("[jogo] " + line));
            await process.WaitForExitAsync();
            Console.WriteLine("[jogo] encerrado com código " + process.ExitCode);
            return process.ExitCode;
        }
        catch (Exception ex) { Console.Error.WriteLine("Erro: " + ex.Message); return 2; }
    }
}
