using System.Diagnostics;
using Sentinel.Core.Interop;
using Sentinel.Core.Models;

namespace Sentinel.Core.Sampling;

/// <summary>Identifie les processus qui écrivent le plus, par delta de compteurs I/O.</summary>
public sealed class ProcessIoSampler
{
    private readonly Dictionary<int, ulong> _previous = new();

    public IReadOnlyList<ProcessWrite> Sample(int top = 5)
    {
        var deltas = new List<ProcessWrite>();
        var alive = new HashSet<int>();

        foreach (var process in Process.GetProcesses())
        {
            alive.Add(process.Id);
            try
            {
                IntPtr handle = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, process.Id);
                if (handle == IntPtr.Zero)
                    continue;

                try
                {
                    if (!NativeMethods.GetProcessIoCounters(handle, out var counters))
                        continue;

                    if (_previous.TryGetValue(process.Id, out ulong previous))
                    {
                        long delta = (long)(counters.WriteTransferCount - previous);
                        if (delta > 0)
                            deltas.Add(new ProcessWrite(process.ProcessName, process.Id, delta));
                    }

                    _previous[process.Id] = counters.WriteTransferCount;
                }
                finally
                {
                    NativeMethods.CloseHandle(handle);
                }
            }
            catch
            {
                // Processus protégé ou terminé entre-temps : on ignore.
            }
            finally
            {
                process.Dispose();
            }
        }

        foreach (int pid in _previous.Keys.Where(pid => !alive.Contains(pid)).ToList())
            _previous.Remove(pid);

        return deltas
            .OrderByDescending(w => w.WriteBytesDelta)
            .Take(top)
            .ToList();
    }
}
