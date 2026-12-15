using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace NerdLauncher.Linux;

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Program.Lock == null
                ? Ui.Message("Nerd Launcher", "O Nerd Launcher já está aberto nesta sessão.", close: true)
                : new MainWindow(Program.Core!);
            desktop.Exit += (_, _) => Program.Lock?.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Cores e pequenos construtores de UI (tema escuro inspirado na edição Windows).</summary>
static class Ui
{
    public static readonly IBrush Background = Brush.Parse("#0d1117");
    public static readonly IBrush Card = Brush.Parse("#161b22");
    public static readonly IBrush Border = Brush.Parse("#30363d");
    public static readonly IBrush Accent = Brush.Parse("#2f81f7");
    public static readonly IBrush Green = Brush.Parse("#2ea043");
    public static readonly IBrush Muted = Brush.Parse("#8b949e");

    public static TextBlock Text(string text, double size = 14, IBrush? color = null, FontWeight weight = FontWeight.Normal)
        => new() { Text = text, FontSize = size, Foreground = color ?? Brushes.White, FontWeight = weight, TextWrapping = TextWrapping.Wrap };

    public static Border Panel(Control child, double padding = 16)
        => new() { Background = Card, BorderBrush = Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(padding), Child = child };

    public static Window Message(string title, string message, bool close = false)
    {
        var ok = new Button { Content = "OK", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, MinWidth = 90 };
        var w = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, Background = Background, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children = { Text(message), ok } }
        };
        ok.Click += (_, _) => w.Close();
        return w;
    }
}
