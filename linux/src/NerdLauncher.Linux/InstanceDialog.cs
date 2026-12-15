using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NerdLauncher.Core;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Linux;

/// <summary>Criar/editar instância: nome, versão do Minecraft, loader (Vanilla/Fabric/Quilt/Forge/NeoForge) e memória.</summary>
public sealed class InstanceDialog : Window
{
    readonly TextBox name = new() { MaxLength = 48, PlaceholderText = "Nome da instância" };
    readonly ComboBox version = new() { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 320 };
    readonly ComboBox loader = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "Vanilla", "Fabric", "Quilt", "Forge", "NeoForge" } };
    readonly ComboBox loaderVersion = new() { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 320, IsEnabled = false };
    readonly NumericUpDown memory = new() { Minimum = 1024, Maximum = 16384, Increment = 256, FormatString = "0", Value = 4096 };
    readonly TextBlock message = Ui.Text("", 12, Brush.Parse("#f85149"));
    readonly Instance? source;
    int revision;

    public InstanceDialog(Launcher core, Instance? source)
    {
        this.source = source;
        Title = source == null ? "Nova instância" : "Editar instância";
        Width = 460; SizeToContent = SizeToContent.Height; CanResize = false; Background = Ui.Background;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        string[] releases;
        try { releases = core.Installer.Releases(false).GetAwaiter().GetResult(); } catch { releases = Versions.IncludedReleases; }
        version.ItemsSource = releases;
        name.Text = source?.Name ?? "Minha instância";
        version.SelectedItem = source?.GameVersion ?? ProductInfo.DefaultGameVersion;
        loader.SelectedIndex = source?.Loader switch { "fabric" => 1, "quilt" => 2, "forge" => 3, "neoforge" => 4, _ => 0 };
        memory.Value = source?.Memory ?? 4096;
        if (source != null && !Versions.LinuxSupportsLoader(source.Loader)) message.Text = Versions.LoaderName(source.Loader) + " ainda não é suportado no Linux.";
        if (!string.IsNullOrEmpty(source?.Loader)) loader.IsEnabled = false; // trocar loader exige nova instância (preserva mundos), igual ao Windows

        version.SelectionChanged += async (_, _) => await LoadLoaderVersions();
        loader.SelectionChanged += async (_, _) => await LoadLoaderVersions();

        var save = new Button { Content = "Salvar", MinWidth = 100, Background = Ui.Green, Foreground = Brushes.White };
        var cancel = new Button { Content = "Cancelar", MinWidth = 100 };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 8,
            Children =
            {
                Ui.Text("Nome", 12, Ui.Muted), name,
                Ui.Text("Versão do Minecraft", 12, Ui.Muted), version,
                Ui.Text("Loader", 12, Ui.Muted), loader,
                Ui.Text("Versão do loader", 12, Ui.Muted), loaderVersion,
                Ui.Text("Memória (MiB)", 12, Ui.Muted), memory,
                message,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { cancel, save } }
            }
        };
        Opened += async (_, _) => await LoadLoaderVersions();
    }

    string? Kind => loader.SelectedIndex switch { 1 => "fabric", 2 => "quilt", 3 => "forge", 4 => "neoforge", _ => null };

    async Task LoadLoaderVersions()
    {
        int current = ++revision;
        loaderVersion.ItemsSource = null; loaderVersion.IsEnabled = false;
        if (Kind == null || version.SelectedItem is not string game) return;
        message.Text = "Buscando versões do " + Versions.LoaderName(Kind) + "...";
        try
        {
            var list = await LoaderProfiles.Versions(Kind, game);
            if (current != revision) return;
            loaderVersion.ItemsSource = list;
            loaderVersion.SelectedItem = source?.Loader == Kind && list.Contains(source.LoaderVersion) ? source.LoaderVersion : list.FirstOrDefault();
            loaderVersion.IsEnabled = list.Length > 0;
            message.Text = list.Length == 0 ? Versions.LoaderName(Kind) + " não tem versão para o Minecraft " + game + (Versions.ForgeFamily(Kind) ? " (Forge: só 1.20.1; NeoForge: só 1.21.1, igual ao Windows)." : ".") : "";
        }
        catch (Exception ex) { if (current == revision) message.Text = "Não foi possível listar as versões: " + ex.Message; }
    }

    void Save()
    {
        var game = version.SelectedItem as string;
        var kind = Kind;
        var lv = kind == null ? null : loaderVersion.SelectedItem as string;
        int mem = (int)(memory.Value ?? 4096);
        if (string.IsNullOrWhiteSpace(name.Text) || name.Text.Length > 48) { message.Text = "Informe um nome (até 48 caracteres)."; return; }
        if (!Versions.Supports(game) || !Versions.CompatibleLoader(kind, game, lv)) { message.Text = "Selecione uma versão e um loader disponíveis."; return; }
        if (!Preferences.MemoryValid(mem)) { message.Text = "Memória entre 1024 e 16384 MiB, em passos de 256."; return; }
        if (source != null && (source.Loader ?? "") != (kind ?? "")) { message.Text = "Crie uma nova instância para trocar o tipo de loader e preservar seus mundos."; return; }
        var result = new Instance
        {
            Id = source?.Id ?? Guid.NewGuid().ToString("N"), Name = name.Text.Trim(), GameVersion = game!, Loader = kind, LoaderVersion = lv, Memory = mem,
            PackProjectId = source?.PackProjectId, PackReleaseId = source?.PackReleaseId, PackVersion = source?.PackVersion, PackProvider = source?.PackProvider,
            SkippedClientVisuals = source?.SkippedClientVisuals ?? 0
        };
        Close(result);
    }
}
