using System.IO;
using System.Windows;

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

        int renderIdx = Array.FindIndex(e.Args, a => a.Equals("--render-guide", StringComparison.OrdinalIgnoreCase));
        if (renderIdx >= 0)
        {
            string outDir = renderIdx + 1 < e.Args.Length
                ? e.Args[renderIdx + 1]
                : Path.Combine(AppContext.BaseDirectory, "guide-screenshots");

            var win = new MainWindow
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
            await win.CaptureGuideScreenshotsAsync(outDir);
            Shutdown(0);
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }
}
