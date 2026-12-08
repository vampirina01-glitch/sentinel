using System.Diagnostics;

namespace Sentinel.Core.Processes;

public sealed record ProcessSnapshot(int Pid, string Name, DateTime StartTimeUtc,
    double? CpuPercent, double MemoryMb, ProcessPriorityClass Priority);

/// <summary>Mesures CPU normalisées sur l'ensemble des processeurs logiques.</summary>
public sealed class ProcessMonitor
{
    private Dictionary<(int, DateTime), (TimeSpan Cpu, long Timestamp)> _previous = new();

    public IReadOnlyList<ProcessSnapshot> Sample()
    {
        var next = new Dictionary<(int, DateTime), (TimeSpan, long)>();
        var rows = new List<ProcessSnapshot>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var start = process.StartTime.ToUniversalTime();
                    var key = (process.Id, start);
                    var cpu = process.TotalProcessorTime;
                    long now = Stopwatch.GetTimestamp();
                    double? percent = null;
                    if (_previous.TryGetValue(key, out var last))
                    {
                        double elapsed = Stopwatch.GetElapsedTime(last.Timestamp, now).TotalSeconds;
                        if (elapsed > 0)
                            percent = Math.Clamp((cpu - last.Cpu).TotalSeconds / elapsed
                                / Environment.ProcessorCount * 100, 0, 100);
                    }
                    next[key] = (cpu, now);
                    rows.Add(new(process.Id, process.ProcessName, start, percent,
                        process.WorkingSet64 / 1048576d, process.PriorityClass));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
                    or InvalidOperationException or NotSupportedException)
                {
                    // Les processus protégés ou terminés ne sont pas contrôlables.
                }
            }
        }
        _previous = next;
        return rows.OrderByDescending(p => p.CpuPercent ?? -1)
            .ThenByDescending(p => p.MemoryMb).ToList();
    }
}
