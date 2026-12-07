namespace Sentinel.Core.Storage;

/// <summary>
/// Verrou inter-processus garantissant qu'un seul collecteur écrit dans un
/// répertoire de données donné. Le service Windows et l'interface graphique
/// peuvent ainsi tourner ensemble : le premier collecte, le second affiche.
/// Le verrou est un simple fichier ouvert en <see cref="FileShare.None"/> ;
/// il est libéré automatiquement par l'OS si le processus disparaît.
/// </summary>
public sealed class CollectorLock : IDisposable
{
    private const string LockFileName = "collector.lock";

    private readonly FileStream? _stream;

    public CollectorLock(string dataDirectory)
    {
        try
        {
            Directory.CreateDirectory(dataDirectory);
            _stream = new FileStream(
                Path.Combine(dataDirectory, LockFileName),
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
            Acquired = true;
        }
        catch (IOException)
        {
            // Déjà détenu par un autre collecteur (service ou autre instance).
            Acquired = false;
        }
        catch
        {
            // Imprévu (droits, disque) : on ne bloque pas la collecte.
            Acquired = true;
        }
    }

    /// <summary>Vrai si ce processus est le collecteur actif.</summary>
    public bool Acquired { get; }

    public void Dispose() => _stream?.Dispose();
}
