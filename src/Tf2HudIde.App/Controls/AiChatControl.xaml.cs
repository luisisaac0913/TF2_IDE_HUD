using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tf2HudIde.Core.Ai;

namespace Tf2HudIde.App.Controls;

public partial class AiChatControl : UserControl
{
    private readonly AiConfigStore _configStore;
    private readonly List<AiChatTurn> _history = [];
    private AiSettings _settings;
    private Func<AiHudContextSnapshot>? _contextProvider;
    private bool _isLoadingSettings;
    private bool _isSending;

    public event EventHandler? CloseRequested;
    public event EventHandler<IReadOnlyList<AiProposedAction>>? ApplyActionsRequested;
    public event EventHandler<string>? StatusToastRequested;

    public AiChatControl()
    {
        InitializeComponent();
        var localConfig = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tf2HudIde",
            "ai-config.json");
        _configStore = new AiConfigStore(localConfig, new DpapiSecretProtector());
        _settings = _configStore.Load();
        PopulateSettingsUi();
    }

    public void InitializeContextProvider(Func<AiHudContextSnapshot> provider)
    {
        _contextProvider = provider;
        RefreshContextBadge();
    }

    public void RefreshContextBadge()
    {
        if (_contextProvider == null) return;
        var ctx = _contextProvider();
        var sel = string.IsNullOrWhiteSpace(ctx.SelectedControlKey)
            ? string.Empty
            : $" · {ctx.SelectedControlFriendlyName ?? ctx.SelectedControlKey}";
        ContextSummaryText.Text = $"{ctx.ActiveFileRelative}{sel}";
        UpdateProviderBadge();
    }

    public void AddShowcaseSampleConversation()
    {
        if (_history.Count > 0) return;
        EmptyStatePanel.Visibility = Visibility.Collapsed;
        AppendMessageBubble("user", "Pon el color principal en cian esports y sube un 15% el tamaño de la vida.", []);
        var sampleActions = new List<AiProposedAction>
        {
            new("set_color_token", ColorToken: "G_Highlight", Rgba: "0 212 255 255", Summary: "Color principal -> Cian esports (0 212 255 255)"),
            new("scale_group", TargetFile: "resource/ui/hudplayerhealth.res", ControlKey: "G_PlayerStatusHealthValue", ScaleRatio: 1.15, Summary: "Escalar vida + sombra + fuente (+15%)")
        };
        AppendMessageBubble("assistant",
            "Listo: actualizo `G_Highlight` en `clientscheme_colors.res` y escalo el grupo de Vida junto con su fuente en `clientscheme_fonts.res`.",
            sampleActions,
            autoApplied: false);
    }

    private void PopulateSettingsUi()
    {
        _isLoadingSettings = true;
        foreach (ComboBoxItem item in ProviderCombo.Items)
        {
            if (item.Tag is string tag && string.Equals(tag, _settings.Provider.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                ProviderCombo.SelectedItem = item;
                break;
            }
        }
        ModelBox.Text = _settings.ModelName;
        EndpointBox.Text = _settings.EndpointUrl;
        ApiKeyBox.Password = _settings.ApiKey;
        AutoApplyCheck.IsChecked = _settings.AutoApplyActions;
        DetectModelsBtn.Visibility = _settings.Provider == AiProviderKind.GoogleGemini ? Visibility.Visible : Visibility.Collapsed;
        _isLoadingSettings = false;
        UpdateProviderBadge();
    }

    private void UpdateProviderBadge()
    {
        bool ready = _settings.Provider == AiProviderKind.OllamaLocal || !string.IsNullOrWhiteSpace(_settings.ApiKey);
        string providerShort = _settings.Provider switch
        {
            AiProviderKind.GoogleGemini => "Gemini",
            AiProviderKind.OpenAiCompatible => "OpenAI",
            AiProviderKind.AnthropicClaude => "Claude",
            AiProviderKind.OllamaLocal => "Ollama",
            _ => "IA"
        };

        ProviderStatusText.Text = ready ? $"Listo · {providerShort}" : $"Sin clave · {providerShort}";
        ProviderStatusText.Foreground = TryFindResource(ready ? "DuoGreenBrush" : "DuoOrangeBrush") as Brush ?? Brushes.Orange;
    }

    private void ToggleSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClearChat_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        MessagesHost.Children.Clear();
        EmptyStatePanel.Visibility = Visibility.Visible;
    }

    private void ClosePanel_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void ProviderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings) return;
        if (ProviderCombo.SelectedItem is ComboBoxItem item && item.Tag is string raw &&
            Enum.TryParse<AiProviderKind>(raw, out var kind))
        {
            var (defUrl, defModel) = AiConfigStore.GetProviderDefaults(kind);
            EndpointBox.Text = defUrl;
            ModelBox.Text = defModel;
            DetectModelsBtn.Visibility = kind == AiProviderKind.GoogleGemini ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void DetectModels_Click(object sender, RoutedEventArgs e)
    {
        var tempSettings = new AiSettings(
            AiProviderKind.GoogleGemini,
            EndpointBox.Text.Trim(),
            ModelBox.Text.Trim(),
            ApiKeyBox.Password,
            AutoApplyCheck.IsChecked == true);

        try
        {
            DetectModelsBtn.IsEnabled = false;
            var models = await AiAssistantService.ListAvailableModelsAsync(tempSettings);
            var best = models.FirstOrDefault(m => m.Contains("3.8", StringComparison.OrdinalIgnoreCase) && m.Contains("flash", StringComparison.OrdinalIgnoreCase))
                       ?? models.FirstOrDefault(m => m.Contains("flash", StringComparison.OrdinalIgnoreCase))
                       ?? models.FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(best))
            {
                ModelBox.Text = best;
                StatusToastRequested?.Invoke(this, $"Modelo detectado: {best}");
            }
            else
            {
                StatusToastRequested?.Invoke(this, "No se pudieron listar modelos (revisa tu API Key)");
            }
        }
        catch (Exception ex)
        {
            StatusToastRequested?.Invoke(this, ex.Message);
        }
        finally
        {
            DetectModelsBtn.IsEnabled = true;
        }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var provider = AiProviderKind.GoogleGemini;
        if (ProviderCombo.SelectedItem is ComboBoxItem item && item.Tag is string raw &&
            Enum.TryParse<AiProviderKind>(raw, out var parsed))
            provider = parsed;

        _settings = new AiSettings(
            provider,
            EndpointBox.Text.Trim(),
            ModelBox.Text.Trim(),
            ApiKeyBox.Password,
            AutoApplyCheck.IsChecked == true);
        _configStore.Save(_settings);
        UpdateProviderBadge();
        SettingsPanel.Visibility = Visibility.Collapsed;
        StatusToastRequested?.Invoke(this, "Configuración de IA guardada localmente (cifrada DPAPI)");
    }

    private void AutoApplyCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { AutoApplyActions = AutoApplyCheck.IsChecked == true };
        _configStore.Save(_settings);
    }

    private void QuickPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string prompt)
            _ = SendUserPromptAsync(prompt);
    }

    private void PromptInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            _ = SendUserPromptAsync(PromptInputBox.Text);
        }
    }

    private void SendPrompt_Click(object sender, RoutedEventArgs e)
    {
        _ = SendUserPromptAsync(PromptInputBox.Text);
    }

    private async Task SendUserPromptAsync(string rawPrompt)
    {
        var prompt = rawPrompt.Trim();
        if (string.IsNullOrEmpty(prompt) || _isSending) return;

        bool needsKey = _settings.Provider != AiProviderKind.OllamaLocal;
        if (needsKey && string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            SettingsPanel.Visibility = Visibility.Visible;
            StatusToastRequested?.Invoke(this, "Ingresa y guarda tu API Key personal primero");
            return;
        }

        _isSending = true;
        SendBtn.IsEnabled = false;
        PromptInputBox.Text = string.Empty;
        EmptyStatePanel.Visibility = Visibility.Collapsed;

        _history.Add(new AiChatTurn("user", prompt));
        AppendMessageBubble("user", prompt, []);

        var thinkingBanner = new TextBlock
        {
            Text = "Pensando respuesta...",
            FontSize = 11.5,
            FontStyle = FontStyles.Italic,
            Foreground = TryFindResource("TextMutedBrush") as Brush ?? Brushes.Gray,
            Margin = new Thickness(4, 4, 4, 8)
        };
        MessagesHost.Children.Add(thinkingBanner);
        MessagesScroll.ScrollToBottom();

        try
        {
            var ctx = _contextProvider?.Invoke() ?? new AiHudContextSnapshot(
                "TF2 HUD", "BasicVisual", "Todo el HUD", null, null,
                new Dictionary<string, string>(), null, null);

            var response = await AiAssistantService.SendChatAsync(_settings, _history, ctx);
            MessagesHost.Children.Remove(thinkingBanner);

            _history.Add(new AiChatTurn("assistant", response.ReplyText));
            bool autoApplied = _settings.AutoApplyActions && response.ProposedActions.Count > 0;
            AppendMessageBubble("assistant", StripActionFence(response.ReplyText), response.ProposedActions, autoApplied);

            if (autoApplied)
                ApplyActionsRequested?.Invoke(this, response.ProposedActions);
        }
        catch (Exception ex)
        {
            MessagesHost.Children.Remove(thinkingBanner);
            AppendMessageBubble("assistant", $"No pude completar la petición: {ex.Message}", []);
        }
        finally
        {
            _isSending = false;
            SendBtn.IsEnabled = true;
            MessagesScroll.ScrollToBottom();
        }
    }

    private void AppendMessageBubble(
        string role,
        string messageText,
        IReadOnlyList<AiProposedAction> actions,
        bool autoApplied = false)
    {
        bool isUser = role.Equals("user", StringComparison.OrdinalIgnoreCase);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = isUser ? new Thickness(28, 0, 0, 8) : new Thickness(0, 0, 14, 8),
            Background = TryFindResource(isUser ? "BgSelectedBrush" : "BgSurfaceBrush") as Brush ?? Brushes.Transparent,
            BorderBrush = TryFindResource(isUser ? "DuoBlueBrush" : "BorderBrushMain") as Brush ?? Brushes.Gray,
            BorderThickness = new Thickness(1.2)
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = isUser ? "Tú" : "Asistente IA",
            FontSize = 10,
            FontWeight = FontWeights.ExtraBold,
            Foreground = TryFindResource(isUser ? "DuoBlueBrush" : "DuoPurpleBrush") as Brush ?? Brushes.MediumPurple,
            Margin = new Thickness(0, 0, 0, 3)
        });

        stack.Children.Add(new TextBlock
        {
            Text = messageText,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Foreground = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White
        });

        if (actions.Count > 0)
        {
            var actionBox = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 8, 0, 0),
                Background = TryFindResource("BgEditorBrush") as Brush ?? Brushes.Black,
                BorderBrush = TryFindResource("BorderBrushMain") as Brush ?? Brushes.Gray,
                BorderThickness = new Thickness(1)
            };

            var actionStack = new StackPanel();
            actionStack.Children.Add(new TextBlock
            {
                Text = $"ACCIONES EN EL HUD ({actions.Count})",
                FontSize = 9.5,
                FontWeight = FontWeights.ExtraBold,
                Foreground = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen,
                Margin = new Thickness(0, 0, 0, 4)
            });

            foreach (var act in actions)
            {
                var line = string.IsNullOrWhiteSpace(act.Summary) ? $"{act.Type} {act.ControlKey ?? act.ColorToken ?? act.FontFamily}" : act.Summary;
                actionStack.Children.Add(new TextBlock
                {
                    Text = $"• {line}",
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.LightGray,
                    Margin = new Thickness(0, 1, 0, 1)
                });
            }

            if (autoApplied)
            {
                actionStack.Children.Add(new TextBlock
                {
                    Text = "✓ Aplicado automáticamente (Ctrl+Z para deshacer)",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen,
                    Margin = new Thickness(0, 6, 0, 0)
                });
            }
            else
            {
                var applyBtn = new Button
                {
                    Style = TryFindResource("DuoGreenButton") as Style,
                    Content = "Aplicar cambios al HUD",
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 6, 0, 0),
                    Tag = actions
                };
                applyBtn.Click += (_, _) =>
                {
                    ApplyActionsRequested?.Invoke(this, actions);
                    applyBtn.IsEnabled = false;
                    applyBtn.Content = "✓ Aplicado";
                };
                actionStack.Children.Add(applyBtn);
            }

            actionBox.Child = actionStack;
            stack.Children.Add(actionBox);
        }

        card.Child = stack;
        MessagesHost.Children.Add(card);
        MessagesScroll.ScrollToBottom();
    }

    private static string StripActionFence(string raw)
    {
        var idx = raw.IndexOf("```hud-actions", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) idx = raw.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
        return idx > 0 ? raw[..idx].Trim() : raw.Trim();
    }
}
