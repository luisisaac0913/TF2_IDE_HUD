using System.IO;
using System.Windows;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.App;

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
        var opts = EditorLaunchOptions.Parse(e.Args);

        if (opts.RenderGuideOutDir != null)
        {
            var win = new MainWindow(new EditorLaunchOptions(null, null, true, false, null, opts.RenderGuideOutDir))
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000,
                Width = 1480,
                Height = 900
            };
            MainWindow = win;
            win.Show();
            await win.CaptureGuideScreenshotsAsync(opts.RenderGuideOutDir);
            Shutdown(0);
            return;
        }

        if (opts.SimulateHudReportPath != null)
        {
            DispatcherUnhandledException += (_, exArgs) =>
            {
                try { File.WriteAllText(opts.SimulateHudReportPath + ".crash.txt", exArgs.Exception.ToString()); } catch { }
            };
            try
            {
                var win = new MainWindow(new EditorLaunchOptions(null, null, true, false, null, null, opts.SimulateHudReportPath))
                {
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Left = -32000,
                    Top = -32000,
                    Width = 1480,
                    Height = 900
                };
                MainWindow = win;
                win.Show();
                int simExit = await win.RunFullHudSimulationAsync(opts.SimulateHudReportPath);
                Shutdown(simExit);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(opts.SimulateHudReportPath + ".crash.txt", ex.ToString()); } catch { }
                Shutdown(1);
            }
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

        var main = new MainWindow(opts);
        MainWindow = main;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseSingleInstanceLock();
        base.OnExit(e);
    }
}
