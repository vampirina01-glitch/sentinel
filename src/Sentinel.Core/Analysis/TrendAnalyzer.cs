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

        TimeSpan? ToZero = Eta(current, slope);

        TimeSpan? ToWarning = current <= warningBytes
            ? TimeSpan.Zero
            : Eta(current - warningBytes, slope);

        TimeSpan? ToCritical = current <= criticalBytes
            ? TimeSpan.Zero
            : Eta(current - criticalBytes, slope);

        return new TrendResult(slope, ToZero, ToWarning, ToCritical, n);
    }

    private static readonly double MaxHorizonSeconds = TimeSpan.FromDays(365).TotalSeconds;

    /// <summary>
    /// Convertit une réserve d'octets et une pente en durée, sans débordement.
    /// Un horizon supérieur à un an est considéré comme « non atteint » (stable).
    /// </summary>
    private static TimeSpan? Eta(double remainingBytes, double slope)
    {
        if (slope >= 0 || remainingBytes <= 0)
            return null;

        double seconds = remainingBytes / -slope;
        if (!double.IsFinite(seconds) || seconds < 0 || seconds > MaxHorizonSeconds)
            return null;

        return TimeSpan.FromSeconds(seconds);
    }
}
