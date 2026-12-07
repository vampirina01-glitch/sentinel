namespace Sentinel.Core.Models;

/// <summary>Configuration du collecteur. Les seuils sont exprimés en octets.</summary>
public sealed class SentinelOptions
{
    public string DataDirectory { get; set; } = SentinelPaths.DefaultDataDirectory;
    public string DriveLetter { get; set; } = "C";
    public int DiskNumber { get; set; } = 0;
    public int SampleIntervalSeconds { get; set; } = 5;
    public long RingFileMaxBytes { get; set; } = 10L * 1024 * 1024;
    public int RingFileCount { get; set; } = 5;

    public long WarningFreeBytes { get; set; } = 20L * 1024 * 1024 * 1024;
    public long CriticalFreeBytes { get; set; } = 10L * 1024 * 1024 * 1024;
    public long EmergencyFreeBytes { get; set; } = 5L * 1024 * 1024 * 1024;

    public bool EnableEmergencyReserve { get; set; }
    public long EmergencyReserveBytes { get; set; } = 2L * 1024 * 1024 * 1024;

    public bool MirrorIncidentsToEventLog { get; set; } = true;
    public string? IncidentMirrorDirectory { get; set; }
}
