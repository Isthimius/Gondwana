using System.Globalization;
using System.Text;
using Gondwana.Cli.Catalog;
using Gondwana.Extensibility;
using Gondwana.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spectre.Console;
using Spectre.Console.Cli;

// Keep stdout available for command reports, including machine-readable JSON.
using var loggerFactory = LoggerFactory.Create(builder => builder
    .SetMinimumLevel(LogLevel.Warning)
    .AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace));
new ServiceCollection().AddSingleton<ILoggerFactory>(loggerFactory).AddEngineLogging();
EngineLogger.Mode = EngineLoggingMode.Synchronous;

// Studio explicitly requests a noninteractive, fixed-width ANSI display.
if (Console.IsOutputRedirected &&
    int.TryParse(Environment.GetEnvironmentVariable("GONDWANA_CLI_DISPLAY_WIDTH"), NumberStyles.None, CultureInfo.InvariantCulture, out int columns))
{
    Console.OutputEncoding = Encoding.UTF8;
    AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
    {
        Ansi = AnsiSupport.Yes,
        ColorSystem = ColorSystemSupport.TrueColor,
        Interactive = InteractionSupport.No,
        Out = new AnsiConsoleOutput(Console.Out)
    });
    AnsiConsole.Profile.Width = Math.Clamp(columns, 40, 240);
}

var app = new CommandApp();

app.Configure(config => CliApplication.Configure(config));

return app.Run(args);
