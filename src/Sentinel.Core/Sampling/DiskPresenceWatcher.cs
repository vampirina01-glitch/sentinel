using System.Management;
using Sentinel.Core.Models;

namespace Sentinel.Core.Sampling;

/// <summary>
/// Détecte la disparition et la réapparition du disque via WMI.
/// C'est la preuve la plus directe d'un décrochage matériel ou pilote.
/// </summary>
public sealed class DiskPresenceWatcher : IDisposable
{
    private ManagementEventWatcher? _removal;
    private ManagementEventWatcher? _arrival;

    public event Action<Incident>? Changed;

    public bool IsRunning => _removal is not null;

    public void Start()
    {
        if (_removal is not null)
            return;

        try
        {
            var scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();

            _removal = new ManagementEventWatcher(
                scope,
                new WqlEventQuery("SELECT * FROM __InstanceDeletionEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_DiskDrive'"));
            _removal.EventArrived += (_, e) => Raise(e, "disparition");
            _removal.Start();

            _arrival = new ManagementEventWatcher(
                scope,
                new WqlEventQuery("SELECT * FROM __InstanceCreationEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_DiskDrive'"));
            _arrival.EventArrived += (_, e) => Raise(e, "réapparition");
            _arrival.Start();
        }
        catch
        {
            Dispose();
        }
    }

    private void Raise(EventArrivedEventArgs args, string change)
    {
        try
        {
            if (args.NewEvent["TargetInstance"] is not ManagementBaseObject target)
                return;

            string model = target["Model"]?.ToString() ?? "inconnu";
            string deviceId = target["DeviceID"]?.ToString() ?? "?";
            string mediaType = target["MediaType"]?.ToString() ?? string.Empty;

            if (mediaType.Contains("Removable", StringComparison.OrdinalIgnoreCase))
                return; // ignore les clés USB

            var details = new Dictionary<string, string>
            {
                ["Model"] = model,
                ["DeviceID"] = deviceId,
                ["Change"] = change
            };

            Changed?.Invoke(new Incident(
                DateTimeOffset.Now,
                IncidentKind.DiskDropout,
                $"Disque {change} : {model}",
                details));
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        try
        {
            if (_removal is not null)
            {
                _removal.Stop();
                _removal.Dispose();
            }
        }
        catch
        {
        }
        finally
        {
            _removal = null;
        }

        try
        {
            if (_arrival is not null)
            {
                _arrival.Stop();
                _arrival.Dispose();
            }
        }
        catch
        {
        }
        finally
        {
            _arrival = null;
        }
    }
}
