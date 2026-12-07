using System.Text.Json;
using Sentinel.Core.Models;
using Sentinel.Core.Storage;

namespace Sentinel.Core.Tests;

public class JsonlRingStoreTests
{
    [Fact]
    public void Append_ThenDeserialize_RoundTrips()
    {
        string directory = Path.Combine(Path.GetTempPath(), "sentinel-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var store = new JsonlRingStore(directory, "samples", 1024 * 1024, 3))
            {
                var sample = new DiskSample(
                    DateTimeOffset.Now,
                    123,
                    456,
                    7,
                    8,
                    0.5,
                    2,
                    new List<ProcessWrite> { new("dotnet", 42, 1000) });

                store.Append(sample);
            }

            string line = File.ReadLines(Path.Combine(directory, "samples.jsonl")).First();
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var restored = JsonSerializer.Deserialize<DiskSample>(line, options);

            Assert.NotNull(restored);
            Assert.Equal(123, restored!.FreeBytes);
            Assert.Single(restored.TopWriters);
            Assert.Equal("dotnet", restored.TopWriters[0].Name);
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
