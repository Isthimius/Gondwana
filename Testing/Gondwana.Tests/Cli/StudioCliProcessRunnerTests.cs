using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Gondwana.Tooling.Studio.Core.Commands;

namespace Gondwana.Tests.Cli;

/// <summary>Exercises Studio's UI-independent CLI process boundary on each build host.</summary>
public sealed class StudioCliProcessRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "Gondwana CLI & test " + Guid.NewGuid().ToString("N"));

    public StudioCliProcessRunnerTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void BundledCliTakesPrecedenceAndIncompleteBundleFails()
    {
        var tooling = Path.Combine(_root, "Tooling");
        var studio = Path.Combine(tooling, "Studio", "Gondwana.Tooling.Studio.WinForms", "bin", "Debug", "net10.0-windows");
        var development = Path.Combine(tooling, "Gondwana.Cli", "bin", "Debug", "net10.0", CliInstallation.ExecutableName);
        Directory.CreateDirectory(studio);
        Directory.CreateDirectory(Path.GetDirectoryName(development)!);
        File.WriteAllText(Path.Combine(_root, "Gondwana.sln"), "");
        File.WriteAllText(development, "");
        Assert.Equal(development, CliInstallation.Locate(studio));

        var bundle = Path.Combine(studio, CliInstallation.FolderName);
        Directory.CreateDirectory(bundle);
        Assert.Throws<FileNotFoundException>(() => CliInstallation.Locate(studio));
        var bundled = Path.Combine(bundle, CliInstallation.ExecutableName);
        File.WriteAllText(bundled, "");
        Assert.Equal(bundled, CliInstallation.Locate(studio));
    }

    [Fact]
    public void MissingInstallationDoesNotSearchWorkingDirectoryOrPath()
    {
        File.WriteAllText(Path.Combine(_root, CliInstallation.ExecutableName), "");
        Assert.Throws<FileNotFoundException>(() => CliInstallation.Locate(_root));
    }

    [Fact]
    public void ProcessUsesSeparateArgumentsAndExplicitWorkingDirectory()
    {
        string[] arguments = ["assets", "diagnostics", "--scope", "a folder & another"];
        var start = CliProcessRunner.CreateStartInfo("gondwana", _root, arguments);
        Assert.Equal(_root, start.WorkingDirectory);
        Assert.False(start.UseShellExecute);
        Assert.True(start.CreateNoWindow);
        Assert.True(start.RedirectStandardInput);
        Assert.True(start.RedirectStandardOutput);
        Assert.True(start.RedirectStandardError);
        Assert.Equal(arguments, start.ArgumentList);
        Assert.Throws<ArgumentException>(() => CliProcessRunner.CreateStartInfo("gondwana", ".", arguments));
        Assert.Throws<DirectoryNotFoundException>(() =>
            CliProcessRunner.CreateStartInfo("gondwana", Path.Combine(_root, "missing"), arguments));
    }

    [Fact]
    public async Task ReadsRealVersionedCatalogWithoutGlobalTool()
    {
        var runner = DevelopmentRunner();
        var version = typeof(CliProcessRunner).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var catalog = await new CliCatalogClient(runner).ReadAsync(_root, version, timeout.Token);
        Assert.Equal(version, catalog.CliVersion);
        Assert.Equal(CliCatalogClient.SupportedSchemaVersion, catalog.SchemaVersion);
        Assert.Contains(catalog.Catalog.GetProperty("commands").EnumerateArray(),
            command => command.GetProperty("name").GetString() == "assets diagnostics");
    }

    [Fact]
    public void RejectsVersionSchemaAndMalformedCatalog()
    {
        const string valid = """{"schemaVersion":1,"cliVersion":"test","groups":[],"commands":[{"name":"help"}]}""";
        Assert.Equal("test", CliCatalogClient.Parse(valid, "test").CliVersion);
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse(valid, "other"));
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse(valid.Replace(":1", ":2"), "test"));
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse("{}", "test"));
        Assert.Throws<JsonReaderException>(() => CliCatalogClient.Parse("{", "test"));
    }

    [Fact]
    public async Task StreamsStdoutAndStderrAndPreservesNonzeroExitCode()
    {
        var path = Path.Combine(_root, "bad & archive.gaf");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var stream = archive.CreateEntry("bad").Open();
            stream.WriteByte(1);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result = await DevelopmentRunner().RunAsync(
            ["assets", "diagnostics", "--scope", Path.GetFileName(path), "--json"],
            _root,
            chunk => (chunk.Stream == CliOutputStream.StandardOutput ? stdout : stderr).Append(chunk.Text),
            timeout.Token);

        Assert.Equal(1, result.ExitCode);
        using var json = JsonDocument.Parse(stdout.ToString());
        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Contains("Invalid entry format", stderr.ToString());
    }

    [Fact]
    public async Task CancelsRunningCliAfterReceivingOutput()
    {
        File.WriteAllText(Path.Combine(_root, "index.html"), "<html><body>test</body></html>");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var output = new StringBuilder();
        bool ready = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DevelopmentRunner().RunAsync(
            ["serve", "--root", _root, "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--no-open"],
            _root,
            chunk =>
            {
                output.Append(chunk.Text);

                if (output.ToString().Contains("Serving ", StringComparison.Ordinal))
                {
                    ready = true;
                    stop.Cancel();
                }
            },
            stop.Token));

        Assert.True(ready, output.ToString());
    }

    [Fact]
    public async Task PreCancelledInvocationDoesNotStartProcess()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DevelopmentRunner().RunAsync(["commands"], _root, _ => throw new InvalidOperationException(), new CancellationToken(true)));
    }

    private static CliProcessRunner DevelopmentRunner()
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = output.Parent?.Name ?? throw new InvalidOperationException("Test build configuration not found.");

        for (DirectoryInfo? directory = output; directory is not null; directory = directory.Parent)
        {
            if (!File.Exists(Path.Combine(directory.FullName, "Gondwana.sln")))
                continue;

            var studio = Path.Combine(directory.FullName, "Tooling", "Studio", "Gondwana.Tooling.Studio.WinForms",
                "bin", configuration, "net10.0-windows");
            return new(CliInstallation.Locate(studio));
        }

        throw new DirectoryNotFoundException("Gondwana repository not found.");
    }
}
