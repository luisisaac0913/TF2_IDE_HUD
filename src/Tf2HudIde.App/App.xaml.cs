using System.IO;
using System.Windows;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.App;

public partial class App : Application
{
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

        var main = new MainWindow(opts);
        MainWindow = main;
        main.Show();
    }
}
