namespace Sentinel.Core.Models;

/// <summary>Un point d'échantillonnage complet de l'état du disque.</summary>
public sealed record DiskSample(
    DateTimeOffset Timestamp,
    long FreeBytes,
    long TotalBytes,
    long? ReadBytesPerSec,
    long? WriteBytesPerSec,
    double? AvgLatencyMs,
    int? QueueDepth,
    List<ProcessWrite> TopWriters);
