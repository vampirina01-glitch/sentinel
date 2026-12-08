using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Sentinel.Core;
using Sentinel.Core.Analysis;
using Sentinel.Core.Models;
using Sentinel.Core.Reserve;
using Sentinel.Core.Storage;

namespace Sentinel.App.ViewModels;

public sealed record WriterRow(string Name, string Rate);

public sealed class MainViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private static readonly Brush Green = BrushFrom("#3E7055");
    private static readonly Brush Orange = BrushFrom("#996315");
    private static readonly Brush Red = BrushFrom("#B24035");

    private readonly SentinelOptions _options = new() { SampleIntervalSeconds = 2 };
    private readonly List<DiskSample> _history = new();
    private readonly List<Incident> _incidentObjects = new();

    private SentinelEngine? _engine;
    private CancellationTokenSource? _cts;
    private Task? _runTask;

    // Mode affichage seule : un service (ou une autre instance) collecte déjà.
    private bool _viewerMode;
    private CancellationTokenSource? _viewerCts;
    private Task? _viewerTask;
    private long _viewOffset;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ObservableCollection<WriterRow> Writers { get; } = new();
    public ObservableCollection<string> Incidents { get; } = new();
    public ObservableCollection<string> LogLines { get; } = new();

    private string _status = "Prêt";
    public string Status { get => _status; private set => Set(ref _status, value); }

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
                OnPropertyChanged(nameof(IsNotRunning));
        }
    }

    public bool IsNotRunning => !IsRunning;

    private string _freeSpace = "—";
    public string FreeSpace { get => _freeSpace; private set => Set(ref _freeSpace, value); }

    private string _totalSpace = "—";
    public string TotalSpace { get => _totalSpace; private set => Set(ref _totalSpace, value); }

    private double _freePercent;
    public double FreePercent { get => _freePercent; private set => Set(ref _freePercent, value); }

    private string _health = "—";
    public string Health { get => _health; private set => Set(ref _health, value); }

    private Brush _healthBrush = Green;
    public Brush HealthBrush { get => _healthBrush; private set => Set(ref _healthBrush, value); }

    private string _trend = "—";
    public string Trend { get => _trend; private set => Set(ref _trend, value); }

    private string _eta = "—";
    public string Eta { get => _eta; private set => Set(ref _eta, value); }

    private string _latency = "—";
    public string Latency { get => _latency; private set => Set(ref _latency, value); }

    private string _writeRate = "—";
    public string WriteRate { get => _writeRate; private set => Set(ref _writeRate, value); }

    private string _queue = "—";
    public string Queue { get => _queue; private set => Set(ref _queue, value); }

    private string _sampleCount = "0";
    public string SampleCount { get => _sampleCount; private set => Set(ref _sampleCount, value); }

    public string DataDirectory => _options.DataDirectory;
    public string DriveLabel => $"Volume {_options.DriveLetter}:";

    private string _actionFeedback = "";
    public string ActionFeedback { get => _actionFeedback; private set => Set(ref _actionFeedback, value); }
    private bool _creatingReserve;
    public bool CanCreateReserve => !_creatingReserve;
    public void ClearActionFeedback() => ActionFeedback = "";

    public async Task StartAsync()
    {
        try
        {
            await StartCoreAsync();
        }
        catch (Exception ex)
        {
            AddLog($"Échec du démarrage : {ex}");
            Status = "Erreur";
        }
    }

    private async Task StartCoreAsync()
    {
        if (_engine is not null || _viewerMode)
            return;

        LoadExistingSamples();
        LoadExistingIncidents();

        var engine = new SentinelEngine(_options, AddLog);
        if (!engine.IsWriter)
        {
            // Un service (ou une autre instance) collecte déjà : on affiche.
            await engine.DisposeAsync();
            _viewerMode = true;
            _viewerCts = new CancellationTokenSource();
            _viewerTask = Task.Run(() => RunViewerAsync(_viewerCts.Token));
            IsRunning = true;
            Status = "Veille (collecteur actif)";
            AddLog("Un autre collecteur est actif : mode affichage seule.");
            AddLog($"Données : {_options.DataDirectory}");
            return;
        }

        _cts = new CancellationTokenSource();
        _engine = engine;
        _engine.SampleCollected += OnSample;
        _engine.IncidentRecorded += OnIncident;

        IsRunning = true;
        Status = "Surveillance active";
        AddLog($"Surveillance démarrée (échantillon toutes les {_options.SampleIntervalSeconds} s).");
        AddLog($"Données : {_options.DataDirectory}");

        _runTask = Task.Run(() => _engine.RunAsync(_cts.Token));
        _ = _runTask.ContinueWith(
            t => AddLog($"La boucle de collecte s'est arrêtée : {t.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted);
    }

    public async Task StopAsync()
    {
        if (_viewerMode)
        {
            _viewerCts?.Cancel();
            try
            {
                if (_viewerTask is not null)
                    await _viewerTask;
            }
            catch
            {
                // Arrêt volontaire.
            }

            _viewerCts?.Dispose();
            _viewerCts = null;
            _viewerTask = null;
            _viewerMode = false;
            IsRunning = false;
            Status = "Arrêté";
            AddLog("Affichage arrêté.");
            return;
        }

        if (_engine is null)
            return;

        _cts?.Cancel();
        try
        {
            if (_runTask is not null)
                await _runTask;
        }
        catch
        {
            // Arrêt volontaire.
        }

        await _engine.DisposeAsync();
        _engine = null;
        IsRunning = false;
        Status = "Arrêté";
        AddLog("Surveillance arrêtée.");
    }

    private void LoadExistingIncidents()
    {
        try
        {
            var store = new IncidentStore(SentinelPaths.IncidentsDirectory(_options.DataDirectory));
            foreach (var incident in store.ReadAll().OrderByDescending(i => i.Timestamp).Take(50))
            {
                _incidentObjects.Add(incident);
                Incidents.Add(FormatIncident(incident));
            }
        }
        catch
        {
            // Aucun historique accessible.
        }
    }

    private void LoadExistingSamples()
    {
        try
        {
            string path = SentinelPaths.SamplesFile(_options.DataDirectory);
            if (!File.Exists(path))
                return;

            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var lines = new List<string>();

            // FileShare.ReadWrite : on peut lire même si le service écrit en parallèle.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                while (reader.ReadLine() is { } line)
                {
                    if (line.Length == 0)
                        continue;

                    lines.Add(line);
                    if (lines.Count > 2000)
                        lines.RemoveAt(0);
                }
            }

            foreach (string line in lines)
            {
                try
                {
                    if (JsonSerializer.Deserialize<DiskSample>(line, options) is { } sample)
                        _history.Add(sample);
                }
                catch
                {
                    // Ligne tronquée lors d'une coupure : ignorée.
                }
            }

            if (_history.Count > 0)
                RenderSample(_history[^1]);
        }
        catch
        {
            // Historique illisible : on repart de zéro sans bloquer l'interface.
        }
    }

    private async Task RunViewerAsync(CancellationToken token)
    {
        string path = SentinelPaths.SamplesFile(_options.DataDirectory);
        try
        {
            _viewOffset = File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch
        {
            _viewOffset = 0;
        }

        int tick = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                ReadNewSamples(path);
                if (tick++ % 5 == 0)
                    ReadNewIncidents();
            }
            catch
            {
                // Lecture best-effort : on réessaie au prochain tour.
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private void ReadNewSamples(string path)
    {
        if (!File.Exists(path))
            return;

        long length;
        try
        {
            length = new FileInfo(path).Length;
        }
        catch
        {
            return;
        }

        if (length < _viewOffset)
            _viewOffset = 0; // rotation du journal

        if (length <= _viewOffset)
            return;

        const int maxRead = 8 * 1024 * 1024;
        if (length - _viewOffset > maxRead)
            _viewOffset = length - maxRead;

        byte[] buffer = new byte[(int)(length - _viewOffset)];
        int total = 0;

        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            stream.Seek(_viewOffset, SeekOrigin.Begin);
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer, total, buffer.Length - total);
                if (read <= 0)
                    break;
                total += read;
            }
        }

        if (total <= 0)
            return;

        int lastNewline = Array.LastIndexOf(buffer, (byte)'\n', total - 1);
        if (lastNewline < 0)
            return; // rien de complet pour l'instant

        string text = Encoding.UTF8.GetString(buffer, 0, lastNewline);
        _viewOffset += lastNewline + 1;

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0)
                continue;

            try
            {
                if (JsonSerializer.Deserialize<DiskSample>(line, JsonOptions) is { } sample)
                    OnSample(sample);
            }
            catch
            {
                // Ligne partielle ou corrompue : ignorée.
            }
        }
    }

    private void ReadNewIncidents()
    {
        try
        {
            var store = new IncidentStore(SentinelPaths.IncidentsDirectory(_options.DataDirectory));
            var dispatcher = Application.Current?.Dispatcher;

            foreach (var incident in store.ReadAll().OrderBy(i => i.Timestamp))
            {
                void Apply()
                {
                    if (_incidentObjects.Any(i => i.Timestamp == incident.Timestamp && i.Kind == incident.Kind))
                        return;

                    _incidentObjects.Add(incident);
                    Incidents.Insert(0, FormatIncident(incident));
                    while (Incidents.Count > 100)
                        Incidents.RemoveAt(Incidents.Count - 1);
                    AddLog($"INCIDENT {incident.Kind} : {incident.Summary}");
                }

                if (dispatcher is null || dispatcher.CheckAccess())
                    Apply();
                else
                    dispatcher.BeginInvoke(new Action(Apply));
            }
        }
        catch
        {
            // Aucun incident lisible.
        }
    }

    private void OnSample(DiskSample sample)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
            return;

        if (dispatcher.CheckAccess())
            UpdateSample(sample);
        else
            dispatcher.BeginInvoke(new Action(() => UpdateSample(sample)));
    }

    private void UpdateSample(DiskSample sample)
    {
        _history.Add(sample);
        if (_history.Count > 4000)
            _history.RemoveAt(0);

        RenderSample(sample);
    }

    private void RenderSample(DiskSample sample)
    {
        FreeSpace = $"{Gb(sample.FreeBytes)} Go";
        TotalSpace = $"{Gb(sample.TotalBytes)} Go";
        FreePercent = sample.TotalBytes > 0 ? 100.0 * sample.FreeBytes / sample.TotalBytes : 0;
        Latency = sample.AvgLatencyMs is { } latency ? $"{latency:F1} ms" : "n/a (admin)";
        double? writeRate = sample.WriteBytesPerSec;
        if (writeRate is null && sample.TopWriters.Count > 0)
        {
            writeRate = sample.TopWriters.Sum(w => (double)w.WriteBytesDelta)
                / Math.Max(1, _options.SampleIntervalSeconds);
        }
        WriteRate = writeRate is { } write ? $"{write / 1048576.0:F1} Mo/s" : "n/a";
        Queue = sample.QueueDepth?.ToString() ?? "n/a";
        SampleCount = _history.Count.ToString("N0");

        Writers.Clear();
        foreach (var writer in sample.TopWriters)
        {
            double mbPerSecond = writer.WriteBytesDelta / 1048576.0 / Math.Max(1, _options.SampleIntervalSeconds);
            Writers.Add(new WriterRow(writer.Name, $"{mbPerSecond:F2} Mo/s"));
        }

        if (sample.FreeBytes <= _options.CriticalFreeBytes)
        {
            Health = "Espace critique";
            HealthBrush = Red;
        }
        else if (sample.FreeBytes <= _options.WarningFreeBytes)
        {
            Health = "Espace à surveiller";
            HealthBrush = Orange;
        }
        else
        {
            Health = "De l'espace pour respirer";
            HealthBrush = Green;
        }

        var trend = TrendAnalyzer.Analyze(
            _history,
            DateTimeOffset.Now,
            _options.WarningFreeBytes,
            _options.CriticalFreeBytes);

        Trend = $"{trend.SlopeBytesPerSecond / 1048576.0:F2} Mo/s";
        Eta = trend.TimeToZero is { } eta ? FormatEta(eta) : "non atteinte (stable)";
    }

    private void OnIncident(Incident incident)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
            return;

        void Apply()
        {
            _incidentObjects.Add(incident);
            Incidents.Insert(0, FormatIncident(incident));
            while (Incidents.Count > 100)
                Incidents.RemoveAt(Incidents.Count - 1);

            AddLog($"INCIDENT {incident.Kind} : {incident.Summary}");
        }

        if (dispatcher.CheckAccess())
            Apply();
        else
            dispatcher.BeginInvoke(new Action(Apply));
    }

    public void GenerateReport()
    {
        try
        {
            string markdown = ReportGenerator.Generate(_history, _incidentObjects, _options, DateTimeOffset.Now);
            Directory.CreateDirectory(_options.DataDirectory);

            string path = Path.Combine(_options.DataDirectory, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            File.WriteAllText(path, markdown);

            AddLog($"Rapport généré : {path}");
            ActionFeedback = $"Rapport enregistré : {path}";
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AddLog($"Échec du rapport : {ex.Message}");
            ActionFeedback = $"Impossible de générer ou ouvrir le rapport : {ex.Message}";
        }
    }

    public async Task CreateReserveAsync()
    {
        if (_creatingReserve) return;
        _creatingReserve = true;
        OnPropertyChanged(nameof(CanCreateReserve));
        ActionFeedback = "Création de la réserve en cours… Vous pouvez continuer à naviguer.";
        try
        {
            var reserve = new EmergencyReserve(_options.DataDirectory, _options.EmergencyReserveBytes);
            bool ok = await Task.Run(() => reserve.Ensure(_options.CriticalFreeBytes));
            ActionFeedback = ok
                ? $"Réserve d'urgence créée ({_options.EmergencyReserveBytes / 1073741824.0:F1} Go)."
                : "Réserve non créée : espace insuffisant, réserve de taille différente ou fichier inaccessible. Consultez le journal.";
            AddLog(ActionFeedback);
        }
        catch (Exception ex)
        {
            AddLog($"Échec de la réserve : {ex.Message}");
            ActionFeedback = $"Échec de création de la réserve : {ex.Message}";
        }
        finally
        {
            _creatingReserve = false;
            OnPropertyChanged(nameof(CanCreateReserve));
        }
    }

    public void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(_options.DataDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", _options.DataDirectory) { UseShellExecute = true });
            ActionFeedback = $"Dossier des données : {_options.DataDirectory}";
        }
        catch (Exception ex)
        {
            AddLog($"Impossible d'ouvrir le dossier : {ex.Message}");
            ActionFeedback = $"Impossible d'ouvrir les données : {ex.Message}";
        }
    }

    private void AddLog(string message)
    {
        var dispatcher = Application.Current?.Dispatcher;

        void Apply()
        {
            LogLines.Add($"{DateTime.Now:HH:mm:ss}  {message}");
            while (LogLines.Count > 500)
                LogLines.RemoveAt(0);
            AppendToLogFile(message);
        }

        if (dispatcher is null || dispatcher.CheckAccess())
            Apply();
        else
            dispatcher.BeginInvoke(new Action(Apply));
    }

    private static void AppendToLogFile(string message)
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sentinel");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "ui.log"),
                $"{DateTime.Now:O}  {message}{Environment.NewLine}");
        }
        catch
        {
            // Journalisation best-effort.
        }
    }

    private static string FormatIncident(Incident incident) =>
        $"{incident.Timestamp:dd/MM HH:mm}  [{incident.Kind}]  {incident.Summary}";

    private static string Gb(long bytes) => (bytes / 1073741824.0).ToString("F1");

    private static string FormatEta(TimeSpan eta)
    {
        if (eta <= TimeSpan.Zero)
            return "déjà atteinte";
        if (eta.TotalDays >= 1)
            return $"{(int)eta.TotalDays} j {eta.Hours} h";
        if (eta.TotalHours >= 1)
            return $"{(int)eta.TotalHours} h {eta.Minutes} min";
        return $"{(int)eta.TotalMinutes} min";
    }

    private static Brush BrushFrom(string hex) =>
        new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(name);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
