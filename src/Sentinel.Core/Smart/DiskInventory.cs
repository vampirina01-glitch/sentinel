using System.Management;

namespace Sentinel.Core.Smart;

public sealed record DiskIdentity(int Number, string Model, string Serial, string Firmware,
    string Interface, ulong SizeBytes)
{
    public string Label => $"Disque {Number} — {Model} ({SizeBytes / 1073741824d:F0} Go)";
}

public static class DiskInventory
{
    public static IReadOnlyList<DiskIdentity> Read()
    {
        using var searcher = new ManagementObjectSearcher(
            new ManagementScope(@"\\.\root\cimv2"),
            new ObjectQuery("SELECT Index, Model, SerialNumber, FirmwareRevision, InterfaceType, Size FROM Win32_DiskDrive"),
            new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(10) });
        using var results = searcher.Get();
        var disks = new List<DiskIdentity>();
        foreach (ManagementObject disk in results)
        {
            using (disk)
            {
                string Text(string name) => Convert.ToString(disk[name])?.Trim() is { Length: > 0 } text
                    ? text : "Indisponible";
                disks.Add(new(Convert.ToInt32(disk["Index"]), Text("Model"), Text("SerialNumber"),
                    Text("FirmwareRevision"), Text("InterfaceType"), Convert.ToUInt64(disk["Size"])));
            }
        }
        return disks.OrderBy(d => d.Number).ToList();
    }
}
