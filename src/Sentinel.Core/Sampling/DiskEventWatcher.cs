using System.Diagnostics.Eventing.Reader;
using Sentinel.Core.Models;

namespace Sentinel.Core.Sampling;

/// <summary>
/// Surveille le journal système pour les signatures de défaillance disque :
/// erreurs I/O, resets du contrôleur, arrêts inattendus et BSOD.
/// </summary>
public sealed class DiskEventWatcher : IDisposable
{
    private const string Query =
        "*[System[(EventID=7 or EventID=9 or EventID=11 or EventID=51 or EventID=129 or " +
        "EventID=153 or EventID=157 or EventID=41 or EventID=1001 or EventID=6008)]]";

    private EventLogWatcher? _watcher;

    public event Action<Incident>? IncidentDetected;

    public bool IsRunning => _watcher is not null;

    public void Start()
    {
        if (_watcher is not null)
            return;

        try
        {
            var query = new EventLogQuery("System", PathType.LogName, Query)
            {
                TolerateQueryErrors = true
            };
            _watcher = new EventLogWatcher(query);
            _watcher.EventRecordWritten += OnEventWritten;
            _watcher.Enabled = true;
        }
        catch
        {
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    private void OnEventWritten(object? sender, EventRecordWrittenEventArgs args)
    {
        var record = args.EventRecord;
        if (record is null)
            return;

        try
        {
            IncidentKind? kind = Map(record.Id);
            if (kind is null)
                return;

            var details = new Dictionary<string, string>
            {
                ["EventId"] = record.Id.ToString(),
                ["Provider"] = record.ProviderName ?? string.Empty,
                ["Level"] = record.LevelDisplayName ?? string.Empty
            };

            string summary;
            try
            {
                summary = record.FormatDescription() ?? $"Événement {record.Id}";
            }
            catch
            {
                summary = $"Événement {record.Id}";
            }

            var timestamp = record.TimeCreated is DateTime created
                ? new DateTimeOffset(created)
                : DateTimeOffset.Now;

            IncidentDetected?.Invoke(new Incident(timestamp, kind.Value, summary, details));
        }
        catch
        {
            // Ne jamais laisser une exception tuer le watcher.
        }
        finally
        {
            record.Dispose();
        }
    }

    private static IncidentKind? Map(int id) => id switch
    {
        7 or 9 or 11 or 51 => IncidentKind.DiskIoError,
        129 or 153 or 157 => IncidentKind.DiskDropout,
        41 or 6008 => IncidentKind.UnexpectedShutdown,
        1001 => IncidentKind.BugCheck,
        _ => null
    };

    public void Dispose()
    {
        if (_watcher is null)
            return;

        try
        {
            _watcher.Enabled = false;
            _watcher.EventRecordWritten -= OnEventWritten;
        }
        catch
        {
        }
        finally
        {
            _watcher.Dispose();
            _watcher = null;
        }
    }
}
