using Sentinel.Core.Analysis;
using Sentinel.Core.Models;
using Sentinel.Core.Reserve;
using Sentinel.Core.Sampling;
using Sentinel.Core.Storage;

namespace Sentinel.Core;

/// <summary>
/// Orchestre l'échantillonnage, la persistance et la détection d'incidents.
/// </summary>
public sealed class SentinelEngine : IAsyncDisposable
{
    private readonly SentinelOptions _options;
    private readonly Action<string>? _log;
    private readonly JsonlRingStore _store;
    private readonly IncidentStore _incidents;
    private readonly CollectorLock _collectorLock;
    private readonly DiskSpaceSampler _space;
    private readonly DiskPerformanceSampler _performance;
    private readonly ProcessIoSampler _processes;
    private readonly DiskEventWatcher _events;
    private readonly DiskPresenceWatcher _presence;
    private readonly EmergencyReserve _reserve;

    private readonly List<DiskSample> _recent = new();
    private readonly Dictionary<string, DateTimeOffset> _lastRaised = new();
    private readonly object _sync = new();

    public event Action<Incident>? IncidentRecorded;
    public event Action<DiskSample>? SampleCollected;

    /// <summary>Vrai si ce moteur détient le verrou de collecte (aucun autre collecteur actif).</summary>
    public bool IsWriter => _collectorLock.Acquired;

    public SentinelEngine(SentinelOptions options, Action<string>? log = null)
    {
        _options = options;
        _log = log;

        Directory.CreateDirectory(options.DataDirectory);

        _store = new JsonlRingStore(options.DataDirectory, "samples", options.RingFileMaxBytes, options.RingFileCount);
        _incidents = new IncidentStore(SentinelPaths.IncidentsDirectory(options.DataDirectory));
        _collectorLock = new CollectorLock(options.DataDirectory);
        _space = new DiskSpaceSampler(options.DriveLetter);
        _performance = new DiskPerformanceSampler(options.DiskNumber);
        _processes = new ProcessIoSampler();
        _events = new DiskEventWatcher();
        _presence = new DiskPresenceWatcher();
        _reserve = new EmergencyReserve(options.DataDirectory, options.EmergencyReserveBytes);

        _events.IncidentDetected += RecordIncident;
        _presence.Changed += RecordIncident;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!_collectorLock.Acquired)
        {
            _log?.Invoke("Un autre collecteur est déjà actif : collecte ignorée (mode affichage seule).");
            return;
        }

        _events.Start();
        _presence.Start();

        if (!_performance.Open())
            _log?.Invoke("Latence I/O indisponible (administrateur requis ou disque inaccessible).");

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var sample = CollectSample();

                lock (_sync)
                {
                    _recent.Add(sample);
                    if (_recent.Count > 4000)
                        _recent.RemoveRange(0, _recent.Count - 4000);
                }

                // La protection ne doit pas dépendre de la réussite d'une écriture
                // du journal : celle-ci peut échouer précisément lorsque le disque est plein.
                Analyze(sample);
                try
                {
                    _store.Append(sample);
                }
                catch (Exception ex)
                {
                    _log?.Invoke($"Impossible d'écrire l'échantillon : {ex.Message}");
                }
                SampleCollected?.Invoke(sample);
            }
            catch (Exception ex)
            {
                _log?.Invoke($"Erreur d'échantillonnage : {ex.Message}");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.SampleIntervalSeconds)), cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private DiskSample CollectSample()
    {
        var (free, total) = _space.Sample();
        var performance = _performance.Sample();
        var writers = _processes.Sample(5).ToList();

        return new DiskSample(
            DateTimeOffset.Now,
            free,
            total,
            performance?.ReadBytesPerSec,
            performance?.WriteBytesPerSec,
            performance?.AvgLatencyMs,
            performance?.QueueDepth,
            writers);
    }

    private void Analyze(DiskSample sample)
    {
        // Priorité absolue à la libération, avant toute écriture d'incident.
        if (sample.FreeBytes <= _options.EmergencyFreeBytes && _reserve.Exists)
        {
            if (_reserve.Release())
            {
                RaiseThrottled(
                    IncidentKind.FreeSpaceEmergency,
                    "Réserve d'urgence libérée pour laisser respirer Windows.",
                    new Dictionary<string, string>(),
                    TimeSpan.FromHours(1));
            }
            else
            {
                _log?.Invoke("ÉCHEC : impossible de libérer la réserve d'urgence. Nouvelle tentative au prochain échantillon.");
            }
        }

        if (sample.FreeBytes <= _options.CriticalFreeBytes)
        {
            RaiseThrottled(
                IncidentKind.FreeSpaceCritical,
                $"Espace critique : {Gb(sample.FreeBytes)} Go libres.",
                new Dictionary<string, string> { ["FreeBytes"] = sample.FreeBytes.ToString() },
                TimeSpan.FromMinutes(10));
        }
        else if (sample.FreeBytes <= _options.WarningFreeBytes)
        {
            RaiseThrottled(
                IncidentKind.FreeSpaceWarning,
                $"Espace faible : {Gb(sample.FreeBytes)} Go libres.",
                new Dictionary<string, string> { ["FreeBytes"] = sample.FreeBytes.ToString() },
                TimeSpan.FromMinutes(30));
        }

        List<DiskSample> snapshot;
        lock (_sync)
            snapshot = _recent.ToList();

        var trend = TrendAnalyzer.Analyze(
            snapshot,
            DateTimeOffset.Now,
            _options.WarningFreeBytes,
            _options.CriticalFreeBytes);

        if (trend.TimeToZero is { } eta && eta < TimeSpan.FromHours(24))
        {
            RaiseThrottled(
                IncidentKind.TrendWarning,
                $"Saturation prévue dans {eta:hh\\:mm} (tendance {trend.SlopeBytesPerSecond / 1048576:F1} Mo/s).",
                new Dictionary<string, string> { ["EtaMinutes"] = ((int)eta.TotalMinutes).ToString() },
                TimeSpan.FromHours(1));
        }

        // La création conserve le seuil critique libre, réserve déduite.
        if (_options.EnableEmergencyReserve
                 && sample.FreeBytes > _options.CriticalFreeBytes
                 && !_reserve.Exists)
        {
            if (!_reserve.Ensure(_options.CriticalFreeBytes))
                _log?.Invoke("Réserve non créée : espace insuffisant ou fichier inaccessible.");
        }
    }

    private void RaiseThrottled(IncidentKind kind, string summary, Dictionary<string, string> details, TimeSpan cooldown)
    {
        var now = DateTimeOffset.Now;
        lock (_sync)
        {
            if (_lastRaised.TryGetValue(kind.ToString(), out var last) && now - last < cooldown)
                return;
            _lastRaised[kind.ToString()] = now;
        }

        RecordIncident(new Incident(now, kind, summary, details));
    }

    private void RecordIncident(Incident incident)
    {
        try
        {
            string path = _incidents.Write(incident);
            _log?.Invoke($"[{incident.Kind}] {incident.Summary}");
            IncidentRecorded?.Invoke(incident);

            if (_options.MirrorIncidentsToEventLog)
                MirrorToEventLog(incident);

            if (!string.IsNullOrWhiteSpace(_options.IncidentMirrorDirectory))
            {
                try
                {
                    Directory.CreateDirectory(_options.IncidentMirrorDirectory);
                    File.Copy(path, Path.Combine(_options.IncidentMirrorDirectory, Path.GetFileName(path)), overwrite: true);
                }
                catch
                {
                    // Miroir best-effort.
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Invoke($"Impossible d'enregistrer l'incident : {ex.Message}");
        }
    }

    private static void MirrorToEventLog(Incident incident)
    {
        try
        {
            const string source = "Sentinel";
            if (!System.Diagnostics.EventLog.SourceExists(source))
                System.Diagnostics.EventLog.CreateEventSource(source, "Application");

            var entryType = incident.Kind is IncidentKind.DiskDropout
                or IncidentKind.BugCheck
                or IncidentKind.FreeSpaceCritical
                or IncidentKind.FreeSpaceEmergency
                ? System.Diagnostics.EventLogEntryType.Error
                : System.Diagnostics.EventLogEntryType.Warning;

            System.Diagnostics.EventLog.WriteEntry(source, $"{incident.Kind}: {incident.Summary}", entryType);
        }
        catch
        {
            // Droits insuffisants : on ignore.
        }
    }

    private static string Gb(long bytes) => (bytes / 1024d / 1024d / 1024d).ToString("F2");

    public ValueTask DisposeAsync()
    {
        _events.Dispose();
        _presence.Dispose();
        _performance.Dispose();
        _store.Dispose();
        _collectorLock.Dispose();
        return ValueTask.CompletedTask;
    }
}
