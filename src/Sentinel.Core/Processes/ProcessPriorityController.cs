using System.Diagnostics;

namespace Sentinel.Core.Processes;

/// <summary>Réduction manuelle et réversible de priorité CPU, sans arrêt de processus.</summary>
public sealed class ProcessPriorityController
{
    private readonly Dictionary<(int, DateTime), ProcessPriorityClass> _original = new();
    public int ModifiedCount => _original.Count;

    public void Reduce(ProcessSnapshot snapshot)
    {
        using var process = Open(snapshot.Pid, snapshot.StartTimeUtc);
        var key = (snapshot.Pid, snapshot.StartTimeUtc);
        var priority = process.PriorityClass;
        // Ne pas relever involontairement la priorité d'un processus déjà inactif.
        if (priority is ProcessPriorityClass.Idle or ProcessPriorityClass.BelowNormal)
            return;
        process.PriorityClass = ProcessPriorityClass.BelowNormal;
        _original.TryAdd(key, priority);
    }

    public void Restore(ProcessSnapshot snapshot) => Restore(snapshot.Pid, snapshot.StartTimeUtc);

    private void Restore(int pid, DateTime start)
    {
        if (!_original.TryGetValue((pid, start), out var priority))
            return;
        try
        {
            using var process = Open(pid, start);
            // Respecte un changement effectué entre-temps par un autre outil.
            if (process.PriorityClass == ProcessPriorityClass.BelowNormal)
                process.PriorityClass = priority;
            _original.Remove((pid, start));
        }
        catch (ArgumentException) { _original.Remove((pid, start)); }
        catch (InvalidOperationException) { _original.Remove((pid, start)); }
    }

    public IReadOnlyList<string> RestoreAll()
    {
        var errors = new List<string>();
        foreach (var key in _original.Keys.ToList())
        {
            try { Restore(key.Item1, key.Item2); }
            catch (Exception ex) { errors.Add($"PID {key.Item1} : {ex.Message}"); }
        }
        return errors;
    }

    private static Process Open(int pid, DateTime expectedStart)
    {
        var process = Process.GetProcessById(pid);
        try
        {
            // Maintient le handle pour éviter d'agir sur un PID réutilisé.
            _ = process.Handle;
            if (process.HasExited || process.StartTime.ToUniversalTime() != expectedStart)
                throw new InvalidOperationException("Le processus a changé ou est terminé. Actualisez la liste.");
            return process;
        }
        catch { process.Dispose(); throw; }
    }
}
