using Sentinel.Core.Models;

namespace Sentinel.Core.Analysis;

public sealed record TrendResult(
    double SlopeBytesPerSecond,
    TimeSpan? TimeToZero,
    TimeSpan? TimeToWarning,
    TimeSpan? TimeToCritical,
    int SampleCount)
{
    public static TrendResult Unknown { get; } = new(0, null, null, null, 0);
    public bool IsDeclining => SlopeBytesPerSecond < 0;
}

/// <summary>Régression linéaire de l'espace libre pour estimer la saturation.</summary>
public static class TrendAnalyzer
{
    public static TrendResult Analyze(
        IReadOnlyList<DiskSample> samples,
        DateTimeOffset now,
        long warningBytes,
        long criticalBytes,
        TimeSpan? window = null)
    {
        DateTimeOffset since = now - (window ?? TimeSpan.FromHours(24));
        var points = samples
            .Where(s => s.Timestamp >= since)
            .OrderBy(s => s.Timestamp)
            .ToList();

        if (points.Count < 3)
            return TrendResult.Unknown;

        int n = points.Count;
        double sumX = 0, sumY = 0, sumXY = 0, sumXX = 0;

        foreach (var point in points)
        {
            double x = (point.Timestamp - now).TotalSeconds;
            double y = point.FreeBytes;
            sumX += x;
            sumY += y;
            sumXY += x * y;
            sumXX += x * x;
        }

        double denominator = n * sumXX - sumX * sumX;
        if (Math.Abs(denominator) < 1e-9)
            return TrendResult.Unknown;

        double slope = (n * sumXY - sumX * sumY) / denominator;
        long current = points[^1].FreeBytes;

        TimeSpan? ToZero = slope < 0 && current > 0
            ? TimeSpan.FromSeconds(current / -slope)
            : null;

        TimeSpan? ToWarning = current <= warningBytes
            ? TimeSpan.Zero
            : slope < 0
                ? TimeSpan.FromSeconds((current - warningBytes) / -slope)
                : null;

        TimeSpan? ToCritical = current <= criticalBytes
            ? TimeSpan.Zero
            : slope < 0
                ? TimeSpan.FromSeconds((current - criticalBytes) / -slope)
                : null;

        return new TrendResult(slope, ToZero, ToWarning, ToCritical, n);
    }
}
