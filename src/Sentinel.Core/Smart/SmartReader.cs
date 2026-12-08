using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Sentinel.Core.Interop;

namespace Sentinel.Core.Smart;

public sealed record SmartAttribute(int Id, string Name, int Value, int Worst, long Raw);

public sealed record SmartReport(
    bool Available,
    string? Error,
    int? PowerOnHours,
    int? WearLevel,
    long? ReallocatedSectors,
    long? PendingSectors,
    long? UncorrectableSectors,
    long? CrcErrors,
    IReadOnlyList<SmartAttribute> Attributes);

/// <summary>
/// Lecture SMART native par ATA pass-through (commande 0xB0 / READ DATA).
/// Best-effort : le mode RAID Intel RST bloque souvent cette opération.
/// </summary>
public sealed class SmartReader
{
    [StructLayout(LayoutKind.Sequential)]
    private struct AtaPassThroughDirect
    {
        public ushort Length;
        public ushort AtaFlags;
        public byte PathId;
        public byte TargetId;
        public byte Lun;
        public byte ReservedAsUchar;
        public uint DataTransferLength;
        public uint TimeOutValue;
        public uint ReservedAsUlong;
        public IntPtr DataBuffer;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] PreviousTaskFile;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] CurrentTaskFile;
    }

    private const ushort AtaFlagsDrdyRequired = 0x01;
    private const ushort AtaFlagsDataIn = 0x02;

    public SmartReport Read(int diskNumber = 0)
    {
        SafeFileHandle? handle = null;
        IntPtr dataBuffer = IntPtr.Zero;

        try
        {
            string device = $@"\\.\PhysicalDrive{diskNumber}";
            handle = NativeMethods.CreateFileW(
                device,
                NativeMethods.GENERIC_READ | 0x40000000, // ATA pass-through exige READ | WRITE.
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                IntPtr.Zero,
                NativeMethods.OPEN_EXISTING,
                NativeMethods.FILE_ATTRIBUTE_NORMAL,
                IntPtr.Zero);

            if (handle is null || handle.IsInvalid)
                return Unavailable("Ouverture du disque impossible (administrateur requis).");

            dataBuffer = Marshal.AllocHGlobal(512);
            Marshal.Copy(new byte[512], 0, dataBuffer, 512);

            byte[] taskFile = new byte[8];
            taskFile[0] = 0xD0; // Features : SMART READ DATA
            taskFile[1] = 0x01; // Nombre de secteurs
            taskFile[2] = 0x00; // LBA low
            taskFile[3] = 0x4F; // LBA mid : signature SMART
            taskFile[4] = 0xC2; // LBA high : signature SMART
            taskFile[5] = 0x00; // Device
            taskFile[6] = 0xB0; // Commande SMART

            var request = new AtaPassThroughDirect
            {
                Length = (ushort)Marshal.SizeOf<AtaPassThroughDirect>(),
                AtaFlags = AtaFlagsDrdyRequired | AtaFlagsDataIn,
                DataTransferLength = 512,
                TimeOutValue = 10,
                DataBuffer = dataBuffer,
                PreviousTaskFile = new byte[8],
                CurrentTaskFile = taskFile
            };

            int requestSize = Marshal.SizeOf<AtaPassThroughDirect>();
            IntPtr requestBuffer = Marshal.AllocHGlobal(requestSize);
            try
            {
                Marshal.StructureToPtr(request, requestBuffer, false);
                bool ok = NativeMethods.DeviceIoControl(
                    handle,
                    NativeMethods.IOCTL_ATA_PASS_THROUGH_DIRECT,
                    requestBuffer, (uint)requestSize,
                    requestBuffer, (uint)requestSize,
                    out _, IntPtr.Zero);

                if (!ok)
                {
                    int error = Marshal.GetLastWin32Error();
                    return Unavailable($"ATA pass-through refusé (Win32 {error}). Le mode RAID/RST bloque fréquemment le SMART.");
                }

                var response = Marshal.PtrToStructure<AtaPassThroughDirect>(requestBuffer);
                if ((response.CurrentTaskFile[6] & 0x21) != 0)
                    return Unavailable("Le disque a refusé la commande SMART (erreur ATA).");
            }
            finally
            {
                Marshal.FreeHGlobal(requestBuffer);
            }

            var buffer = new byte[512];
            Marshal.Copy(dataBuffer, buffer, 0, buffer.Length);
            return Parse(buffer);
        }
        catch (Exception ex)
        {
            return Unavailable(ex.Message);
        }
        finally
        {
            if (dataBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(dataBuffer);
            handle?.Dispose();
        }
    }

    private static SmartReport Parse(byte[] data)
    {
        var attributes = new List<SmartAttribute>();

        for (int i = 0; i < 30; i++)
        {
            int offset = 2 + i * 12;
            if (offset + 12 > data.Length)
                break;

            int id = data[offset];
            if (id == 0)
                continue;

            int value = data[offset + 3];
            int worst = data[offset + 4];

            long raw = 0;
            for (int b = 0; b < 6; b++)
                raw |= (long)data[offset + 5 + b] << (8 * b);

            attributes.Add(new SmartAttribute(id, AttributeName(id), value, worst, raw));
        }

        if (attributes.Count == 0)
            return Unavailable("Réponse SMART vide ou non reconnue.");

        long? RawOf(int id) => attributes.FirstOrDefault(a => a.Id == id)?.Raw;
        int? ValueOf(int id) => attributes.FirstOrDefault(a => a.Id == id)?.Value;

        int? wear = ValueOf(231) ?? ValueOf(177) ?? ValueOf(202);

        return new SmartReport(
            Available: true,
            Error: null,
            PowerOnHours: RawOf(9) is { } hours ? (int)hours : null,
            WearLevel: wear,
            ReallocatedSectors: RawOf(5),
            PendingSectors: RawOf(197),
            UncorrectableSectors: RawOf(198),
            CrcErrors: RawOf(199),
            Attributes: attributes);
    }

    private static SmartReport Unavailable(string error) =>
        new(false, error, null, null, null, null, null, null, Array.Empty<SmartAttribute>());

    private static string AttributeName(int id) => id switch
    {
        1 => "Raw Read Error Rate",
        5 => "Reallocated Sectors",
        9 => "Power-On Hours",
        12 => "Power Cycle Count",
        177 => "Wear Leveling Count",
        194 => "Temperature",
        196 => "Reallocation Event Count",
        197 => "Current Pending Sectors",
        198 => "Offline Uncorrectable",
        199 => "UltraDMA CRC Errors",
        202 => "Wear Leveling (vendor)",
        231 => "SSD Life Left",
        241 => "Total LBAs Written",
        _ => $"Attribute {id}"
    };
}
