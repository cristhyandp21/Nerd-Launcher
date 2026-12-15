using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NerdLauncher.Core;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.Import;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Linux;

/// <summary>
/// "Importar de outro launcher": escolhe a pasta (ou um atalho encontrado), lista as instâncias com checkbox e o motivo
/// das incompatíveis, copia com barra de progresso e permite "Importar só mundos…" para uma instância existente.
/// </summary>
public sealed class ImportWindow : Window
{
    static readonly IBrush Danger = Brush.Parse("#f85149");
    static readonly IBrush Warn = Brush.Parse("#d29922");

    readonly Launcher core;
    readonly Preferences prefs;
    readonly Action<Instance> onImported;
    readonly Action<string> log;

    readonly TextBox path = new() { PlaceholderText = "Pasta do CurseForge ou do Modrinth App (instância, raiz ou Instances/profiles)" };
    readonly WrapPanel shortcuts = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel list = new() { Spacing = 6 };
    readonly NumericUpDown memory = new() { Minimum = 1024, Maximum = 16384, Increment = 256, FormatString = "0", Width = 150 };
    readonly Button scan = new() { Content = "Procurar" };
    readonly Button browse = new() { Content = "Escolher pasta…" };
    readonly Button import = new() { Content = "Importar selecionadas", IsEnabled = false };
    readonly Button cancel = new() { Content = "Cancelar", IsEnabled = false };
    readonly Button worlds = new() { Content = "Importar só mundos…" };
    readonly ComboBox worldTarget = new() { MinWidth = 280, PlaceholderText = "Instância de destino" };
    readonly ProgressBar progress = new() { Minimum = 0, Maximum = 1, Height = 6 };
    readonly TextBlock status = Ui.Text("Escolha uma pasta ou um atalho.", 12, Ui.Muted);
    readonly List<(CheckBox Box, ExternalInstance Item)> rows = new();
    CancellationTokenSource? running;

    public ImportWindow(Launcher core, Preferences prefs, Action<Instance> onImported, Action<string> log, string? initialPath = null)
    {
        this.core = core; this.prefs = prefs; this.onImported = onImported; this.log = log;
        Title = "Importar de outro launcher";
        Width = 900; Height = 680; MinWidth = 760; MinHeight = 520;
        Background = Ui.Background;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        memory.Value = Preferences.MemoryValid(prefs.Memory) ? prefs.Memory : 4096;
        import.Background = Ui.Green; import.Foreground = Brushes.White;

        browse.Click += async (_, _) => await Browse();
        scan.Click += async (_, _) => await Scan();
        path.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await Scan(); };
        import.Click += async (_, _) => await ImportSelected();
        cancel.Click += (_, _) => running?.Cancel();
        worlds.Click += async (_, _) => await ImportWorlds();
        Closing += (_, e) => { if (running != null) { e.Cancel = true; status.Text = "Aguarde ou cancele a cópia antes de fechar."; } };

        FillShortcuts();
        RefreshTargets();
        Content = Build();
        if (!string.IsNullOrWhiteSpace(initialPath)) { path.Text = initialPath; Opened += async (_, _) => await Scan(); }
    }

    Control Build()
    {
        var help = Ui.Text("O launcher COPIA mods, configs, defaultconfigs, kubejs, scripts, datapacks, mundos, resourcepacks, shaderpacks, options.txt e servers.dat " +
                           "para uma instância nova e isolada. Logs, crash-reports, caches e os metadados do outro launcher ficam de fora. A pasta de origem nunca é alterada.", 12, Ui.Muted);
        var pathRow = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0, 0, 0), Children = { browse, scan } };
        DockPanel.SetDock(buttons, Dock.Right);
        pathRow.Children.Add(buttons); pathRow.Children.Add(path);

        var top = Ui.Panel(new StackPanel
        {
            Spacing = 8,
            Children = { Ui.Text("Importar de outro launcher", 18, null, FontWeight.SemiBold), help, pathRow, Ui.Text("Atalhos encontrados neste computador:", 12, Ui.Muted), shortcuts }
        });

        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var middle = Ui.Panel(new DockPanel { Children = { Docked(Ui.Text("Instâncias encontradas", 14, null, FontWeight.SemiBold), Dock.Top), scroll } }, 12);
        middle.Margin = new Thickness(0, 10, 0, 10);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { Ui.Text("Memória (MiB):", 12, Ui.Muted), memory, import, cancel }
        };
        foreach (var c in actions.Children) c.VerticalAlignment = VerticalAlignment.Center;
        var worldRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Ui.Text("Só mundos para:", 12, Ui.Muted), worldTarget, worlds } };
        foreach (var c in worldRow.Children) c.VerticalAlignment = VerticalAlignment.Center;
        var bottom = Ui.Panel(new StackPanel { Spacing = 8, Children = { actions, worldRow, progress, status } }, 12);

        var root = new DockPanel { Margin = new Thickness(16) };
        root.Children.Add(Docked(top, Dock.Top));
        root.Children.Add(Docked(bottom, Dock.Bottom));
        root.Children.Add(middle);
        return root;
    }

    static T Docked<T>(T control, Dock dock) where T : Control { DockPanel.SetDock(control, dock); return control; }

    void FillShortcuts()
    {
        shortcuts.Children.Clear();
        List<ImportShortcut> found;
        try { found = LauncherImport.DefaultShortcuts(); } catch { found = new(); }
        foreach (var s in found)
        {
            var b = new Button { Content = s.Label, Margin = new Thickness(0, 0, 6, 6) };
            ToolTip.SetTip(b, s.Path);
            b.Click += async (_, _) => { path.Text = s.Path; await Scan(); };
            shortcuts.Children.Add(b);
        }
        if (found.Count == 0)
            shortcuts.Children.Add(Ui.Text("Nenhuma pasta padrão encontrada (Modrinth App fica em ~/.local/share/ModrinthApp; o CurseForge pode vir de um disco do Windows, do Wine ou de uma cópia).", 12, Ui.Muted));
    }

    void RefreshTargets()
    {
        var keep = (worldTarget.SelectedItem as Instance)?.Id;
        worldTarget.ItemsSource = prefs.Instances.ToList();
        worldTarget.SelectedItem = prefs.Instances.FirstOrDefault(i => i.Id == keep) ?? prefs.Instances.FirstOrDefault(i => i.Id == prefs.LastPlayedInstanceId) ?? prefs.Instances.FirstOrDefault();
        worlds.IsEnabled = prefs.Instances.Count > 0 && running == null;
    }

    async Task<string?> PickFolder(string title)
    {
        try
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
            return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
        }
        catch (Exception ex)
        {
            status.Text = "Seletor de pastas indisponível (" + ex.Message + "). Digite o caminho no campo e clique em Procurar.";
            return null;
        }
    }

    async Task Browse()
    {
        var chosen = await PickFolder("Escolha a pasta do CurseForge ou do Modrinth App");
        if (chosen == null) return;
        path.Text = chosen;
        await Scan();
    }

    async Task Scan()
    {
        var target = path.Text?.Trim();
        if (string.IsNullOrEmpty(target) || running != null) return;
        status.Text = "Procurando instâncias em " + target + "...";
        list.Children.Clear(); rows.Clear(); import.IsEnabled = false;
        try
        {
            var found = await Task.Run(() => LauncherImport.Discover(target));
            foreach (var item in found) AddRow(item);
            if (found.Length == 0) list.Children.Add(Ui.Text("Nenhuma instância do CurseForge (minecraftinstance.json/manifest.json) ou do Modrinth App (app.db/profile.json) nesta pasta.", 13, Ui.Muted));
            status.Text = found.Length + " instância(s) encontrada(s); " + found.Count(i => i.Supported) + " podem ser importadas.";
            log("Importação: " + found.Length + " instância(s) em " + target);
            UpdateImportButton();
        }
        catch (Exception ex) { status.Text = "Erro: " + ex.Message; }
    }

    void AddRow(ExternalInstance item)
    {
        var details = "Minecraft " + (item.GameVersion.Length == 0 ? "?" : item.GameVersion) + " · " + Versions.LoaderName(item.Loader) +
                      (item.LoaderVersion != null ? " " + item.LoaderVersion : "") + " · " + LauncherImport.ProviderLabel(item.Provider) + " (" + item.MetadataSource + ")";
        var text = new StackPanel { Spacing = 2, Children = { Ui.Text(item.Name, 14, null, FontWeight.SemiBold), Ui.Text(details, 12, Ui.Muted), Ui.Text(item.SourcePath, 11, Ui.Muted) } };
        if (item.UnsupportedReason != null) text.Children.Add(Ui.Text("Não pode ser importada: " + item.UnsupportedReason, 12, Danger));
        else if (item.Warning != null) text.Children.Add(Ui.Text("Aviso: " + item.Warning, 12, Warn));
        // Incompatíveis: desmarcadas e travadas. Forge 1.20.1 e NeoForge 1.21.1 rodam no Linux e vêm marcadas.
        var box = new CheckBox { Content = text, IsEnabled = item.Supported, IsChecked = item.RunsOnLinux };
        box.IsCheckedChanged += (_, _) => UpdateImportButton();
        rows.Add((box, item));
        list.Children.Add(new Border { Background = Ui.Background, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6), Child = box });
    }

    void UpdateImportButton()
    {
        int n = rows.Count(r => r.Box.IsChecked == true && r.Item.Supported);
        import.Content = n <= 1 ? "Importar selecionada" + (n == 0 ? "s" : "") : "Importar " + n + " selecionadas";
        import.IsEnabled = n > 0 && running == null;
    }

    void Busy(bool on)
    {
        running = on ? new CancellationTokenSource() : null;
        cancel.IsEnabled = on; scan.IsEnabled = !on; browse.IsEnabled = !on; worlds.IsEnabled = !on && prefs.Instances.Count > 0;
        foreach (var r in rows) r.Box.IsEnabled = !on && r.Item.Supported;
        UpdateImportButton();
    }

    async Task ImportSelected()
    {
        var chosen = rows.Where(r => r.Box.IsChecked == true && r.Item.Supported).Select(r => r.Item).ToList();
        if (chosen.Count == 0 || running != null) return;
        int mem = (int)(memory.Value ?? 4096);
        if (!Preferences.MemoryValid(mem)) { status.Text = "Memória entre 1024 e 16384 MiB, em passos de 256."; return; }
        Busy(true);
        var token = running!.Token;
        int done = 0;
        try
        {
            for (int index = 0; index < chosen.Count; index++)
            {
                var item = chosen[index];
                var names = prefs.Instances.Select(i => i.Name).ToList();
                int position = index;
                var result = await Task.Run(() => LauncherImport.ImportInstance(core.Root, item, mem, names, p => Dispatcher.UIThread.Post(() =>
                {
                    progress.Value = (position + p.Fraction) / chosen.Count;
                    status.Text = item.Name + ": " + p.Message;
                }), token), token);
                onImported(result.Instance);
                done++;
                log("Importada \"" + result.Instance.Name + "\" de " + LauncherImport.ProviderLabel(item.Provider) + ": " + result.Files + " arquivos → " + result.Directory);
                if (result.Skipped.Count > 0) log("Pulados por segurança: " + string.Join(" | ", result.Skipped));
                if (!item.RunsOnLinux) log(item.Warning ?? "");
            }
            progress.Value = 1;
            status.Text = done + " instância(s) importada(s). Elas já aparecem na lista principal.";
        }
        catch (OperationCanceledException) { status.Text = "Importação cancelada (" + done + " concluída(s); a cópia interrompida foi descartada)."; }
        catch (Exception ex) { status.Text = "Erro: " + ex.Message; log("Importação: " + ex.Message); }
        finally { Busy(false); RefreshTargets(); }
    }

    async Task ImportWorlds()
    {
        if (worldTarget.SelectedItem is not Instance target || running != null) { status.Text = "Crie ou importe uma instância de destino primeiro."; return; }
        var source = await PickFolder("Escolha a pasta saves, um mundo ou uma instância");
        if (source == null && !string.IsNullOrWhiteSpace(path.Text) && status.Text?.StartsWith("Seletor") == true) source = path.Text.Trim();
        if (source == null) return;
        Busy(true);
        progress.IsIndeterminate = true;
        try
        {
            var dest = core.Installer.InstanceDirectory(target.GameVersion, target.Id);
            var created = await Task.Run(() => LauncherImport.ImportWorlds(source, dest, m => Dispatcher.UIThread.Post(() => status.Text = m), running!.Token));
            status.Text = created.Count + " mundo(s) copiado(s) para \"" + target.Name + "\": " + string.Join(", ", created);
            log(status.Text);
        }
        catch (OperationCanceledException) { status.Text = "Cancelado."; }
        catch (Exception ex) { status.Text = "Erro: " + ex.Message; }
        finally { progress.IsIndeterminate = false; Busy(false); }
    }
}
