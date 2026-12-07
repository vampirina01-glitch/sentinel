using Sentinel.Core;
using Sentinel.Core.Models;

namespace Sentinel.Collector;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IConfiguration _configuration;

    public Worker(ILogger<Worker> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = new SentinelOptions();
        _configuration.GetSection("Sentinel").Bind(options);

        await using var engine = new SentinelEngine(options, message => _logger.LogInformation("{Message}", message));
        engine.IncidentRecorded += incident =>
            _logger.LogWarning("Incident {Kind}: {Summary}", incident.Kind, incident.Summary);

        _logger.LogInformation(
            "Sentinel Collector démarré (intervalle {Interval}s, données {DataDirectory})",
            options.SampleIntervalSeconds,
            options.DataDirectory);

        await engine.RunAsync(stoppingToken);
    }
}
