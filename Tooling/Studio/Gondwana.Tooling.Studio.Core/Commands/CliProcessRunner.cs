using System.Diagnostics;
using System.Text;

namespace Gondwana.Tooling.Studio.Core.Commands;

/// <summary>Identifies which redirected stream produced an output chunk.</summary>
public enum CliOutputStream
{
    StandardOutput,
    StandardError
}

/// <summary>A fragment of UTF-8 decoded output; chunks need not end at line boundaries.</summary>
public sealed record CliOutputChunk(CliOutputStream Stream, string Text);

/// <summary>Exit status and duration of a completed CLI invocation.</summary>
public sealed record CliProcessResult(int ExitCode, TimeSpan Elapsed);

/// <summary>Runs one Gondwana CLI process at a time per invocation, without a shell or UI dependency.</summary>
/// <remarks>The caller owns cancellation and should marshal output to its UI. Output callbacks are serialized
/// but can run on worker threads; ordering is preserved within each individual stream, not across both streams.
/// Cancellation requests process-tree termination, not rollback of filesystem changes.</remarks>
public sealed class CliProcessRunner
{
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Initializes a runner using an explicitly located executable.</summary>
    public CliProcessRunner(string executable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        Executable = Path.GetFullPath(executable);

        if (!File.Exists(Executable))
            throw new FileNotFoundException("Gondwana CLI executable not found.", Executable);
    }

    /// <summary>The absolute executable path selected by the host.</summary>
    public string Executable { get; }

    /// <summary>Runs structured arguments using a specific existing working directory.</summary>
    public Task<CliProcessResult> RunAsync(
        IReadOnlyList<string> arguments,
        string workingDirectory,
        Action<CliOutputChunk> output,
        CancellationToken cancellationToken = default)
        => RunCoreAsync(arguments, workingDirectory, output, null, null, cancellationToken);

    /// <summary>Runs a command with opt-in ANSI presentation at the requested column width.</summary>
    public Task<CliProcessResult> RunDisplayAsync(
        IReadOnlyList<string> arguments,
        string workingDirectory,
        Action<CliOutputChunk> output,
        int columns,
        CancellationToken cancellationToken = default) =>
        RunCoreAsync(arguments, workingDirectory, output, Math.Clamp(columns, 40, 240), null, cancellationToken);

    internal Task<CliProcessResult> RunProtectedAsync(
        IReadOnlyList<string> arguments,
        string workingDirectory,
        string credentialInput,
        int columns,
        CancellationToken cancellationToken) =>
        // Do not expose protected-process output to the transcript or logs.
        RunCoreAsync(arguments, workingDirectory, _ => { }, Math.Clamp(columns, 40, 240),
            credentialInput, cancellationToken);

    private async Task<CliProcessResult> RunCoreAsync(
        IReadOnlyList<string> arguments,
        string workingDirectory,
        Action<CliOutputChunk> output,
        int? columns,
        string? credentialInput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        var start = CreateStartInfo(Executable, workingDirectory, arguments, columns);
        if (credentialInput is not null)
            start.Environment["GONDWANA_CLI_STDIN_CREDENTIALS"] = "1";

        var stopwatch = Stopwatch.StartNew();

        using var process = Process.Start(start)
                            ?? throw new InvalidOperationException("Gondwana CLI could not be started.");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var gate = new object();

        async Task PumpAsync(StreamReader reader, CliOutputStream stream)
        {
            var buffer = new char[4096];

            try
            {
                while (true)
                {
                    int count = await reader.ReadAsync(buffer.AsMemory(), stop.Token).ConfigureAwait(false);

                    if (count == 0)
                        break;

                    lock (gate)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        output(new(stream, new string(buffer, 0, count)));
                    }
                }
            }
            catch
            {
                // If a consumer fails, do not leave the child blocked on a full pipe.
                await stop.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }

        // Closed stdin prevents commands that ask for input from hanging on Studio's console.
        var stdout = PumpAsync(process.StandardOutput, CliOutputStream.StandardOutput);
        var stderr = PumpAsync(process.StandardError, CliOutputStream.StandardError);
        var completion = Task.WhenAll(process.WaitForExitAsync(CancellationToken.None), stdout, stderr);

        try
        {
            if (credentialInput is not null)
                await process.StandardInput.WriteAsync(credentialInput.AsMemory(), stop.Token).ConfigureAwait(false);

            process.StandardInput.Close();
            await completion.WaitAsync(stop.Token).ConfigureAwait(false);
            return new(process.ExitCode, stopwatch.Elapsed);
        }
        catch
        {
            await stop.CancelAsync().ConfigureAwait(false);

            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // The child may have exited between HasExited and Kill.
            }
            finally
            {
                process.StandardOutput.Dispose();
                process.StandardError.Dispose();
            }

            try
            {
                await completion.WaitAsync(CleanupTimeout, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) when (completion.IsCompleted)
            {
                // Observe cancelled/faulted pumps without replacing the original failure.
            }

            if (completion.Exception is { } failure && !cancellationToken.IsCancellationRequested)
                throw new InvalidOperationException("CLI output processing failed.", failure);

            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(
        string executable,
        string workingDirectory,
        IReadOnlyList<string> arguments,
        int? columns = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);

        if (!Path.IsPathFullyQualified(workingDirectory))
            throw new ArgumentException("An absolute working directory is required.", nameof(workingDirectory));

        if (!Directory.Exists(workingDirectory))
            throw new DirectoryNotFoundException("The selected working directory does not exist.");

        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetFullPath(workingDirectory),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // Machine-readable invocations must not inherit display mode.
        start.Environment.Remove("GONDWANA_CLI_DISPLAY_WIDTH");
        start.Environment.Remove("GONDWANA_CLI_STDIN_CREDENTIALS");

        if (columns.HasValue)
            start.Environment["GONDWANA_CLI_DISPLAY_WIDTH"] = columns.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        return start;
    }
}
