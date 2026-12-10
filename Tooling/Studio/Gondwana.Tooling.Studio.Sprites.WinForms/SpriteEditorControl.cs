using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

/// <summary>The shared standalone and Studio GSPR authoring surface.</summary>
public sealed partial class SpriteEditorControl : UserControl, IEditorStatusSource
{
    string IEditorStatusSource.StatusContext => $"Template {Document.Definition.Key}";

    internal AssetPackageCatalog SourcePackages => _packages;

    /// <summary>Gets the pane titles accepted by the pane visibility methods.</summary>
    public static IReadOnlyList<string> PaneNames { get; } = Array.AsReadOnly(
        new[]
        {
            "Template preview", "Tilesheets", "Animations", "Properties", "Validation"
        });

    /// <summary>Gets the mutable authoring document displayed by this editor.</summary>
    public SpriteDocument Document { get; }

    private readonly AssetPackageCatalog _packages;
    private readonly bool _ownsPackages;
    private readonly EditorDockWorkspace _workspace = new("gspr");
    private readonly TilesheetSourceBrowser _sourceBrowser = new();
    private readonly TreeView _sourceTree;
    private readonly ListView _sourceFrames;

    private readonly PropertyGrid _properties = new()
    { Dock = DockStyle.Fill, PropertySort = PropertySort.Categorized };

    private readonly ValidationTextBox _validation = new();

    private readonly SpritePreviewControl _preview = new();
    private readonly List<SpriteTilesheetSource> _sources = [];
    private readonly List<AnimationDefinition> _animationDefinitions = [];
    private readonly AnimationSourceBrowser<AnimationDefinition> _animationBrowser;
    private readonly Dictionary<string, AuthoringResource> _animationResources = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<SpriteTilesheetSource>> _animationTilesheets =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _sourceWarnings = [];
    private readonly Dictionary<object, List<string>> _sourceLoadWarnings = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _animationFrameWarnings = [];

    /// <summary>Whether all declared authoring sources loaded without warnings or errors.</summary>
    public bool SourcesLoadedSuccessfully => _sourceLoadWarnings.Count == 0 && _sourceWarnings.Count == 0 &&
                                             _animationFrameWarnings.Count == 0;

    private readonly HashSet<string> _loadedTilesheetPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadedAnimationPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the selected reusable template.</summary>
    public SpriteDefinition SelectedTemplate => Document.SelectedDefinition;

    /// <summary>Creates an editor with its own asset-package cache.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public SpriteEditorControl(SpriteDocument document) : this(document, null) { }

    /// <summary>Creates an editor and loads its declared sources for previews.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <param name="packages">A borrowed package cache, or null to create a cache owned by the control.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public SpriteEditorControl(SpriteDocument document, AssetPackageCatalog? packages)
    {
        _packages = packages ?? PackedResourcePicker.CreateCatalog(this);
        _ownsPackages = packages is null;
        Document = document;
        _animationBrowser = new AnimationSourceBrowser<AnimationDefinition>(
            definition => definition, definition => _animationResources[definition.Key], ResolveAnimationBrowserFrame);
        var shortcuts = UndoRedoMenu.Route(this, () => Document.History, CommitEdits);
        Disposed += (_, _) => shortcuts.Dispose();
        _sourceTree = _sourceBrowser.SourceTree;
        _sourceFrames = _sourceBrowser.Frames;
        ConfigureSourceBrowser();
        Dock = DockStyle.Fill;
        Controls.Add(_workspace);
        var preview = _workspace.AddPane("sprite-preview", "Template preview", _preview);
        var frames = _workspace.AddPane("gts-sources", "Tilesheets", _sourceBrowser, BuildSourceToolbar());
        var animations = _workspace.AddPane("gani-animations", "Animations", _animationBrowser, BuildAnimationToolbar());
        var properties = _workspace.AddPane("properties", "Properties", _properties);
        var validation = _workspace.AddPane("validation", "Validation", _validation);
        _workspace.Place(preview, () => preview.Show(_workspace.DockPanel, DockState.Document));
        _workspace.Place(properties, () => properties.Show(preview.Pane, DockAlignment.Right, 0.3));
        _workspace.Place(frames, () => frames.Show(preview.Pane, DockAlignment.Bottom, 0.4));
        _workspace.Place(animations, () => animations.Show(frames.Pane, DockAlignment.Right, 0.5));
        _workspace.Place(validation, () => validation.Show(properties.Pane, DockAlignment.Bottom, 0.4));
        _workspace.InitializeLayout();
        _preview.EnableAuthoringOverlays();
        _preview.Toolbar.Items.Add(CreateTemplateDragHandle());
        _properties.PropertyValueChanged += (_, _) => RefreshSelection();

        WireResourceDragDrop();
        Document.Changed += DocumentChanged;
        LoadSources();
        RememberDisplayedSources();
        RefreshSelection();

        var definitionBar = new DefinitionSelectionBar<SpriteDefinition>(
            () => Document.Definitions,
            () => Document.SelectedDefinition,
            definition => definition.Key,
            Document.SelectDefinition,
            () => Document.AddDefinition(),
            () => Document.DuplicateDefinition(),
            () => Document.RemoveDefinition(Document.SelectedDefinition),
            Document.RenameDefinition,
            RefreshSelectedDefinition,
            "gspr",
            (path, select) => Document.ImportDefinitions(path, select));

        definitionBar.UseModalRenameAfterSelector();
        Controls.Add(definitionBar);
        Document.Changed += definitionBar.RefreshMembers;
        definitionBar.Disposed += (_, _) => Document.Changed -= definitionBar.RefreshMembers;
        ToolingAppearance.Apply(this);
    }

    /// <summary>Clears the package cache, releases loaded previews, and reloads the document's declared sources.</summary>
    /// <remarks>Also clears a cache supplied by the host. Does not save or change the authoring document.</remarks>
    public void ReloadSources()
    {
        _packages.Clear();
        RefreshSelectedDefinition();
    }

    /// <summary>Selects an owned definition and refreshes its source previews and controls without reloading or saving the document.</summary>
    public void SelectDefinition(SpriteDefinition definition)
    {
        if (ReferenceEquals(Document.SelectedDefinition, definition) && ReferenceEquals(_historyDefinition, definition))
            return;

        if (!ReferenceEquals(Document.SelectedDefinition, definition))
            Document.SelectDefinition(definition);

        RefreshSelectedDefinition();
    }

    private void RefreshSelectedDefinition()
    {
        _preview.SetSelection(null, null, null);
        ClearTilesheetBrowser();
        _animationBrowser.RefreshSources([]);

        foreach (var source in _sources)
            source.Dispose();

        ClearAnimationTilesheets();
        _sources.Clear();
        _animationDefinitions.Clear();
        _animationResources.Clear();
        _sourceWarnings.Clear();
        _sourceLoadWarnings.Clear();
        _animationFrameWarnings.Clear();
        _loadedTilesheetPaths.Clear();
        _loadedAnimationPaths.Clear();
        LoadSources();
        RefreshSelection();
        RememberDisplayedSources();
    }

    private void LoadSources()
    {
        foreach (var source in Document.Definition.AnimationSources)
        {
            if (source.Kind == SpriteAnimationSourceKind.LooseDefinitionFile && source.GaniPath is { } path)
                TryLoad(() => LoadAnimation(Document.ResolveReferencePath(path), source.AnimationKey), source);
            else if (source.Kind == SpriteAnimationSourceKind.PackedDefinitionFile &&
                     source.AssetsFilePath is { } archivePath && source.AssetEntryName is { } entry)
                TryLoad(
                    () =>
                    {
                        var resource = new AuthoringResource(
                            Document.ResolveReferencePath(archivePath),
                            AssetTypes.AnimationDefinition,
                            entry);

                        AddAnimationDefinition(
                            new AuthoringResourceResolver(_packages).LoadAnimation(resource, source.AnimationKey),
                            resource);
                    },
                    source);
        }

        foreach (var source in Document.Definition.TilesheetSources)
        {
            if (source.Kind == SpriteTilesheetSourceKind.LooseDefinitionFile && source.GtsPath is { } path)
                TryLoad(() => LoadTilesheet(Document.ResolveReferencePath(path), source.Tilesheet), source);
            else if (source.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile &&
                     source.AssetsFilePath is { } archivePath && source.AssetEntryName is { } entry)
                TryLoad(
                    () => AddTilesheetDefinition(
                        SpriteTilesheetSource.LoadPacked(
                            Document.ResolveReferencePath(archivePath),
                            entry,
                            source.Tilesheet,
                            _packages)),
                    source);
        }
    }

    private void ClearAnimationTilesheets()
    {
        foreach (var source in _animationTilesheets.Values.SelectMany(sources => sources))
            source.Dispose();

        _animationTilesheets.Clear();
    }

    /// <summary>Validates and adds one packed tilesheet member and its frame thumbnails.</summary>
    public void AddPackedTilesheetSource(PackedResourceSelection selection)
    {
        selection.Validate(_packages, AssetTypes.TilesheetDefinition);
        var resource = selection.Resource;

        using var prepared = SpriteTilesheetSource.LoadPacked(
            resource.Path, resource.EntryName!, selection.Member!, _packages);
        Document.AddPackedTilesheetSource(selection.Member!, resource.Path, resource.EntryName!);
        RefreshSelectedDefinition();
    }

    /// <summary>Validates and adds one packed animation member using its own dependencies for previews.</summary>
    public void AddPackedAnimationSource(PackedResourceSelection selection)
    {
        selection.Validate(_packages, AssetTypes.AnimationDefinition);
        var resource = selection.Resource;
        new AuthoringResourceResolver(_packages).LoadAnimation(resource, selection.Member);
        Document.AddPackedAnimationSource(selection.Member!, resource.Path, resource.EntryName!);
        RefreshSelectedDefinition();
    }

    private void TryLoad(Action action, object? source = null)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (IsDropException(ex))
        {
            if (source is null)
                _sourceWarnings.Add(ex.Message);
            else
            {
                if (!_sourceLoadWarnings.TryGetValue(source, out var warnings))
                    _sourceLoadWarnings.Add(source, warnings = []);

                warnings.Add(ex.Message);
            }
        }
    }

    /// <summary>Loads the members of loose animation files for authoring and records their source paths in the document.</summary>
    /// <param name="paths">Definition files to load; relative paths use the process's current directory.</param>
    /// <remarks>Earlier additions remain if a later file fails to load.</remarks>
    public void AddAnimationSources(IEnumerable<string> paths)
    {
        using var transaction = Document.History.BeginTransaction("Add sources");

        try
        {
            foreach (var path in paths)
                foreach (var member in AnimationDefinitionSerializer.Instance.LoadAll(path))
                    Document.SetLooseAnimationSource(member.Key, path);
        }
        finally
        {
            transaction.Commit();
            RefreshSelectedDefinition();
        }
    }

    private void LoadAnimation(string path, string key)
    {
        var fullPath = Path.GetFullPath(path);
        var memberPath = fullPath + " :: " + key;

        if (_loadedAnimationPaths.Contains(memberPath))
            return;

        var definition = AnimationDefinitionSerializer.Instance.Load(path, key);
        _loadedAnimationPaths.Add(memberPath);
        AddAnimationDefinition(definition, new AuthoringResource(fullPath, AssetTypes.AnimationDefinition));
    }

    private void AddAnimationDefinition(AnimationDefinition definition, AuthoringResource resource)
    {
        if (_animationDefinitions.Any(existing => string.Equals(
                existing.Key,
                definition.Key,
                StringComparison.OrdinalIgnoreCase)))
        {
            _sourceWarnings.Add($"Duplicate GANI source for '{definition.Key}'.");
            return;
        }

        _animationDefinitions.Add(definition);
        _animationResources[definition.Key] = resource;
        var sheets = new List<SpriteTilesheetSource>();
        _animationTilesheets[definition.Key] = sheets;

        foreach (var reference in definition.TilesheetSources)
            TryLoad(
                () => sheets.Add(
                    SpriteTilesheetSource.LoadResource(
                        AuthoringResourceResolver.TilesheetSource(reference, resource.BaseDirectory),
                        reference.Tilesheet,
                        _packages)),
                definition);
    }

    /// <summary>Loads the members of loose tilesheet files for authoring and records their source paths in the document.</summary>
    /// <param name="paths">Definition files to load; relative paths use the process's current directory.</param>
    /// <remarks>Earlier additions remain if a later file fails to load.</remarks>
    public void AddTilesheetSources(IEnumerable<string> paths)
    {
        using var transaction = Document.History.BeginTransaction("Add sources");

        try
        {
            foreach (var path in paths)
                foreach (var member in TilesheetDefinitionSerializer.Instance.LoadAll(path))
                    Document.SetLooseTilesheetSource(member.Name, path);
        }
        finally
        {
            transaction.Commit();
            RefreshSelectedDefinition();
        }
    }

    private SpriteTilesheetSource LoadTilesheet(string path, string? identity = null)
    {
        var fullPath = Path.GetFullPath(path);
        var memberPath = fullPath + " :: " + identity;

        if (_loadedTilesheetPaths.Contains(memberPath))
            return _sources.First(source =>
                source.FilePath.Equals(fullPath, StringComparison.OrdinalIgnoreCase) &&
                source.Definition.Name == identity);

        var source = SpriteTilesheetSource.LoadMember(path, identity, _packages);
        _loadedTilesheetPaths.Add(memberPath);
        AddTilesheetDefinition(source);
        return source;
    }

    private void AddTilesheetDefinition(SpriteTilesheetSource source)
    {
        _sources.Add(source);
        AddTilesheetNode(source);
    }

    private void RefreshSelection()
    {
        ObservePreviewAssignments();
        _animationBrowser.RefreshSources(_animationDefinitions);
        var entry = SelectedTemplate;
        var matches = _sources.Where(source => source.Definition.Name == entry.Frame?.Tilesheet).ToList();
        var initialSource = matches.Count == 1 ? matches[0] : null;
        SpriteFrameDefinition? previewFrame = entry.Frame;

        if (PreviewUsesAnimation(entry) && entry.AnimationKey is { } animationKey)
        {
            var animation = _animationDefinitions.FirstOrDefault(item => string.Equals(
                item.Key,
                animationKey,
                StringComparison.OrdinalIgnoreCase));

            if (animation?.Frames.FirstOrDefault() is { } frame)
            {
                previewFrame = new()
                {
                    Tilesheet = frame.Tilesheet,
                    RegionName = frame.RegionName,
                    XTile = frame.XTile,
                    YTile = frame.YTile
                };

                matches = animation.TilesheetSources.Any(source => source.Tilesheet == frame.Tilesheet)
                    ? _animationTilesheets[animationKey].Where(source => source.Definition.Name == frame.Tilesheet)
                        .ToList()
                    : _sources.Where(source => source.Definition.Name == frame.Tilesheet).ToList();
            }
        }

        var displayedSource = matches.Count == 1 ? matches[0] : null;
        var initial = SpritePreviewControl.FrameDefaults(entry.Frame, initialSource);
        var displayed = SpritePreviewControl.FrameDefaults(previewFrame, displayedSource);
        bool sameDefinition = _properties.SelectedObject is SpriteProperties current && current.IsFor(entry);
        var properties = sameDefinition
            ? (SpriteProperties)_properties.SelectedObject!
            : new SpriteProperties(entry, Document, () => _animationDefinitions.Select(animation => animation.Key));

        properties.Visuals = this;
        properties.SetFrameInsets(initial.Adjustment, displayed.Size.IsEmpty ? null : displayed.Adjustment);

        if (sameDefinition)
            _properties.Refresh();
        else
            _properties.SelectedObject = properties;

        _preview.SetSelection(
            entry,
            displayedSource,
            null,
            previewFrame,
            initialSource);

        UpdateValidation();
    }

    private bool _historyRefreshPending;
    private object[] _historySources = [];
    private SpriteDefinition? _historyDefinition;

    private object[] CurrentSources() => Document.Definition.TilesheetSources.Cast<object>()
        .Concat(Document.Definition.AnimationSources).ToArray();

    private void RememberDisplayedSources()
    {
        _historyDefinition = Document.Definition;
        _historySources = CurrentSources();
    }

    private void DocumentChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing)
            return;

        ObservePreviewAssignments();

        if (_historyRefreshPending)
            return;

        if (!IsHandleCreated)
        {
            if (!Document.History.InTransaction)
                RefreshDocumentState();

            return;
        }

        _historyRefreshPending = true;

        BeginInvoke(() =>
        {
            _historyRefreshPending = false;

            if (IsDisposed)
                return;

            RefreshDocumentState();
        });
    }

    private void RefreshDocumentState()
    {
        if (!ReferenceEquals(_historyDefinition, Document.Definition) || !_historySources.SequenceEqual(CurrentSources()))
            RefreshSelectedDefinition();
        else
            RefreshSelection();
    }

    /// <summary>Moves focus out of the property editor and validates pending control input without saving the document.</summary>
    /// <returns><see langword="true"/> if control validation succeeds and the property editor releases focus; otherwise, <see langword="false"/>.</returns>
    public bool CommitEdits()
    {
        _validation.Focus();
        return !_properties.ContainsFocus && ValidateChildren();
    }

    /// <summary>Validates the document and refreshes the diagnostics pane.</summary>
    /// <returns>The document's structural validation errors. Source and preview warnings shown in the pane are not included.</returns>
    public IReadOnlyList<string> UpdateValidation()
    {
        ValidateAnimationFrames();

        var errors = Document.Validate();
        var lines = errors.Select(error => "ERROR: " + error).ToList();

        if (errors.Count == 0)
            lines.Add("VALID: GSPR structural validation passed.");

        if (_resourceDropError is { } error)
            lines.Add("WARNING: Resource drop rejected. " + error);

        lines.AddRange(
            _sourceWarnings.Concat(_sourceLoadWarnings.Values.SelectMany(warnings => warnings))
                .Concat(_animationFrameWarnings)
                .Select(warning => "WARNING: " + warning));

        var loadedPaths = _sources.Select(source => source.FilePath);

        foreach (var path in loadedPaths.Distinct(StringComparer.OrdinalIgnoreCase))
            if (!File.Exists(path))
                lines.Add($"WARNING: Loaded authoring source no longer exists: {path}");

        lines.AddRange(
            _sources.Concat(_animationTilesheets.Values.SelectMany(sources => sources))
                .Where(source => source.PreviewWarning is not null)
                .Select(source => $"WARNING: GTS '{source.Definition.Name}': {source.PreviewWarning}"));

        if (SelectedTemplate is { } entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.AnimationKey) &&
                !_animationDefinitions.Any(animation => string.Equals(
                    animation.Key,
                    entry.AnimationKey,
                    StringComparison.OrdinalIgnoreCase)))
                lines.Add(
                    $"WARNING: Sprite '{entry.Key}': GANI animation '{entry.AnimationKey}' has no loaded authoring source.");

            if (entry.Frame is null)
                lines.Add($"WARNING: Sprite '{entry.Key}': Frame is unassigned.");
            else
            {
                var sources = _sources.Where(source => source.Definition.Name == entry.Frame.Tilesheet).ToList();

                if (sources.Count != 1 || !sources[0].TryResolve(entry.Frame, out _, out _))
                    lines.Add($"WARNING: Sprite '{entry.Key}': GTS frame missing or ambiguous.");
            }
        }

        lines.Add("INFO: Runtime references are logical; source metadata is authoring-only.");
        _validation.SetMessages(lines);
        return errors;
    }

    /// <summary>Shows and activates the named pane.</summary>
    /// <param name="name">Case-insensitive pane title from <see cref="PaneNames"/>.</param>
    /// <returns>True if the pane exists and has not been disposed; otherwise false.</returns>
    public bool ShowPane(string name) => _workspace.ShowPane(name);

    /// <summary>Checks whether the named pane is currently visible.</summary>
    /// <param name="name">Case-insensitive pane title from <see cref="PaneNames"/>.</param>
    /// <returns>True if the pane exists, is not disposed, and is not hidden.</returns>
    public bool IsPaneVisible(string name) => _workspace.IsPaneVisible(name);

    /// <summary>
    /// Shows every editor pane.
    /// </summary>
    public void ShowAllPanes() => _workspace.ShowAllPanes();

    /// <summary>
    /// Restores the default editor pane layout.
    /// </summary>
    public void ResetLayout() => _workspace.ResetLayout();

    /// <summary>Releases previews, unsubscribes document events, and disposes the package cache if this control created it.</summary>
    /// <param name="disposing">True to release managed resources as well as the base control.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _resourceHover = null;
            Document.Changed -= DocumentChanged;
            ClearPreviewAssignments();
            _preview.SetSelection(null, null, null);
            ClearTilesheetBrowser();
            _animationBrowser.RefreshSources([]);

            foreach (var source in _sources)
                source.Dispose();
        }

        if (disposing)
            ClearAnimationTilesheets();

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
