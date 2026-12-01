using System.Globalization;
using System.Text;
using System.Text.Json;
using Gondwana.Cli.Catalog;
using Gondwana.Cli.Commands.Assets;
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

// Only the explicitly marked, redirected Studio invocation reads a credential
// payload. Passwords never appear in the operating-system command line.
if (Console.IsInputRedirected && Environment.GetEnvironmentVariable("GONDWANA_CLI_STDIN_CREDENTIALS") == "1")
{
    try
    {
        var buffer = new char[65_537];
        int length = 0;

        while (length < buffer.Length)
        {
            int count = Console.In.Read(buffer, length, buffer.Length - length);

            if (count == 0)
                break;

            length += count;
        }

        if (length == buffer.Length)
            throw new InvalidDataException();

        using var payload = JsonDocument.Parse(new string(buffer, 0, length));
        Array.Clear(buffer);
        if (payload.RootElement.TryGetProperty("credentials", out var credentials))
            AssetCommandCredentials.StudioCredentials = credentials.Deserialize<Dictionary<string, string>>();

        if (payload.RootElement.TryGetProperty("password", out var password))
        {
            int index = Array.IndexOf(args, "--password=" + AssetCommandCredentials.StudioInput);

            if (index < 0)
                throw new InvalidDataException();

            args[index] = "--password=" + password.GetString();
        }
    }
    catch
    {
        Console.Error.WriteLine("Invalid Studio credential input.");
        return 1;
    }
}

var app = new CommandApp();

app.Configure(config => CliApplication.Configure(config));

return app.Run(args);
