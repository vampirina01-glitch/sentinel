using System.Diagnostics;
using System.Text.Json;
using Sentinel.Core;
using Sentinel.Core.Analysis;
using Sentinel.Core.Models;
using Sentinel.Core.Reserve;
using Sentinel.Core.Sampling;
using Sentinel.Core.Smart;
using Sentinel.Core.Storage;

namespace Sentinel.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }
        catch
        {
            // Certaines consoles n'acceptent pas le changement d'encodage.
        }

        if (args.Length == 0)
        {
            PrintHelp();
            return 0;
        }

        string command = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToList();
        var options = BuildOptions(rest);

        try
        {
            return command switch
            {
                "collect" => await CollectAsync(options, rest),
                "report" => Report(options, rest),
                "reserve" => Reserve(options, rest),
                "smart" => Smart(),
                "info" => Info(options),
                "help" or "-h" or "--help" => PrintHelp(),
                _ => Unknown(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Erreur : {ex.Message}");
            return 1;
        }
    }

    private static SentinelOptions BuildOptions(IReadOnlyList<string> args)
    {
        var options = new SentinelOptions();

        if (Option(args, "--data") is { } dataDirectory)
            options.DataDirectory = dataDirectory;

        if (Option(args, "--drive") is { } drive)
            options.DriveLetter = drive;

        if (Option(args, "--interval") is { } interval && int.TryParse(interval, out int seconds))
            options.SampleIntervalSeconds = Math.Max(1, seconds);

        if (Option(args, "--disk") is { } disk && int.TryParse(disk, out int diskNumber))
            options.DiskNumber = diskNumber;

        return options;
    }

    private static async Task<int> CollectAsync(SentinelOptions options, IReadOnlyList<string> args)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cts.Cancel();
        };

        if (Option(args, "--duration") is { } duration && int.TryParse(duration, out int durationSeconds) && durationSeconds > 0)
            cts.CancelAfter(TimeSpan.FromSeconds(durationSeconds));

        await using var engine = new SentinelEngine(
            options,
            message => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {message}"));

        engine.IncidentRecorded += incident =>
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} INCIDENT {incident.Kind}: {incident.Summary}");

        if (!engine.IsWriter)
        {
            Console.WriteLine("Un autre collecteur est déjà actif (service ou interface) : collecte ignorée.");
            Console.WriteLine("Utilisez « report » pour consulter les données existantes.");
            return 2;
        }

        Console.WriteLine($"Sentinel — collecte démarrée (intervalle {options.SampleIntervalSeconds}s, lecteur {options.DriveLetter}:).");
        Console.WriteLine($"Données : {options.DataDirectory}");
        Console.WriteLine("Ctrl+C pour arrêter.");

        await engine.RunAsync(cts.Token);
        return 0;
    }

    private static int Report(SentinelOptions options, IReadOnlyList<string> args)
    {
        var samples = LoadSamples(options.DataDirectory);
        var incidents = new IncidentStore(SentinelPaths.IncidentsDirectory(options.DataDirectory)).ReadAll();
        string markdown = ReportGenerator.Generate(samples, incidents, options, DateTimeOffset.Now);

        string output = Option(args, "--out")
            ?? Path.Combine(options.DataDirectory, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.md");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllText(output, markdown);

        Console.WriteLine(markdown);
        Console.WriteLine();
        Console.WriteLine($"Rapport écrit : {output}");
        return 0;
    }

    private static int Reserve(SentinelOptions options, IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            Console.WriteLine("Usage: sentinel reserve create|remove [--size 2]");
            return 1;
        }

        if (Option(args, "--size") is { } size
            && double.TryParse(size, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double gigabytes))
        {
            options.EmergencyReserveBytes = (long)(gigabytes * 1024 * 1024 * 1024);
        }

        var reserve = new EmergencyReserve(options.DataDirectory, options.EmergencyReserveBytes);

        switch (args[0].ToLowerInvariant())
        {
            case "create":
                bool created = reserve.Ensure(options.CriticalFreeBytes);
                Console.WriteLine(created
                    ? $"Réserve créée : {options.EmergencyReserveBytes / 1024d / 1024d / 1024d:F2} Go ({reserve.Path})"
                    : "Échec de création de la réserve.");
                return created ? 0 : 1;

            case "remove":
                bool removed = reserve.Release();
                Console.WriteLine(removed ? "Réserve supprimée." : "Échec de suppression.");
                return removed ? 0 : 1;

            default:
                Console.WriteLine("Usage: sentinel reserve create|remove [--size 2]");
                return 1;
        }
    }

    private static int Smart()
    {
        var report = new SmartReader().Read();
        if (!report.Available)
        {
            Console.WriteLine($"SMART indisponible : {report.Error}");
            return 2;
        }

        Console.WriteLine("SMART disponible :");
        Console.WriteLine($"- Heures de fonctionnement : {report.PowerOnHours?.ToString() ?? "n/a"}");
        Console.WriteLine($"- Usure (vie restante)      : {report.WearLevel?.ToString() ?? "n/a"}");
        Console.WriteLine($"- Secteurs réalloués        : {report.ReallocatedSectors?.ToString() ?? "n/a"}");
        Console.WriteLine($"- Secteurs en attente       : {report.PendingSectors?.ToString() ?? "n/a"}");
        Console.WriteLine($"- Secteurs non corrigeables : {report.UncorrectableSectors?.ToString() ?? "n/a"}");
        Console.WriteLine($"- Erreurs CRC               : {report.CrcErrors?.ToString() ?? "n/a"}");
        return 0;
    }

    private static int Info(SentinelOptions options)
    {
        var (free, total) = new DiskSpaceSampler(options.DriveLetter).Sample();

        Console.WriteLine("Sentinel — informations système");
        Console.WriteLine($"- Machine      : {Environment.MachineName}");
        Console.WriteLine($"- OS           : {Environment.OSVersion}");
        Console.WriteLine($"- .NET         : {Environment.Version}");
        Console.WriteLine($"- Lecteur      : {options.DriveLetter}: — {Gb(free)} Go libres / {Gb(total)} Go");
        Console.WriteLine($"- Données      : {options.DataDirectory}");
        Console.WriteLine($"- Administrateur : {IsAdministrator()}");
        return 0;
    }

    private static IEnumerable<string> ReadLinesShared(string path)
    {
        // FileShare.ReadWrite : on peut lire pendant qu'un collecteur écrit.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
            yield return line;
    }

    private static List<DiskSample> LoadSamples(string dataDirectory)
    {
        var samples = new List<DiskSample>();
        if (!Directory.Exists(dataDirectory))
            return samples;

        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        foreach (string file in Directory.EnumerateFiles(dataDirectory, "samples*.jsonl").OrderBy(f => f))
        {
            foreach (string line in ReadLinesShared(file))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                try
                {
                    var sample = JsonSerializer.Deserialize<DiskSample>(line, jsonOptions);
                    if (sample is not null)
                        samples.Add(sample);
                }
                catch
                {
                    // Ligne partielle (coupure) : on l'ignore.
                }
            }
        }

        samples.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return samples;
    }

    private static string? Option(IReadOnlyList<string> args, string name)
    {
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return null;
    }

    private static bool IsAdministrator()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal = new System.Security.Principal.WindowsPrincipal(identity);
        return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private static string Gb(long bytes) => (bytes / 1024d / 1024d / 1024d).ToString("F1");

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Commande inconnue : {command}");
        PrintHelp();
        return 1;
    }

    private static int PrintHelp()
    {
        Console.WriteLine("Sentinel — garde-fou et diagnostic de saturation SSD");
        Console.WriteLine();
        Console.WriteLine("Usage : sentinel <commande> [options]");
        Console.WriteLine();
        Console.WriteLine("Commandes :");
        Console.WriteLine("  collect     Collecte au premier plan (Ctrl+C pour arrêter)");
        Console.WriteLine("  report      Génère un rapport Markdown des dernières 24 h");
        Console.WriteLine("  smart       Tente une lecture SMART (admin recommandé)");
        Console.WriteLine("  reserve     Gère la réserve d'urgence (create|remove)");
        Console.WriteLine("  info        Affiche les informations système");
        Console.WriteLine();
        Console.WriteLine("Options :");
        Console.WriteLine("  --data <dir>      Répertoire de données (défaut : %ProgramData%\\Sentinel)");
        Console.WriteLine("  --drive <lettre>  Lecteur surveillé (défaut : C)");
        Console.WriteLine("  --interval <sec>  Intervalle d'échantillonnage (défaut : 5)");
        Console.WriteLine("  --disk <num>      Numéro de disque physique (défaut : 0)");
        Console.WriteLine("  --duration <sec>  Arrêt automatique de la collecte après N secondes");
        Console.WriteLine("  --out <fichier>   Fichier de sortie du rapport");
        Console.WriteLine("  --size <go>       Taille de la réserve d'urgence");
        return 0;
    }
}
