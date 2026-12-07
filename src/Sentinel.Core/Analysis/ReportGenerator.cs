using System.Text;
using Sentinel.Core.Models;

namespace Sentinel.Core.Analysis;

/// <summary>Génère un rapport Markdown lisible à partir des échantillons et incidents.</summary>
public static class ReportGenerator
{
    public static string Generate(
        IReadOnlyList<DiskSample> samples,
        IReadOnlyList<Incident> incidents,
        SentinelOptions options,
        DateTimeOffset now,
        string? machineName = null)
    {
        var sb = new StringBuilder();
        var ordered = samples.OrderBy(s => s.Timestamp).ToList();
        var window = ordered.Where(s => s.Timestamp >= now.AddHours(-24)).ToList();

        sb.AppendLine("# Rapport Sentinel");
        sb.AppendLine();
        sb.AppendLine($"- Généré le : {now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"- Machine : {machineName ?? Environment.MachineName}");
        sb.AppendLine($"- Lecteur surveillé : {options.DriveLetter}:");
        sb.AppendLine($"- Échantillons dans les dernières 24 h : {window.Count}");
        sb.AppendLine();

        if (window.Count == 0)
        {
            sb.AppendLine("> Aucun échantillon dans les dernières 24 h. Lancez `sentinel collect` d'abord.");
            return sb.ToString();
        }

        var last = window[^1];
        var minimum = window.MinBy(s => s.FreeBytes)!;
        var trend = TrendAnalyzer.Analyze(ordered, now, options.WarningFreeBytes, options.CriticalFreeBytes);

        sb.AppendLine("## Résumé");
        sb.AppendLine();
        sb.AppendLine($"- Espace libre actuel : **{Gb(last.FreeBytes)} Go** / {Gb(last.TotalBytes)} Go");
        sb.AppendLine($"- Minimum observé (24 h) : {Gb(minimum.FreeBytes)} Go le {minimum.Timestamp:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- Tendance : {trend.SlopeBytesPerSecond / (1024 * 1024):F2} Mo/s");
        sb.AppendLine($"- Saturation estimée : {FormatEta(trend.TimeToZero)}");
        sb.AppendLine($"- Seuil d'alerte ({Gb(options.WarningFreeBytes)} Go) : {FormatEta(trend.TimeToWarning)}");
        sb.AppendLine($"- Seuil critique ({Gb(options.CriticalFreeBytes)} Go) : {FormatEta(trend.TimeToCritical)}");

        var latencies = window.Where(s => s.AvgLatencyMs.HasValue).Select(s => s.AvgLatencyMs!.Value).ToList();
        if (latencies.Count > 0)
        {
            sb.AppendLine($"- Latence disque : moyenne {latencies.Average():F2} ms, max {latencies.Max():F2} ms");
        }
        else
        {
            sb.AppendLine("- Latence disque : indisponible (droits administrateur requis)");
        }

        sb.AppendLine();
        sb.AppendLine("## Top processus écrivains (24 h)");
        sb.AppendLine();

        var writers = window
            .SelectMany(s => s.TopWriters)
            .GroupBy(w => w.Name)
            .Select(g => new { Name = g.Key, Bytes = g.Sum(x => x.WriteBytesDelta) })
            .OrderByDescending(x => x.Bytes)
            .Take(10)
            .ToList();

        if (writers.Count == 0)
        {
            sb.AppendLine("_Aucune donnée d'écriture par processus._");
        }
        else
        {
            foreach (var writer in writers)
                sb.AppendLine($"- `{writer.Name}` : {Gb(writer.Bytes)} Go");
        }

        sb.AppendLine();
        sb.AppendLine("## Incidents");
        sb.AppendLine();

        var recentIncidents = incidents
            .Where(i => i.Timestamp >= now.AddDays(-7))
            .OrderByDescending(i => i.Timestamp)
            .ToList();

        if (recentIncidents.Count == 0)
        {
            sb.AppendLine("_Aucun incident enregistré sur 7 jours._");
        }
        else
        {
            foreach (var incident in recentIncidents)
                sb.AppendLine($"- `{incident.Timestamp:yyyy-MM-dd HH:mm}` **{incident.Kind}** — {incident.Summary}");
        }

        sb.AppendLine();
        sb.AppendLine("## Recommandations");
        sb.AppendLine();

        int recommendations = 0;

        if (recentIncidents.Any(i => i.Kind is IncidentKind.DiskDropout or IncidentKind.DiskIoError or IncidentKind.BugCheck))
        {
            sb.AppendLine("- ⚠️ **Décrochages disque détectés.** Sauvegardez les données et testez le SSD (SMART). Un logiciel ne peut pas corriger un disque qui disparaît.");
            recommendations++;
        }

        if (trend.TimeToZero is { } eta && eta < TimeSpan.FromHours(48))
        {
            sb.AppendLine("- ⚠️ **Saturation imminente.** Libérez de l'espace maintenant (caches, mises à jour, vidages).");
            recommendations++;
        }

        if (latencies.Count > 0 && latencies.Max() > 50)
        {
            sb.AppendLine("- ⚠️ **Latence disque élevée.** Suspectez un SSD saturé ou un mode stockage inadapté (Intel RST / RAID).");
            recommendations++;
        }

        if (recommendations == 0)
            sb.AppendLine("- ✅ Aucun signal critique sur la période. Continuez la surveillance.");

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("_Rapport généré par Sentinel — Phase 0. Données locales dans `%ProgramData%\\Sentinel`._");

        return sb.ToString();
    }

    private static string Gb(long bytes) => (bytes / 1024d / 1024d / 1024d).ToString("F2");

    private static string FormatEta(TimeSpan? eta)
    {
        if (eta is null)
            return "non atteinte (tendance stable)";

        var value = eta.Value;
        if (value <= TimeSpan.Zero)
            return "déjà atteinte";
        if (value.TotalDays >= 1)
            return $"{(int)value.TotalDays} j {value.Hours} h";
        if (value.TotalHours >= 1)
            return $"{(int)value.TotalHours} h {value.Minutes} min";
        return $"{(int)value.TotalMinutes} min";
    }
}
