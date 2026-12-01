using System.Diagnostics;
using System.Globalization;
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
        Assert.False(CliInstallation.TryLocate(studio, out string missing, out string? error));
        Assert.Equal(Path.Combine(bundle, CliInstallation.ExecutableName), missing);
        Assert.Contains("incomplete", error!);
        Assert.Throws<FileNotFoundException>(() => CliInstallation.Locate(studio));
        var bundled = Path.Combine(bundle, CliInstallation.ExecutableName);
        File.WriteAllText(bundled, "");
        Assert.Equal(bundled, CliInstallation.Locate(studio));
        Assert.True(CliInstallation.TryLocate(studio, out string found, out string? successError));
        Assert.Equal(bundled, found);
        Assert.Null(successError);
    }

    [Fact]
    public void MissingInstallationDoesNotSearchWorkingDirectoryOrPath()
    {
        File.WriteAllText(Path.Combine(_root, CliInstallation.ExecutableName), "");
        Assert.False(CliInstallation.TryLocate(_root, out _, out string? error));
        Assert.Contains("not found", error!);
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
        Assert.Equal("external", catalog.Catalog.GetProperty("commands").EnumerateArray()
            .Single(command => command.GetProperty("name").GetString() == "templates list")
            .GetProperty("effect").GetString());
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(catalog, ["templates", "list"]));
        Assert.Equal("templates list --help", ConsoleCommandInput.ValidateReadOnly(catalog, ["templates", "list", "--help"]));
    }

    [Fact]
    public void RejectsVersionSchemaAndMalformedCatalog()
    {
        const string valid = """{"schemaVersion":1,"cliVersion":"test","groups":[],"commands":[{"name":"help"}]}""";
        Assert.Equal("test", CliCatalogClient.Parse(valid, "test").CliVersion);
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse(valid, "other"));
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse(valid.Replace(":1", ":2"), "test"));
        Assert.Throws<InvalidDataException>(() => CliCatalogClient.Parse("{}", "test"));
        Assert.ThrowsAny<JsonException>(() => CliCatalogClient.Parse("{", "test"));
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
            ["serve", "--root", _root, "--port", port.ToString(CultureInfo.InvariantCulture), "--no-open"],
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

    [Fact]
    public async Task CancellationTerminatesParentAndDescendant()
    {
        // The shell is only a portable test fixture; production always launches the CLI apphost.
        string executable;
        string[] arguments;

        if (OperatingSystem.IsWindows())
        {
            executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var script = Path.Combine(_root, "process-tree.ps1");
            File.WriteAllText(script, """
                $ErrorActionPreference = 'Stop'
                $child = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList '-NoProfile -NonInteractive -Command Start-Sleep -Seconds 120' -NoNewWindow -PassThru
                Set-Content -LiteralPath 'process-ids.txt' -Value "$PID $($child.Id)"
                Write-Output 'tree-ready'
                $child.WaitForExit()
                """);
            arguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script];
        }
        else
        {
            executable = "/bin/sh";
            arguments = ["-c", "sleep 120 & child=$!; printf '%s %s\\n' \"$(ps -o ppid= -p \"$child\")\" \"$child\" > process-ids.txt; echo tree-ready; wait \"$child\""];
        }

        var idsPath = Path.Combine(_root, "process-ids.txt");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var output = new StringBuilder();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CliProcessRunner(executable).RunAsync(
                arguments,
                _root,
                chunk =>
                {
                    output.Append(chunk.Text);

                    if (output.ToString().Contains("tree-ready", StringComparison.Ordinal))
                        stop.Cancel();
                },
                stop.Token));

            Assert.Contains("tree-ready", output.ToString());
            var ids = ReadProcessIds(idsPath);
            Assert.Equal(2, ids.Length);

            using var exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            while (ids.Any(IsRunning) && !exitTimeout.IsCancellationRequested)
                await Task.Delay(100, CancellationToken.None);

            Assert.All(ids, id => Assert.False(IsRunning(id), $"Process {id} survived cancellation."));
        }
        finally
        {
            // Clean up even when the assertion or the bounded wait fails.
            foreach (int id in ReadProcessIds(idsPath).Reverse())
            {
                try
                {
                    using var process = Process.GetProcessById(id);

                    if (IsRunning(id))
                        process.Kill(entireProcessTree: true);
                }
                catch (ArgumentException)
                {
                    // Already exited.
                }
                catch (InvalidOperationException)
                {
                    // Already exited.
                }
            }
        }
    }

    private static int[] ReadProcessIds(string path) =>
        File.Exists(path)
            ? File.ReadAllText(path).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray()
            : [];

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);

            if (process.HasExited)
                return false;

            // A terminated Linux child may briefly remain as an unreaped zombie.
            if (OperatingSystem.IsLinux())
            {
                var stat = File.ReadAllText($"/proc/{id}/stat");
                int end = stat.LastIndexOf(')');

                if (end >= 0 && stat.Length > end + 2 && stat[end + 2] == 'Z')
                    return false;
            }

            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    [Fact]
    public async Task DisplayModeProducesAnsiAndLeavesJsonMachineReadable()
    {
        var runner = DevelopmentRunner();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var text = new StringBuilder();
        var result = await runner.RunDisplayAsync(
            ["help"], _root,
            chunk =>
            {
                if (chunk.Stream == CliOutputStream.StandardOutput)
                    text.Append(chunk.Text);
            },
            80, timeout.Token);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("\u001b[", text.ToString());
        var parser = new AnsiOutputParser();
        var runs = parser.Parse(text.ToString());
        Assert.Contains(runs, run => run.Style.Foreground is not null || run.Style.Bold);
        Assert.DoesNotContain('\u001b', string.Concat(runs.Select(run => run.Text)));

        text.Clear();
        result = await runner.RunAsync(
            ["commands", "--json"], _root,
            chunk =>
            {
                if (chunk.Stream == CliOutputStream.StandardOutput)
                    text.Append(chunk.Text);
            },
            timeout.Token);

        Assert.Equal(0, result.ExitCode);
        using var document = JsonDocument.Parse(text.ToString());
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public async Task ProtectedStdinSupportsSinglePasswordAndScopedCredentials()
    {
        var runner = DevelopmentRunner();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        string source = Directory.CreateDirectory(Path.Combine(_root, "source")).FullName;
        File.WriteAllText(Path.Combine(source, "readme.txt"), "hello");
        string archive = Path.Combine(_root, "protected.gaf");
        const string password = "test password & unicode café";
        string payload = JsonSerializer.Serialize(new { password });
        var packed = await runner.RunProtectedAsync(
            ["assets", "pack", source, archive, "--encrypt", "--password=@studio-stdin"],
            _root, payload, 80, timeout.Token);
        Assert.Equal(0, packed.ExitCode);
        Assert.True(File.Exists(archive));

        var wrong = await runner.RunProtectedAsync(
            ["assets", "list", archive, "--password=@studio-stdin"], _root,
            JsonSerializer.Serialize(new { password = "wrong" }), 80, timeout.Token);
        Assert.NotEqual(0, wrong.ExitCode);

        var listed = await runner.RunProtectedAsync(
            ["assets", "list", archive, "--password=@studio-stdin"], _root, payload, 80, timeout.Token);
        Assert.Equal(0, listed.ExitCode);

        string map = JsonSerializer.Serialize(new
        {
            credentials = new Dictionary<string, string> { [archive] = password }
        });
        var scanned = await runner.RunProtectedAsync(
            ["assets", "diagnostics", "--scope", archive, "--credentials=@studio-stdin"],
            _root, map, 80, timeout.Token);
        Assert.Equal(0, scanned.ExitCode);

        var unprotected = await runner.RunAsync(["assets", "list", archive], _root, _ => { }, timeout.Token);
        Assert.NotEqual(0, unprotected.ExitCode);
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
