using Sentinel.Core.Reserve;

namespace Sentinel.Core.Tests;

public sealed class EmergencyReserveTests : IDisposable
{
    private readonly string _directory = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "SentinelReserveTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void CreateAndRelease_UsesRequestedSize()
    {
        var reserve = new EmergencyReserve(_directory, 4096);

        Assert.True(reserve.Ensure(0));
        Assert.Equal(4096L, new FileInfo(reserve.Path).Length);
        Assert.True(reserve.Release());
        Assert.False(reserve.Exists);
        Assert.True(reserve.Release());
    }

    [Fact]
    public void InsufficientSpace_DoesNotCreateFile()
    {
        var reserve = new EmergencyReserve(_directory, 4096);

        Assert.False(reserve.Ensure(long.MaxValue));
        Assert.False(reserve.Exists);
    }

    [Fact]
    public void ExistingDifferentSize_IsNotOverwritten()
    {
        Directory.CreateDirectory(_directory);
        var reserve = new EmergencyReserve(_directory, 4096);
        byte[] original = { 1, 2, 3 };
        File.WriteAllBytes(reserve.Path, original);

        Assert.False(reserve.Ensure(0));
        Assert.Equal(original, File.ReadAllBytes(reserve.Path));
    }

    [Fact]
    public void ExistingCompleteReserve_IsNotRewritten()
    {
        var reserve = new EmergencyReserve(_directory, 4096);
        Assert.True(reserve.Ensure(0));
        byte[] original = File.ReadAllBytes(reserve.Path);

        Assert.True(reserve.Ensure(long.MaxValue));
        Assert.Equal(original, File.ReadAllBytes(reserve.Path));
    }

    [Fact]
    public void LockedReserve_ReleaseReportsFailure()
    {
        var reserve = new EmergencyReserve(_directory, 4096);
        Assert.True(reserve.Ensure(0));
        using var stream = new FileStream(reserve.Path, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.False(reserve.Release());
        Assert.True(reserve.Exists);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidSize_IsRejected(long size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new EmergencyReserve(_directory, size));
    }

    [Fact]
    public void NegativeSafetyMargin_IsRejected()
    {
        var reserve = new EmergencyReserve(_directory, 4096);
        Assert.Throws<ArgumentOutOfRangeException>(() => reserve.Ensure(-1));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
