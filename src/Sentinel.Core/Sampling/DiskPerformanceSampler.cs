using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Sentinel.Core.Interop;

namespace Sentinel.Core.Sampling;

public readonly record struct DiskPerformanceDelta(
    long ReadBytesPerSec,
    long WriteBytesPerSec,
    double AvgLatencyMs,
    int QueueDepth);

/// <summary>
/// Lit les compteurs de performance du disque physique via IOCTL_DISK_PERFORMANCE.
/// Nécessite des droits administrateur ; échoue proprement sinon.
/// </summary>
public sealed class DiskPerformanceSampler : IDisposable
{
    private readonly string _devicePath;
    private SafeFileHandle? _handle;
    private NativeMethods.DISK_PERFORMANCE? _previous;
    private DateTime _previousAt;

    public DiskPerformanceSampler(int diskNumber = 0)
    {
        _devicePath = $@"\\.\PhysicalDrive{diskNumber}";
    }

    public bool IsAvailable => _handle is { IsInvalid: false };

    public bool Open()
    {
        try
        {
            _handle = NativeMethods.CreateFileW(
                _devicePath,
                NativeMethods.GENERIC_READ,
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                IntPtr.Zero,
                NativeMethods.OPEN_EXISTING,
                NativeMethods.FILE_ATTRIBUTE_NORMAL,
                IntPtr.Zero);

            return _handle is { IsInvalid: false };
        }
        catch
        {
            return false;
        }
    }

    public DiskPerformanceDelta? Sample()
    {
        if (_handle is not { IsInvalid: false })
            return null;

        int size = Marshal.SizeOf<NativeMethods.DISK_PERFORMANCE>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!NativeMethods.DeviceIoControl(
                    _handle,
                    NativeMethods.IOCTL_DISK_PERFORMANCE,
                    IntPtr.Zero, 0,
                    buffer, (uint)size,
                    out _, IntPtr.Zero))
            {
                return null;
            }

            var current = Marshal.PtrToStructure<NativeMethods.DISK_PERFORMANCE>(buffer);
            var now = DateTime.UtcNow;

            if (_previous is null)
            {
                _previous = current;
                _previousAt = now;
                return null;
            }

            var prev = _previous.Value;
            double seconds = (now - _previousAt).TotalSeconds;
            if (seconds <= 0)
                return null;

            long dRead = current.BytesRead - prev.BytesRead;
            long dWrite = current.BytesWritten - prev.BytesWritten;
            long dReadTime = current.ReadTime - prev.ReadTime;
            long dWriteTime = current.WriteTime - prev.WriteTime;
            long dOps = ((long)current.ReadCount - prev.ReadCount) + ((long)current.WriteCount - prev.WriteCount);

            if (dRead < 0 || dWrite < 0)
            {
                // Compteurs réinitialisés (redémarrage du périphérique) : on repart de zéro.
                _previous = current;
                _previousAt = now;
                return null;
            }

            double latencyMs = dOps > 0
                ? (dReadTime + dWriteTime) / 10000.0 / dOps
                : 0;

            _previous = current;
            _previousAt = now;

            return new DiskPerformanceDelta(
                (long)(dRead / seconds),
                (long)(dWrite / seconds),
                latencyMs,
                (int)current.QueueDepth);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        _handle?.Dispose();
        _handle = null;
    }
}
