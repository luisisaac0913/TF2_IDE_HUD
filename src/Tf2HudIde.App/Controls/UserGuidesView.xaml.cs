using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Tf2HudIde.App.Controls;

public sealed record GuideTutorial(
    string Id,
    string Badge,
    string Title,
    string Subtitle,
    string ScreenshotFileName,
    string Tip,
    IReadOnlyList<(string StepTitle, string StepBody)> Steps,
    string? ActionLabel = null,
    string? ActionKey = null
);

public partial class UserGuidesView : UserControl
{
    private string _imagesDir = string.Empty;
    private string _selectedId = "new-hud";
    private List<GuideTutorial> _tutorials = [];

    public event EventHandler<string>? GuideActionRequested;

    public UserGuidesView()
    {
        InitializeComponent();
    }

    public void Initialize(string ideRoot)
    {
        _imagesDir = Path.Combine(ideRoot, "Documentacion", "imagenes");
        _tutorials = BuildTutorials();
        RenderTopics();
        SelectTutorial(_selectedId);
    }

    public void SelectTutorial(string id)
    {
        _selectedId = id;
        RenderTopics();
        var item = _tutorials.FirstOrDefault(t => t.Id == id) ?? _tutorials.First();
        RenderArticle(item);
    }

    private void RenderTopics()
    {
        TopicsHost.Children.Clear();
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textSecondary = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        var bgSurface = TryFindResource("BgSurfaceBrush") as Brush ?? Brushes.DimGray;
        var bgSelected = TryFindResource("BgSelectedBrush") as Brush ?? Brushes.SlateGray;
        var borderMain = TryFindResource("BorderBrushMain") as Brush ?? Brushes.Gray;
        var purple = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;

        foreach (var tut in _tutorials)
        {
            bool active = tut.Id == _selectedId;
            var card = new Border
            {
                Background = active ? bgSelected : bgSurface,
                BorderBrush = active ? purple : borderMain,
                BorderThickness = new Thickness(1.5, 1.5, 1.5, 3.5),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = tut.Badge.ToUpperInvariant(),
                FontSize = 10,
                FontWeight = FontWeights.ExtraBold,
                Foreground = purple
            });
            stack.Children.Add(new TextBlock
            {
                Text = tut.Title,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = textPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 2)
            });
            stack.Children.Add(new TextBlock
            {
                Text = tut.Subtitle,
                FontSize = 11,
                Foreground = textSecondary,
                TextWrapping = TextWrapping.Wrap
            });

            string capturedId = tut.Id;
            card.MouseLeftButtonUp += (_, _) => SelectTutorial(capturedId);
            card.Child = stack;
            TopicsHost.Children.Add(card);
        }
    }

    private void RenderArticle(GuideTutorial tut)
    {
        ArticleHost.Children.Clear();

        var cardStyle = TryFindResource("DuoCardStyle") as Style;
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textSecondary = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        var blue = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
        var green = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var purple = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;
        var yellow = TryFindResource("DuoYellowBrush") as Brush ?? Brushes.Gold;
        var borderStrong = TryFindResource("BorderBrushStrong") as Brush ?? Brushes.Gray;

        // Header badge + title
        var badge = new Border
        {
            Background = purple,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        badge.Child = new TextBlock { Text = tut.Badge, FontSize = 11, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White };
        ArticleHost.Children.Add(badge);

        ArticleHost.Children.Add(new TextBlock
        {
            Text = tut.Title,
            FontSize = 24,
            FontWeight = FontWeights.ExtraBold,
            Foreground = textPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        ArticleHost.Children.Add(new TextBlock
        {
            Text = tut.Subtitle,
            FontSize = 13.5,
            Foreground = textSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 18)
        });

        // Action CTA button if provided
        if (!string.IsNullOrEmpty(tut.ActionLabel) && !string.IsNullOrEmpty(tut.ActionKey))
        {
            var actionBtn = new Button
            {
                Style = TryFindResource("DuoGreenButton") as Style,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(16, 8, 16, 8),
                Margin = new Thickness(0, 0, 0, 18),
                Content = tut.ActionLabel
            };
            string key = tut.ActionKey;
            actionBtn.Click += (_, _) => GuideActionRequested?.Invoke(this, key);
            ArticleHost.Children.Add(actionBtn);
        }

        // Embedded Screenshot Card
        var imgPath = Path.Combine(_imagesDir, tut.ScreenshotFileName);
        if (File.Exists(imgPath))
        {
            var imgFrame = new Border
            {
                Style = cardStyle,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 18),
                BorderBrush = borderStrong
            };
            var imgStack = new StackPanel();
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(imgPath, UriKind.Absolute);
            bmp.EndInit();

            imgStack.Children.Add(new Image
            {
                Source = bmp,
                Stretch = Stretch.Uniform,
                MaxHeight = 460
            });
            imgStack.Children.Add(new TextBlock
            {
                Text = $"Captura real del IDE: {tut.ScreenshotFileName}",
                FontSize = 11,
                Foreground = textSecondary,
                Margin = new Thickness(4, 6, 4, 0)
            });
            imgFrame.Child = imgStack;
            ArticleHost.Children.Add(imgFrame);
        }

        // Numbered Steps
        for (int i = 0; i < tut.Steps.Count; i++)
        {
            var (stepTitle, stepBody) = tut.Steps[i];
            var stepCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(14) };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var numPill = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = i % 2 == 0 ? blue : green,
                VerticalAlignment = VerticalAlignment.Top
            };
            numPill.Child = new TextBlock
            {
                Text = (i + 1).ToString(),
                FontWeight = FontWeights.ExtraBold,
                FontSize = 13,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(numPill, 0);
            grid.Children.Add(numPill);

            var content = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            content.Children.Add(new TextBlock
            {
                Text = stepTitle,
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Foreground = textPrimary
            });
            content.Children.Add(new TextBlock
            {
                Text = stepBody,
                FontSize = 12.5,
                Foreground = textSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetColumn(content, 1);
            grid.Children.Add(content);

            stepCard.Child = grid;
            ArticleHost.Children.Add(stepCard);
        }

        // Tip Card
        var tipCard = new Border
        {
            Style = cardStyle,
            BorderBrush = yellow,
            Margin = new Thickness(0, 6, 0, 12),
            Padding = new Thickness(14)
        };
        var tipStack = new StackPanel();
        tipStack.Children.Add(new TextBlock
        {
            Text = "CONSEJO PRÁCTICO",
            FontSize = 11,
            FontWeight = FontWeights.ExtraBold,
            Foreground = yellow
        });
        tipStack.Children.Add(new TextBlock
        {
            Text = tut.Tip,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = textPrimary,
            Margin = new Thickness(0, 4, 0, 0)
        });
        tipCard.Child = tipStack;
        ArticleHost.Children.Add(tipCard);
    }

    private static List<GuideTutorial> BuildTutorials() =>
    [
        new(
            "new-hud",
            "Inicio Rápido",
            "Cómo crear un nuevo HUD (y tu perfil de proyecto)",
            "Usa el Launcher independiente estilo Visual Studio 2026 para crear un HUD limpio desde la plantilla base.",
            "05-start-hub-proyectos.png",
            "Cada HUD nuevo actualiza automáticamente info.vdf con tu nombre y guarda una copia independiente sin tocar la plantilla base.",
            [
                ("Abre el Launcher (Tf2HudIde.Launcher.exe)", "Al abrir el Launcher ves tus HUDs recientes a la izquierda y las acciones de creación/actualización desde GitHub a la derecha."),
                ("Pulsa 'Crear un nuevo HUD'", "Se abrirá el asistente de configuración donde escribes el nombre de tu HUD (ej. MiTF2HUD) y confirmas la carpeta destino."),
                ("Elige Configuración Básica o Avanzada", "Básica oculta el código VDF y te da controles visuales por zona; Avanzada abre el editor completo con código, linter y timeline."),
                ("Opcional: Vincula con tf/custom", "Marca la casilla o hazlo luego en TF2 Deploy para que TF2 cargue tu HUD en tiempo real sin copiar archivos manualmente.")
            ],
            "Abrir Asistente para Nuevo HUD",
            "open-wizard"
        ),
        new(
            "basic-mode",
            "Modo Visual Básico",
            "Cómo editar zonas sencillas y colores sin tocar código",
            "Personaliza Salud, Munición, Crosshairs, Transparencia y colores G_* de forma visual.",
            "07-modo-basico-visual.png",
            "En cualquier momento puedes alternar entre 'Modo Básico' y 'Modo Avanzado' desde la barra superior sin perder cambios.",
            [
                ("Activa o crea tu HUD en Modo Básico", "En Modo Básico el lienzo 2D ocupa todo el espacio central con botones rápidos por zona (Salud, Munición, TargetID, Scoreboard)."),
                ("Haz clic en una zona sencilla", "El IDE abre el archivo correspondiente y muestra sus cajas en el Wireframe 2D listas para mover o ajustar."),
                ("Usa el panel Tokens Rápidos (Paleta)", "Activa Viewmodels Transparentes (TVM), ajusta tamaño/opacidad de Crosshair1..3 y edita los colores G_* con vista previa instantánea."),
                ("Restaura cualquier cambio al instante", "Si algo no te gusta, el botón 'Restaurar Base' devuelve ese token o archivo a la plantilla original.")
            ],
            "Ir a Tokens Rápidos",
            "open-tokens"
        ),
        new(
            "move-elements",
            "Diseño Visual 2D",
            "Cómo mover y redimensionar elementos en el HUD",
            "Domina el Wireframe Canvas 2D, el anclaje proporcional de TF2 y el Inspector de propiedades.",
            "01-ide-tema-oscuro-split.png",
            "Al arrastrar una caja en el Wireframe, el IDE conserva automáticamente prefijos como c- (centro) o r (borde derecho) para que tu HUD siga centrado en cualquier monitor.",
            [
                ("Selecciona un elemento en el lienzo", "Haz clic sobre cualquier rectángulo del Wireframe (por ejemplo PlayerStatusHealthImageBG o AmmoInClip)."),
                ("Arrastra para mover o usa la esquina amarilla", "Arrastra el cuerpo de la caja para cambiar xpos/ypos, o la esquina inferior derecha para cambiar wide/tall."),
                ("Ajusta con precisión en el Inspector derecho", "Escribe valores exactos como cs-0.5 (centrado exacto) o f0 (ancho completo), y activa Minmode arriba para probar la vista compacta."),
                ("Activa 'Ver Ocultos' si falta algún elemento", "Muchos elementos de la plantilla base usan visible 0 o -9999; activa 'Ver Ocultos' en la barra superior para localizarlos.")
            ],
            "Ver Wireframe del HUD",
            "open-wireframe"
        ),
        new(
            "tf2-hotreload",
            "Pruebas en Juego",
            "Cómo vincular con TF2 y usar Hot-Reload (hud_reloadscheme)",
            "Ve tus cambios dentro de Team Fortress 2 en menos de 1 segundo cada vez que guardas.",
            "04-ide-deploy-tf2-netcon.png",
            "La ruta predeterminada configurada es C:\\Program Files (x86)\\Steam\\steamapps\\common\\Team Fortress 2\\tf\\custom.",
            [
                ("Agrega -netconport 2121 en Steam", "En Steam → Clic derecho en Team Fortress 2 → Propiedades → Parámetros de lanzamiento, escribe: -netconport 2121."),
                ("Crea el Junction en TF2 Deploy", "Abre la pestaña del rayo (TF2 Deploy) en el menú izquierdo y pulsa 'Vincular en tf/custom (Junction)'."),
                ("Conecta el IDE con TF2 abierto", "Pulsa el botón azul 'Conectar TF2' en la barra superior. El estado cambiará a 'TF2 Conectado'."),
                ("Guarda con Ctrl+S o 'Guardar + Reload'", "Cada guardado envía hud_reloadscheme al juego y refresca la interfaz al instante; también puedes probar vgui_drawtree 1.")
            ],
            "Abrir Panel TF2 Deploy",
            "open-deploy"
        ),
        new(
            "advanced-anim",
            "Modo Avanzado",
            "Código VDF lossless, herencia #base y Animaciones",
            "Edita archivos .res y toonhudanimations.txt sin perder comentarios ni condicionales.",
            "03-ide-guia-toonhud-timeline.png",
            "El parser del IDE está probado sobre los 312 archivos de ToonHUD byte a byte: nunca borra comentarios como // Crosshair1 size ni etiquetas [$WINDOWS].",
            [
                ("Cambia a Modo Avanzado o Split", "Verás el editor de código a la izquierda y el Wireframe 2D (o Timeline de Animaciones) a la derecha."),
                ("Revisa la herencia #base", "Archivos como huditemeffectmeter_cleaver.res heredan controles de su archivo #base; el Inspector muestra el badge 'Heredado #base'."),
                ("Edita eventos en el Timeline", "Al abrir scripts/toonhudanimations.txt aparece la línea de tiempo visual de eventos (Hitmarker, HudHealthBonusPulse, etc.)."),
                ("Consulta el Linter inferior", "La pestaña 'Problemas (Linter)' detecta colores, fuentes o pin_to_sibling rotos antes de abrir el juego.")
            ],
            "Abrir Animaciones (si hay proyecto)",
            "open-animations"
        )
    ];
}
