using Sentinel.Collector;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "SentinelCollector");
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
