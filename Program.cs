using Avalonia;
using Widgets;

namespace ReseauWidget;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Pas de dépendance à ICU : culture neutre, mais nombres à la française (virgule décimale).
        var fr = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        fr.NumberFormat.NumberDecimalSeparator = ",";
        fr.NumberFormat.NumberGroupSeparator = " ";
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = fr;
        System.Globalization.CultureInfo.CurrentCulture = fr;

        if (args.Length >= 1 && args[0] is "--version" or "-v")
        {
            Console.WriteLine("Widget Réseau pour Linux " + typeof(Program).Assembly.GetName().Version?.ToString(3));
            return 0;
        }
        if (args.Length >= 1 && args[0] is "--help" or "-h")
        {
            Console.WriteLine("""
                Widget Réseau pour Linux

                  reseau-widget                    lance le widget
                  reseau-widget --snapshot         affiche une mesure dans le terminal, puis quitte
                  reseau-widget --capture <png>    enregistre une image du widget après quelques secondes, puis quitte
                  reseau-widget --version          affiche la version
                """);
            return 0;
        }
        if (Cli.Run(args) is int code) return code;
        if (args.Length >= 2 && args[0] == "--capture") WidgetChrome.CapturePath = Path.GetFullPath(args[1]);

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont();
}
