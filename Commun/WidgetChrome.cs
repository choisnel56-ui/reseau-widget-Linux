using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace Widgets;

/// <summary>Réglages communs à tous les widgets, plus quelques valeurs propres à chacun (Extra).</summary>
public sealed class WidgetSettings
{
    public int? Left { get; set; }
    public int? Top { get; set; }
    public bool Topmost { get; set; } = true;
    public double Opacity { get; set; } = 1.0;
    public double? Width { get; set; }
    public Dictionary<string, string> Extra { get; set; } = new();
}

[JsonSerializable(typeof(WidgetSettings))]
internal sealed partial class WidgetSettingsContext : JsonSerializerContext;

/// <summary>
/// Comportement commun des widgets : déplacement à la souris, position et réglages retenus,
/// largeur réglable (bord droit), premier plan, opacité, démarrage automatique à l'ouverture de session et capture d'écran (--capture).
/// </summary>
public sealed class WidgetChrome
{
    public const double CaptureScale = 2;
    public const double MinWidgetWidth = 250, MaxWidgetWidth = 480;

    private readonly Window _window;
    private readonly Border _root;
    private readonly LayoutTransformControl _zoom;
    private readonly string _settingsPath;
    private readonly string _configDir;
    private readonly string _autostartPath;
    private readonly string _command;
    private readonly string _displayName;
    private readonly string _comment;
    private readonly int _defaultTop;
    private readonly DispatcherTimer _saveLater = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public WidgetSettings Settings { get; private set; } = new();
    public Button? PinButton { get; set; }
    public MenuItem? TopmostItem { get; set; }
    public MenuItem? StartupItem { get; set; }
    public Action<string>? ShowError { get; set; }

    /// <param name="configDirName">Dossier des réglages dans ~/.config.</param>
    /// <param name="command">Nom de la commande installée (et de l'icône).</param>
    /// <param name="defaultTop">Position verticale par défaut, en pixels sous le haut de l'écran.</param>
    public WidgetChrome(Window window, Border root, LayoutTransformControl zoom,
                        string configDirName, string command, string displayName, string comment, int defaultTop)
    {
        _window = window;
        _root = root;
        _zoom = zoom;
        _command = command;
        _displayName = displayName;
        _comment = comment;
        _defaultTop = defaultTop;
        var config = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _configDir = Path.Combine(config, configDirName);
        _settingsPath = Path.Combine(_configDir, "settings.json");
        _autostartPath = Path.Combine(config, "autostart", command + ".desktop");
    }

    /// <summary>À appeler dans le constructeur de la fenêtre, après InitializeComponent.</summary>
    public void Attach()
    {
        Load();
        if (CapturePath != null)
        {
            _zoom.LayoutTransform = new ScaleTransform(CaptureScale, CaptureScale);
            _window.Width *= CaptureScale;
        }
        _root.PointerPressed += OnDrag;
        _root.PointerMoved += OnResizeMove;
        _root.PointerReleased += OnResizeEnd;
        _saveLater.Tick += (_, _) => { _saveLater.Stop(); Save(); };
        _window.PositionChanged += (_, _) => { _saveLater.Stop(); _saveLater.Start(); };
        _window.Closing += (_, _) => Save();
    }

    /// <summary>Fichier PNG demandé par --capture.</summary>
    public static string? CapturePath { get; set; }

    public string Get(string key, string fallback) => Settings.Extra.TryGetValue(key, out var v) ? v : fallback;

    public void Set(string key, string value)
    {
        Settings.Extra[key] = value;
        Save();
    }

    // ---------- Déplacement ----------

    private void OnDrag(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;
        if (NearRightEdge(e))
        {
            _resizing = true;
            _resizeStartX = e.GetPosition(_window).X;
            _resizeStartW = _window.Width;
            e.Pointer.Capture(_root);
            e.Handled = true;
            return;
        }
        _window.BeginMoveDrag(e);
    }

    // ---------- Largeur réglable : tirer le bord droit (le texte garde sa taille) ----------

    private const double ResizeEdge = 8;
    private bool _resizing;
    private double _resizeStartX, _resizeStartW;
    private static Cursor? _resizeCursor;   // créé à la demande, une fois Avalonia démarré
    private static Cursor ResizeCursor => _resizeCursor ??= new(StandardCursorType.SizeWestEast);

    private bool NearRightEdge(PointerEventArgs e) => e.GetPosition(_root).X >= _root.Bounds.Width - ResizeEdge;

    private void OnResizeMove(object? sender, PointerEventArgs e)
    {
        if (_resizing)
        {
            _window.Width = Math.Clamp(_resizeStartW + e.GetPosition(_window).X - _resizeStartX, MinWidgetWidth, MaxWidgetWidth);
            return;
        }
        _root.Cursor = NearRightEdge(e) ? ResizeCursor : null;
    }

    private void OnResizeEnd(object? sender, PointerReleasedEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        e.Pointer.Capture(null);
        Settings.Width = Math.Round(_window.Width);
        Save();
    }


    // ---------- Premier plan, opacité, réduire, quitter ----------

    public void ToggleTopmost()
    {
        _window.Topmost = !_window.Topmost;
        ApplyTopmostVisual();
        Save();
    }

    private void ApplyTopmostVisual()
    {
        if (TopmostItem != null) TopmostItem.IsChecked = _window.Topmost;
        if (PinButton != null)
        {
            PinButton.Opacity = _window.Topmost ? 1 : 0.45;
            ToolTip.SetTip(PinButton, _window.Topmost ? "Toujours au premier plan (activé)" : "Toujours au premier plan (désactivé)");
        }
    }

    public void SetOpacity(object? sender)
    {
        if (sender is MenuItem { Tag: string tag } &&
            double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var o))
        {
            _window.Opacity = o;
            Save();
        }
    }

    // ---------- Démarrage automatique (~/.config/autostart) ----------

    public void ToggleStartup()
    {
        try
        {
            if (File.Exists(_autostartPath)) File.Delete(_autostartPath);
            else
            {
                // Installé par le paquet : la commande est dans le PATH. Sinon, chemin complet.
                var exe = File.Exists("/usr/bin/" + _command) ? _command : $"\"{Environment.ProcessPath}\"";
                Directory.CreateDirectory(Path.GetDirectoryName(_autostartPath)!);
                File.WriteAllText(_autostartPath, $"""
                    [Desktop Entry]
                    Type=Application
                    Name={_displayName}
                    Comment={_comment}
                    Exec={exe}
                    Icon={_command}
                    X-GNOME-Autostart-enabled=true
                    X-GNOME-Autostart-Delay=10

                    """);
            }
        }
        catch (Exception ex) { ShowError?.Invoke("Impossible de modifier le démarrage automatique : " + ex.Message); }
        if (StartupItem != null) StartupItem.IsChecked = File.Exists(_autostartPath);
    }

    // ---------- Réglages ----------

    private void Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
                Settings = JsonSerializer.Deserialize(File.ReadAllText(_settingsPath), WidgetSettingsContext.Default.WidgetSettings) ?? new();
        }
        catch { Settings = new(); }

        _window.Topmost = Settings.Topmost;
        _window.Opacity = Math.Clamp(Settings.Opacity, 0.3, 1.0);
        if (Settings.Width is double w && w >= MinWidgetWidth && w <= MaxWidgetWidth) _window.Width = w;
        ApplyTopmostVisual();
        if (StartupItem != null) StartupItem.IsChecked = File.Exists(_autostartPath);

        if (Settings.Left is int l && Settings.Top is int t)
        {
            _window.WindowStartupLocation = WindowStartupLocation.Manual;
            _window.Position = new PixelPoint(l, t);
        }
        else
        {
            // Par défaut : en haut à droite de l'écran principal, les widgets les uns sous les autres.
            _window.Opened += (_, _) =>
            {
                if (_window.Screens.Primary is { } scr)
                {
                    var wa = scr.WorkingArea;
                    _window.Position = new PixelPoint(
                        wa.Right - (int)(_window.Width * scr.Scaling) - 12,
                        wa.Y + (int)(_defaultTop * scr.Scaling));
                }
            };
        }
    }

    public void Save()
    {
        if (CapturePath != null) return;   // une capture de test ne change pas les réglages
        try
        {
            Settings.Left = _window.Position.X;
            Settings.Top = _window.Position.Y;
            Settings.Topmost = _window.Topmost;
            Settings.Opacity = _window.Opacity;
            Directory.CreateDirectory(_configDir);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(Settings, WidgetSettingsContext.Default.WidgetSettings));
        }
        catch { /* réglages non critiques */ }
    }

    // ---------- Capture d'écran (--capture fichier.png) ----------

    public async Task CaptureAndQuit(string path, int delayMs)
    {
        await Task.Delay(delayMs);
        var oldBg = _root.Background;
        _root.Background = new ImmutableSolidColorBrush(Color.FromRgb(0x0C, 0x0A, 0x0B));
        await Task.Delay(150);
        var width = _zoom.Bounds.Width;
        _zoom.Measure(new Size(width, double.PositiveInfinity));
        var full = _zoom.DesiredSize;
        _zoom.Arrange(new Rect(0, 0, width, full.Height));
        var size = new PixelSize((int)Math.Ceiling(width), (int)Math.Ceiling(full.Height));
        using (var bmp = new RenderTargetBitmap(size, new Vector(96, 96)))
        {
            bmp.Render(_zoom);
#pragma warning disable CS0618 // format PNG par défaut, ce qui convient ici
            bmp.Save(path);
#pragma warning restore CS0618
        }
        _root.Background = oldBg;
        _window.Close();
    }
}
