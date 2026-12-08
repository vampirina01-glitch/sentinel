using System.Security.Cryptography;

namespace Sentinel.Core.Reserve;

/// <summary>
/// Réserve d'urgence : un fichier dont l'espace est réellement réservé, supprimé
/// au seuil critique pour laisser à Windows de quoi démarrer et réparer.
/// </summary>
public sealed class EmergencyReserve
{
    private const int ChunkSize = 1024 * 1024;

    private readonly string _path;
    private readonly long _sizeBytes;

    public EmergencyReserve(string dataDirectory, long sizeBytes)
    {
        if (sizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));

        _path = System.IO.Path.Combine(dataDirectory, "reserve.bin");
        _sizeBytes = sizeBytes;
    }

    public string Path => _path;
    public bool Exists => File.Exists(_path);

    /// <summary>
    /// Crée la réserve. Les données sont aléatoires et uniques : sur certains
    /// SSD/volumes, des blocs nuls ou répétés ne consomment pas réellement
    /// d'espace (compression), ce qui rendrait la réserve inutile.
    /// Conserve minimumFreeBytes disponibles sur le volume après création.
    /// </summary>
    public bool Ensure(long minimumFreeBytes = 5L * 1024 * 1024 * 1024)
    {
        if (minimumFreeBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumFreeBytes));

        bool created = false;
        try
        {
            // Ne jamais tronquer une réserve existante, même incomplète ou utilisée
            // par un autre processus : elle peut encore servir en urgence.
            if (File.Exists(_path))
                return new FileInfo(_path).Length == _sizeBytes;

            var drive = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(_path))!);
            bool HasSpace(long bytes)
            {
                long available = drive.AvailableFreeSpace;
                return available >= bytes && available - bytes >= minimumFreeBytes;
            }

            if (!HasSpace(_sizeBytes))
                return false;

            string? directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using var stream = new FileStream(
                _path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                ChunkSize,
                FileOptions.WriteThrough);
            created = true;

            var buffer = new byte[ChunkSize];
            long remaining = _sizeBytes;

            while (remaining > 0)
            {
                // Une autre application peut consommer l'espace pendant la création.
                if (!HasSpace(remaining))
                    throw new IOException("Espace insuffisant pour créer la réserve en sécurité.");

                int count = (int)Math.Min(ChunkSize, remaining);
                RandomNumberGenerator.Fill(buffer.AsSpan(0, count));
                stream.Write(buffer, 0, count);
                remaining -= count;
            }

            stream.Flush(true);
            return true;
        }
        catch
        {
            if (created)
            {
                try { File.Delete(_path); }
                catch { /* La réserve partielle reste libérable en urgence. */ }
            }
            return false;
        }
    }

    public bool Release()
    {
        try
        {
            if (File.Exists(_path))
                File.Delete(_path);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
