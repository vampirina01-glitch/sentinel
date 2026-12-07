namespace Sentinel.Core;

public static class SentinelPaths
{
    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sentinel");

    public static string SamplesFile(string dataDirectory) =>
        Path.Combine(dataDirectory, "samples.jsonl");

    public static string IncidentsDirectory(string dataDirectory) =>
        Path.Combine(dataDirectory, "incidents");
}
