namespace Sentinel.Core.Reserve;

/// <summary>
/// Réserve d'urgence : un fichier dont l'espace est réservé, supprimé au seuil
/// critique pour laisser à Windows de quoi démarrer et réparer.
/// </summary>
public sealed class EmergencyReserve
{
    private readonly string _path;
    private readonly long _sizeBytes;

    public EmergencyReserve(string dataDirectory, long sizeBytes)
    {
        _path = System.IO.Path.Combine(dataDirectory, "reserve.bin");
        _sizeBytes = sizeBytes;
    }

    public string Path => _path;
    public bool Exists => File.Exists(_path);

    public bool Ensure()
    {
        try
        {
            string? directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            if (File.Exists(_path) && new FileInfo(_path).Length == _sizeBytes)
                return true;

            using var stream = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None);
            stream.SetLength(_sizeBytes);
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
