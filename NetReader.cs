using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;

namespace ReseauWidget;

/// <summary>Lecture du réseau dans le noyau Linux : /sys/class/net, /proc/net/route, /proc/net/tcp.</summary>
internal static class NetReader
{
    private static readonly string[] VirtualNics =
        ["lo", "docker", "veth", "br-", "virbr", "vnet", "tun", "tap", "wg", "tailscale", "zt", "lxc", "podman", "cni", "flannel"];

    public sealed record Nic(string Name, string Description);

    /// <summary>Cartes réseau physiques ou Wi-Fi actives.</summary>
    public static List<Nic> ActiveNics()
    {
        var list = new List<Nic>();
        try
        {
            foreach (var dir in Directory.GetDirectories("/sys/class/net").OrderBy(d => d, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(dir);
                if (VirtualNics.Any(v => name.StartsWith(v, StringComparison.Ordinal))) continue;
                var state = Read(Path.Combine(dir, "operstate"));
                if (state is not ("up" or "unknown")) continue;
                if (state == "unknown" && Read(Path.Combine(dir, "carrier")) != "1") continue;
                list.Add(new Nic(name, Describe(dir)));
            }
        }
        catch { /* /sys indisponible */ }
        return list;
    }

    private static string Describe(string dir) =>
        Directory.Exists(Path.Combine(dir, "wireless")) || Directory.Exists(Path.Combine(dir, "phy80211")) ? "Wi-Fi"
        : Path.GetFileName(dir).StartsWith("ww", StringComparison.Ordinal) ? "réseau mobile"
        : "Ethernet";

    /// <summary>Carte qui porte la route par défaut (accès Internet), sinon la plus active.</summary>
    public static Nic? Select(string? wanted)
    {
        var all = ActiveNics();
        if (!string.IsNullOrEmpty(wanted) && all.FirstOrDefault(n => n.Name == wanted) is { } m) return m;
        var gw = DefaultRouteNics();
        var withGw = all.Where(n => gw.Contains(n.Name)).ToList();
        var pool = withGw.Count > 0 ? withGw : all;
        return pool.OrderByDescending(n => Counters(n.Name)?.Rx ?? 0).FirstOrDefault();
    }

    private static HashSet<string> DefaultRouteNics()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in Lines("/proc/net/route").Skip(1))
        {
            var f = l.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (f.Length > 2 && f[1] == "00000000") set.Add(f[0]);
        }
        foreach (var l in Lines("/proc/net/ipv6_route"))
        {
            var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length >= 10 && f[0] == new string('0', 32) && f[1] == "00" && f[9] != "lo") set.Add(f[9]);
        }
        return set;
    }

    /// <summary>Octets reçus et envoyés depuis le démarrage.</summary>
    public static (ulong Rx, ulong Tx)? Counters(string nic)
    {
        var dir = Path.Combine("/sys/class/net", nic, "statistics");
        return ulong.TryParse(Read(Path.Combine(dir, "rx_bytes")), out var rx) &&
               ulong.TryParse(Read(Path.Combine(dir, "tx_bytes")), out var tx)
            ? (rx, tx) : null;
    }

    // ---------- Latence : connexion TCP vers Cloudflare (1.1.1.1:443), comme la version Windows ----------

    public static async Task<long?> PingAsync()
    {
        long? best = null;
        for (int i = 0; i < 2; i++)
        {
            using var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            using var cts = new CancellationTokenSource(800);
            var sw = Stopwatch.StartNew();
            try
            {
                await sock.ConnectAsync("1.1.1.1", 443, cts.Token);
                var ms = sw.ElapsedMilliseconds;
                if (best is null || ms < best) best = ms;
            }
            catch { /* délai dépassé ou pas de réseau */ }
        }
        return best;
    }

    // ---------- Programmes connectés ----------

    public sealed record Apps(int Total, List<(string Name, int Count)> ByApp);

    /// <summary>
    /// Connexions TCP établies (hors boucle locale), regroupées par programme. Sans droits d'administrateur,
    /// seuls les programmes de l'utilisateur sont identifiés ; les autres sont comptés dans « système ».
    /// </summary>
    public static Apps ConnectedApps()
    {
        var inodes = new Dictionary<string, int>(StringComparer.Ordinal);   // inode → nombre de connexions
        int total = 0;
        foreach (var file in new[] { "/proc/net/tcp", "/proc/net/tcp6" })
        {
            foreach (var l in Lines(file).Skip(1))
            {
                var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 10 || f[3] != "01") continue;          // 01 = ESTABLISHED
                if (IsLoopback(f[2])) continue;
                total++;
                inodes[f[9]] = inodes.GetValueOrDefault(f[9]) + 1;
            }
        }

        var byApp = new Dictionary<string, int>(StringComparer.Ordinal);
        int found = 0;
        if (inodes.Count > 0)
        {
            foreach (var pidDir in SafeDirs("/proc"))
            {
                var pid = Path.GetFileName(pidDir);
                if (!pid.All(char.IsAsciiDigit)) continue;
                string? name = null;
                foreach (var fd in SafeFiles(Path.Combine(pidDir, "fd")))
                {
                    string? target;
                    try { target = new FileInfo(fd).LinkTarget; } catch { continue; }
                    if (target is null || !target.StartsWith("socket:[", StringComparison.Ordinal)) continue;
                    var inode = target[8..^1];
                    if (!inodes.Remove(inode, out var n)) continue;
                    name ??= ProcessName(pidDir, pid);
                    byApp[name] = byApp.GetValueOrDefault(name) + n;
                    found += n;
                }
                if (inodes.Count == 0) break;
            }
        }
        if (total - found > 0) byApp["système"] = byApp.GetValueOrDefault("système") + total - found;

        return new Apps(total, byApp.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => (kv.Key, kv.Value)).ToList());
    }

    private static string ProcessName(string pidDir, string pid)
    {
        var comm = Read(Path.Combine(pidDir, "comm"));
        if (string.IsNullOrEmpty(comm)) return "pid " + pid;
        // « comm » est coupé à 15 caractères : on prend alors le nom du fichier lancé.
        if (comm.Length >= 15)
        {
            var cmd = Read(Path.Combine(pidDir, "cmdline"))?.Split('\0')[0];
            if (!string.IsNullOrEmpty(cmd)) return Path.GetFileName(cmd);
        }
        return comm;
    }

    private static bool IsLoopback(string remote)
    {
        var addr = remote.Split(':')[0];
        return addr.Length switch
        {
            8 => addr.EndsWith("7F", StringComparison.Ordinal),                              // 127.x.x.x
            32 => addr == "00000000000000000000000001000000"                                 // ::1
                  || (addr.StartsWith("0000000000000000FFFF0000", StringComparison.Ordinal) && addr.EndsWith("7F", StringComparison.Ordinal)),
            _ => false,
        };
    }

    // ---------- Aides ----------

    private static string? Read(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch { return null; }
    }

    private static string[] Lines(string path)
    {
        try { return File.Exists(path) ? File.ReadAllLines(path) : []; }
        catch { return []; }
    }

    private static string[] SafeDirs(string path)
    {
        try { return Directory.GetDirectories(path); } catch { return []; }
    }

    private static string[] SafeFiles(string path)
    {
        try { return Directory.GetFiles(path); } catch { return []; }
    }

    // ---------- Mise en forme ----------

    public static string FormatRate(double bytesPerSec, bool bytes)
    {
        if (bytes)
            return bytesPerSec >= 1048576 ? (bytesPerSec / 1048576).ToString("0.0") + " Mo/s"
                                          : (bytesPerSec / 1024).ToString("0") + " Ko/s";
        var mbit = bytesPerSec * 8 / 1e6;
        if (mbit >= 100) return mbit.ToString("0") + " Mb/s";
        if (mbit >= 1) return mbit.ToString("0.0") + " Mb/s";
        return (bytesPerSec * 8 / 1e3).ToString("0", CultureInfo.CurrentCulture) + " kb/s";
    }
}
