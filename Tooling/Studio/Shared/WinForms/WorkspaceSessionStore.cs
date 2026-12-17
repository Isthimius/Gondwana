using System.Text.Json;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Session;

/// <summary>Only saved document identities belong here, never editor models or content.</summary>
public sealed record WorkspaceSessionDocument(
    string Path,
    string Format,
    int? AssetType = null,
    string? EntryName = null)
{
    public bool SameIdentity(WorkspaceSessionDocument other) =>
        string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase) && AssetType == other.AssetType &&
        string.Equals(EntryName, other.EntryName, StringComparison.OrdinalIgnoreCase);

    public static WorkspaceSessionDocument? FromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        string? format = System.IO.Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".gaf" or ".zip" => "gaf",
            ".gts" => "gts",
            ".gani" => "gani",
            ".gsnd" => "gsnd",
            ".gscn" => "gscn",
            ".gspr" => "gspr",
            _ => null
        };

        return format is null ? null : new(System.IO.Path.GetFullPath(path), format);
    }
}

public sealed record WorkspaceSession
{
    /// <summary>Gets the persisted session schema version; the reader currently accepts only version 1.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Gets whether startup may restore the saved working directory and documents.</summary>
    public bool RestoreOnStartup { get; init; } = true;

    /// <summary>Gets whether to skip restoration on the next launch; the controller consumes and clears this flag.</summary>
    public bool StartEmptyOnce { get; init; }

    /// <summary>Gets the saved working-directory path, or null when none was captured.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Gets saved document identities in tab order; unsaved content and passwords are not stored.</summary>
    public WorkspaceSessionDocument[] Documents { get; init; } = [];

    /// <summary>Gets the active loose document path, or null when no loose document was active.</summary>
    public string? ActiveDocument { get; init; }

    /// <summary>Gets the active typed archive entry identity, or null when no packed document was active.</summary>
    public WorkspaceSessionDocument? ActivePackedDocument { get; init; }
}

/// <summary>Recoverable, atomic per-application preferences independent of docking and content files.</summary>
public sealed class WorkspaceSessionStore
{
    private readonly Action<string> _report;
    public string FilePath { get; }

    public WorkspaceSessionStore(Action<string> report, string? applicationId = null, string? settingsRoot = null)
    {
        _report = report;

        FilePath = Path.Combine(
            DockLayoutStore.ApplicationDirectory(applicationId, settingsRoot),
            "workspace-session.json");
    }

    public WorkspaceSession Read()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new();

            if (new FileInfo(FilePath).Length > 1024 * 1024)
                throw new InvalidDataException("Session metadata is too large.");

            var session = JsonSerializer.Deserialize<WorkspaceSession>(File.ReadAllText(FilePath))
                          ?? throw new InvalidDataException("Session metadata is empty.");

            if (session.Version != 1)
                throw new InvalidDataException("Unsupported session version.");

            return session;
        }
        catch (Exception ex)
        {
            _report($"Workspace session ignored: {ex.Message} Start with --empty-workspace to bypass restoration.");
            return new();
        }
    }

    public bool Write(WorkspaceSession session)
    {
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(session));
            File.Move(temporary, FilePath, overwrite: true);

            return true;
        }
        catch (Exception ex)
        {
            _report($"Workspace session could not be saved: {ex.Message}");
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (Exception ex)
            {
                _report($"Session temporary file could not be removed: {ex.Message}");
            }
        }
    }
}

/// <summary>Reopens current files through host adapters; failures are isolated to one document.</summary>
public static class WorkspaceSessionRestore
{
#pragma warning disable S107
    public static void Restore(
        WorkspaceSession session,
        IReadOnlyCollection<string> supportedFormats,
        Action<string> setDirectory,
        Action<WorkspaceSessionDocument> open,
        Action<string> activate,
        Action<string> report,
        bool startEmpty = false,
        Action<WorkspaceSessionDocument>? activatePacked = null,
        CancellationToken cancellationToken = default)
#pragma warning restore S107
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (startEmpty || !session.RestoreOnStartup)
            return;

        if (session.WorkingDirectory is { } directory)
        {
            try
            {
                if (!Directory.Exists(directory))
                    throw new DirectoryNotFoundException(directory);

                cancellationToken.ThrowIfCancellationRequested();
                setDirectory(Path.GetFullPath(directory));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                report($"Working directory was not restored: {ex.Message} Choose File > Open working directory.");
            }
        }

        var opened = new List<WorkspaceSessionDocument>();
        var attempted = new List<WorkspaceSessionDocument>();

        foreach (var document in (session.Documents ?? []).Take(1024))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (document is null)
                    continue;

                if (!Path.IsPathFullyQualified(document.Path))
                    throw new InvalidDataException("Expected an absolute document path.");

                var identity = document with { Path = Path.GetFullPath(document.Path) };

                if (document.EntryName is null)
                {
                    string extension = Path.GetExtension(document.Path).TrimStart('.').ToLowerInvariant();
                    identity = identity with { Format = extension == "zip" ? "gaf" : extension };
                }

                if (identity.Format != document.Format ||
                    !supportedFormats.Contains(identity.Format))
                    throw new NotSupportedException($"Editor unavailable for {document.Path}.");

                if (identity.EntryName is not null && (identity.AssetType is null || activatePacked is null))
                    throw new NotSupportedException("Packed document restoration is unavailable in this editor.");

                if (attempted.Any(item => item.SameIdentity(identity)))
                    continue;

                attempted.Add(identity);

                if (!File.Exists(identity.Path))
                    throw new FileNotFoundException("File was moved or removed.", identity.Path);

                cancellationToken.ThrowIfCancellationRequested();
                open(identity);
                cancellationToken.ThrowIfCancellationRequested();
                opened.Add(identity);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                report($"Could not restore {document?.Path}: {ex.Message} Reopen it with File > Open.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (session.ActivePackedDocument is { } packed && opened.Any(item => item.SameIdentity(packed)))
        {
            try
            {
                activatePacked?.Invoke(packed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                report($"Active packed document was not restored: {ex.Message}");
            }
        }
        else if (session.ActiveDocument is { } active)
        {
            try
            {
                active = Path.GetFullPath(active);

                if (opened.Any(item => item.EntryName is null
                                       && string.Equals(item.Path, active, StringComparison.OrdinalIgnoreCase)))
                {
                    activate(active);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                report($"Active document was not restored: {ex.Message}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }
}
