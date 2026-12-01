using Gondwana.Cli.Catalog;
using Gondwana.Extensibility;
using Gondwana.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spectre.Console.Cli;

// Keep stdout available for command reports, including machine-readable JSON.
using var loggerFactory = LoggerFactory.Create(builder => builder
    .SetMinimumLevel(LogLevel.Warning)
    .AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace));
new ServiceCollection().AddSingleton<ILoggerFactory>(loggerFactory).AddEngineLogging();
EngineLogger.Mode = EngineLoggingMode.Synchronous;

var app = new CommandApp();

app.Configure(config => CliApplication.Configure(config));

return app.Run(args);
