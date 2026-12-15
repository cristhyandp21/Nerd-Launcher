using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using NerdLauncher.Core;
using NerdLauncher.Core.Auth;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Linux;

public sealed class MainWindow : Window
{
    readonly Launcher core;
    Preferences prefs;
    MinecraftAccount? account;
    CancellationTokenSource? running;
    Process? game;

    readonly ListBox instances = new() { MinHeight = 260 };
    readonly TextBox nickname = new() { PlaceholderText = "Apelido (3–16 letras, números ou _)", MaxLength = 16 };
    readonly RadioButton offline = new() { Content = "Offline", GroupName = "conta" };
    readonly RadioButton microsoft = new() { Content = "Microsoft", GroupName = "conta" };
    readonly Button signIn = new() { Content = "Entrar com Microsoft" };
    readonly TextBlock accountStatus = Ui.Text("", 12, Ui.Muted);
    readonly TextBox java = new() { PlaceholderText = "Automático (Java oficial da Mojang para Linux)" };
    readonly TextBlock selected = Ui.Text("Nenhuma instância selecionada", 18, null, FontWeight.SemiBold);
    readonly TextBlock selectedInfo = Ui.Text("", 13, Ui.Muted);
    readonly Button play = new() { Content = "JOGAR", FontSize = 18, FontWeight = FontWeight.Bold, MinWidth = 200, Height = 52, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    readonly Button cancel = new() { Content = "Cancelar", IsEnabled = false };
    readonly ProgressBar progress = new() { IsIndeterminate = false, Height = 6, Minimum = 0, Maximum = 1 };
    readonly TextBlock status = Ui.Text("Pronto.", 12, Ui.Muted);
    readonly TextBox log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("monospace"), FontSize = 11, Height = 170 };
    readonly List<string> logLines = new();

    public MainWindow(Launcher core)
    {
        this.core = core;
        Title = "Nerd Launcher · RN Team";
        Width = 1100; Height = 720; MinWidth = 900; MinHeight = 600;
        Background = Ui.Background;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://nerd-launcher/Assets/rabbit.png"))); } catch { }

        try { prefs = core.LoadPreferences(); }
        catch (Exception ex) { prefs = new Preferences(); Log("profiles.json inválido, usando padrão: " + ex.Message); }
        account = core.Sessions.Load();

        play.Background = Ui.Green; play.Foreground = Brushes.White;
        signIn.Background = Ui.Accent; signIn.Foreground = Brushes.White;
        Content = Build();
        Refresh();
        Log("Nerd Launcher " + ProductInfo.Version + " · dados em " + core.Root);
        if (Program.ImportUiPath != null) Opened += async (_, _) => await OpenImport(Program.ImportUiPath);
    }

    /// <summary>Abre "Importar de outro launcher"; cada instância copiada entra no profiles.json na hora.</summary>
    async Task OpenImport(string? initialPath)
    {
        var window = new ImportWindow(core, prefs, imported =>
        {
            prefs.Instances.Add(imported);
            prefs.LastPlayedInstanceId = imported.Id;
            SaveQuiet();
            Refresh();
        }, Log, initialPath);
        await window.ShowDialog(this);
        Refresh();
    }

    Control Build()
    {
        Image? logo = null;
        try { logo = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://nerd-launcher/Assets/rabbit.png"))), Width = 44, Height = 44 }; } catch { }
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var titles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        if (logo != null) titles.Children.Add(logo);
        titles.Children.Add(new StackPanel { Children = { Ui.Text("NERD LAUNCHER", 22, null, FontWeight.Bold), Ui.Text("RN TEAM · edição Linux (prévia)", 11, Ui.Accent, FontWeight.SemiBold) } });
        var version = Ui.Text(ProductInfo.Version, 12, Ui.Muted); version.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(version, Avalonia.Controls.Dock.Right);
        header.Children.Add(version); header.Children.Add(titles);

        // Coluna de instâncias
        var add = new Button { Content = "Nova" }; var edit = new Button { Content = "Editar" };
        var remove = new Button { Content = "Remover" }; var folder = new Button { Content = "Abrir pasta" };
        var importButton = new Button { Content = "Importar de outro launcher", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        importButton.Click += async (_, _) => await OpenImport(null);
        add.Click += async (_, _) => await EditInstance(null);
        edit.Click += async (_, _) => { if (instances.SelectedItem is Instance i) await EditInstance(i); };
        remove.Click += async (_, _) => await RemoveInstance();
        folder.Click += (_, _) => { if (instances.SelectedItem is Instance i) Safe(() => NerdLauncher.Core.Launcher.OpenFolder(core.Installer.InstanceDirectory(i.GameVersion, i.Id))); };
        instances.SelectionChanged += (_, _) => ShowSelected();
        var left = Ui.Panel(new DockPanel
        {
            Children =
            {
                Docked(Ui.Text("Instâncias", 16, null, FontWeight.SemiBold), Avalonia.Controls.Dock.Top),
                Docked(importButton, Avalonia.Controls.Dock.Bottom),
                Docked(new WrapPanel { Margin = new Thickness(0, 10, 0, 0), Children = { add, edit, remove, folder } }, Avalonia.Controls.Dock.Bottom),
                new Border { Margin = new Thickness(0, 10, 0, 0), Child = instances }
            }
        });
        foreach (var b in new[] { add, edit, remove, folder }) b.Margin = new Thickness(0, 0, 6, 6);

        // Conta
        offline.IsCheckedChanged += (_, _) => { prefs.AccountMode = offline.IsChecked == true ? "offline" : "microsoft"; UpdateAccount(); SaveQuiet(); };
        nickname.LostFocus += (_, _) => { if (Preferences.NicknameValid(nickname.Text)) { prefs.Nickname = nickname.Text!; SaveQuiet(); } };
        signIn.Click += async (_, _) => await SignInOrOut();
        var accountCard = Ui.Panel(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Ui.Text("Conta", 16, null, FontWeight.SemiBold),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { offline, microsoft } },
                nickname, signIn, accountStatus
            }
        });

        // Jogo
        var detect = new Button { Content = "Detectar Java do sistema" };
        detect.Click += (_, _) =>
        {
            var found = JavaRuntime.FindJava();
            java.Text = found;
            Log(found.Length == 0 ? "Nenhum Java x86-64 encontrado (JAVA_HOME, PATH, /usr/lib/jvm). O launcher baixa o oficial da Mojang." : "Java encontrado: " + found + " (Java " + JavaRuntime.JavaMajor(found) + ")");
        };
        java.LostFocus += (_, _) => { prefs.Java = java.Text ?? ""; SaveQuiet(); };
        play.Click += async (_, _) => await Play();
        cancel.Click += (_, _) => { running?.Cancel(); try { game?.Kill(true); } catch { } };
        var gameCard = Ui.Panel(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                selected, selectedInfo,
                Ui.Text("Java", 13, Ui.Muted), new DockPanel { Children = { Docked(detect, Avalonia.Controls.Dock.Right), java } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 8, 0, 0), Children = { play, cancel } },
                progress, status
            }
        });
        detect.Margin = new Thickness(8, 0, 0, 0);

        var right = new StackPanel { Spacing = 14, Children = { accountCard, gameCard } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("360,16,*") };
        Grid.SetColumn(left, 0); Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);

        var logPanel = Ui.Panel(new StackPanel { Spacing = 6, Children = { Ui.Text("Registro", 13, Ui.Muted), log } }, 10);
        logPanel.Margin = new Thickness(0, 14, 0, 0);
        var root = new DockPanel { Margin = new Thickness(20) };
        root.Children.Add(Docked(header, Avalonia.Controls.Dock.Top));
        root.Children.Add(Docked(logPanel, Avalonia.Controls.Dock.Bottom));
        root.Children.Add(grid);
        return root;
    }

    static T Docked<T>(T control, Avalonia.Controls.Dock dock) where T : Control { DockPanel.SetDock(control, dock); return control; }

    void Refresh()
    {
        var keep = (instances.SelectedItem as Instance)?.Id ?? prefs.LastPlayedInstanceId;
        instances.ItemsSource = null;
        instances.ItemsSource = prefs.Instances.ToList();
        instances.SelectedItem = prefs.Instances.FirstOrDefault(i => i.Id == keep) ?? prefs.Instances.FirstOrDefault();
        nickname.Text = prefs.Nickname;
        java.Text = prefs.Java;
        offline.IsChecked = prefs.AccountMode != "microsoft";
        microsoft.IsChecked = prefs.AccountMode == "microsoft";
        UpdateAccount(); ShowSelected();
    }

    void UpdateAccount()
    {
        bool ms = microsoft.IsChecked == true;
        nickname.IsVisible = !ms; signIn.IsVisible = ms;
        signIn.Content = account == null ? "Entrar com Microsoft" : "Sair (" + account.Name + ")";
        accountStatus.Text = ms
            ? (account == null ? "O navegador padrão abre o login da Microsoft; o retorno volta para http://localhost." : "Conectado como " + account.Name + ".")
            : "Modo offline: servidores com autenticação (online-mode) não aceitam esta conta.";
    }

    void ShowSelected()
    {
        if (instances.SelectedItem is not Instance i) { selected.Text = "Nenhuma instância selecionada"; selectedInfo.Text = "Crie uma instância em \"Nova\"."; play.IsEnabled = false; return; }
        selected.Text = i.Name;
        var supported = Versions.LinuxSupportsLoader(i.Loader) && (i.Loader == null || Versions.CompatibleLoader(i.Loader, i.GameVersion, i.LoaderVersion));
        selectedInfo.Text = "Minecraft " + i.GameVersion + " · " + Versions.LoaderName(i.Loader) + (i.LoaderVersion != null ? " " + i.LoaderVersion : "") + " · " + i.Memory + " MiB" +
            (supported ? "" : "\n" + Versions.LoaderName(i.Loader) + " " + i.LoaderVersion + " não é compatível com o Minecraft " + i.GameVersion + " neste launcher.");
        play.IsEnabled = supported && running == null;
    }

    void Log(string line)
    {
        Dispatcher.UIThread.Post(() =>
        {
            logLines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + line);
            if (logLines.Count > 400) logLines.RemoveRange(0, logLines.Count - 400);
            log.Text = string.Join('\n', logLines);
            log.CaretIndex = log.Text.Length;
        });
    }

    void SetStatus(string text) => Dispatcher.UIThread.Post(() => status.Text = text);

    void SaveQuiet() { try { core.SavePreferences(prefs); } catch (Exception ex) { Log("Não foi possível salvar o profiles.json: " + ex.Message); } }

    void Safe(Action action) { try { action(); } catch (Exception ex) { _ = Ui.Message("Nerd Launcher", ex.Message).ShowDialog(this); } }

    async Task EditInstance(Instance? source)
    {
        var dialog = new InstanceDialog(core, source);
        var result = await dialog.ShowDialog<Instance?>(this);
        if (result == null) return;
        try
        {
            if (source == null) prefs.Instances.Add(result);
            else
            {
                if (source.GameVersion != result.GameVersion)
                {
                    // Corrige o problema da edição Windows: mundos ficavam presos na pasta da versão antiga.
                    var from = core.Installer.InstanceDirectory(source.GameVersion, source.Id);
                    var to = core.Installer.InstanceDirectory(result.GameVersion, source.Id);
                    if (Directory.Exists(from) && !Directory.Exists(to)) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); Directory.Move(from, to); Log("Pasta da instância movida para " + to); }
                }
                var index = prefs.Instances.FindIndex(i => i.Id == source.Id);
                prefs.Instances[index] = result;
            }
            prefs.LastPlayedInstanceId = result.Id;
            core.SavePreferences(prefs);
            Refresh();
        }
        catch (Exception ex) { await Ui.Message("Nerd Launcher", ex.Message).ShowDialog(this); }
    }

    async Task RemoveInstance()
    {
        if (instances.SelectedItem is not Instance i) return;
        var confirm = new ConfirmDialog("Remover instância", "Remover \"" + i.Name + "\"? A pasta (mundos, mods, configs) vai para a lixeira do launcher, em " + Path.Combine(core.Root, "lixeira") + ".");
        if (!await confirm.ShowDialog<bool>(this)) return;
        try { var moved = core.RemoveInstance(prefs, i); Log(moved == null ? "Instância removida." : "Instância removida; pasta movida para " + moved); Refresh(); }
        catch (Exception ex) { await Ui.Message("Nerd Launcher", ex.Message).ShowDialog(this); }
    }

    async Task SignInOrOut()
    {
        if (account != null) { core.Sessions.Clear(); account = null; UpdateAccount(); Log("Sessão Microsoft removida."); return; }
        signIn.IsEnabled = false;
        try
        {
            SetStatus("Aguardando o login no navegador...");
            account = await Task.Run(() => MicrosoftAuth.SignIn(MicrosoftAuth.OpenBrowser, CancellationToken.None));
            core.Sessions.Save(account);
            Log("Conectado como " + account.Name + ".");
            SetStatus("Pronto.");
        }
        catch (Exception ex) { Log("Login Microsoft: " + ex.Message); SetStatus(ex.Message); }
        finally { signIn.IsEnabled = true; UpdateAccount(); }
    }

    async Task Play()
    {
        if (instances.SelectedItem is not Instance i || running != null) return;
        bool ms = microsoft.IsChecked == true;
        if (!ms && !Preferences.NicknameValid(nickname.Text)) { await Ui.Message("Nerd Launcher", "Escolha um apelido válido (3 a 16 caracteres: letras, números ou _).").ShowDialog(this); return; }
        if (!ms) prefs.Nickname = nickname.Text!;
        prefs.Java = java.Text ?? ""; prefs.LastPlayedInstanceId = i.Id; SaveQuiet();
        running = new CancellationTokenSource();
        play.IsEnabled = false; cancel.IsEnabled = true; progress.IsIndeterminate = true;
        var token = running.Token;
        try
        {
            if (ms)
            {
                if (account == null) throw new IOException("Entre com a conta Microsoft primeiro.");
                account = await MicrosoftAuth.Renew(account, token);
                core.Sessions.Save(account);
            }
            var request = new LaunchRequest
            {
                Nickname = ms ? account!.Name : prefs.Nickname, Memory = i.Memory, Java = string.IsNullOrWhiteSpace(prefs.Java) ? null : prefs.Java,
                InstanceId = i.Id, GameVersion = i.GameVersion, Loader = i.Loader, LoaderVersion = i.LoaderVersion, Account = ms ? account : null
            };
            var plan = await Task.Run(() => core.Installer.Prepare(request, m => { SetStatus(m); Log(m); }, token), token);
            Log("Iniciando: " + plan.Display());
            SetStatus("Jogo em execução.");
            game = NerdLauncher.Core.Launcher.Start(plan, Log);
            await game.WaitForExitAsync(token);
            Log("O jogo foi encerrado (código " + game.ExitCode + ").");
            SetStatus("Pronto.");
        }
        catch (OperationCanceledException) { Log("Cancelado."); SetStatus("Cancelado."); }
        catch (Exception ex) { Log("Erro: " + ex.Message); SetStatus("Erro: " + ex.Message); }
        finally
        {
            running?.Dispose(); running = null; game = null;
            cancel.IsEnabled = false; progress.IsIndeterminate = false; ShowSelected();
        }
    }
}

sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message)
    {
        Title = title; Width = 480; SizeToContent = SizeToContent.Height; Background = Ui.Background; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var yes = new Button { Content = "Remover", MinWidth = 100 }; var no = new Button { Content = "Cancelar", MinWidth = 100 };
        yes.Click += (_, _) => Close(true); no.Click += (_, _) => Close(false);
        Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children = { Ui.Text(message), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, yes } } } };
    }
}
