using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.App;

public partial class AnimSimulatorWindow : Window
{
    private readonly Func<string> _getProjectRoot;
    private readonly Func<SchemeIndex?> _getSchemeIndex;
    private readonly Action<HudAnimFrameState?, string?> _applyFrame;
    private readonly Action<string> _onSaved;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };

    private HudAnimationsDocument? _animDoc;
    private string? _previewColorRgba;
    private double _elapsed;

    public bool IsSimulationRunning => _timer.IsEnabled;

    public AnimSimulatorWindow(
        Func<string> getProjectRoot,
        Func<SchemeIndex?> getSchemeIndex,
        Action<HudAnimFrameState?, string?> applyFrame,
        Action<string> onSaved)
    {
        InitializeComponent();
        _getProjectRoot = getProjectRoot;
        _getSchemeIndex = getSchemeIndex;
        _applyFrame = applyFrame;
        _onSaved = onSaved;

        EventCombo.ItemsSource = HudAnimationSimulator.SupportedEvents
            .Select(e => e.DisplayName).ToList();
        EventCombo.SelectedIndex = 0;
        SpeedCombo.ItemsSource = new[] { "0.5x", "1.0x", "1.5x", "2.0x" };
        SpeedCombo.SelectedIndex = 1;

        ColorPicker.ColorPicked += (_, rgba) =>
        {
            _previewColorRgba = rgba;
            if (_timer.IsEnabled)
                EvaluateFrame();
        };

        _timer.Tick += (_, _) =>
        {
            _elapsed += 0.033 * GetSpeedMultiplier();
            EvaluateFrame();
        };

        Closed += (_, _) => StopSimulation();
        ReloadDocument();
    }

    public void ReloadDocument()
    {
        var root = _getProjectRoot();
        if (string.IsNullOrEmpty(root))
        {
            _animDoc = null;
            return;
        }
        var animPath = Path.Combine(root, "scripts", "toonhudanimations.txt");
        _animDoc = File.Exists(animPath) ? HudAnimationsParser.ParseFile(animPath) : null;
        SyncColorPicker();
    }

    public string GetSelectedEventName()
    {
        int idx = EventCombo.SelectedIndex;
        if (idx >= 0 && idx < HudAnimationSimulator.SupportedEvents.Length)
            return HudAnimationSimulator.SupportedEvents[idx].EventName;
        return HudAnimationSimulator.SupportedEvents[0].EventName;
    }

    public double GetSpeedMultiplier()
    {
        var raw = (SpeedCombo.SelectedItem as string ?? "1.0x").TrimEnd('x', 'X');
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double mult)
            ? Math.Clamp(mult, 0.25, 4.0)
            : 1.0;
    }

    public void StartSimulation()
    {
        ReloadDocument();
        _elapsed = 0;
        PlayToggle.IsChecked = true;
        PlayToggle.Content = "⏹ Detener";
        _timer.Start();
        EvaluateFrame();
    }

    public void StopSimulation()
    {
        _timer.Stop();
        PlayToggle.IsChecked = false;
        PlayToggle.Content = "▶ Simular";
        LiveTimeLabel.Text = "Detenido · 0.00 s";
        CycleProgressBar.Value = 0;
        _applyFrame(null, null);
    }

    private void SyncColorPicker()
    {
        if (_animDoc == null) return;
        var (targetVal, _) = HudAnimationSimulator.ReadPrimaryVisualSettings(_animDoc, GetSelectedEventName());
        _previewColorRgba = null;
        ColorPicker.SetValueFromVdf(targetVal, _getSchemeIndex(), allowTokenSelection: false);
    }

    private void EvaluateFrame()
    {
        if (_animDoc == null) return;
        var evName = GetSelectedEventName();
        (byte R, byte G, byte B, byte A)? colorOv = null;
        if (!string.IsNullOrWhiteSpace(_previewColorRgba) &&
            SchemeIndexer.TryParseRgba(_previewColorRgba, out byte r, out byte g, out byte b, out byte a))
        {
            colorOv = (r, g, b, a);
        }

        var frame = HudAnimationSimulator.Evaluate(_animDoc, _getSchemeIndex(), evName, _elapsed, colorOv);
        _applyFrame(frame, evName);
        LiveTimeLabel.Text = $"Reproduciendo {evName} · {_elapsed:0.00} s";
        CycleProgressBar.Value = (_elapsed % 1.0) * 100.0;
    }

    private void EventCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _elapsed = 0;
        SyncColorPicker();
        if (_timer.IsEnabled)
            EvaluateFrame();
    }

    private void PlayToggle_Click(object sender, RoutedEventArgs e)
    {
        if (PlayToggle.IsChecked == true)
            StartSimulation();
        else
            StopSimulation();
    }

    private void SaveAnimBtn_Click(object sender, RoutedEventArgs e)
    {
        var root = _getProjectRoot();
        if (string.IsNullOrEmpty(root)) return;
        var animPath = Path.Combine(root, "scripts", "toonhudanimations.txt");
        var evName = GetSelectedEventName();
        var speed = GetSpeedMultiplier();
        if (!HudAnimationSimulator.UpdateEventColorAndSpeed(animPath, evName, _previewColorRgba, speed))
        {
            MessageBox.Show(this, "Cambia primero el color o la velocidad antes de guardar.",
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SpeedCombo.SelectedIndex = 1;
        ReloadDocument();
        _onSaved(evName);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
