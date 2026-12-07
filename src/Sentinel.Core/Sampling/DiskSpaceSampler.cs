using Sentinel.Core.Interop;

namespace Sentinel.Core.Sampling;

/// <summary>Lit l'espace libre et la taille totale du volume surveillé.</summary>
public sealed class DiskSpaceSampler
{
    private readonly string _root;

    public DiskSpaceSampler(string driveLetter)
    {
        string letter = driveLetter.TrimEnd('\\', ':');
        _root = letter + ":\\";
    }

    public (long FreeBytes, long TotalBytes) Sample()
    {
        if (NativeMethods.GetDiskFreeSpaceExW(_root, out ulong free, out ulong total, out _))
            return ((long)free, (long)total);

        var drive = new DriveInfo(_root);
        return (drive.AvailableFreeSpace, drive.TotalSize);
    }
}
