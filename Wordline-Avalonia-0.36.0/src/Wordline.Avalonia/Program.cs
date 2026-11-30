using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Wordline.Engine;

namespace Wordline.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool software = args.Contains("--software", StringComparer.OrdinalIgnoreCase);
        string? project = args.FirstOrDefault(x => x.EndsWith(".wordline", StringComparison.OrdinalIgnoreCase) ||
            x.EndsWith(".wordline-edit.json", StringComparison.OrdinalIgnoreCase));
        EditingSession.ConfigureRuntime(AppContext.BaseDirectory);
        Build(software).StartWithClassicDesktopLifetime(
            project == null ? [] : [project], ShutdownMode.OnMainWindowClose);
    }

    internal static AppBuilder Build(bool software) => AppBuilder.Configure<WordlineApp>()
        .UsePlatformDetect()
        .With(new Win32PlatformOptions
        {
            RenderingMode = software ? [Win32RenderingMode.Software]
                : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software],
            CompositionMode = software ? [Win32CompositionMode.RedirectionSurface]
                : [Win32CompositionMode.WinUIComposition, Win32CompositionMode.RedirectionSurface]
        });
}

internal sealed class WordlineApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(new EditingSession());
            desktop.MainWindow = window;
            if (desktop.Args?.FirstOrDefault() is string path)
                window.Opened += async (_, _) => await window.OpenPath(path);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
