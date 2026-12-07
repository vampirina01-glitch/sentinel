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
        _path = System.IO.Path.Combine(dataDirectory, "reserve.bin");
        _sizeBytes = sizeBytes;
    }

    public string Path => _path;
    public bool Exists => File.Exists(_path);

    /// <summary>
    /// Crée la réserve. Les données sont aléatoires et uniques : sur certains
    /// SSD/volumes, des blocs nuls ou répétés ne consomment pas réellement
    /// d'espace (compression), ce qui rendrait la réserve inutile.
    /// </summary>
    public bool Ensure()
    {
        try
        {
            string? directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            if (File.Exists(_path) && new FileInfo(_path).Length == _sizeBytes)
                return true;

            using var stream = new FileStream(
                _path,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                ChunkSize,
                FileOptions.WriteThrough);

            var buffer = new byte[ChunkSize];
            long remaining = _sizeBytes;

            while (remaining > 0)
            {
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
