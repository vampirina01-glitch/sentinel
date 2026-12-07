namespace Sentinel.Core.Models;

public enum IncidentKind
{
    DiskIoError,
    DiskDropout,
    BugCheck,
    UnexpectedShutdown,
    FreeSpaceWarning,
    FreeSpaceCritical,
    FreeSpaceEmergency,
    TrendWarning,
    Info
}

/// <summary>Un fait marquant détecté pendant la collecte.</summary>
public sealed record Incident(
    DateTimeOffset Timestamp,
    IncidentKind Kind,
    string Summary,
    Dictionary<string, string> Details);
