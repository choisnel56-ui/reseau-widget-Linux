namespace ReseauWidget;

/// <summary>Options en ligne de commande propres à ce widget.</summary>
internal static class Cli
{
    public static int? Run(string[] args)
    {
        if (args.Length == 0 || args[0] != "--snapshot") return null;

        // Une mesure complète, affichée dans le terminal (diagnostic).
        var nic = NetReader.Select(null);
        Console.WriteLine("Cartes actives : " + string.Join(", ", NetReader.ActiveNics().Select(n => $"{n.Name} ({n.Description})")));
        Console.WriteLine("Carte choisie  : " + (nic?.Name ?? "aucune"));
        if (nic != null && NetReader.Counters(nic.Name) is { } a)
        {
            Thread.Sleep(1000);
            if (NetReader.Counters(nic.Name) is { } b)
                Console.WriteLine($"Débit          : ↓ {NetReader.FormatRate(b.Rx - a.Rx, false)} · ↑ {NetReader.FormatRate(b.Tx - a.Tx, false)}");
        }
        var ping = NetReader.PingAsync().GetAwaiter().GetResult();
        Console.WriteLine("Ping 1.1.1.1   : " + (ping is long p ? $"{p} ms" : "hors ligne"));
        var apps = NetReader.ConnectedApps();
        Console.WriteLine($"Connexions     : {apps.Total}");
        foreach (var (name, count) in apps.ByApp.Take(12)) Console.WriteLine($"  {name} : {count}");
        return 0;
    }
}
