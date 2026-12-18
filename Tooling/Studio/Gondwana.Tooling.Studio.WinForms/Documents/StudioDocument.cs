using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>Binds one editor and its live model to one Studio document tab.</summary>
/// <remarks>
/// Create a fresh binding for each open or reload. Studio calls the delegates on the editor UI thread.
/// The editor owns its inner layout. The outer tab disposes the editor, then invokes <see cref="Release"/>.
/// </remarks>
public sealed class StudioDocument : IDisposable
{
    /// <summary>The unparented editor control that fills the document tab.</summary>
    public required UserControl Editor { get; init; }
    internal string Kind { get; set; } = null!;
    internal AssetTypes? PluginAssetType { get; set; }
    internal AssetTypes DocumentType => PluginAssetType ?? TypeFor(Extension);
    internal string Extension { get; set; } = null!;
    internal string? SaveDirectoryHint { get; set; }

    /// <summary>Returns the current absolute loose path, or null before the first save.</summary>
    public required Func<string?> Path { get; init; }
    internal Func<AssetLocation?> PackedLocation { get; init; } = () => null;
    internal Func<byte[]>? SerializePacked { get; init; }
    internal Action? AcceptPackedSave { get; init; }

    // Whole archives have one accepted version, owned by the editor that owns the buffer.
    // Packed definitions independently track the container behind their accepted entry.
    internal byte[]? ArchiveHash
    {
        get
        {
            if (Kind == "asset" && Editor is IArchiveSaveTarget assets)
                return assets.AcceptedHash;

            return field;
        }
        set
        {
            if (Kind == "asset" && Editor is IArchiveSaveTarget assets)
                assets.AcceptedHash = value;
            else
                field = value;
        }
    }

    internal byte[]? OriginalEntry { get; set; }
    internal string? ArchivePassword { get; set; }
    private StudioArchiveSave? _archiveSave;
    internal StudioArchiveSave ArchiveSave => _archiveSave ??= new(this);
    internal DocumentSubscriptions Subscriptions { get; } = new();
    internal bool PreviewStale
    {
        get => Subscriptions.PreviewStale;
        set => Subscriptions.PreviewStale = value;
    }
    internal PrimarySourceConflict Conflict => Subscriptions.Conflict;
    internal bool ContentStale => Conflict.IsStale;
    internal string? SourceProblem => Subscriptions.Problem;
    internal long SourceGeneration => Subscriptions.Generation;
    internal Dictionary<AssetLocation, DocumentSourceMonitor.Registration> Sources => Subscriptions.Active;

    /// <summary>Returns the last accepted loose file version for external conflict detection.</summary>
    /// <remarks>
    /// File-backed plugins should capture the version on open, verify the bytes read, and publish the installed
    /// version on each successful save. Omitting this callback opts out of Studio's external change notifications.
    /// Monitoring does not authorize writes. The <see cref="Save"/> callback owns conflict protection.
    /// </remarks>
    public Func<DocumentSourceVersion?>? SourceVersion { get; init; }
    internal Func<string>? BaseDirectory { get; init; }
    internal Func<string>? SourceSignature { get; set; }
    internal Func<bool> ReloadPreviews { get; set; } = () => true;
    internal AssetLocation[] PreviewSources { get; private set; } = [];
    internal Dictionary<AssetLocation, DocumentSourceVersion> LoadedPreviews { get; } =
        new(DocumentSourceDependencies.Comparer);
    private long _previewRevision;

    /// <summary>Registers the complete set of physical inputs used by a plugin's preview.</summary>
    /// <param name="sources">Absolute loose files or typed archive entries. Omit remote URIs and the document itself.</param>
    /// <param name="loadedVersions">For already decoded media, supply the versions verified at load time.
    /// Omit only for deferred inputs that have no displayed bytes.</param>
    /// <param name="reload">Reload dependency previews on the UI thread. Return false to keep the old source versions.</param>
    /// <remarks>
    /// Call on the editor thread at open and when references change, including undo, redo and Save As.
    /// Studio copies the locations, monitors them and offers Reload dependency previews without replacing the editor.
    /// Use an empty collection to stop watching inputs. This does not mark the model dirty.
    /// </remarks>
    public void SetPreviewSources(IEnumerable<AssetLocation> sources, Func<bool> reload,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? loadedVersions = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (Kind is not null and not "plugin")
            throw new InvalidOperationException("Built-in editors discover preview sources from their definitions.");

        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(reload);
        var inputs = new HashSet<AssetLocation>(DocumentSourceDependencies.Comparer);

        foreach (var source in sources)
        {
            ArgumentNullException.ThrowIfNull(source);
            inputs.Add(source);
        }

        ReloadPreviews = reload;
        bool changed = !inputs.SetEquals(PreviewSources);

        foreach (var removed in LoadedPreviews.Keys.Where(key => !inputs.Contains(key)).ToArray())
            LoadedPreviews.Remove(removed);

        if (loadedVersions is not null)
        {
            foreach (var (source, version) in loadedVersions)
            {
                if (!inputs.Contains(source) ||
                    (LoadedPreviews.GetValueOrDefault(source) ?? Subscriptions.Dependencies.GetValueOrDefault(source)) == version)
                    continue;

                LoadedPreviews[source] = version;
                changed = true;
            }
        }

        if (SourceSignature is not null && !changed)
            return;

        // Replace the snapshot so a worker already reading the previous set can finish safely.
        PreviewSources = inputs.ToArray();
        _previewRevision++;
        string signature = _previewRevision.ToString(System.Globalization.CultureInfo.InvariantCulture);
        SourceSignature = () => signature;
        NotifyChanged();
    }

    internal Func<float?>? ReadZoom { get; set; }
    internal Action<float?>? RestoreZoom { get; set; }
    internal Func<string, (bool Committed, Exception? Error, string? Pane)>? CommitForSave { get; set; }

    internal DocumentSourceVersion? AcceptedSource => ArchiveHash is { } hash
        ? new(DocumentSourceStatus.Available, Convert.ToHexString(hash),
            OriginalEntry is { } entry ? DocumentSourceVersion.Hash(entry) : Convert.ToHexString(hash))
        : Kind == "asset" ? new(DocumentSourceStatus.Missing, null, null) : SourceVersion?.Invoke();

    internal string ReferenceDirectory => BaseDirectory?.Invoke() ??
        (Path() is { } path ? System.IO.Path.GetDirectoryName(path) : SaveDirectoryHint) ?? Environment.CurrentDirectory;

    internal HashSet<string> DependencyArchives { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal AssetLocation? Location => PackedLocation() ?? (Path() is { } path
        ? new AssetLocation(DocumentType, System.IO.Path.GetFullPath(path))
        : null);

    internal bool AcceptsDestination(string destination) => Kind == "asset"
        ? AssetArchiveFormat.IsArchive(destination)
        : DefinitionSave.HasExtension(destination, Extension);

    internal string Caption => PackedLocation() is { } packed
        ? $"{packed.AssetEntryName} ({System.IO.Path.GetFileName(packed.Path)})"
        : Path() is { } path
            ? System.IO.Path.GetFileName(path)
            : $"Untitled.{Extension}";

    internal string DisplayKind => Kind switch
    {
        "animation" => ToolingBranding.GaniDisplayName,
        "plugin" => Extension,
        _ => Kind
    };

    internal string Tooltip => Location?.ToString() ?? $"Unsaved {DisplayKind}";

    internal static AssetTypes TypeFor(string format) => StudioEditorRegistry.TypeFor(format);
    internal static string? FormatFor(AssetTypes type) => StudioEditorRegistry.FormatFor(type);
    internal static string? FormatFor(string path) => StudioEditorRegistry.BuiltInFormat(path);

    /// <summary>Includes committed changes, drafts and an unverified replacement of this document.</summary>
    public required Func<bool> Dirty
    {
        get;
        init => field = () => _archiveSave?.NeedsVerification == true || value();
    }

    /// <summary>Commits focused input. Return false to keep the tab open and cancel a save.</summary>
    public required Func<bool> CommitEdits { get; init; }

    /// <summary>Returns false if the editor cannot persist its current state.</summary>
    public Func<bool> CanSave { get; init; } = () => true;
    /// <summary>Reports structural errors. The host asks before saving with errors.</summary>
    public required Func<IReadOnlyList<string>> Validate { get; init; }

    /// <summary>Writes to the absolute destination. The second argument indicates approval to save invalid content.</summary>
    /// <remarks>
    /// Stage the write and use <see cref="DocumentSourceSave.Save"/> or equivalent protection to verify the
    /// accepted version immediately before installation. For Save As, verify the chosen destination independently.
    /// On success, adopt the destination, installed source version and saved checkpoint before returning.
    /// On failure, throw without advancing any of them.
    /// </remarks>
    public required Action<string, bool> Save { get; init; }
    internal Action<string, bool, DocumentSourceVersion?>? SaveDefinition { get; init; }

    /// <summary>Stable names of the inner panes available to the host View menu.</summary>
    public required IReadOnlyList<string> PaneNames { get; init; }

    /// <summary>Returns a display title for a stable pane name.</summary>
    public Func<string, string> GetPaneTitle { get; init; } = name => name;
    /// <summary>Shows a named pane and reports whether it was found.</summary>
    public required Func<string, bool> ShowPane { get; init; }

    /// <summary>Reports visibility of a named pane.</summary>
    public required Func<string, bool> IsPaneVisible { get; init; }

    /// <summary>Reveals all editor panes.</summary>
    public required Action ShowAllPanes { get; init; }

    /// <summary>Restores the default inner layout.</summary>
    public required Action ResetLayout { get; init; }

    /// <summary>Optional history borrowed from the document model for focused undo and redo commands.</summary>
    public EditHistory? History { get; init; }

    /// <summary>Returns the selected logical identity for multi-member files.</summary>
    public Func<string?>? CurrentMember { get; init; }

    /// <summary>Selects an exact logical identity and reports whether the match was unique.</summary>
    public Func<string, bool>? ActivateMember { get; init; }

    /// <summary>Releases owned model resources, including history, once after the editor control is disposed.</summary>
    public Action? Release { get; init; }
    internal Action? Detach { get; set; }
    internal event EventHandler? Changed;
    internal string? SelectedMember => CurrentMember?.Invoke();
    internal bool SelectMember(string identity) => ActivateMember?.Invoke(identity) == true;

    private long _uncommittedRevision;
    internal Func<long>? DraftRevision { get; init; }
    internal long UncommittedRevision => _uncommittedRevision;

    /// <summary>Notify the host of edits, selection changes and accepted saves on the owning UI thread.</summary>
    public void NotifyChanged()
    {
        // Plugin notifications and machine drafts can represent edits outside command history.
        _uncommittedRevision++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void PendingChanged(object? sender, EventArgs e) => NotifyChanged();

    internal static StudioDocument Create(
        string format,
        string directory,
        string? path = null,
        AssetPackageCatalog? packages = null,
        string? password = null,
        bool encrypt = false,
        AssetsFile? archive = null,
        string? entryName = null) =>
        new StudioEditorRegistry().Create(format, directory, path, packages, password, encrypt, archive, entryName);

    internal void OnChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    private bool _disposed;

    /// <summary>Detaches model change handlers, disposes the editor, and releases owned model resources.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Subscriptions.Dispose();
        Detach?.Invoke();
        Changed = null;

        try
        {
            Editor.Dispose();
        }
        finally
        {
            Release?.Invoke();
        }
    }
}
