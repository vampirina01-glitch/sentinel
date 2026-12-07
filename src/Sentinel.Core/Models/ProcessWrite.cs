namespace Sentinel.Core.Models;

/// <summary>Delta d'écriture disque observé pour un processus.</summary>
public sealed record ProcessWrite(string Name, int Pid, long WriteBytesDelta);
