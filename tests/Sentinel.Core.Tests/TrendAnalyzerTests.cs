using Sentinel.Core.Analysis;
using Sentinel.Core.Models;

namespace Sentinel.Core.Tests;

public class TrendAnalyzerTests
{
    private static DiskSample Sample(DateTimeOffset at, long freeGb) => new(
        at,
        freeGb * 1024L * 1024 * 1024,
        256L * 1024 * 1024 * 1024,
        null,
        null,
        null,
        null,
        new List<ProcessWrite>());

    [Fact]
    public void DecliningFreeSpace_ProducesNegativeSlopeAndEta()
    {
        var now = DateTimeOffset.UtcNow;
        var samples = Enumerable.Range(0, 12)
            .Select(i => Sample(now.AddHours(-11).AddHours(i), 100 - i))
            .ToList();

        var result = TrendAnalyzer.Analyze(samples, now, 20L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024);

        Assert.True(result.IsDeclining);
        Assert.NotNull(result.TimeToZero);
        Assert.Equal(12, result.SampleCount);
    }

    [Fact]
    public void StableFreeSpace_HasNoEta()
    {
        var now = DateTimeOffset.UtcNow;
        var samples = Enumerable.Range(0, 12)
            .Select(i => Sample(now.AddHours(-11).AddHours(i), 100))
            .ToList();

        var result = TrendAnalyzer.Analyze(samples, now, 20L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024);

        Assert.False(result.IsDeclining);
        Assert.Null(result.TimeToZero);
    }

    [Fact]
    public void TooFewSamples_ReturnsUnknown()
    {
        var now = DateTimeOffset.UtcNow;
        var samples = new List<DiskSample> { Sample(now, 100) };

        var result = TrendAnalyzer.Analyze(samples, now, 20L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024);

        Assert.Equal(0, result.SampleCount);
    }

    [Fact]
    public void TinyDecline_DoesNotOverflow()
    {
        var now = DateTimeOffset.UtcNow;
        long baseline = 100L * 1024 * 1024 * 1024;

        var samples = Enumerable.Range(0, 12)
            .Select(i => new DiskSample(
                now.AddHours(-11).AddHours(i),
                baseline - i, // 1 octet par heure : pente infime
                256L * 1024 * 1024 * 1024,
                null, null, null, null,
                new List<ProcessWrite>()))
            .ToList();

        var result = TrendAnalyzer.Analyze(samples, now, 20L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024);

        Assert.Null(result.TimeToZero); // horizon > 1 an => considéré stable
    }
}
