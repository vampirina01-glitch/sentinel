using System.Text.Json;
using Sentinel.Core.Models;

namespace Sentinel.Core.Storage;

/// <summary>Persiste chaque incident dans un fichier JSON individuel (preuve lisible).</summary>
public sealed class IncidentStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _directory;

    public IncidentStore(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(directory);
    }

    public string Write(Incident incident)
    {
        string name = $"{incident.Timestamp:yyyyMMdd-HHmmss}-{incident.Kind}.json";
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, JsonSerializer.Serialize(incident, JsonOptions));
        return path;
    }

    public IReadOnlyList<Incident> ReadAll()
    {
        var incidents = new List<Incident>();
        if (!Directory.Exists(_directory))
            return incidents;

        foreach (string file in Directory.EnumerateFiles(_directory, "*.json").OrderBy(f => f))
        {
            try
            {
                var incident = JsonSerializer.Deserialize<Incident>(File.ReadAllText(file), JsonOptions);
                if (incident is not null)
                    incidents.Add(incident);
            }
            catch
            {
                // Fichier partiel : on l'ignore.
            }
        }

        return incidents;
    }
}
