using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Widgets;

namespace ReseauWidget;

public partial class MainWindow : Window
{
    private static readonly IBrush Good = new ImmutableSolidColorBrush(Color.Parse("#3FD17F"));
    private static readonly IBrush Fair = new ImmutableSolidColorBrush(Color.Parse("#F7C948"));
    private static readonly IBrush Bad = new ImmutableSolidColorBrush(Color.Parse("#FF6B5E"));

    private readonly WidgetChrome _chrome;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<(double Down, double Up)> _hist = new();
    private readonly Stopwatch _sw = new();
    private NetReader.Nic? _nic;
    private (ulong Rx, ulong Tx)? _last;
    private int _tick;
    private bool _pinging, _scanning;

    public MainWindow()
    {
        InitializeComponent();
        _chrome = new WidgetChrome(this, Root, Zoom, "ReseauWidget", "reseau-widget",
            "Widget Réseau", "Débit réseau en direct", defaultTop: 200)
        {
            PinButton = PinBtn, TopmostItem = MenuTopmost, StartupItem = MenuStartup,
            ShowError = msg => AppsText.Text = msg,
        };
        _chrome.Attach();
        ApplyUnitMenu();
        BuildNicMenu();
        MenuNic.SubmenuOpened += (_, _) => BuildNicMenu();

        Chart.SizeChanged += (_, _) => DrawChart();
        _timer.Tick += (_, _) =>
        {
            _tick++;
            Sample();
            if (_tick % 5 == 1) _ = MeasurePing();
            if (_tick % 4 == 2) _ = UpdateApps();
        };
        Opened += (_, _) =>
        {
            UseNic();
            Sample();
            _ = MeasurePing();
            _ = UpdateApps();
            _timer.Start();
            if (WidgetChrome.CapturePath is { } png) _ = _chrome.CaptureAndQuit(png, 10000);
        };
        Closing += (_, _) => _timer.Stop();
    }

    private bool Bytes => _chrome.Get("unite", "bits") == "bytes";
    private string Rate(double v) => NetReader.FormatRate(v, Bytes);

    // ---------- Carte réseau et débits ----------

    private void UseNic()
    {
        _nic = NetReader.Select(_chrome.Get("carte", ""));
        _last = null;
        _hist.Clear();
        if (_nic != null)
        {
            NicName.Text = _nic.Name;
            ToolTip.SetTip(Root, $"{_nic.Name} — {_nic.Description}");
        }
        else
        {
            NicName.Text = "aucune carte active";
            Dot.Fill = Bad;
        }
    }

    private void Sample()
    {
        if (_nic == null || NetReader.Counters(_nic.Name) is not { } c)
        {
            UseNic();
            if (_nic == null) return;
            c = NetReader.Counters(_nic.Name) ?? (0, 0);
        }
        var dt = _sw.Elapsed.TotalSeconds;
        _sw.Restart();
        if (_last is { } p && dt > 0.2 && c.Rx >= p.Rx && c.Tx >= p.Tx)
        {
            double d = (c.Rx - p.Rx) / dt, u = (c.Tx - p.Tx) / dt;
            _hist.Add((d, u));
            while (_hist.Count > 60) _hist.RemoveAt(0);
            Down.Text = Rate(d);
            Up.Text = Rate(u);
            DrawChart();
        }
        _last = c;
    }

    private void DrawChart()
    {
        double w = Chart.Bounds.Width, h = Chart.Bounds.Height;
        int n = _hist.Count;
        if (n < 2 || w <= 0 || h <= 0) return;
        double mx = Math.Max(1024, _hist.Max(s => Math.Max(s.Down, s.Up)));
        double x0 = w * (60 - n) / 59;
        Point Pt(int i, double v) => new(x0 + i * w / 59, 2 + (1 - v / mx) * (h - 4));

        LineDown.Data = Polyline(n, i => Pt(i, _hist[i].Down), null);
        LineUp.Data = Polyline(n, i => Pt(i, _hist[i].Up), null);
        AreaDown.Data = Polyline(n, i => Pt(i, _hist[i].Down), [new Point(w, h), new Point(x0, h)]);
        Peak.Text = "max " + Rate(mx);
    }

    private static StreamGeometry Polyline(int n, Func<int, Point> pt, Point[]? close)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        g.BeginFigure(pt(0), close != null);
        for (int i = 1; i < n; i++) g.LineTo(pt(i));
        if (close != null) foreach (var c in close) g.LineTo(c);
        g.EndFigure(close != null);
        return geo;
    }

    // ---------- Latence ----------

    private async Task MeasurePing()
    {
        if (_pinging) return;
        _pinging = true;
        try
        {
            var ms = await NetReader.PingAsync();
            IBrush col;
            if (ms is not long v) { Ping.Text = "hors ligne"; col = Bad; }
            else { Ping.Text = $"{v} ms"; col = v < 40 ? Good : v < 100 ? Fair : Bad; }
            Ping.Foreground = col;
            Dot.Fill = col;
        }
        finally { _pinging = false; }
    }

    // ---------- Programmes connectés ----------

    private async Task UpdateApps()
    {
        if (_scanning) return;
        _scanning = true;
        try
        {
            var apps = await Task.Run(NetReader.ConnectedApps);
            var top = apps.ByApp.Take(3).Select(a => $"{a.Name} {a.Count}");
            AppsText.Text = $"{apps.Total} connexion{(apps.Total > 1 ? "s" : "")}" +
                            (apps.ByApp.Count > 0 ? " · " + string.Join(" · ", top) : "");
            ToolTip.SetTip(AppsText, apps.ByApp.Count == 0 ? null :
                string.Join("\n", apps.ByApp.Take(12).Select(a => $"{a.Name} : {a.Count} connexion{(a.Count > 1 ? "s" : "")}")));
        }
        catch { AppsText.Text = "Connexions indisponibles"; }
        finally { _scanning = false; }
    }

    // ---------- Menu ----------

    private void ApplyUnitMenu()
    {
        MenuBits.IsChecked = !Bytes;
        MenuBytes.IsChecked = Bytes;
    }

    private void SetUnit(string unit)
    {
        _chrome.Set("unite", unit);
        ApplyUnitMenu();
        if (_hist.Count > 0) { Down.Text = Rate(_hist[^1].Down); Up.Text = Rate(_hist[^1].Up); }
        DrawChart();
    }

    private void BuildNicMenu()
    {
        var wanted = _chrome.Get("carte", "");
        var items = new List<object>();
        var auto = new MenuItem { Header = "Automatique (accès Internet)", ToggleType = MenuItemToggleType.Radio, IsChecked = wanted == "" };
        auto.Click += (_, _) => SetNic("");
        items.Add(auto);
        items.Add(new Separator());
        foreach (var nic in NetReader.ActiveNics())
        {
            var mi = new MenuItem { Header = $"{nic.Name}  ({nic.Description})", ToggleType = MenuItemToggleType.Radio, IsChecked = wanted == nic.Name };
            mi.Click += (_, _) => SetNic(nic.Name);
            items.Add(mi);
        }
        MenuNic.ItemsSource = items;
    }

    private void SetNic(string name)
    {
        _chrome.Set("carte", name);
        UseNic();
        BuildNicMenu();
    }

    private void OnBits(object? sender, RoutedEventArgs e) => SetUnit("bits");
    private void OnBytes(object? sender, RoutedEventArgs e) => SetUnit("bytes");
    private void OnToggleTopmost(object? sender, RoutedEventArgs e) => _chrome.ToggleTopmost();
    private void OnOpacity(object? sender, RoutedEventArgs e) => _chrome.SetOpacity(sender);
    private void OnToggleStartup(object? sender, RoutedEventArgs e) => _chrome.ToggleStartup();
    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnQuit(object? sender, RoutedEventArgs e) => Close();
}
