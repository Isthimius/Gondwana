using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Shared standalone and Studio editor for the logical definitions in a GANI document.</summary>
public sealed partial class AnimationEditorControl : UserControl, IEditorStatusSource, IDefinitionEditor<AnimationDefinition>, ISourceNavigationEditor, IPendingEditSource
{
    /// <summary>Requests the exact source document and selection from the host.</summary>
    public event Action<ResourceAddress>? OpenSourceRequested;

    string IEditorStatusSource.StatusContext =>
        $"{Definition.Frames.Count} frame(s)  |  " +
        $"{Definition.Frames.Sum(frame => frame.DurationSeconds ?? Definition.ThrottleTime):0.###} s sequence  |  " +
        $"{(PreviewIsPlaying ? "Playing" : "Paused")}";

    internal AssetPackageCatalog SourcePackages => _packages;
    AssetPackageCatalog IDefinitionEditor<AnimationDefinition>.Packages => SourcePackages;

    (bool Committed, Exception? Error, string? Pane) IDefinitionEditor<AnimationDefinition>.CommitForSave(string caption)
    {
        bool committed = CommitEdits(out var error);
        return error is null
            ? (committed, null, null)
            : (false, SaveValidationError.MachineDraft(caption, error), "State machines");
    }

    void IDefinitionEditor<AnimationDefinition>.Save(string destination, bool allowInvalid, DocumentSourceVersion? expectedDestination) =>
        Document.Save(destination, allowInvalid, expectedDestination);

    bool IDefinitionEditor<AnimationDefinition>.ReloadPreviews()
    {
        return ReloadSources(clearPackages: false) && SourcesLoadedSuccessfully;
    }

    /// <summary>Validates and adds one packed GTS member with its exact entry identity and preview.</summary>
    public void AddPackedTilesheetSource(PackedResourceSelection selection)
    {
        selection.Validate(_packages, AssetTypes.TilesheetDefinition);
        var resource = selection.Resource;

        var source = TilesheetSource.LoadPacked(
            resource.Path,
            resource.EntryName!,
            selection.Member!,
            _packages);

        try
        {
            Document.AddPackedTilesheetSource(selection.Member!, resource.Path, resource.EntryName!);
        }
        catch
        {
            source.Dispose();
            throw;
        }

        _sources.Add(source);
        RefreshAfterSourceChange();
    }

    /// <summary>Gets the pane titles accepted by the pane visibility methods.</summary>
    public static IReadOnlyList<string> PaneNames { get; } =
        Array.AsReadOnly(
        [
            "Tilesheets",
            "Animations",
            "State machines",
            "Frame",
            "Preview",
            "Animation frames",
            "Animation",
            "Validation"
        ]);

    private const int FrameThumbnailSize = 32;

    private sealed record RegionTag(
        TilesheetSource Source,
        TilesheetRegionDefinition Region);

    private sealed record FrameTag(
        TilesheetSource Source,
        TilesheetRegionDefinition Region,
        int X,
        int Y);

    private readonly List<TilesheetSource> _sources = [];
    private readonly List<string> _sourceDiagnostics = [];

    /// <summary>Whether all declared authoring sources loaded without reported errors.</summary>
    public bool SourcesLoadedSuccessfully =>
        _sourceDiagnostics.Count == 0 && _animationSources.All(entry => entry.Error is null) &&
        !_sources.Any(sheet => sheet.ImageLoadFailed) && _previewSession?.SourceLoadFailed != true;

    // Indexed exactly like the ImageList. The source owns each bitmap, the ImageList owns the scaled copies.
    private readonly List<(Bitmap Image, Rectangle Bounds)> _frameThumbnails = [];
    private readonly ImageList _animationFrameImages = new()
    {
        ImageSize = new Size(
            FrameThumbnailSize,
            FrameThumbnailSize),
        ColorDepth = ColorDepth.Depth32Bit,
        TransparentColor = Color.Transparent
    };

    private readonly TreeView _sourceTree;
    private readonly PaneToolStrip _sequenceToolbar = new("GaniSequenceToolbar");
    private AnimationDefinition? _listedDefinition;
    private int? _listedSheetRevision;
    private bool CanEditListedFrames => ReferenceEquals(_listedDefinition, Definition);

    private readonly FrameSequenceListView _frames = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = false
    };

    private readonly PropertyGrid _properties = new()
    {
        Dock = DockStyle.Fill,
        ToolbarVisible = false,
        HelpVisible = true
    };

    private readonly ValidationTextBox _validation = new()
    {
        ScrollBars = RichTextBoxScrollBars.Both,
        WordWrap = false
    };

    private readonly AnimationPreviewControl _preview = new();
    private readonly ToolStripButton _playButton = new("Play");
    private ToolStripControlHost _animationDragHandle = null!;
    private readonly AnimationPropertyAdapter _propertyAdapter;
    private bool _refreshPending;
    private bool _cycleRefreshPending;
    private MachinePreviewSession? _incompatiblePreview;
    private readonly EventArgs _memberSelection = new();
    private bool _syncingPreviewSelection;
    private bool _syncingSourceTreeSelection;
    private EditorDockWorkspace _workspace = null!;
    private readonly DefinitionSelectionBar<AnimationDefinition> _definitionBar;

    /// <summary>Gets the mutable authoring document displayed by this editor.</summary>
    public AnimationDocument Document { get; }

    private readonly AssetPackageCatalog _packages;
    private readonly bool _ownsPackages;

    /// <summary>Gets the mutable definition currently selected in the document.</summary>
    public AnimationDefinition Definition => Document.Definition;

    /// <summary>Creates an editor for a new animation document based in the current working directory.</summary>
    public AnimationEditorControl()
        : this(AnimationDocument.Create(Environment.CurrentDirectory))
    {
    }

    /// <summary>Creates an editor with its own asset-package cache.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public AnimationEditorControl(AnimationDocument document) : this(document, null) { }

    /// <summary>Creates an editor and loads its declared sources for previews.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <param name="packages">A borrowed package cache, or null to create a cache owned by the control.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public AnimationEditorControl(AnimationDocument document, AssetPackageCatalog? packages)
    {
        _packages = packages ?? PackedResourcePicker.CreateCatalog(this);
        _ownsPackages = packages is null;
        Document = document ?? throw new ArgumentNullException(nameof(document));
        var shortcuts = UndoRedoMenu.Route(this, () => Document.History, CommitEdits);
        Disposed += (_, _) => shortcuts.Dispose();
        _propertyAdapter = new AnimationPropertyAdapter(Document);

        // Start with the existing editor proportions; the host may resize it.
        Size = new Size(1200, 800);
        Dock = DockStyle.Fill;

        _sourceTree = _sourceBrowser.SourceTree;
        _sourceFrames = _sourceBrowser.Frames;
        _frames.SmallImageList = _animationFrameImages;
        ConfigureSourceBrowser();
        ConfigureAnimationSourceTree();

        BuildLayout();

        _properties.SelectedObject = _propertyAdapter;

        WireFrameDragDrop();
        _sourceTree.AfterSelect += SourceTreeAfterSelect;

        _preview.DoubleClick += (_, _) =>
        {
            if (_previewSession is null && _preview.IsShowingSourceFrame)
                AddSelectedSourceFrame();
        };

        _frames.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPreviewSelection || !CanEditListedFrames)
                return;

            _properties.Refresh();
            ShowSelectedAnimationFrameSource();
        };

        _frames.ItemActivate += (_, _) =>
        {
            if (!_syncingPreviewSelection && CanEditListedFrames)
                ShowSelectedAnimationFrameSource();
        };

        _preview.CurrentFrameChanged += (_, _) => SyncPlayingFrame();

        LoadDefinitionTilesheetSources();

        // Legacy inference is an initial-load migration, never a member refresh.
        if (Document.PackedLocation is null && Document.Definitions.Count != 0)
            RecoverLegacySources();

        Document.Changed += DocumentChanged;

        _definitionBar = new DefinitionSelectionBar<AnimationDefinition>(
            () => Document.Definitions,
            () => Document.SelectedDefinition,
            definition => definition.Key,
            SelectDocumentMember,
            () => Document.AddDefinition(),
            () => Document.DuplicateDefinition(),
            () => Document.RemoveDefinition(Document.SelectedDefinition),
            RenameSelectedCycle,
            () =>
            {
                EndPreviewSession();
                RefreshSelectedDefinition();
            },
            "gani",
            (path, select) => Document.ImportDefinitions(path, select));

        _definitionBar.CommitBeforeChange = CommitFocusedProperties;
        _definitionBar.UseModalRenameAfterSelector();
        Controls.Add(_definitionBar);
        ToolingAppearance.Apply(this);
        RefreshView();
        _historyDefinition = Definition;
        _historySources = SheetReferences().ToArray();
        _historyFrames = Definition.Frames.ToArray();
    }

    /// <summary>Loads every tilesheet member from the supplied loose GTS files and records their sources in the document.</summary>
    /// <param name="paths">Loose GTS file paths.</param>
    /// <remarks>Already loaded members from the same file are skipped. Earlier additions remain if a later member fails.</remarks>
    /// <exception cref="InvalidOperationException">A logical tilesheet name is already loaded from another source.</exception>
    public void AddTilesheetSources(IEnumerable<string> paths)
    {
        using var transaction = Document.History.BeginTransaction("Add tilesheet sources");

        try
        {
            bool changed = false;

            try
            {
                foreach (var path in paths)
                    changed |= AddTilesheetSourceCore(path);
            }
            finally
            {
                if (changed)
                    RefreshAfterSourceChange();
            }
        }
        finally
        {
            transaction.Commit();
        }
    }

    /// <summary>Loads every tilesheet member from a loose GTS file and records their sources in the document.</summary>
    /// <param name="path">Loose GTS file path.</param>
    /// <remarks>Already loaded members from the same file are skipped. Earlier additions remain if a later member fails.</remarks>
    /// <exception cref="InvalidOperationException">A logical tilesheet name is already loaded from another source.</exception>
    public void AddTilesheetSource(string path)
    {
        using var transaction = Document.History.BeginTransaction("Add tilesheet sources");

        try
        {
            if (AddTilesheetSourceCore(path))
                RefreshAfterSourceChange();
        }
        finally
        {
            transaction.Commit();
        }
    }

    private bool AddTilesheetSourceCore(
        string path,
        bool persistReference = true,
        string? expectedTilesheet = null,
        List<TilesheetSource>? destination = null)
    {
        path = Path.GetFullPath(path);
        destination ??= _sources;

        if (expectedTilesheet is null)
        {
            bool changed = false;

            foreach (var definition in TilesheetDefinitionSerializer.Instance.LoadAll(path))
                changed |= AddTilesheetSourceCore(path, persistReference, definition.Name, destination);

            return changed;
        }

        if (destination.Any(source => source.Definition.Name == expectedTilesheet &&
                                      string.Equals(
                                          source.FilePath,
                                          path,
                                          StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var loaded = LoadBrowserSheet(new AuthoringResource(path, AssetTypes.TilesheetDefinition), expectedTilesheet);

        if (loaded is null)
            return false;

        if (!string.IsNullOrWhiteSpace(expectedTilesheet) &&
            !string.Equals(
                loaded.Definition.Name,
                expectedTilesheet,
                StringComparison.Ordinal))
        {
            loaded.Dispose();

            throw new InvalidDataException(
                $"GANI expects tilesheet '{expectedTilesheet}', but '{path}' defines '{loaded.Definition.Name}'.");
        }

        var duplicateName = destination.FirstOrDefault(source =>
            string.Equals(
                source.Definition.Name,
                loaded.Definition.Name,
                StringComparison.Ordinal));

        if (duplicateName is not null)
        {
            loaded.Dispose();

            throw new InvalidOperationException(
                $"Tilesheet name '{duplicateName.Definition.Name}' is already loaded from '{duplicateName.FilePath}'. " +
                "GANI frame references resolve by logical tilesheet name, so two sources with the same name would be ambiguous.");
        }

        destination.Add(loaded);

        if (persistReference)
        {
            Document.SetLooseTilesheetSource(
                loaded.Definition.Name,
                path);

            string diagnosticKey =
                $"tilesheet '{loaded.Definition.Name}'";

            _sourceDiagnostics.RemoveAll(message =>
                message.Contains(
                    diagnosticKey,
                    StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }

    private void RefreshAfterSourceChange()
    {
        _historyDefinition = Definition;
        _historySources = SheetReferences().ToArray();
        RefreshSourceTree();
        RefreshFrameList();
        UpdateValidation();
        _preview.Invalidate();
    }

    /// <summary>Reloads the document's declared sources before retiring the previous previews.</summary>
    /// <remarks>Also clears a supplied package cache to retry failed reads and same-stamp replacements.</remarks>
    public void ReloadSources() => ReloadSources(clearPackages: true);

    private bool ReloadSources(bool clearPackages)
    {
        _animationSourceDirectory = null;
        _validationSnapshot = null;

        if (clearPackages)
            _packages.Clear();

        // Invalidation prevents borrowing stale playback sheets. Keep them
        // paintable until the session binds the replacement clip.
        return LoadDefinitionTilesheetSources(() => RefreshView());
    }

    private int _browserRequest;

    private TilesheetSource? LoadBrowserSheet(AuthoringResource resource, string member)
    {
        int request = _browserRequest;
        var cycle = Definition;
        var sheet = _previewSession?.AcquireSheet(new ResourceAddress(resource, member))
            ?? TilesheetSource.LoadResource(resource, member, _packages);

        if (!IsDisposed && !Disposing && request == _browserRequest && ReferenceEquals(Definition, cycle))
            return sheet;

        sheet.Dispose();
        return null;
    }

    private bool LoadDefinitionTilesheetSources(Action? refresh = null)
    {
        int request = ++_browserRequest;
        var cycle = Definition;
        var references = SheetReferences().ToArray();
        List<TilesheetSource> pending = [];
        List<string> diagnostics = [];
        TilesheetSource[] retired = [];

        try
        {
            foreach (var reference in references)
            {
                if (!Current())
                    return false;

                var sourceReference = reference.Source;

                switch (sourceReference.Kind)
                {
                    case AnimationTilesheetSourceKind.LooseDefinitionFile:
                        LoadLooseDefinitionSource(sourceReference, pending, diagnostics);
                        break;

                    case AnimationTilesheetSourceKind.PackedDefinitionFile:
                        try
                        {
                            var resource = AuthoringResourceResolver.TilesheetSource(sourceReference, Document.BaseDirectory);

                            if (LoadBrowserSheet(resource, sourceReference.Tilesheet) is { } sheet)
                                pending.Add(sheet);
                        }
                        catch (Exception ex)
                        {
                            diagnostics.Add(ex.Message);
                        }

                        break;
                }
            }

            // A password dialog can pump painting, another reload, a member
            // switch or disposal. Only the winning request may publish, even
            // when it has to publish a genuine load failure.
            if (!Current() || !references.SequenceEqual(SheetReferences()))
                return false;

            retired = _sources.ToArray();
            _sources.Clear();
            _sources.AddRange(pending);
            pending.Clear();
            _sourceDiagnostics.Clear();
            _sourceDiagnostics.AddRange(diagnostics);
            refresh?.Invoke();
            return Current();
        }
        finally
        {
            foreach (var source in pending)
                source.Dispose();

            foreach (var source in retired)
                source.Dispose();
        }

        bool Current() => !IsDisposed && !Disposing && request == _browserRequest && ReferenceEquals(Definition, cycle);
    }

    private void RecoverLegacySources()
    {
        var explicitTilesheets = new HashSet<string>(
            (Definition.TilesheetSources ?? [])
            .Where(source => !string.IsNullOrWhiteSpace(source.Tilesheet))
            .Select(source => source.Tilesheet),
            StringComparer.Ordinal);

        foreach (var tilesheet in Definition.Frames
                     .Select(frame => frame.Tilesheet)
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.Ordinal))
        {
            if (FindSource(tilesheet) is not null || explicitTilesheets.Contains(tilesheet))
                continue;

            TryRecoverLegacyLooseSource(tilesheet);
        }
    }

    private void LoadLooseDefinitionSource(
        AnimationTilesheetSourceDefinition sourceReference,
        List<TilesheetSource> pending,
        List<string> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(sourceReference.GtsPath))
            return;

        try
        {
            string path = Document.ResolveReferencePath(
                sourceReference.GtsPath);

            if (!File.Exists(path))
            {
                diagnostics.Add(
                    $"WARNING: Tilesheet '{sourceReference.Tilesheet}' references missing GTS file '{sourceReference.GtsPath}'.");

                return;
            }

            AddTilesheetSourceCore(
                path,
                persistReference: false,
                expectedTilesheet: sourceReference.Tilesheet,
                destination: pending);
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            diagnostics.Add(
                $"WARNING: Could not load GTS source for tilesheet '{sourceReference.Tilesheet}': {ex.Message}");
        }
    }

    private void TryRecoverLegacyLooseSource(string tilesheet)
    {
        List<string> matches = [];

        try
        {
            foreach (var path in Directory.EnumerateFiles(
                             Document.BaseDirectory,
                             "*",
                             SearchOption.TopDirectoryOnly)
                         .Where(path =>
                             Path.GetExtension(path).Equals(
                                 ".gts",
                                 StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var definition =
                        TilesheetDefinitionSerializer.Instance.Load(path, tilesheet);

                    if (string.Equals(
                            definition.Name,
                            tilesheet,
                            StringComparison.Ordinal))
                    {
                        matches.Add(path);
                    }
                }
                catch (Exception ex) when (
                    ex is IOException or
                        InvalidDataException or
                        ArgumentException or
                        UnauthorizedAccessException or
                        NotSupportedException)
                {
                    // A neighboring unrelated GTS should not prevent opening
                    // a legacy GANI document.
                }
            }
        }
        catch (Exception ex) when (
            ex is IOException or
                UnauthorizedAccessException)
        {
            _sourceDiagnostics.Add(
                $"WARNING: Could not inspect '{Document.BaseDirectory}' for legacy GTS dependencies: {ex.Message}");

            return;
        }

        if (matches.Count == 0)
            return;

        if (matches.Count > 1)
        {
            _sourceDiagnostics.Add(
                $"WARNING: Legacy GANI references tilesheet '{tilesheet}', but multiple matching GTS files exist beside the GANI. Add the intended source explicitly.");

            return;
        }

        try
        {
            string path = matches[0];

            if (AddTilesheetSourceCore(
                    path,
                    persistReference: false,
                    expectedTilesheet: tilesheet))
            {
                Document.RecoverLooseTilesheetSource(
                    tilesheet,
                    path);

                _sourceDiagnostics.Add(
                    $"INFO: Recovered legacy tilesheet source '{tilesheet}' from '{Path.GetFileName(path)}'. Save the GANI to persist this dependency.");
            }
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            _sourceDiagnostics.Add(
                $"WARNING: Could not recover legacy GTS source for tilesheet '{tilesheet}': {ex.Message}");
        }
    }

    private sealed record ValidationSnapshot(IReadOnlyList<string> Errors, IReadOnlyList<string> Messages);
    private ValidationSnapshot? _validationSnapshot;

    /// <summary>Validates the document and refreshes the diagnostics pane.</summary>
    /// <returns>The document's structural validation errors. Source and preview warnings shown in the pane are not included.</returns>
    public IReadOnlyList<string> UpdateValidation()
    {
        _validationSnapshot = ValidateContent();
        return DisplayValidation();
    }

    private ValidationSnapshot ValidateContent()
    {
        var errors = Document.Validate();
        var lines = errors.Select(error => "ERROR: " + error).ToList();

        lines.AddRange(_animationSources.Where(source => source.Error is not null)
            .Select(source => $"WARNING: Animation '{source.Reference.AnimationKey}': {source.Error}"));

        if (Document.StateMachines.Count > 0)
        {
            var cycles = MachineCycles();

            foreach (var machine in Document.StateMachines)
                lines.AddRange(MachineCycleIssues(machine, cycles).Select(issue => "WARNING: " + issue));
        }

        var localCycleKeys = Document.Definitions.Select(member => member.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        lines.AddRange(_animationSources.Where(source => localCycleKeys.Contains(source.Reference.AnimationKey))
            .Select(source => $"WARNING: Animation '{source.Reference.AnimationKey}' in '{source.SourceText}' " +
                              "duplicates a cycle in this GANI; " +
                              "rename the external key to reference it separately."));

        return new(errors, lines);
    }

    private IReadOnlyList<string> DisplayValidation()
    {
        var snapshot = _validationSnapshot ??= ValidateContent();
        var errors = snapshot.Errors;
        var lines = new List<string>(snapshot.Messages);

        if (_frameDropError is not null)
            lines.Add("WARNING: Frame drop rejected. " + _frameDropError);

        if (_animationDropError is not null)
            lines.Add("WARNING: Animation drop rejected. " + _animationDropError);

        lines.AddRange(_sourceDiagnostics);

        for (int i = 0; i < Definition.Frames.Count; i++)
        {
            var frame = Definition.Frames[i];
            var source = FindSource(frame.Tilesheet);

            if (source is null)
            {
                lines.Add(
                    $"WARNING: Frame {i} references tilesheet '{frame.Tilesheet}', but no matching GTS source is loaded.");

                continue;
            }

            if (!source.TryResolve(frame, out _, out _))
            {
                lines.Add(
                    $"WARNING: Frame {i} cannot resolve {frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile}) in the loaded GTS.");
            }
            else if (source.PreviewWarning is { } warning)
            {
                lines.Add(
                    $"WARNING: {source.Definition.Name}: {warning}");
            }
        }

        if (errors.Count == 0)
            lines.Insert(0, "VALID: GANI structural validation passed.");

        lines.Add(
            "INFO: GANI frame references remain logical at runtime; TilesheetSources records portable authoring locations for GTS dependencies.");

        _validation.SetMessages(lines.Distinct());
        return errors;
    }

    /// <summary>
    /// Shows the named editor pane.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the named pane was found; otherwise, <see langword="false"/>.</returns>
    public bool ShowPane(string paneName) =>
        _workspace.ShowPane(paneName);

    /// <summary>
    /// Determines whether the named editor pane is visible.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the pane is visible; otherwise, <see langword="false"/>.</returns>
    public bool IsPaneVisible(string paneName) =>
        _workspace.IsPaneVisible(paneName);

    /// <summary>Restore the default pane arrangement for this editor type.</summary>
    public void ResetLayout() => _workspace.ResetLayout();

    /// <summary>
    /// Shows every editor pane.
    /// </summary>
    public void ShowAllPanes() =>
        _workspace.ShowAllPanes();

    /// <summary>Moves focus out of the property editor and validates pending control input without saving the document.</summary>
    /// <returns><see langword="true"/> if control validation succeeds and the property editor releases focus; otherwise, <see langword="false"/>.</returns>
    public bool CommitEdits()
    {
        bool committed = CommitEdits(out var machineError);

        if (machineError is not null)
            ShowPane("State machines");

        return committed;
    }

    long IDefinitionEditor<AnimationDefinition>.DraftRevision => _retiredDraftRevisions + (_machineEditor?.DraftRevision ?? 0);

    private bool CommitFocusedProperties() =>
        (!_properties.ContainsFocus && !_sourceProperties.ContainsFocus) ||
        _definitionBar.CommitProperties(this, _validation, _properties, _sourceProperties);

    /// <summary>Commits pending edits and returns the inline diagnostic when a machine draft fails validation.</summary>
    public bool CommitEdits(out string? machineError)
    {
        machineError = null;

        if (!_definitionBar.CommitProperties(this, _validation, _properties, _sourceProperties))
            return false;

        if (CommitMachineEdits())
            return true;

        machineError = _machineEditor!.ValidationMessage;
        return false;
    }

    private void BuildLayout()
    {
        _frames.Columns.Add("Frame", 56);
        _frames.Columns.Add("#", 42, HorizontalAlignment.Right);
        _frames.Columns.Add("Tilesheet", 150);
        _frames.Columns.Add("Region", 130);
        _frames.Columns.Add("X", 55, HorizontalAlignment.Right);
        _frames.Columns.Add("Y", 55, HorizontalAlignment.Right);
        _frames.Columns.Add("Duration (s)", 100);

        _workspace = new EditorDockWorkspace("gani");
        Controls.Add(_workspace);
        var dock = _workspace.DockPanel;

        var sources = _workspace.AddPane(
            "gts-sources",
            "Tilesheets",
            _sourceBrowser,
            BuildSourceToolbar());

        var animations = _workspace.AddPane("gani-animations", "Animations", _animationSourceTree, BuildAnimationToolbar());

        var machines = _workspace.AddPane("state-machines", "State machines", _machinePane, BuildMachineToolbar());

        var preview = _workspace.AddPane(
            "preview",
            "Preview",
            _preview,
            BuildPreviewToolbar());

        var frames = _workspace.AddPane(
            "frames",
            "Animation frames",
            _frames,
            BuildSequenceToolbar());

        var properties = _workspace.AddPane("properties", "Animation", _properties);
        var tileProperties = _workspace.AddPane("tile-properties", "Frame", _sourceProperties, _framePlaybackHint);
        var validation = _workspace.AddPane("validation", "Validation", _validation);
        _cyclePanes = [sources, properties];
        _workspace.Place(preview, () => preview.Show(dock, DockState.Document));
        _workspace.Place(sources, () => sources.Show(preview.Pane, DockAlignment.Left, 360d / 1200));
        _workspace.Place(animations, () =>
        {
            animations.Show(sources.Pane, null);
            sources.Show(sources.Pane, null);
        });
        _workspace.Place(machines, () =>
        {
            var group = animations.Pane ?? sources.Pane;

            if (group is null)
            {
                machines.Show(dock, DockState.Document);
                return;
            }

            var active = group.ActiveContent;
            machines.Show(group, null);

            if (active is not null)
                group.ActiveContent = active;
        });
        _workspace.Place(frames, () => frames.Show(preview.Pane, DockAlignment.Bottom, 410d / 800));
        _workspace.Place(properties, () => properties.Show(frames.Pane, DockAlignment.Right, 320d / 880));
        _workspace.Place(validation, () => validation.Show(properties.Pane, DockAlignment.Bottom, 180d / 410));
        _workspace.Place(tileProperties, () => tileProperties.Show(preview.Pane, DockAlignment.Left, 0.48));
        _workspace.InitializeLayout();
    }

    private ToolStrip BuildSourceToolbar() => TilesheetSourceBrowser.CreateToolbar(
        "GaniSourcesToolbar",
        ReloadSources,
        ChooseTilesheetSources,
        () => PackedResourcePicker.PickAndApply(
            this,
            _packages,
            Document.BaseDirectory,
            AssetTypes.TilesheetDefinition,
            AddPackedTilesheetSource),
        RemoveSelectedSource,
        showReload: false);

    private ToolStrip BuildSequenceToolbar()
    {
        _sequenceToolbar.AddCommand("Add", ToolbarGlyphs.EditingCommand.Add, (_, _) => AddSelectedSourceFrame());
        _sequenceToolbar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveSelectedFrame());
        _sequenceToolbar.AddCommand("Up", ToolbarGlyphs.EditingCommand.Up, (_, _) => MoveSelectedFrame(-1));
        _sequenceToolbar.AddCommand("Down", ToolbarGlyphs.EditingCommand.Down, (_, _) => MoveSelectedFrame(1));
        return _sequenceToolbar;
    }

    private bool PreviewIsPlaying => _preview.IsPlaying || _previewSession?.IsEvaluating == true;

    private void UpdateFrameCommands() =>
        _sequenceToolbar.Enabled = CanEditListedFrames && !PreviewIsPlaying;

    private void UpdatePlaybackControls()
    {
        UpdateFrameCommands();
        bool playing = PreviewIsPlaying;
        _sourceProperties.Visible = !playing;
        _framePlaybackHint.Visible = playing;

        if (playing)
            _sourceProperties.SelectedObject = null;
        else
            ShowPreviewFrameProperties();

        string label = playing ? "Pause" : "Play";

        if (_playButton.Text == label && _playButton.AccessibleName == label)
            return;

        _playButton.Text = label;
        _playButton.ToolTipText = _playButton.Text;
        _playButton.AccessibleName = _playButton.Text;

        if (_playButton.Owner is PaneToolStrip bar)
            bar.RefreshGlyph(_playButton);
    }

    private ToolStrip BuildPreviewToolbar()
    {
        var bar = new PaneToolStrip("GaniPreviewToolbar") { ShowItemToolTips = true };

        EventHandler playbackChanged = (_, _) => UpdatePlaybackControls();
        _preview.PlaybackChanged += playbackChanged;
        _playButton.Disposed += (_, _) =>
        {
            _preview.PlaybackChanged -= playbackChanged;
        };

        bar.AddCommand(
            "Restart",
            ToolbarGlyphs.EditingCommand.Restart,
            (_, _) =>
            {
                if (_previewSession is { } session)
                    session.Restart();
                else
                {
                    _previewedLocalCycle = Definition;
                    _preview.StartCycle(Definition, ResolveFramePreview, Definition.Key, play: true);
                }
            });

        _playButton.Click += (_, _) =>
        {
            if (_previewSession is { } session)
                session.TogglePlay();
            else
            {
                _previewedLocalCycle = Definition;
                _preview.TogglePlay();
            }
        };
        bar.Items.Add(_playButton);
        bar.SetCommandGlyph(_playButton, pixels => ToolbarGlyphs.CreateEditingBitmap(
            PreviewIsPlaying ? ToolbarGlyphs.EditingCommand.Pause : ToolbarGlyphs.EditingCommand.Play, pixels) ?? new Bitmap(pixels, pixels));
        UpdatePlaybackControls();

        bar.AddCommand(
            "Step",
            ToolbarGlyphs.EditingCommand.Step,
            (_, _) =>
            {
                if (_previewSession is { } session)
                    session.Step();
                else
                    _preview.Step();
            });

        var zoom = new ToolStripComboBox
        {
            AccessibleName = "Preview zoom",
            Width = 80,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = ToolingAppearance.Palette.Background,
            ForeColor = ToolingAppearance.Palette.Foreground,
            FlatStyle = FlatStyle.Flat
        };

        var zoomSelector = new ZoomSelector(zoom.ComboBox, _preview.SetZoom);
        zoomSelector.Show(1f, fit: true);

        void StepZoom(float factor) => zoomSelector.Show(_preview.ZoomBy(factor), fit: false);

        bar.Items.Add(new ToolStripSeparator());
        bar.AddCommand("Zoom out", ToolbarGlyphs.EditingCommand.ZoomOut, (_, _) => StepZoom(1f / 1.25f));
        bar.Items.Add(zoom);
        bar.SetLogicalWidth(zoom, 80);
        bar.AddCommand("Zoom in", ToolbarGlyphs.EditingCommand.ZoomIn, (_, _) => StepZoom(1.25f));

        var overlays = _preview.CreateAuthoringOverlayMenu();
        bar.Items.Add(overlays);
        bar.SetGlyph(overlays, pixels => ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Grid, pixels) ?? new Bitmap(pixels, pixels));

        bar.Items.Add(new ToolStripSeparator());
        _animationDragHandle = CreateAnimationDragHandle();
        bar.Items.Add(_animationDragHandle);

        return bar;
    }

    private void ChooseTilesheetSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana tilesheets|*.gts",
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            AddTilesheetSources(dialog.FileNames);
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            ShowError(ex);
        }
    }

    private void RemoveSelectedSource()
    {
        var node = _sourceTree.SelectedNode;

        if (node is null)
            return;

        while (node.Parent is not null)
            node = node.Parent;

        if (node.Tag is not TilesheetSource source)
            return;

        ShowSourceRegion(null);
        _sources.Remove(source);
        Document.RemoveTilesheetSource(source.Definition.Name);
        source.Dispose();
        RefreshAfterSourceChange();
    }

    private void AddSelectedSourceFrame()
    {
        if (!CanEditListedFrames || SelectedSourceFrame is not { } frame)
            return;

        Document.AddFrame(
            frame.Source.CreateFrame(
                frame.Region,
                frame.X,
                frame.Y));

        SelectFrame(Definition.Frames.Count - 1);
    }

    private void RemoveSelectedFrame()
    {
        if (!CanEditListedFrames || _frames.SelectedIndices.Count != 1)
            return;

        int index = _frames.SelectedIndices[0];
        Document.RemoveFrame(Definition.Frames[index]);
        SelectFrame(Math.Min(index, Definition.Frames.Count - 1));
    }

    private void MoveSelectedFrame(int offset)
    {
        if (!CanEditListedFrames || _frames.SelectedIndices.Count != 1)
            return;

        int index = _frames.SelectedIndices[0];
        int target = index + offset;

        if (target < 0 || target >= Definition.Frames.Count)
            return;

        Document.MoveFrame(index, offset);
        SelectFrame(target);
    }

    private void SelectFrame(int index)
    {
        // Editing a sequence selects the authored frame, just like clicking its row.
        if (_previewSession?.Machine is not null && !PreviewIsPlaying && CanEditListedFrames)
            EndPreviewSession();

        RefreshFrameList();

        if (index < 0 || index >= _frames.Items.Count)
            return;

        _frames.Items[index].Selected = true;
        _frames.Items[index].Focused = true;
        _frames.Items[index].EnsureVisible();
    }

    /// <summary>Selects an owned definition and refreshes its source previews and controls without reloading or saving the document.</summary>
    public void SelectDefinition(AnimationDefinition definition)
    {
        if (IsDisposed || Disposing || _sourceTree.IsDisposed || _sourceTree.Disposing ||
            _animationSourceTree.IsDisposed || _animationSourceTree.Disposing || !CommitFocusedProperties())
            return;

        EndPreviewSession();

        if (!ReferenceEquals(Document.SelectedDefinition, definition))
            SelectDocumentMember(definition);
        else if (ReferenceEquals(_historyDefinition, definition))
            return;

        // A machine may already have switched the model while its browser is still on the previous member.
        if (ReferenceEquals(Document.SelectedDefinition, definition) && _previewSession is null)
            RefreshSelectedDefinition();
    }

    internal void RenameSelectedCycle(string name)
    {
        if (!CommitMachineEdits())
            throw new InvalidDataException($"{_machineEditor!.ValidationMessage}{Environment.NewLine}Cancel Rename and correct the draft in State machines.");

        Document.RenameDefinition(name);
    }

    private void SelectDocumentMember(AnimationDefinition definition)
    {
        // Only our own selection is refreshed synchronously. A nested change during
        // notification can still replace the applied machine or edit another member.
        Document.SelectDefinition(definition, _memberSelection);
    }

    private void RefreshSelectedDefinition(bool preservePreview = false)
    {
        if (IsDisposed || Disposing || _sourceTree.IsDisposed || _sourceTree.Disposing ||
            _animationSourceTree.IsDisposed || _animationSourceTree.Disposing)
            return;

        bool reuseSources = HasSelectedTilesheetSources();

        if (reuseSources)
            RefreshMember();
        else
            LoadDefinitionTilesheetSources(RefreshMember);

        void RefreshMember()
        {
            _historyDefinition = Definition;
            _historySources = SheetReferences().ToArray();
            _historyFrames = Definition.Frames.ToArray();
            RefreshView(preservePreview, reuseSources);
            SyncSelectedAnimationNode();
        }
    }

    private bool HasSelectedTilesheetSources()
    {
        if (Definition.TilesheetSources is not { } references || references.Count != _sources.Count || _sourceDiagnostics.Count > 0)
            return false;

        try
        {
            for (int i = 0; i < references.Count; i++)
            {
                var reference = references[i];
                var loaded = _sources[i];

                var requested = new ResourceAddress(AuthoringResourceResolver.TilesheetSource(reference, Document.BaseDirectory), reference.Tilesheet);

                if (requested != new ResourceAddress(loaded.Resource, loaded.Definition.Name) || !loaded.IsCurrent(_packages))
                    return false;
            }

            return true;
        }
        catch (Exception ex) when (IsPreviewException(ex))
        {
            // Let the normal source loader report an invalid reference in the validation pane.
            return false;
        }
    }

    private Control[] _cyclePanes = [];

    private void RefreshView(bool preservePreview = false, bool reuseSources = false)
    {
        foreach (var pane in _cyclePanes)
            pane.Enabled = Document.Definitions.Count > 0;

        if (!reuseSources)
            RefreshSourceTree();

        if (preservePreview)
        {
            // The session reports the cycle actually displayed, including transition clips.
            _frames.AllowDrop = CanEditListedFrames;
            UpdatePlaybackControls();
        }
        else
            RefreshFrameList(refreshPreview: true);

        _properties.Refresh();
        DisplayValidation();
    }

    private void RefreshPreview()
    {
        _animationDragHandle.Available = _previewSession is null && Document.Definitions.Count > 0;

        if (_previewSession is null)
            _preview.Configure(Definition, ResolveFramePreview, _previewedLocalCycle?.Key);
        else
            RefreshContextualPreview();
    }

    private void SyncPlayingFrame()
    {
        if (IsDisposed || Disposing)
            return;

        // A machine can move to another clip without changing the definition being edited.
        if (_previewSession is not null && (!ReferenceEquals(_listedDefinition, _preview.DisplayedAnimation) ||
            _listedSheetRevision != _previewSession.SheetRevision))
            PopulateFrameList(_preview.DisplayedAnimation);

        int index = _preview.CurrentFrameIndex;

        if (!PreviewIsPlaying)
            ShowPreviewFrameProperties();

        if (_preview.IsShowingSourceFrame || index < 0 || index >= _frames.Items.Count)
            return;

        var row = _frames.Items[index];

        if (row.Selected)
            return;

        bool syncing = _syncingPreviewSelection;
        _syncingPreviewSelection = true;

        try
        {
            row.Selected = true;
            row.EnsureVisible();
        }
        finally
        {
            _syncingPreviewSelection = syncing;
        }
    }

    private AnimationDefinition? FrameListDefinition => _previewSession is not null
        ? _preview.DisplayedAnimation
        : Document.Definitions.Count > 0 ? Definition : null;

    private void RefreshFrameList(bool refreshPreview = false)
    {
        RefreshAnimationSources();
        RefreshMachineEditor();

        // A machine can display another cycle with a different sheet of the same name.
        // Rebuild its resolver before asking it for thumbnails or inspector metadata.
        if (refreshPreview)
            RefreshPreview();

        PopulateFrameList(FrameListDefinition);

        if (refreshPreview && _previewSession is not null && !PreviewIsPlaying)
            ShowPreviewFrameProperties();
    }

    private void PopulateFrameList(AnimationDefinition? cycle)
    {
        bool sameCycle = ReferenceEquals(_listedDefinition, cycle);

        if (!sameCycle)
            ClearFrameDrag();

        _listedDefinition = cycle;
        _listedSheetRevision = _previewSession?.SheetRevision;
        UpdateFrameCommands();
        _frames.AllowDrop = CanEditListedFrames;
        bool syncing = _syncingPreviewSelection;
        _syncingPreviewSelection |= _previewSession is not null || _preview.IsPlaying;

        try
        {
            if (!sameCycle)
                _frames.SelectedIndices.Clear();

            RefreshFrameRows(cycle);

            // A retained row does not raise SelectedIndexChanged after an edit or replay.
            // Rebind the authored preview explicitly without interrupting machine playback.
            if (sameCycle && !_syncingPreviewSelection && CanEditListedFrames && _frames.SelectedIndices.Count == 1)
                ShowSelectedAnimationFrameSource();
        }
        finally
        {
            _syncingPreviewSelection = syncing;
        }
    }

    private void RefreshFrameRows(AnimationDefinition? cycle)
    {
        _frames.BeginUpdate();

        try
        {
            int count = cycle?.Frames.Count ?? 0;
            int thumbnails = 0;

            while (_frames.Items.Count > count)
                _frames.Items.RemoveAt(_frames.Items.Count - 1);

            for (int i = 0; i < count; i++)
            {
                var frame = cycle!.Frames[i];
                var item = i < _frames.Items.Count ? _frames.Items[i] : new ListViewItem(string.Empty);
                item.Tag = frame;
                var preview = _previewSession is null ? ResolveFramePreview(frame) : _preview.ResolveAnimationFrame(frame);
                int image = preview is { } artwork ? FrameThumbnail(thumbnails, artwork) : -1;

                if (image >= 0)
                    thumbnails++;

                if (item.ImageIndex != image)
                    item.ImageIndex = image;

                SetColumn(item, 1, (i + 1).ToString());
                SetColumn(item, 2, frame.Tilesheet);
                SetColumn(item, 3, frame.RegionName);
                SetColumn(item, 4, frame.XTile.ToString());
                SetColumn(item, 5, frame.YTile.ToString());
                SetColumn(item, 6, frame.DurationSeconds?.ToString(System.Globalization.CultureInfo.InvariantCulture) ??
                    $"{cycle.ThrottleTime.ToString(System.Globalization.CultureInfo.InvariantCulture)} (default)");

                if (item.ListView is null)
                    _frames.Items.Add(item);
            }

            while (_frameThumbnails.Count > thumbnails)
            {
                int last = _frameThumbnails.Count - 1;
                _animationFrameImages.Images.RemoveAt(last);
                _frameThumbnails.RemoveAt(last);
            }
        }
        finally
        {
            _frames.EndUpdate();
        }

        static void SetColumn(ListViewItem item, int index, string? value)
        {
            if (item.SubItems.Count == index)
                item.SubItems.Add(value);
            else if (item.SubItems[index].Text != value)
                item.SubItems[index].Text = value;
        }
    }

    private int FrameThumbnail(int index, FramePreview preview)
    {
        var input = (preview.Image, preview.SourceBounds);
        bool replace = index < _frameThumbnails.Count;

        if (replace && _frameThumbnails[index] == input)
            return index;

        int result = TilesheetSourceBrowser.AddFrameThumbnail(
            _animationFrameImages, preview.Image, preview.SourceBounds, replace ? index : -1);

        if (result < 0)
            return -1;

        if (replace)
            _frameThumbnails[index] = input;
        else
            _frameThumbnails.Add(input);

        return result;
    }

    private void RefreshSourceTree()
    {
        _sourceTree.BeginUpdate();

        try
        {
            _sourceTree.Nodes.Clear();
            ShowSourceRegion(null);

            foreach (var source in _sources.OrderBy(
                         source => source.Definition.Name,
                         StringComparer.OrdinalIgnoreCase))
            {
                var root = TilesheetSourceBrowser.CreateSourceNode(
                    source.Definition,
                    source.Resource,
                    source,
                    region => new RegionTag(source, region));

                _sourceTree.Nodes.Add(root);
                root.Expand();
            }
        }
        finally
        {
            NavigationSizing.RefreshImages(_sourceTree);
            _sourceTree.EndUpdate();
        }

        if (_sourceTree.Nodes.Count > 0 && _sourceTree.Nodes[0].Nodes.Count > 0)
            _sourceTree.SelectedNode = _sourceTree.Nodes[0].Nodes[0];
    }

    private void SourceTreeAfterSelect(
        object? sender,
        TreeViewEventArgs e)
    {
        if (!_syncingSourceTreeSelection)
            ClearAnimationFrameSelection();

        ShowSourceRegion(e.Node.Tag as RegionTag);
    }

    private FramePreview? ResolveFramePreview(AnimationFrameDefinition frame) =>
        ResolveFrameArtwork(FindSource(frame.Tilesheet), frame);

    internal static FramePreview? ResolveFrameArtwork(TilesheetSource? source, AnimationFrameDefinition frame)
    {
        if (source?.Image is null)
            return null;

        if (!source.TryResolve(
                frame,
                out var region,
                out var bounds))
        {
            return null;
        }

        return new FramePreview(
            source.Image,
            bounds)
        {
            Overlays = FrameOverlayGeometry.Create(
                region!,
                bounds,
                region!.Frames.FirstOrDefault(metadata => metadata is not null &&
                    metadata.XTile == frame.XTile && metadata.YTile == frame.YTile))
        };
    }

    private TilesheetSource? FindSource(string logicalName) =>
        _sources.FirstOrDefault(source =>
            string.Equals(
                source.Definition.Name,
                logicalName,
                StringComparison.Ordinal));

    private readonly record struct SheetReference(AnimationTilesheetSourceDefinition Source, string Name,
        AnimationTilesheetSourceKind Kind, string? Path, string? Archive, string? Entry, string Directory);

    private IEnumerable<SheetReference> SheetReferences() =>
        Definition.TilesheetSources.Select(source => new SheetReference(source, source.Tilesheet, source.Kind,
            source.GtsPath, source.AssetsFilePath, source.AssetEntryName, Document.BaseDirectory));

    private SheetReference[] _historySources = [];
    private AnimationFrameDefinition[] _historyFrames = [];
    private AnimationDefinition? _historyDefinition;

    private void DocumentChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing)
            return;

        var replacement = e as AnimationDocument.MachineReplacement;

        if (replacement is null)
            _definitionBar.RefreshMembers(sender, e);

        UpdateAnimationCommands();

        // Release the old edit target immediately, including direct model navigation and
        // history replay. A reusable sheet says nothing about ownership of its frames.
        if (!ReferenceEquals(_historyDefinition, Definition) ||
            _sourceProperties.SelectedObject is AnimationFramePropertyAdapter { IsCurrent: false })
        {
            _sourceProperties.SelectedObject = null;
            _preview.ClearSourceFrame();
            _sourceFrames.SelectedIndices.Clear();
        }

        if (ReferenceEquals(e, _memberSelection))
            return;

        _validationSnapshot = null;

        if (replacement is not null)
        {
            // An earlier Changed subscriber can undo or replace this edit before we
            // receive it. Let the posted tree refresh resolve the live machine in
            // that case instead of installing a retired evaluator.
            if (_previewSession is { } session && ReferenceEquals(session.Machine, replacement.Previous) &&
                (!Document.StateMachines.Contains(replacement.Current) || !session.TryUpdateAppliedMachine(replacement.Current)))
                _incompatiblePreview = session;

            _machineEditor?.AcceptReplacement(replacement);
        }

        if (!IsHandleCreated)
        {
            HandleCreated -= RefreshWhenHosted;
            HandleCreated += RefreshWhenHosted;
            return;
        }

        // A frame, source, selection or unknown change in the same batch takes precedence.
        _cycleRefreshPending |= replacement is null;

        if (_refreshPending)
            return;

        _refreshPending = true;

        BeginInvoke(() =>
        {
            bool refreshCycles = _cycleRefreshPending;
            bool resetMachine = _incompatiblePreview is not null && ReferenceEquals(_previewSession, _incompatiblePreview);
            _cycleRefreshPending = false;
            _incompatiblePreview = null;
            _refreshPending = false;

            if (!IsDisposed && !Disposing)
            {
                RefreshMachineTree();

                if (!refreshCycles)
                {
                    if (resetMachine)
                        RefreshContextualPreview();

                    DisplayValidation();
                    return;
                }

                if (!Document.IsDirty)
                {
                    _sourceDiagnostics.RemoveAll(message =>
                        message.StartsWith(
                            "INFO: Recovered legacy tilesheet source",
                            StringComparison.Ordinal));
                }

                if (!ReferenceEquals(_historyDefinition, Definition) || !_historySources.SequenceEqual(SheetReferences()))
                {
                    if (ReferenceEquals(_historyDefinition, Definition) && _historyFrames.SequenceEqual(Definition.Frames))
                    {
                        RefreshSourcesPreservingSelection();
                        return;
                    }

                    if (!ReferenceEquals(_historyDefinition, Definition))
                        EndPreviewSession();

                    _preview.ClearSourceFrame();
                    RefreshSelectedDefinition();
                    return;
                }

                var frames = Definition.Frames.ToArray();

                if (!_historyFrames.SequenceEqual(frames))
                    _preview.ClearSourceFrame();

                _historyFrames = frames;
                RefreshFrameList(refreshPreview: true);
                _properties.Refresh();

                if (_previewSession is null && Definition.Frames.Count == 0)
                {
                    _preview.Pause();
                }

                UpdateValidation();
            }
        });
    }

    private void RefreshWhenHosted(object? sender, EventArgs args)
    {
        HandleCreated -= RefreshWhenHosted;
        DocumentChanged(sender, args);
    }

    private void ShowError(Exception ex) =>
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GANI editor",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Document.Changed -= DocumentChanged;
            EndPreviewSession(restoreFrames: false);

            _sourceBrowser.ShowRegion(null);

            foreach (var source in _sources)
                source.Dispose();

            _sources.Clear();
            _frameThumbnails.Clear();
            _animationFrameImages.Dispose();
        }

        if (disposing && _ownsPackages)
            _packages.Dispose();

        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        UndoRedoMenu.TryShortcut(
            this,
            keyData,
            Document.History,
            CommitEdits) || base.ProcessCmdKey(ref msg, keyData);
}
