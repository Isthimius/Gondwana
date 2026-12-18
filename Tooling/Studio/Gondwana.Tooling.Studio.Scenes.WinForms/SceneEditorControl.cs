using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Shared standalone and Studio editor for the logical definitions in a GSCN document.</summary>
public sealed partial class SceneEditorControl : UserControl, IEditorStatusSource, IDefinitionEditor<SceneDefinition>, ISourceNavigationEditor
{
    string IEditorStatusSource.StatusContext =>
        $"{Definition.Layers.Count} layer(s)  |  " +
        (_selectedLayer is { } layer
            ? $"{layer.ID}: {layer.Columns} × {layer.Rows}  |  X: {_tileX.Value}  Y: {_tileY.Value}  |  "
            : "No layer  |  ") +
        $"Zoom: {(_preview.IsFit ? "Fit" : $"{_preview.Zoom:P0}")}";

    internal AssetPackageCatalog SourcePackages => _packages;
    AssetPackageCatalog IDefinitionEditor<SceneDefinition>.Packages => SourcePackages;

    void IDefinitionEditor<SceneDefinition>.Save(string destination, bool allowInvalid, DocumentSourceVersion? expectedDestination) =>
        Document.Save(destination, allowInvalid, expectedDestination);

    bool IDefinitionEditor<SceneDefinition>.ReloadPreviews()
    {
        ReloadSources(clearPackages: false);
        return SourcesLoadedSuccessfully;
    }

    /// <summary>Validates and adds one packed GTS member with its exact entry identity and preview.</summary>
    public void AddPackedTilesheetSource(PackedResourceSelection selection)
    {
        _preview.CancelGesture();
        selection.Validate(_packages, AssetTypes.TilesheetDefinition);
        var resource = selection.Resource;

        var source = SceneTilesheetSource.LoadPacked(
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

        _tilesheetSources.Add(source);
        RefreshSourceTree();
        RefreshPreview();
        UpdateValidation();
        SelectTilesheetRoot(source);
    }

    /// <summary>Validates and adds one packed GANI member and its representative frames.</summary>
    public void AddPackedAnimationSource(PackedResourceSelection selection)
    {
        _preview.CancelGesture();
        selection.Validate(_packages, AssetTypes.AnimationDefinition);
        var resource = selection.Resource;

        var source = SceneAnimationSource.LoadPacked(
            resource.Path,
            resource.EntryName!,
            selection.Member!,
            _packages);

        try
        {
            Document.AddPackedAnimationSource(selection.Member!, resource.Path, resource.EntryName!);
        }
        catch
        {
            source.Dispose();
            throw;
        }

        _animationSources.Add(source);
        RefreshAnimationList();
        RefreshPreview();
        UpdateValidation();
        SelectAnimation(source);
    }

    private enum PaintSourceKind { Frame, Animation }

    private PaintSourceKind? _paintSourceKind;
    private bool _restoringSourceSelection;

    private readonly ToolStripLabel _paintSourceLabel = new()
    {
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(6, 0, 6, 0),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private readonly Dictionary<SceneEditorTool, ToolStripButton> _toolButtons = [];
    internal SceneEditorTool ActiveTool { get; private set; } = SceneEditorTool.Select;

    /// <summary>Gets the pane titles accepted by the pane visibility methods.</summary>
    public static IReadOnlyList<string> PaneNames { get; } =
        Array.AsReadOnly(
        [
            "Scene structure",
            "Scene preview",
            "Tilesheets",
            "Animations",
            "Sprites",
            "Selection preview",
            "Paint source preview",
            "Scene properties",
            "Scene Layer properties",
            "Tile properties",
            "Validation"
        ]);

    private readonly TreeView _structure = new()
    {
        Dock = DockStyle.Fill,
        HideSelection = false,
        ShowNodeToolTips = true,
        CheckBoxes = true
    };

    private readonly PropertyGrid _sceneProperties = CreatePropertyGrid();
    private readonly PropertyGrid _layerProperties = CreatePropertyGrid();
    private readonly PropertyGrid _selectionProperties = CreatePropertyGrid();

    private readonly ScenePreviewControl _preview = new();

    private readonly TreeView _sourceTree;
    private readonly ListView _sourceFrames;

    private readonly AnimationSourceBrowser<SceneAnimationSource> _animationBrowser;
    private TreeView AnimationTree => _animationBrowser.SourceTree;

    private static PropertyGrid CreatePropertyGrid() => new()
    {
        Dock = DockStyle.Fill,
        ToolbarVisible = false,
        HelpVisible = true,
        PropertySort = PropertySort.Categorized
    };

    private readonly DefinitionSelectionBar<SceneDefinition> _definitionBar;
    private readonly ValidationTextBox _validation = new();

    private readonly NumericUpDown _tileX = new() { Minimum = 0, Width = 64 };
    private readonly NumericUpDown _tileY = new() { Minimum = 0, Width = 64 };
    private readonly List<SceneTilesheetSource> _tilesheetSources = [];
    private readonly List<SceneAnimationSource> _animationSources = [];
    private readonly List<string> _sourceDiagnostics = [];
    private readonly Dictionary<object, string> _declaredSourceDiagnostics = new(ReferenceEqualityComparer.Instance);

    private bool HasCurrentSourceBinding =>
        ReferenceEquals(_displayedDefinition, Definition) && _displayedSources == Document.PreviewRevision;

    /// <summary>Whether the most recent declared-source load completed without diagnostics.</summary>
    public bool SourcesLoadedSuccessfully =>
        HasCurrentSourceBinding &&
        _declaredSourceDiagnostics.Count == 0 && _sourceDiagnostics.Count == 0 &&
        !_tilesheetSources.Any(sheet => sheet.ImageLoadFailed) &&
        !_animationSources.Any(animation => animation.Tilesheets.Any(sheet => sheet.ImageLoadFailed)) &&
        !_spriteArtwork.ImageLoadFailed && !_spriteSourcePreviewSheets.Values.Any(sheet => sheet.ImageLoadFailed);

    private readonly Dictionary<string, DockContent> _panes =
        new(StringComparer.OrdinalIgnoreCase);

    private EditorDockWorkspace _workspace = null!;

    private SceneLayerDefinition? _selectedLayer;
    private readonly Dictionary<SceneLayerDefinition, bool> _previewLayerVisibility = [];
    private bool _syncingStructureChecks;
    private bool _syncingTileCoordinates;
    private bool _refreshPending;

    /// <summary>Gets the mutable authoring document displayed by this editor.</summary>
    public SceneDocument Document { get; }

    /// <summary>Gets or restores preview magnification; null selects Fit. This is view state, not a document edit.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float? PreviewZoom
    {
        get => _preview.IsFit ? null : _preview.Zoom;
        set
        {
            if (value is { } zoom)
                _preview.SetZoom(zoom);
            else
                _preview.Fit();
        }
    }

    private readonly AssetPackageCatalog _packages;
    private readonly bool _ownsPackages;

    /// <summary>Gets the mutable definition currently selected in the document.</summary>
    public SceneDefinition Definition => Document.Definition;

    /// <summary>Gets or sets the optional synchronous save callback used before launching the separate Scene Viewer; true indicates a successful save.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool>? SaveRequested { get; set; }

    /// <summary>Gets or sets the asynchronous save callback used before launching the separate Scene Viewer; takes precedence over the synchronous callback and must return true on success.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Task<bool>>? SaveRequestedAsync { get; set; }

    /// <summary>Creates an editor with its own asset-package cache.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public SceneEditorControl(SceneDocument document) : this(document, null) { }

    /// <summary>Creates an editor and loads its declared sources for previews.</summary>
    /// <param name="document">The mutable document to edit.</param>
    /// <param name="packages">A borrowed package cache, or null to create a cache owned by the control.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public SceneEditorControl(SceneDocument document, AssetPackageCatalog? packages)
    {
        _packages = packages ?? PackedResourcePicker.CreateCatalog(this);
        _ownsPackages = packages is null;
        Document = document ?? throw new ArgumentNullException(nameof(document));

        var shortcuts = UndoRedoMenu.Route(
            this,
            () => Document.History,
            CommitEdits);

        Disposed += (_, _) => shortcuts.Dispose();
        Size = new Size(1400, 900);
        Dock = DockStyle.Fill;

        _sourceTree = _sourceBrowser.SourceTree;
        _sourceFrames = _sourceBrowser.Frames;
        ConfigureSourceBrowser();
        _animationBrowser = new AnimationSourceBrowser<SceneAnimationSource>(
            source => source.Definition, source => source.Resource, ResolveAnimationBrowserFrame);

        AnimationTree.Enter += (_, _) =>
        {
            if (_restoringSourceSelection)
                return;

            _paintSourceKind = PaintSourceKind.Animation;
            UpdatePaintSourceLabel();
        };

        AnimationTree.AfterSelect += (_, _) =>
        {
            if (_restoringSourceSelection)
                return;

            _paintSourceKind = PaintSourceKind.Animation;
            UpdatePaintSourceLabel();
        };

        int layerIconPixels = ToolbarSizing.Pixels(16, _structure.DeviceDpi);

        if (ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Layers, layerIconPixels) is { } layerIcon)
        {
            var layerImages = new ImageList
            {
                ColorDepth = ColorDepth.Depth32Bit,
                ImageSize = new Size(layerIconPixels, layerIconPixels)
            };

            layerImages.Images.Add(layerIcon);
            var spriteIcon = ToolingIconResources.TryCreateBitmap(IconProvider.Icons8, ToolingIconResources.SpriteFileName, layerIconPixels);

            if (spriteIcon is not null)
                layerImages.Images.Add("sprite", spriteIcon);

            _structure.ImageList = layerImages;
            _structure.Disposed += (_, _) =>
            {
                layerImages.Dispose();
                layerIcon.Dispose();
                spriteIcon?.Dispose();
            };
        }

        _structure.AfterSelect += (_, _) => StructureSelectionChanged();
        _structure.AfterCheck += StructureLayerCheckChanged;
        WireSpriteStructure();

        SourceNavigationNode.Attach(AnimationTree, address => OpenSourceRequested?.Invoke(address));
        AnimationTree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _animationBrowser.SelectedSource is not null)
            {
                AssignSelectedAnimation();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        WireResourceDragDrop();
        WireSpritePlacement();
        WireSpriteClickPlacement();
        _preview.NavigationKey += NavigateSelection;
        _layerProperties.Enter += (_, _) => _preview.CancelGesture();
        _sceneProperties.Enter += (_, _) => _preview.CancelGesture();
        _selectionProperties.Enter += (_, _) => _preview.CancelGesture();
        _preview.GestureStarting += BeginPreviewGesture;
        _preview.TileSelected += PreviewCellClicked;
        _preview.GestureEnded += EndPreviewGesture;
        Document.EditingContextChanging += EditingContextChanging;

        _sceneProperties.PropertyValueChanged += DefinitionPropertyChanged;
        _layerProperties.PropertyValueChanged += DefinitionPropertyChanged;

        _tileX.ValueChanged += (_, _) => TileCoordinateChanged();
        _tileY.ValueChanged += (_, _) => TileCoordinateChanged();

        BuildLayout();
        AttachPlacementResetMenu(_selectionProperties);
        LoadDeclaredSources();
        RecoverLegacyLooseSources();
        Document.Changed += DocumentChanged;

        _definitionBar = new DefinitionSelectionBar<SceneDefinition>(
            () => Document.Definitions,
            () => Document.SelectedDefinition,
            definition => definition.ID,
            Document.SelectDefinition,
            () => Document.AddDefinition(),
            () => Document.DuplicateDefinition(),
            () => Document.RemoveDefinition(Document.SelectedDefinition),
            Document.RenameDefinition,
            RefreshSelectedDefinition,
            "gscn",
            (path, select) => Document.ImportDefinitions(path, select));

        _definitionBar.UseModalRenameAfterSelector();
        Controls.Add(_definitionBar);
        void RefreshMembers(object? sender, EventArgs args)
        {
            if (args is not SceneChanges { RefreshMembers: false })
                _definitionBar.RefreshMembers(sender, args);
        }

        Document.Changed += RefreshMembers;
        _definitionBar.Disposed += (_, _) => Document.Changed -= RefreshMembers;
        NavigationSizing.Attach(_structure);
        ToolingAppearance.Apply(this);
        RefreshView();
        _displayedDefinition = Definition;
        _displayedSources = Document.PreviewRevision;
    }

    /// <summary>Loads the members of loose tilesheet files for authoring and records their source paths in the document.</summary>
    /// <param name="paths">Definition files to load; relative paths use the process's current directory.</param>
    /// <remarks>All source-reference changes form one transaction; a load failure cancels the group.</remarks>
    public void AddTilesheetSources(IEnumerable<string> paths)
    {
        _preview.CancelGesture();
        ArgumentNullException.ThrowIfNull(paths);
        using var transaction = Document.History.BeginTransaction("Add tilesheet sources");
        // Source previews are derived state; rebuild them if loading or cancellation changes the group.
        _displayedSources = null;

        SceneTilesheetSource? last = null;

        foreach (var path in paths)
            foreach (var source in SceneTilesheetSource.LoadAll(path, _packages))
            {
                var existing = FindTilesheet(source.Definition.Name);

                if (existing is not null)
                {
                    DetachSceneArtwork();
                    _sourceBrowser.ShowRegion(null);
                    _tilesheetSources.Remove(existing);
                    existing.Dispose();
                }

                Document.SetLooseTilesheetSource(
                    source.Definition.Name,
                    source.FilePath);

                _tilesheetSources.Add(source);
                last = source;
            }

        RefreshSourceTree();
        RefreshPreview();
        UpdateValidation();

        if (last is not null)
            SelectTilesheetRoot(last);

        transaction.Commit();
    }

    /// <summary>Loads the members of loose animation files for authoring and records their source paths in the document.</summary>
    /// <param name="paths">Definition files to load; relative paths use the process's current directory.</param>
    /// <remarks>All source-reference changes form one transaction; a load failure cancels the group.</remarks>
    public void AddAnimationSources(IEnumerable<string> paths)
    {
        _preview.CancelGesture();
        ArgumentNullException.ThrowIfNull(paths);
        using var transaction = Document.History.BeginTransaction("Add animation sources");
        // Source previews are derived state; rebuild them if loading or cancellation changes the group.
        _displayedSources = null;

        SceneAnimationSource? last = null;

        foreach (var path in paths)
            foreach (var source in SceneAnimationSource.LoadAll(path, _packages))
            {
                var existing = FindAnimation(source.Definition.Key);

                if (existing is not null)
                {
                    DetachSceneArtwork();
                    _animationSources.Remove(existing);
                    existing.Dispose();
                }

                Document.SetLooseAnimationSource(
                    source.Definition.Key,
                    source.FilePath);

                _animationSources.Add(source);
                last = source;
            }

        RefreshAnimationList();
        RefreshPreview();
        UpdateValidation();

        if (last is not null)
            SelectAnimation(last);

        transaction.Commit();
    }

    /// <summary>Validates the document and refreshes the diagnostics pane.</summary>
    /// <returns>The document's structural validation errors. Source and preview warnings shown in the pane are not included.</returns>
    public IReadOnlyList<string> UpdateValidation()
    {
        var errors = Document.Validate();
        var lines = new List<string>();

        if (errors.Count == 0)
            lines.Add("VALID: GSCN structural validation passed.");
        else
            lines.AddRange(errors.Select(error => "ERROR: " + error));

        if (_resourceDropError is not null)
            lines.Add("WARNING: Resource drop rejected. " + _resourceDropError);

        var collisions = new SceneCollisionRules(Document, key => ContentTemplate(key).Template?.CollisionProfileName);
        lines.AddRange(collisions.PlacementErrors().Select(error => "ERROR: " + error));
        lines.AddRange(_placementDiagnostics.Values.SelectMany(messages => messages));
        lines.AddRange(_spriteSourceDiagnostics);
        lines.AddRange(_sourceDiagnostics);
        lines.AddRange(_declaredSourceDiagnostics.Values);

        foreach (var layer in Definition.Layers)
        {
            foreach (var tile in layer.Tiles)
            {
                if (tile.Frame is { } frame)
                {
                    var animation = tile.AnimationKey is { } key ? FindAnimation(key) : null;
                    var representative = animation?.FirstPreviewFrame();

                    var source = representative is not null && SceneDocument.FramesMatch(frame, representative) &&
                                 animation!.Definition.TilesheetSources.Any(item => item.Tilesheet == frame.Tilesheet)
                        ? animation.FindTilesheet(frame.Tilesheet)
                        : FindTilesheet(frame.Tilesheet);

                    if (source is null)
                    {
                        lines.Add(
                            $"WARNING: {LayerLabel(layer)} tile ({tile.X},{tile.Y}) references GTS '{frame.Tilesheet}', but no matching authoring source is loaded.");
                    }
                    else if (!source.TryResolve(frame, out _, out _))
                    {
                        lines.Add(
                            $"WARNING: {LayerLabel(layer)} tile ({tile.X},{tile.Y}) cannot resolve {frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile}).");
                    }
                    else if (source.PreviewWarning is { } warning)
                    {
                        lines.Add($"WARNING: {source.Definition.Name}: {warning}");
                    }
                }

                if (!string.IsNullOrWhiteSpace(tile.AnimationKey))
                {
                    var animation = FindAnimation(tile.AnimationKey);

                    if (animation is null)
                    {
                        lines.Add(
                            $"WARNING: {LayerLabel(layer)} tile ({tile.X},{tile.Y}) references GANI '{tile.AnimationKey}', but no matching authoring source is loaded.");
                    }
                    else
                    {
                        lines.AddRange(animation.Diagnostics);
                    }
                }
            }
        }

        lines.Add(
            "INFO: GSCN runtime references remain logical; TilesheetSources and AnimationSources store portable authoring locations only.");

        _validation.SetMessages(lines.Distinct(StringComparer.Ordinal));

        return errors;
    }

    /// <summary>Moves focus out of the property editor and validates pending control input without saving the document.</summary>
    /// <returns><see langword="true"/> if control validation succeeds and the property editor releases focus; otherwise, <see langword="false"/>.</returns>
    public bool CommitEdits()
    {
        _preview.CancelGesture();
        return _definitionBar.CommitProperties(this, _validation, _sceneProperties, _layerProperties, _selectionProperties);
    }

    /// <summary>
    /// Shows the named editor pane.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the named pane was found; otherwise, <see langword="false"/>.</returns>
    public bool ShowPane(string paneName)
    {
        paneName = ResolvePaneName(paneName);

        if (!_panes.TryGetValue(paneName, out var pane) ||
            pane.IsDisposed)
        {
            return false;
        }

        pane.Show();
        pane.Activate();
        return true;
    }

    /// <summary>
    /// Determines whether the named editor pane is visible.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the pane is visible; otherwise, <see langword="false"/>.</returns>
    public bool IsPaneVisible(string paneName) =>
        _panes.TryGetValue(ResolvePaneName(paneName), out var pane) &&
        !pane.IsDisposed &&
        !pane.IsHidden;

    /// <summary>Returns the current caption of an editor pane for the host's View menu.</summary>
    public string GetPaneTitle(string paneName) =>
        _panes.TryGetValue(ResolvePaneName(paneName), out var pane) ? pane.Text : paneName;

    // Keep former public pane names working; persisted layouts use unchanged pane IDs.
    private static string ResolvePaneName(string name)
    {
        if (string.Equals(name, "Sprite properties", StringComparison.OrdinalIgnoreCase))
            return "Tile properties";

        if (string.Equals(name, "Preview", StringComparison.OrdinalIgnoreCase))
            return "Selection preview";

        return string.Equals(name, "Properties", StringComparison.OrdinalIgnoreCase) ? "Scene properties" : name;
    }

    /// <summary>Restore the default pane arrangement for this editor type.</summary>
    public void ResetLayout() => _workspace.ResetLayout();

    /// <summary>
    /// Shows every editor pane.
    /// </summary>
    public void ShowAllPanes()
    {
        foreach (var pane in _panes.Values)
        {
            if (!pane.IsDisposed)
                pane.Show();
        }
    }

    private void BuildLayout()
    {
        _workspace = new EditorDockWorkspace("gscn");
        Controls.Add(_workspace);

        var dock = _workspace.DockPanel;

        var structure = _workspace.AddPane(
            "scene-structure",
            "Scene structure",
            _structure,
            BuildStructureToolbar());

        var preview = _workspace.AddPane(
            "scene-preview",
            "Scene preview",
            new ScenePreviewHost(_preview),
            BuildPreviewToolbar());

        var gts = _workspace.AddPane(
            "gts-sources",
            "Tilesheets",
            _sourceBrowser,
            BuildGtsToolbar());

        var animations = _workspace.AddPane(
            "gani-animations",
            "Animations",
            _animationBrowser,
            BuildAnimationToolbar());

        var sprites = _workspace.AddPane(
            "gspr-sources",
            "Sprites",
            BuildSpriteSourcesContent());
        sprites.DockStateChanged += (_, _) => UpdateSpriteSourcePreviewVisibility();

        var selectionPreview = _workspace.AddPane(
            "selection-preview",
            "Selection preview",
            _selectionPreview,
            BuildSelectionPreviewToolbar(),
            BuildPreviewRoleHeader("Scene selection", ToolbarGlyphs.EditingCommand.Select, Color.SteelBlue));

        var paintSourcePreview = _workspace.AddPane(
            "paint-source-preview",
            "Paint source preview",
            _paintSourcePreview,
            BuildPaintSourcePreviewToolbar(),
            BuildPreviewRoleHeader("Paint source", ToolbarGlyphs.EditingCommand.Paint, Color.Goldenrod));

        selectionPreview.DockStateChanged += (_, _) => UpdateSelectionPreviewVisibility();
        paintSourcePreview.DockStateChanged += (_, _) => UpdatePaintSourcePreviewVisibility();

        var sceneProperties = _workspace.AddPane("properties", "Scene properties", _sceneProperties);
        var layerProperties = _workspace.AddPane("layer-properties", "Scene Layer properties", _layerProperties);

        var tileToolbar = BuildTileToolbar();
        var selectionProperties = _workspace.AddPane(
            "tile-properties",
            "Tile properties",
            _selectionProperties,
            tileToolbar);

        _selectionProperties.SelectedObjectsChanged += (_, _) =>
        {
            bool spriteSelected = _selectionProperties.SelectedObject is SpritePlacementProperties;
            selectionProperties.Text = spriteSelected ? "Sprite properties" : "Tile properties";
            tileToolbar.Visible = !spriteSelected;
        };

        var validation = _workspace.AddPane(
            "validation",
            "Validation",
            _validation);

        _panes.Clear();

        foreach (var pane in new[]
                 {
                     structure,
                     preview,
                     gts,
                     animations,
                     sprites,
                     selectionPreview,
                     paintSourcePreview,
                     sceneProperties,
                     layerProperties,
                     selectionProperties,
                     validation
                 })
        {
            _panes.Add(pane.Text, pane);
        }

        _workspace.Place(preview, () => preview.Show(dock, DockState.Document));
        _workspace.Place(structure, () => structure.Show(preview.Pane, DockAlignment.Left, 300d / 1400));
        _workspace.Place(sceneProperties, () => sceneProperties.Show(preview.Pane, DockAlignment.Right, 330d / 1100));
        _workspace.Place(selectionProperties, () => selectionProperties.Show(sceneProperties.Pane, DockAlignment.Bottom, .48));
        _workspace.Place(layerProperties, () => layerProperties.Show(sceneProperties.Pane, DockAlignment.Bottom, .55));
        _workspace.Place(gts, () => gts.Show(structure.Pane, DockAlignment.Bottom, .72));
        _workspace.Place(animations, () => animations.Show(preview.Pane, DockAlignment.Bottom, .34));
        _workspace.Place(sprites, () =>
        {
            sprites.Show(gts.Pane, null);
            // Retain the Tilesheets tab as the initial active source pane.
            gts.Show(gts.Pane, null);
        });
        _workspace.Place(validation, () => validation.Show(selectionProperties.Pane, DockAlignment.Bottom, .28));
        _workspace.Place(selectionPreview, () => selectionPreview.Show(animations.Pane, DockAlignment.Right, .5));
        _workspace.Place(paintSourcePreview, () => paintSourcePreview.Show(gts.Pane, DockAlignment.Bottom, .38));
        _workspace.InitializeLayout();
    }

    private ToolStrip BuildPreviewToolbar()
    {
        var bar = new PaneToolStrip("GscnPreviewToolbar")
        {
            LayoutStyle = ToolStripLayoutStyle.Flow,
            AutoSize = true,
            CanOverflow = false,
            ShowItemToolTips = true
        };

        foreach (var tool in Enum.GetValues<SceneEditorTool>())
        {
            var button = new ToolStripButton(
                tool switch
                {
                    SceneEditorTool.RectanglePaint => "Rectangle Paint",
                    SceneEditorTool.RectangleErase => "Rectangle Erase",
                    _ => tool.ToString()
                })
            {
                Checked = tool == ActiveTool,
                ToolTipText = tool switch
                {
                    SceneEditorTool.Select => "Select tiles",
                    SceneEditorTool.Paint => "Draw",
                    SceneEditorTool.RectanglePaint => "Draw block",
                    SceneEditorTool.RectangleErase => "Erase block",
                    SceneEditorTool.Fill => "Flood fill",
                    _ => "Erase"
                }
            };

            button.Click += (_, _) =>
            {
                _preview.CancelGesture();
                CancelSpritePlacement();
                ClearMultiSelection();
                ActiveTool = tool;
                _preview.RequireSelectedLayer = tool != SceneEditorTool.Select;

                foreach (var (mode, item) in _toolButtons)
                    item.Checked = mode == tool;
            };

            ToolbarGlyphs.EditingCommand? artwork = tool switch
            {
                SceneEditorTool.Select => ToolbarGlyphs.EditingCommand.Select,
                SceneEditorTool.Paint => ToolbarGlyphs.EditingCommand.Paint,
                SceneEditorTool.Erase => ToolbarGlyphs.EditingCommand.Erase,
                SceneEditorTool.Fill => ToolbarGlyphs.EditingCommand.Fill,
                SceneEditorTool.RectangleErase => ToolbarGlyphs.EditingCommand.RectangleErase,
                SceneEditorTool.RectanglePaint => ToolbarGlyphs.EditingCommand.RectanglePaint,
                _ => null
            };

            _toolButtons.Add(tool, button);
            bar.Items.Add(button);

            if (artwork is { } command)
                bar.SetCommandGlyph(button, command);
        }

        bar.Items.Add(new ToolStripSeparator());

        bar.AddCommand("−", ToolbarGlyphs.EditingCommand.ZoomOut, (_, _) => _preview.ZoomOut()).ToolTipText = "Zoom out";

        var zoom = new ToolStripComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 75,
            BackColor = ToolingAppearance.Palette.Background,
            ForeColor = ToolingAppearance.Palette.Foreground,
            FlatStyle = FlatStyle.Flat
        };

        var zoomSelector = new ZoomSelector(
            zoom.ComboBox,
            requested =>
            {
                if (requested is { } value)
                    _preview.SetZoom(value);
                else
                    _preview.Fit();
            });

        _preview.ZoomChanged += () => zoomSelector.Show(_preview.Zoom, _preview.IsFit);

        bar.Items.Add(zoom);
        bar.SetLogicalWidth(zoom, 75);
        bar.AddCommand("+", ToolbarGlyphs.EditingCommand.ZoomIn, (_, _) => _preview.ZoomIn()).ToolTipText = "Zoom in";
        bar.Items.Add(new ToolStripSeparator());

        var grid = new ToolStripButton("Grid")
        {
            CheckOnClick = true,
            Checked = true,
            ToolTipText = "Show or hide scene preview grid lines"
        };

        grid.CheckedChanged += (_, _) =>
        {
            _preview.ShowGridLines = grid.Checked;
            _preview.Invalidate();
        };

        bar.Items.Add(grid);
        bar.SetCommandGlyph(grid, ToolbarGlyphs.EditingCommand.Grid);
        AddSpritePreviewButtons(bar);
        bar.Items.Add(new ToolStripSeparator());
        var viewScene = bar.Items.Add("View Scene", null, async (_, _) => await ViewSceneAsync());
        bar.SetCommandGlyph(viewScene, pixels => ToolbarGlyphs.Studio("preview", pixels, ToolingAppearance.Palette), showText: true);
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(_paintSourceLabel);
        UpdatePaintSourceLabel();
        return bar;
    }

    /// <summary>Launches the existing Scene Viewer workflow for the current definition, including packed-scene snapshots and save prompts.</summary>
    public async Task ViewSceneAsync()
    {
        if (!CommitEdits())
            return;

        try
        {
            if (Document.PackedLocation is not null)
            {
                var snapshot = SceneViewerLauncher.CreateTemporaryScene(Document);

                try
                {
                    SceneViewerLauncher.Launch(
                        snapshot,
                        string.IsNullOrWhiteSpace(Document.SelectedDefinition.ID)
                            ? null
                            : Document.SelectedDefinition.ID,
                        Document.BaseDirectory,
                        temporaryScene: true);
                }
                catch
                {
                    File.Delete(snapshot);
                    throw;
                }

                return;
            }

            if (SaveRequestedAsync is not null)
            {
                if (Document.IsDirty || Document.FilePath is null)
                {
                    if (ThemedMessageBox.Show(
                            this,
                            "Save and view the scene?",
                            "View Scene",
                            MessageBoxButtons.OKCancel) != DialogResult.OK ||
                        !await SaveRequestedAsync())
                        return;
                }

                if (Document.FilePath is { } savedPath && !Document.IsDirty)
                    SceneViewerLauncher.Launch(savedPath, Document.SelectedDefinition.ID);

                return;
            }

            SceneViewerLauncher.ViewSavedScene(
                Document,
                () =>
                    ThemedMessageBox.Show(
                        this,
                        "This scene must be saved before viewing. Save and view the scene?",
                        "View Scene — saved content",
                        MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Question) == DialogResult.OK,
                () => SaveRequested?.Invoke() ?? false,
                path => SceneViewerLauncher.Launch(path, Document.SelectedDefinition.ID));
        }
        catch (Exception ex)
        {
            ThemedMessageBox.Show(
                this,
                ex.Message,
                "Unable to view scene",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private ToolStrip BuildStructureToolbar()
    {
        var bar = new PaneToolStrip("GscnStructureToolbar");

        bar.AddCommand(
            "+ Layer",
            ToolbarGlyphs.EditingCommand.Add,
            (_, _) =>
            {
                var layer = Document.AddLayer();
                RefreshStructure();
                SelectLayerNode(layer);
                SetSelectedTile(layer, 0, 0);
                RefreshPreview();
                UpdateValidation();
            });

        bar.AddCommand(
            "− Layer",
            ToolbarGlyphs.EditingCommand.Remove,
            (_, _) =>
            {
                if (_structure.SelectedNode?.Tag is not SceneLayerDefinition layer)
                    return;

                if (Document.RemoveLayer(layer))
                    RefreshView();
            });

        bar.Items.Add(new ToolStripSeparator());

        bar.AddCommand("Show all", ToolbarGlyphs.EditingCommand.Show, (_, _) => SetAllPreviewLayersVisible(true))
            .ToolTipText = "Show every layer in the editor preview";

        bar.AddCommand("Hide all", ToolbarGlyphs.EditingCommand.Hide, (_, _) => SetAllPreviewLayersVisible(false))
            .ToolTipText = "Hide every layer in the editor preview";

        return bar;
    }

    private ToolStrip BuildGtsToolbar()
    {
        var bar = TilesheetSourceBrowser.CreateToolbar(
            "GscnGtsToolbar",
            ReloadSources,
            ChooseTilesheetSources,
            () => PackedResourcePicker.PickAndApply(
                this,
                _packages,
                Document.BaseDirectory,
                AssetTypes.TilesheetDefinition,
                AddPackedTilesheetSource),
            RemoveSelectedTilesheetSource,
            showReload: false);
        bar.Items.Add(new ToolStripSeparator());
        AddApplyToSelectionCommand(bar, PaintSourceKind.Frame, showText: true);
        return bar;
    }

    private ToolStrip BuildAnimationToolbar()
    {
        var bar = new PaneToolStrip("GscnAnimationToolbar");
        bar.AddCommand("Add GANI…", ToolbarGlyphs.EditingCommand.Add, (_, _) => ChooseAnimationSources(), showText: true);

        bar.AddCommand(
            "Add from GAF…",
            ToolbarGlyphs.EditingCommand.GafImage,
            (_, _) => PackedResourcePicker.PickAndApply(
                this,
                _packages,
                Document.BaseDirectory,
                AssetTypes.AnimationDefinition,
                AddPackedAnimationSource),
            showText: true);

        bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveSelectedAnimationSource());
        bar.Items.Add(new ToolStripSeparator());
        AddApplyToSelectionCommand(bar, PaintSourceKind.Animation, showText: true);
        return bar;
    }

    private ToolStrip BuildTileToolbar()
    {
        var bar = new PaneToolStrip("GscnTileToolbar")
        {
            LayoutStyle = ToolStripLayoutStyle.Flow,
            AutoSize = true,
            CanOverflow = false,
            ShowItemToolTips = true
        };
        ((FlowLayoutSettings)bar.LayoutSettings!).WrapContents = true;
        bar.SizeChanged += (_, _) => _selectionLabel.MaximumSize = new Size(Math.Max(1, bar.ClientSize.Width - 12), 0);
        bar.Items.Add(new ToolStripLabel("X"));
        bar.Items.Add(new ToolStripControlHost(_tileX));
        bar.Items.Add(new ToolStripLabel("Y"));
        bar.Items.Add(new ToolStripControlHost(_tileY));
        bar.Items.Add(new ToolStripSeparator());
        AddApplyToSelectionCommand(bar);
        AddEraseSelectionCommand(bar);
        _bulkUpdateButton = bar.AddCommand("Bulk Update", ToolbarGlyphs.EditingCommand.Properties, (_, _) => EditSelectedProperties(), showText: true);
        _bulkUpdateButton.Enabled = false;
        _bulkUpdateButton.ToolTipText = "Update checked properties on authored tiles in a multi-cell selection as one undo operation";
        bar.Items.Add(new ToolStripSeparator());

        foreach (var (label, operation, artwork) in new[]
                 {
                     ("Rotate left 90°", TileTransform.Rotate270, ToolbarGlyphs.EditingCommand.RotateLeft),
                     ("Rotate right 90°", TileTransform.Rotate90, ToolbarGlyphs.EditingCommand.RotateRight),
                     ("Flip horizontal", TileTransform.FlipHorizontal, ToolbarGlyphs.EditingCommand.FlipHorizontal),
                     ("Flip vertical", TileTransform.FlipVertical, ToolbarGlyphs.EditingCommand.FlipVertical)
                 })
        {
            var button = bar.Items.Add(
                label,
                null,
                (_, _) =>
                {
                    if (_selectionProperties.SelectedObject is TilePropertyAdapter adapter)
                        adapter.ApplyTransform(operation);
                });

            bar.SetCommandGlyph(button, artwork);
            button.ToolTipText = $"{label} for the active cell";
        }

        _selectionLabelHost = new ToolStripControlHost(_selectionLabel) { Visible = false };
        bar.Items.Add(_selectionLabelHost);
        return bar;
    }

    private void AddApplyToSelectionCommand(
        PaneToolStrip bar,
        PaintSourceKind? requiredSource = null,
        bool showText = false)
    {
        var button = bar.AddCommand(
            showText ? "Assign" : "Apply to selection",
            ToolbarGlyphs.EditingCommand.Apply,
            (_, _) => EditSelectedCells(erase: false),
            showText: showText);
        button.ToolTipText = "Apply Paint source to Scene selection";
        _applyToSelectionButtons.Add((button, requiredSource));
        UpdateApplyToSelectionCommands();
    }

    private void AddEraseSelectionCommand(PaneToolStrip bar) =>
        bar.AddCommand("Erase selection", ToolbarGlyphs.EditingCommand.Erase, (_, _) => EditSelectedCells(erase: true))
            .ToolTipText = "Erase all selected scene cells";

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
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            ShowError(ex);
        }
    }

    private void ChooseAnimationSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = ToolingBranding.GaniFileFilter,
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            AddAnimationSources(dialog.FileNames);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            ShowError(ex);
        }
    }

    /// <summary>Releases loaded previews and reloads the document's declared sources.</summary>
    /// <remarks>Explicit reload retries the package catalog, including a borrowed one. Does not change the document.</remarks>
    public void ReloadSources() => ReloadSources(clearPackages: true);

    private void ReloadSources(bool clearPackages)
    {
        CancelSpritePlacement();
        _preview.CancelGesture();
        ClearMultiSelection();

        if (clearPackages)
            _packages.Clear();

        if (!LoadDeclaredSources())
            return;

        RefreshView();
        // The host accepts dependency versions immediately after this call, even for a hidden editor.
        RefreshSpriteVisuals();
    }

    // Physical artwork can change without a new declaration or history revision.
    // Detach every borrower (including hidden previews and drag ghosts) before retiring any owners.
    private void DetachSceneArtwork()
    {
        CancelSpritePlacement();
        _preview.DetachSpriteArtwork();
        _spriteVisuals.Clear();
        _visualIndexes.Clear();
        _selectedSprite = null;
        _paintSourceAnimation = null;
        _paintSourcePreview.ShowSourceFrame(null, "paint source");
        _selectionAnimation = null;
        _selectionPreviewNeedsRefresh = true;
        ClearSelectionImages();
        _selectionPreview.ShowSourceFrame(null, "selected cells");

        // A template may resolve its sheet or cycle through the scene, including when
        // the template itself has not changed. Its separate playback cache must follow.
        ClearSpriteSourcePreview();
        _spriteSourcesScanned = false;
    }

    private void ReleaseDeclaredSources()
    {
        _sourceBrowser.ShowRegion(null);

        foreach (var source in _tilesheetSources)
            source.Dispose();

        foreach (var source in _animationSources)
            source.Dispose();

        _tilesheetSources.Clear();
        _animationSources.Clear();
        _sourceDiagnostics.Clear();
        _declaredSourceDiagnostics.Clear();
    }

    private long _sourceRequest;

    private bool LoadDeclaredSources()
    {
        // Resolving an archive may prompt for credentials and pump a paint or another edit.
        // Keep the complete previous binding alive until this load can be published.
        long request = ++_sourceRequest;
        var scene = Definition;
        long revision = Document.PreviewRevision;
        var sheets = new List<SceneTilesheetSource>();
        var animations = new List<SceneAnimationSource>();
        var diagnostics = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);

        try
        {
            ReadDeclaredSources(scene, sheets, animations, diagnostics);

            if (IsDisposed || Disposing || request != _sourceRequest ||
                !ReferenceEquals(scene, Definition) || revision != Document.PreviewRevision)
                return false;

            if (_displayedDefinition is not null)
                DetachSceneArtwork();

            ReleaseDeclaredSources();
            _tilesheetSources.AddRange(sheets);
            sheets.Clear();
            _animationSources.AddRange(animations);
            animations.Clear();

            foreach (var (source, diagnostic) in diagnostics)
                _declaredSourceDiagnostics[source] = diagnostic;

            _displayedDefinition = scene;
            _displayedSources = revision;
            return true;
        }
        finally
        {
            foreach (var source in sheets)
                source.Dispose();

            foreach (var source in animations)
                source.Dispose();
        }
    }

    private void ReadDeclaredSources(SceneDefinition scene, List<SceneTilesheetSource> sheets,
        List<SceneAnimationSource> animations, Dictionary<object, string> diagnostics)
    {
        foreach (var source in scene.TilesheetSources.ToArray())
        {
            try
            {
                var loaded = SceneTilesheetSource.LoadResource(
                    AuthoringResourceResolver.TilesheetSource(source, Document.BaseDirectory),
                    source.Tilesheet,
                    _packages);

                if (!string.Equals(
                        loaded.Definition.Name,
                        source.Tilesheet,
                        StringComparison.Ordinal))
                {
                    diagnostics[source] =
                        $"WARNING: GTS source '{source.Tilesheet}' resolves to definition '{loaded.Definition.Name}'.";
                }

                sheets.Add(loaded);
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                diagnostics[source] =
                    $"WARNING: Could not load GTS source '{source.Tilesheet}': {ex.Message}";
            }
        }

        foreach (var source in scene.AnimationSources.Where(item => !item.IsStateMachine).ToArray())
        {
            if (source.Kind != SceneAnimationSourceKind.LooseDefinitionFile ||
                string.IsNullOrWhiteSpace(source.GaniPath))
            {
                try
                {
                    animations.Add(
                        SceneAnimationSource.LoadPacked(
                            Document.ResolveReferencePath(source.AssetsFilePath!),
                            source.AssetEntryName!,
                            source.AnimationKey,
                            _packages));
                }
                catch (Exception ex)
                {
                    diagnostics[source] = ex.Message;
                }

                continue;
            }

            try
            {
                var loaded = SceneAnimationSource.LoadMember(
                    Document.ResolveReferencePath(source.GaniPath),
                    source.AnimationKey,
                    _packages);

                if (!string.Equals(
                        loaded.Definition.Key,
                        source.AnimationKey,
                        StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics[source] =
                        $"WARNING: GANI source '{source.AnimationKey}' resolves to definition '{loaded.Definition.Key}'.";
                }

                animations.Add(loaded);
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                diagnostics[source] =
                    $"WARNING: Could not load GANI source '{source.AnimationKey}': {ex.Message}";
            }
        }
    }

    private void RecoverLegacyLooseSources()
    {
        if (Document.FilePath is null)
            return;

        var requiredTilesheets = Definition.Layers
            .SelectMany(layer => layer.Tiles)
            .Select(tile => tile.Frame?.Tilesheet)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(name =>
                Definition.TilesheetSources.All(source =>
                    !string.Equals(source.Tilesheet, name, StringComparison.Ordinal)))
            .ToList();

        var requiredAnimations = Definition.Layers
            .SelectMany(layer => layer.Tiles)
            .Select(tile => tile.AnimationKey)
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(key =>
                Definition.AnimationSources.All(source => source.IsStateMachine ||
                    !string.Equals(source.AnimationKey, key, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (requiredTilesheets.Count > 0)
            RecoverTilesheets(requiredTilesheets);

        if (requiredAnimations.Count > 0)
            RecoverAnimations(requiredAnimations);
    }

    private void RecoverTilesheets(IReadOnlyCollection<string> required)
    {
        var candidates = new Dictionary<string, List<SceneTilesheetSource>>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(
                     Document.BaseDirectory,
                     "*.gts",
                     SearchOption.TopDirectoryOnly))
        {
            try
            {
                foreach (var loaded in SceneTilesheetSource.LoadAll(path, _packages))
                {
                    if (!required.Contains(loaded.Definition.Name))
                    {
                        loaded.Dispose();
                        continue;
                    }

                    if (!candidates.TryGetValue(loaded.Definition.Name, out var list))
                        candidates[loaded.Definition.Name] = list = [];

                    list.Add(loaded);
                }
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                _sourceDiagnostics.Add(
                    $"INFO: Ignored candidate GTS '{Path.GetFileName(path)}': {ex.Message}");
            }
        }

        foreach (var name in required)
        {
            if (!candidates.TryGetValue(name, out var matches) || matches.Count == 0)
                continue;

            if (matches.Count != 1)
            {
                _sourceDiagnostics.Add(
                    $"WARNING: Multiple same-directory GTS files define '{name}'; legacy source recovery was skipped.");

                foreach (var source in matches)
                    source.Dispose();

                continue;
            }

            var recovered = matches[0];
            _tilesheetSources.Add(recovered);
            Document.SetLooseTilesheetSource(name, recovered.FilePath);

            _sourceDiagnostics.Add(
                $"INFO: Recovered legacy GTS source '{name}' from {Path.GetFileName(recovered.FilePath)}.");
        }
    }

    private void RecoverAnimations(IReadOnlyCollection<string> required)
    {
        var candidates = new Dictionary<string, List<SceneAnimationSource>>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(
                     Document.BaseDirectory,
                     "*.gani",
                     SearchOption.TopDirectoryOnly))
        {
            try
            {
                foreach (var loaded in SceneAnimationSource.LoadAll(path, _packages))
                {
                    if (!required.Contains(loaded.Definition.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        loaded.Dispose();
                        continue;
                    }

                    if (!candidates.TryGetValue(loaded.Definition.Key, out var list))
                        candidates[loaded.Definition.Key] = list = [];

                    list.Add(loaded);
                }
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                _sourceDiagnostics.Add(
                    $"INFO: Ignored candidate GANI '{Path.GetFileName(path)}': {ex.Message}");
            }
        }

        foreach (var key in required)
        {
            if (!candidates.TryGetValue(key, out var matches) || matches.Count == 0)
                continue;

            if (matches.Count != 1)
            {
                _sourceDiagnostics.Add(
                    $"WARNING: Multiple same-directory GANI files define '{key}'; legacy source recovery was skipped.");

                foreach (var source in matches)
                    source.Dispose();

                continue;
            }

            var recovered = matches[0];
            _animationSources.Add(recovered);
            Document.SetLooseAnimationSource(key, recovered.FilePath);

            _sourceDiagnostics.Add(
                $"INFO: Recovered legacy GANI source '{key}' from {Path.GetFileName(recovered.FilePath)}.");
        }
    }

    private void RemoveSelectedTilesheetSource()
    {
        _preview.CancelGesture();
        var node = _sourceTree.SelectedNode;

        if (node is null)
            return;

        while (node.Parent is not null)
            node = node.Parent;

        if (node.Tag is not SceneTilesheetSource source)
            return;

        Document.RemoveTilesheetSource(source.Definition.Name);
        DetachSceneArtwork();
        _sourceBrowser.ShowRegion(null);
        _tilesheetSources.Remove(source);
        source.Dispose();

        RefreshSourceTree();
        RefreshPreview();
        UpdateValidation();
    }

    private void RemoveSelectedAnimationSource()
    {
        _preview.CancelGesture();

        if (_animationBrowser.SelectedSource is not { } source)
        {
            return;
        }

        Document.RemoveAnimationSource(source.Definition.Key);
        DetachSceneArtwork();
        _animationSources.Remove(source);
        source.Dispose();

        RefreshAnimationList();
        RefreshPreview();
        UpdateValidation();
    }

    private FrameTag? SelectedPaintFrame()
    {
        if (_sourceBrowser.SelectedFrameTag is not FrameTag frame ||
            !_tilesheetSources.Contains(frame.Source) ||
            string.IsNullOrWhiteSpace(frame.Source.Definition.Name) ||
            string.IsNullOrWhiteSpace(frame.Region.Name))
            return null;

        var definition = frame.Source.CreateFrame(frame.Region, frame.X, frame.Y);
        return frame.Source.TryResolve(definition, out _, out _) ? frame : null;
    }

    private SceneAnimationSource? SelectedPaintAnimation() =>
        _animationBrowser.SelectedSource is { } source &&
        _animationSources.Contains(source) &&
        AnimationDefinitionValidator.Validate(source.Definition).Count == 0
            ? source
            : null;

    private void UpdatePaintSourceLabel()
    {
        _paintSourceLabel.Text = _paintSourceKind switch
        {
            PaintSourceKind.Frame when SelectedPaintFrame() is { } frame =>
                $"Paint: GTS {frame.Source.Definition.Name}:{frame.Region.Name} ({frame.X},{frame.Y})",
            PaintSourceKind.Animation when SelectedPaintAnimation() is { } animation =>
                $"Paint: GANI {animation.Definition.Key}",
            _ => "No paint source selected"
        };

        _paintSourceLabel.ToolTipText = _paintSourceLabel.Text +
                                        "\nPaint uses the last-selected source pane. Select a frame or animation there to change the source.";
        RefreshPaintSourcePreview();
    }

    private void AssignSelectedAnimation()
    {
        if (SelectedPaintAnimation() is null)
            return;

        _paintSourceKind = PaintSourceKind.Animation;
        UpdatePaintSourceLabel();
        EditSelectedCells(erase: false);
    }

    private void TileCoordinateChanged()
    {
        if (_syncingTileCoordinates || _selectedLayer is null)
            return;

        SetSelectedTile(
            _selectedLayer,
            (int)_tileX.Value,
            (int)_tileY.Value);
    }

    private void SetSelectedTile(
        SceneLayerDefinition layer,
        int x,
        int y,
        bool preserveSelection = false)
    {
        if (!ReferenceEquals(_selectedLayer, layer))
        {
            _preview.CancelGesture();
            CancelSpriteClickPlacement();
            preserveSelection = false;
        }

        SetActiveLayer(layer);

        _syncingTileCoordinates = true;

        try
        {
            _tileX.Maximum = Math.Max(0, layer.Columns - 1);
            _tileY.Maximum = Math.Max(0, layer.Rows - 1);
            _tileX.Value = Math.Clamp(x, 0, (int)_tileX.Maximum);
            _tileY.Value = Math.Clamp(y, 0, (int)_tileY.Maximum);
        }
        finally
        {
            _syncingTileCoordinates = false;
        }

        if (!preserveSelection)
            _selectedCells = new Rectangle(
                (int)_tileX.Value,
                (int)_tileY.Value,
                1,
                1);

        _selectedCells.Intersect(
            new Rectangle(
                0,
                0,
                layer.Columns,
                layer.Rows));

        if (_selectedCells.Width <= 0 || _selectedCells.Height <= 0)
            _selectedCells = layer.Columns > 0 && layer.Rows > 0
                ? new Rectangle(
                    (int)_tileX.Value,
                    (int)_tileY.Value,
                    1,
                    1)
                : Rectangle.Empty;

        UpdateSelectionDisplay();
        RefreshSelectionProperties();

        _preview.SetSelection(
            layer,
            (int)_tileX.Value,
            (int)_tileY.Value);
        UpdateSpriteSourceCommands();
    }

    private void SetActiveLayer(SceneLayerDefinition? layer)
    {
        if (ReferenceEquals(_selectedLayer, layer))
            return;

        _selectedLayer = layer;
        _layerProperties.SelectedObject = layer is null ? null : new ScenePropertyView(Document, layer, this);
    }

    private void DefinitionPropertyChanged(object? sender, PropertyValueChangedEventArgs e)
    {
        ClampTileSelection();
        RefreshStructure();
        RefreshPreview();
        UpdateValidation();
    }

    private void ClampTileSelection()
    {
        if (_selectedLayer is null)
        {
            RefreshSelectionProperties();
            return;
        }

        if (_selectedLayer.Columns <= 0 || _selectedLayer.Rows <= 0)
        {
            _selectedCells = Rectangle.Empty;
            UpdateSelectionDisplay();
            RefreshSelectionProperties();
            _preview.SetSelection(_selectedLayer, 0, 0);
            return;
        }

        SetSelectedTile(
            _selectedLayer,
            Math.Min((int)_tileX.Value, _selectedLayer.Columns - 1),
            Math.Min((int)_tileY.Value, _selectedLayer.Rows - 1),
            preserveSelection: true);
    }

    private void RefreshSelectionProperties()
    {
        if (_structureSpriteSelection is not null)
            return;

        if (_selectedLayer is null ||
            _selectedLayer.Columns <= 0 ||
            _selectedLayer.Rows <= 0)
        {
            _selectionProperties.SelectedObject = null;
            return;
        }

        _selectionProperties.SelectedObject = new TilePropertyAdapter(
            Document,
            _selectedLayer,
            (int)_tileX.Value,
            (int)_tileY.Value,
            _selectionProperties.Refresh,
            () =>
            {
                var tile = Document.FindTile(_selectedLayer, (int)_tileX.Value, (int)_tileY.Value);
                var animation = tile?.AnimationKey is { } key ? FindAnimation(key) : null;
                var frame = animation?.FirstPreviewFrame() ?? tile?.Frame;

                if (frame is null)
                    return (null, null);

                var source = animation?.Definition.TilesheetSources.Any(item => item.Tilesheet == frame.Tilesheet) ==
                             true
                    ? animation.FindTilesheet(frame.Tilesheet)
                    : FindTilesheet(frame.Tilesheet) ?? animation?.FindTilesheet(frame.Tilesheet);

                return (source?.TryResolve(frame, out var region, out _) == true ? region : null, frame);
            },
            AvailableAnimationKeys,
            key => FindAnimation(key)?.FirstPreviewFrame(),
            visuals: this);
    }

    private IEnumerable<string> AvailableAnimationKeys() =>
        _animationSources.Where(source => AnimationDefinitionValidator.Validate(source.Definition).Count == 0)
            .Select(source => source.Definition.Key);

    private bool IsLayerVisibleInPreview(SceneLayerDefinition layer) =>
        _previewLayerVisibility.TryGetValue(layer, out bool shown) ? shown : layer.Visible;

    private void SetAllPreviewLayersVisible(bool shown)
    {
        foreach (var layer in Definition.Layers)
            _previewLayerVisibility[layer] = shown;

        _syncingStructureChecks = true;

        try
        {
            foreach (TreeNode node in _structure.Nodes[0].Nodes)
            {
                if (node.Tag is SceneLayerDefinition layer)
                    node.Checked = IsLayerVisibleInPreview(layer);
            }

            _structure.Nodes[0].Checked =
                Definition.Layers.Count > 0 && Definition.Layers.All(IsLayerVisibleInPreview);
        }
        finally
        {
            _syncingStructureChecks = false;
        }

        RefreshPreview();
    }

    private void StructureLayerCheckChanged(object? sender, TreeViewEventArgs e)
    {
        if (_syncingStructureChecks)
            return;

        if (e.Node.Tag is SceneLayerDefinition layer)
        {
            _previewLayerVisibility[layer] = e.Node.Checked;
        }
        else if (ReferenceEquals(e.Node.Tag, Definition))
        {
            // The scene checkbox is a bulk toggle, not an authored Visible property.
            foreach (var current in Definition.Layers)
                _previewLayerVisibility[current] = e.Node.Checked;
        }
        else
        {
            return;
        }

        _syncingStructureChecks = true;

        try
        {
            foreach (TreeNode node in _structure.Nodes[0].Nodes)
            {
                if (node.Tag is SceneLayerDefinition current)
                    node.Checked = IsLayerVisibleInPreview(current);
            }

            // A partially visible scene has an unchecked "all layers" box.
            _structure.Nodes[0].Checked =
                Definition.Layers.Count > 0 && Definition.Layers.All(IsLayerVisibleInPreview);
        }
        finally
        {
            _syncingStructureChecks = false;
        }

        RefreshPreview();
    }

    private void StructureSelectionChanged()
    {
        if (_refreshingStructure)
            return;

        if (_structure.SelectedNode?.Tag is SpritePlacementNode placement)
        {
            SelectStructureSprite(placement);
            return;
        }

        _structureSpriteSelection = null;
        CancelSpritePlacement();
        ClearPreviewSpriteSelection();

        if (!ReferenceEquals(_structure.SelectedNode?.Tag, _selectedLayer))
            ClearResourceDrop();

        if (_structure.SelectedNode?.Tag is SceneLayerDefinition layer)
        {
            if (!ReferenceEquals(_selectedLayer, layer))
                _preview.CancelGesture();

            SetSelectedTile(layer, 0, 0);
        }
        else
        {
            RefreshSelectionProperties();
            UpdateSelectionDisplay();
        }

        // SetSelectedTile already updates the preview. Selection does not change scene geometry or sprite sources.
        RefreshPaintSourcePreview();
        UpdateSpriteSourceCommands();
    }

    /// <summary>Selects an owned definition and refreshes its source previews and controls without reloading or saving the document.</summary>
    public void SelectDefinition(SceneDefinition definition)
    {
        if (ReferenceEquals(Document.SelectedDefinition, definition))
            return;

        Document.SelectDefinition(definition);
        RefreshSelectedDefinition();
    }

    private void RefreshSelectedDefinition()
    {
        _preview.CancelGesture();
        ClearMultiSelection();

        if (LoadDeclaredSources())
            RefreshView();
    }

    private void RefreshView()
    {
        // A member switch already loaded its sources. Removing a layer can also
        // reach here while a source replacement is still waiting for its callback.
        if (HasCurrentSourceBinding)
            _pendingChanges = null;

        RefreshStructure();
        RefreshSourceTree();
        RefreshAnimationList();

        if (_selectedLayer is null ||
            !Definition.Layers.Contains(_selectedLayer))
        {
            SetActiveLayer(Definition.Layers.FirstOrDefault());
        }

        if (_selectedLayer is not null)
        {
            SelectLayerNode(_selectedLayer);
            SetSelectedTile(_selectedLayer, 0, 0);
        }
        else
        {
            _selectedCells = Rectangle.Empty;
            UpdateSelectionDisplay();
            _selectionProperties.SelectedObject = null;
            _preview.SetSelection(null, 0, 0);
        }

        RefreshPreview();
        UpdateValidation();
    }

    private void RefreshStructure()
    {
        _refreshingStructure = true;

        try
        {
            object? selected = _structureSpriteSelection ?? _structure.SelectedNode?.Tag;
            var expandedLayers = _structure.Nodes.Count == 0
                ? new HashSet<SceneLayerDefinition>()
                : _structure.Nodes[0].Nodes.Cast<TreeNode>()
                    .Where(node => node.IsExpanded && node.Tag is SceneLayerDefinition)
                    .Select(node => (SceneLayerDefinition)node.Tag).ToHashSet();

            // Discard viewer-only state for deleted layers and removed scene members.
            var currentLayers = Document.Definitions.SelectMany(definition => definition.Layers).ToHashSet();

            foreach (var stale in _previewLayerVisibility.Keys.Where(layer => !currentLayers.Contains(layer)).ToArray())
                _previewLayerVisibility.Remove(stale);

            _syncingStructureChecks = true;
            _structure.BeginUpdate();

            try
            {
                _structurePlacements.Clear();
                _structure.Nodes.Clear();

                var root = new TreeNode(
                    string.IsNullOrWhiteSpace(Definition.ID)
                        ? "(scene)"
                        : Definition.ID)
                {
                    Tag = Definition,
                    Checked = Definition.Layers.Count > 0 && Definition.Layers.All(IsLayerVisibleInPreview),
                    ToolTipText = "Check to show all layers; uncheck to hide all layers in the preview"
                };

                foreach (var layer in Definition.Layers
                             .OrderBy(layer => layer.ZOrder))
                {
                    var layerNode = new TreeNode(
                            $"{LayerLabel(layer)}  [{layer.Columns}×{layer.Rows}]  Z={layer.ZOrder}")
                    {
                        Tag = layer,
                        Checked = IsLayerVisibleInPreview(layer),
                        ToolTipText = "Toggle this layer in the preview only; does not change the GSCN"
                    };
                    root.Nodes.Add(layerNode);
                    AddSpriteStructureNodes(layerNode, layer);

                    if (expandedLayers.Contains(layer) || layer.Sprites.Count > 0 && selected is null)
                        layerNode.Expand();
                }

                _structure.Nodes.Add(root);
                root.Expand();
                HideSpriteStructureCheckboxes();
            }
            finally
            {
                _structure.EndUpdate();
                _syncingStructureChecks = false;
            }

            if (selected is SpritePlacementNode selectedPlacement &&
                CurrentSpritePlacement(selectedPlacement) is { } current)
            {
                _structureSpriteSelection = current;
                SelectSpriteStructureNode(current);
            }
            else if (selected is SceneLayerDefinition selectedLayer &&
                Definition.Layers.Contains(selectedLayer))
            {
                SelectLayerNode(selectedLayer);
            }
            else if (_structure.Nodes.Count > 0)
            {
                _structureSpriteSelection = null;
                _structure.SelectedNode = _structure.Nodes[0];
            }

            if (_sceneProperties.SelectedObject is not ScenePropertyView scene ||
                !ReferenceEquals(scene.GetPropertyOwner(null), Definition))
                _sceneProperties.SelectedObject = new ScenePropertyView(Document, Definition, this);

            if (_structure.SelectedNode?.Tag is SpritePlacementNode sprite)
                ShowPlacementProperties(sprite);
        }
        finally
        {
            _refreshingStructure = false;
        }
    }

    private void RefreshSourceTree()
    {
        _sourceTree.BeginUpdate();

        try
        {
            _sourceTree.Nodes.Clear();
            ShowSourceRegion(null);

            foreach (var source in _tilesheetSources.OrderBy(
                         source => source.Definition.Name,
                         StringComparer.OrdinalIgnoreCase))
            {
                var root = CreateTilesheetSourceNode(source);
                _sourceTree.Nodes.Add(root);
                root.Expand();
            }
        }
        finally
        {
            NavigationSizing.RefreshImages(_sourceTree);
            _sourceTree.EndUpdate();
            UpdatePaintSourceLabel();
        }

        if (_sourceTree.Nodes.Count > 0 && _sourceTree.Nodes[0].Nodes.Count > 0)
            _sourceTree.SelectedNode = _sourceTree.Nodes[0].Nodes[0];
    }

    private static TreeNode CreateTilesheetSourceNode(SceneTilesheetSource source) =>
        TilesheetSourceBrowser.CreateSourceNode(
            source.Definition,
            source.Resource,
            source,
            region => new RegionTag(source, region));

    private void RefreshAnimationList()
    {
        _animationBrowser.RefreshSources(_animationSources);
        UpdatePaintSourceLabel();
    }

    private void RefreshPreview()
    {
        UpdateSelectionDisplay();
        RefreshPaintSourcePreview();

        _preview.Configure(
            Definition,
            FindTilesheet,
            FindAnimation,
            IsLayerVisibleInPreview);

        _preview.SetSelection(
            _selectedLayer,
            (int)_tileX.Value,
            (int)_tileY.Value);

        InvalidateSpriteOwners();
    }

    private SceneTilesheetSource? FindTilesheet(string logicalName) =>
        _tilesheetSources.FirstOrDefault(source =>
            string.Equals(
                source.Definition.Name,
                logicalName,
                StringComparison.Ordinal));

    private SceneAnimationSource? FindAnimation(string key) =>
        _animationSources.FirstOrDefault(source =>
            string.Equals(
                source.Definition.Key,
                key,
                StringComparison.OrdinalIgnoreCase));

    private void SelectLayerNode(SceneLayerDefinition layer)
    {
        if (_structure.Nodes.Count == 0)
            return;

        foreach (TreeNode node in _structure.Nodes[0].Nodes)
        {
            if (!ReferenceEquals(node.Tag, layer))
                continue;

            _structure.SelectedNode = node;
            node.EnsureVisible();
            return;
        }
    }

    private void SelectTilesheetRoot(SceneTilesheetSource source)
    {
        foreach (TreeNode node in _sourceTree.Nodes)
        {
            if (!ReferenceEquals(node.Tag, source))
                continue;

            _sourceTree.SelectedNode = node.Nodes.Count > 0 ? node.Nodes[0] : node;
            node.EnsureVisible();
            return;
        }
    }

    private void SelectAnimation(SceneAnimationSource source) => _animationBrowser.Select(source.Definition.Key);

    private SceneDefinition? _displayedDefinition;
    private long? _displayedSources;
    private bool _refreshingStructure;
    private SceneChanges? _pendingChanges;

    private bool RefreshEdits(SceneChanges changes)
    {
        if (changes.Placements.Count > 0 && !RefreshPlacements(changes))
            return false;

        if (changes.Tiles.Count > 0)
        {
            UpdateSelectionDisplay();

            if (_structureSpriteSelection is null)
                _selectionProperties.Refresh();
        }

        bool boundsChanged = changes.PlacementBoundsChanged;

        if (changes.Tiles.Count > 0 || boundsChanged)
            _preview.RefreshContent(changes.Tiles.Count > 0, boundsChanged);

        UpdateValidation();
        return true;
    }

    private void DocumentChanged(object? sender, EventArgs e)
    {
        if (_gestureLayer is not null && !GestureTargetIsValid())
            _preview.CancelGesture();

        QueueEditCompletion(e);
    }

    private void QueueEditCompletion(EventArgs change)
    {
        (_pendingChanges ??= new SceneChanges()).Include(change);
        PostEditCompletion();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PostEditCompletion();
    }

    private void PostEditCompletion()
    {
        if (_pendingChanges is null || _refreshPending || _refreshingSpriteVisuals ||
            !IsHandleCreated || IsDisposed || Disposing)
            return;

        _refreshPending = true;
        BeginInvoke(CompletePendingEdits);
    }

    private void CompletePendingEdits()
    {
        // This callback may have been posted before a sprite dependency opened a password dialog.
        if (_refreshingSpriteVisuals)
        {
            _refreshPending = false;
            return;
        }

        var changes = _pendingChanges;
        _pendingChanges = null;

        try
        {
            if (changes is null || IsDisposed || Disposing)
                return;

            var member = Definition;

            switch (changes.RefreshFor(HasCurrentSourceBinding))
            {
                case SceneRefresh.None:
                    return;
                case SceneRefresh.Incremental when RefreshEdits(changes):
                    return;
                case SceneRefresh.Sources when !ReloadSourcesPreservingSelection():
                    return;
            }

            if (IsDisposed || Disposing || !ReferenceEquals(member, Definition))
                return;

            if (_selectedLayer is null || !Definition.Layers.Contains(_selectedLayer))
            {
                SetActiveLayer(Definition.Layers.FirstOrDefault());
                _selectedCells = Rectangle.Empty;
            }

            RefreshStructure();
            ClampTileSelection();
            _sceneProperties.Refresh();
            _layerProperties.Refresh();
            RefreshPreview();

            if (!_refreshSpritesPending)
                UpdateValidation();
        }
        finally
        {
            // A credential prompt may have pumped another document notification.
            _refreshPending = false;
            PostEditCompletion();
        }
    }

    private bool ReloadSourcesPreservingSelection()
    {
        // Restoring pane selection must not choose a different paint source kind.
        _restoringSourceSelection = true;

        try
        {
            var selectedSourceNode = _sourceTree.SelectedNode;
            var selectedRegion = selectedSourceNode?.Tag is RegionTag regionTag ? regionTag : (RegionTag?)null;
            var selectedFrame = _sourceBrowser.SelectedFrameTag is FrameTag frameTag ? frameTag : (FrameTag?)null;
            var selectedTilesheet = selectedRegion?.Source ?? selectedSourceNode?.Tag as SceneTilesheetSource;

            string? selectedAnimation = _animationBrowser.SelectedSource?.Definition.Key;

            if (!LoadDeclaredSources())
                return false;

            RefreshSourceTree();
            RefreshAnimationList();

            if (selectedTilesheet is not null && FindTilesheet(selectedTilesheet.Definition.Name) is
                { } selectedTilesheetSource && selectedTilesheetSource.Resource == selectedTilesheet.Resource)
            {
                var root = _sourceTree.Nodes.Cast<TreeNode>()
                    .FirstOrDefault(node => ReferenceEquals(node.Tag, selectedTilesheetSource));

                if (root is not null)
                {
                    if (selectedRegion is not { } oldRegion)
                        _sourceTree.SelectedNode = root;
                    else
                    {
                        var region = root.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                            node.Tag is RegionTag tag && string.Equals(
                                tag.Region.Name, oldRegion.Region.Name, StringComparison.OrdinalIgnoreCase));

                        if (region is not null)
                        {
                            _sourceTree.SelectedNode = region;
                            region.EnsureVisible();

                            if (selectedFrame is { } oldFrame)
                                _sourceBrowser.SelectFrame(oldFrame.X, oldFrame.Y);
                        }
                    }
                }
            }

            if (selectedAnimation is not null &&
                _animationSources.FirstOrDefault(source => source.Definition.Key == selectedAnimation) is
                { } selectedSource)
                SelectAnimation(selectedSource);

            return true;
        }
        finally
        {
            _restoringSourceSelection = false;

            if (!IsDisposed && !Disposing)
                UpdatePaintSourceLabel();
        }
    }

    private static string LayerLabel(SceneLayerDefinition layer) =>
        string.IsNullOrWhiteSpace(layer.ID)
            ? "(layer)"
            : layer.ID;

    private static bool IsAuthoringException(Exception ex) =>
        ex is IOException or
            InvalidDataException or
            ArgumentException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException;

    private void ShowError(Exception ex) =>
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GSCN editor",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            Document.EditingContextChanging -= EditingContextChanging;
            Document.Changed -= DocumentChanged;
            _preview.CancelGesture();
            DetachSceneArtwork();
            DisposeSpritePreview();
            ReleaseDeclaredSources();
            _panes.Clear();
        }

        if (disposing && _ownsPackages)
            _packages.Dispose();

        base.Dispose(disposing);
    }

    private readonly record struct RegionTag(
        SceneTilesheetSource Source,
        TilesheetRegionDefinition Region);

    private readonly record struct FrameTag(
        SceneTilesheetSource Source,
        TilesheetRegionDefinition Region,
        int X,
        int Y);

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _preview.HasSpritePlacement)
        {
            CancelSpriteClickPlacement();
            return true;
        }

        if (keyData == Keys.Escape && _preview.HasGesture)
        {
            _preview.CancelGesture();
            return true;
        }

        if (keyData == Keys.Escape && _preview.HasSpriteGesture)
        {
            CancelSpritePlacement();
            return true;
        }

        return UndoRedoMenu.TryShortcut(
            this,
            keyData,
            Document.History,
            CommitEdits) || base.ProcessCmdKey(ref msg, keyData);
    }
}
