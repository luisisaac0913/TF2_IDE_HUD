using System.IO;
using System.Windows;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.Launcher;

public partial class App : Application
{
    private SingleAppInstanceGuard? _instanceGuard;

    public bool IsDarkTheme { get; private set; } = true;

    public void SetTheme(bool dark)
    {
        IsDarkTheme = dark;
        var merged = Resources.MergedDictionaries;
        if (merged.Count == 0) return;
        merged[0] = new ResourceDictionary
        {
            Source = new Uri(dark ? "Themes/ThemeTokens.Dark.xaml" : "Themes/ThemeTokens.Light.xaml", UriKind.Relative)
        };
    }

    public void ReleaseSingleInstanceLock()
    {
        _instanceGuard?.Dispose();
        _instanceGuard = null;
    }

    public bool TryReacquireSingleInstanceLock()
    {
        _instanceGuard ??= SingleAppInstanceGuard.TryAcquire(TimeSpan.Zero);
        return _instanceGuard != null;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        int simIdx = Array.FindIndex(e.Args, a => a.Equals("--simulate-hub", StringComparison.OrdinalIgnoreCase));
        if (simIdx >= 0)
        {
            string outPath = simIdx + 1 < e.Args.Length
                ? e.Args[simIdx + 1]
                : Path.Combine(Path.GetTempPath(), "tf2-launcher-e2e.md");

            var win = new LauncherWindow
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000,
                Width = 1240,
                Height = 820
            };
            MainWindow = win;
            win.Show();
            int exitCode = await win.RunHubSimulationAsync(outPath);
            Shutdown(exitCode);
            return;
        }

        int renderIdx = Array.FindIndex(e.Args, a => a.Equals("--render-guide-hub", StringComparison.OrdinalIgnoreCase));
        if (renderIdx >= 0)
        {
            string outDir = renderIdx + 1 < e.Args.Length
                ? e.Args[renderIdx + 1]
                : Path.Combine(AppContext.BaseDirectory, "guide-screenshots");

            var win = new LauncherWindow
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000,
                Width = 1240,
                Height = 820
            };
            MainWindow = win;
            win.Show();
            await win.CaptureHubScreenshotsAsync(outDir);
            Shutdown(0);
            return;
        }

        var wait = SingleAppInstanceGuard.HasHandoffFlag(e.Args)
            ? TimeSpan.FromSeconds(5)
            : TimeSpan.Zero;
        _instanceGuard = SingleAppInstanceGuard.TryAcquire(wait);
        if (_instanceGuard == null)
        {
            SingleAppInstanceGuard.FocusRunningInstance();
            Shutdown(0);
            return;
        }

        var main = new LauncherWindow();
        MainWindow = main;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseSingleInstanceLock();
        base.OnExit(e);
    }
}
