using Sentinel.Core.Storage;

namespace Sentinel.Core.Tests;

public sealed class CollectorLockTests
{
    [Fact]
    public void SecondCollector_CannotAcquire()
    {
        string directory = Path.Combine(Path.GetTempPath(), "sentinel-lock-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var first = new CollectorLock(directory);
            using var second = new CollectorLock(directory);

            Assert.True(first.Acquired);
            Assert.False(second.Acquired);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // Nettoyage best-effort.
            }
        }
    }

    [Fact]
    public void Lock_IsReleased_OnDispose()
    {
        string directory = Path.Combine(Path.GetTempPath(), "sentinel-lock-" + Guid.NewGuid().ToString("N"));

        try
        {
            using (var first = new CollectorLock(directory))
            {
                Assert.True(first.Acquired);
            }

            using var second = new CollectorLock(directory);
            Assert.True(second.Acquired);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // Nettoyage best-effort.
            }
        }
    }
}
