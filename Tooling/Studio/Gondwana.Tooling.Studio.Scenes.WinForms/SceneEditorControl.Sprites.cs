using Gondwana.Assets;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private sealed record SpriteCandidate(
        ResourceAddress Address,
        SpriteDefinition Member,
        ISceneSpriteOwner? Owner);

    private sealed record PlacementGesture(
        ResourceDragData<SpriteTemplateDrag> Data,
        AuthoringResourceReadSnapshot Reads,
        SceneDefinition Scene,
        ResourceAddress? Target,
        SceneLayerDefinition Layer,
        LayerPlacementGeometry Geometry,
        SpriteCandidate? SavedTemplate = null,
        SpriteTemplateDrag? ImportedOwner = null);

    private readonly record struct LayerPlacementGeometry(
        string Id,
        Point Origin,
        int Width,
        int Height,
        int Columns,
        int Rows,
        CoordinateSystemTypes Projection)
    {
        internal LayerPlacementGeometry(SceneLayerDefinition layer) : this(
            layer.ID,
            layer.OriginPx,
            layer.TileWidth,
            layer.TileHeight,
            layer.Columns,
            layer.Rows,
            layer.CoordinateSystemType)
        {
        }
    }

    private readonly AssetPackageCatalog _spriteDiscoveryPackages = new();
    private readonly SceneSpriteArtworkCache _spriteArtwork = new();
    private readonly Dictionary<ResourceAddress, IReadOnlyList<SpriteDefinition>> _savedSprites = [];
    private readonly List<string> _placementDiagnostics = [];
    private readonly HashSet<string> _explicitSpriteSources = new(StringComparer.OrdinalIgnoreCase);
    private Func<IReadOnlyList<ISceneSpriteOwner>>? _getSpriteOwners;
    private IReadOnlyList<SceneSpriteVisual> _spriteVisuals = [];
    private SceneSpriteVisual? _selectedSprite;
    private SceneSpriteVisual? _spriteSelection;
    private (SceneSpriteVisual Visual, LayerPlacementGeometry Geometry)? _spriteMove;
    private PlacementGesture? _spriteDrop;
    private SceneDefinition? _spriteScene;
    private string? _spriteContentRoot;
    private string? _spriteDiscoveryWarning;
    private bool _spriteSourcesScanned;
    private string? _displayedSpriteSources;
    private string[] _neighborFiles = [];
    private readonly Dictionary<AssetTypes, List<ResourceAddress>> _neighborArtwork = [];
    private bool _refreshSpritesPending;

    /// <summary>Supplies live GSPR editing sessions from the host's own document registry.</summary>
    public void SetSpriteOwners(Func<IReadOnlyList<ISceneSpriteOwner>> getOwners)
    {
        _getSpriteOwners = getOwners;
        InvalidateSpriteOwners(reloadSaved: true);
    }

    /// <summary>Refreshes sprite preview data after the host changes a live source or its registry.</summary>
    public void InvalidateSpriteOwners(bool reloadSaved = false)
    {
        if (reloadSaved)
            _spriteSourcesScanned = false;

        if (IsDisposed || Disposing || _refreshSpritesPending || !IsHandleCreated)
            return;

        _refreshSpritesPending = true;

        BeginInvoke(() =>
        {
            _refreshSpritesPending = false;

            if (!IsDisposed && !Disposing && Visible)
                RefreshSpriteVisuals();
        });
    }

    /// <summary>Cancels an active sprite drag when the host switches or closes a document.</summary>
    public void CancelSpritePlacement()
    {
        _preview.CancelSpriteGesture();
        _spriteMove = null;
        ClearSpriteDrop();
    }

    private void WireSpritePlacement()
    {
        _preview.SpriteSelected += SelectPreviewSprite;
        _preview.HandleCreated += (_, _) => InvalidateSpriteOwners();

        _preview.SpriteMoved += (visual, position) =>
        {
            var gesture = _spriteMove;
            _spriteMove = null;

            if (gesture is { } move && move.Visual.SameInstance(visual) && Definition.Layers.Contains(visual.Layer) &&
                visual.Layer.Sprites.Contains(visual.Placement) && move.Geometry == new LayerPlacementGeometry(visual.Layer))
            {
                Document.Edit(visual.Placement, "Move sprite placement", () => visual.Placement.Position = position);
                RefreshSpriteVisuals();
            }
        };

        _preview.SpriteMoveCanceled += () => _spriteMove = null;

        VisibleChanged += (_, _) =>
        {
            if (Visible)
                InvalidateSpriteOwners(reloadSaved: true);
            else
                CancelSpritePlacement();
        };
    }

    private void AddSpritePreviewButtons(PaneToolStrip bar)
    {
        var show = new ToolStripButton("Show Sprites") { CheckOnClick = true, Checked = true };
        show.CheckedChanged += (_, _) => _preview.ShowSprites(show.Checked);
        bar.Items.Add(show);
        bar.SetCommandGlyph(show, ToolbarGlyphs.EditingCommand.Show, showText: true);

        bar.AddCommand(
            "Sprite Sources…",
            ToolbarGlyphs.EditingCommand.Import,
            (_, _) =>
            {
                using var dialog = new OpenFileDialog
                {
                    InitialDirectory = Document.BaseDirectory,
                    Filter = "Sprite sources (*.gspr;*.gaf)|*.gspr;*.gaf",
                    Multiselect = true,
                    Title = "Load saved sprite previews"
                };

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                foreach (var path in dialog.FileNames)
                    _explicitSpriteSources.Add(path);

                _spriteSourcesScanned = false;
                RefreshSpriteVisuals();
            },
            showText: true);

        var placements = new ToolStripDropDownButton("Placements");
        placements.DropDownOpening += (_, _) => PopulatePlacements(placements);
        bar.Items.Add(placements);
    }

    private ResourceAddress? SceneAddress()
    {
        var location = Document.PackedLocation;

        if (location is null && Document.FilePath is { } file)
            location = new AssetLocation(AssetTypes.SceneDefinition, file);

        return location is null || string.IsNullOrWhiteSpace(Definition.ID) ? null : new(location, Definition.ID);
    }

    private void ScanSavedSprites(string? root, IReadOnlyList<ISceneSpriteOwner> owners)
    {
        _spriteContentRoot = root;
        _spriteSourcesScanned = true;
        _spriteDiscoveryWarning = null;
        _savedSprites.Clear();
        _neighborArtwork.Clear();
        _neighborFiles = [];
        _spriteDiscoveryPackages.Clear();

        var authored = Definition.SpriteSources.Select(source =>
            AuthoringResourceResolver.SceneSpriteSource(source, Document.BaseDirectory).Location.Path).ToArray();
        IEnumerable<string> paths = _explicitSpriteSources.Concat(authored);

        if (root is not null && Directory.Exists(root))
        {
            try
            {
                _neighborFiles = Directory.GetFiles(root);
                paths = paths.Concat(_neighborFiles);
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                _spriteDiscoveryWarning = ex.Message;
            }
        }

        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            bool explicitSource = _explicitSpriteSources.Contains(path) || authored.Contains(path, StringComparer.OrdinalIgnoreCase);
            var packages = explicitSource ? _packages : _spriteDiscoveryPackages;

            try
            {
                var resources = Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".gspr" => new[] { new AuthoringResource(path, AssetTypes.SpriteDefinition) },
                    ".gaf" => packages.GetResources(path, AssetTypes.SpriteDefinition),
                    _ => []
                };

                foreach (var resource in resources)
                {
                    var address = new ResourceAddress(resource);

                    if (owners.Any(owner => Owns(owner, address)))
                        continue;

                    try
                    {
                        _savedSprites.TryAdd(address, new AuthoringResourceResolver(packages).LoadTemplates(resource));
                    }
                    catch (Exception ex) when (IsAuthoringException(ex))
                    {
                        _spriteDiscoveryWarning = ex.Message;
                    }
                }
            }
            catch (Exception ex) when (IsAuthoringException(ex) || ex is OperationCanceledException)
            {
                _spriteDiscoveryWarning = ex.Message;
            }
        }
    }

    private ResourceAddress? FindNeighborArtwork(AssetTypes type, string member)
    {
        if (!_neighborArtwork.TryGetValue(type, out var available))
        {
            available = [];
            _neighborArtwork.Add(type, available);
            string extension = type == AssetTypes.TilesheetDefinition ? ".gts" : ".gani";
            var resolver = new AuthoringResourceResolver(_spriteDiscoveryPackages);

            foreach (string path in _neighborFiles)
            {
                try
                {
                    var resources = Path.GetExtension(path).ToLowerInvariant() switch
                    {
                        ".gaf" => _spriteDiscoveryPackages.GetResources(path, type),
                        var candidate when candidate == extension => new[] { new AuthoringResource(path, type) },
                        _ => []
                    };

                    foreach (var resource in resources)
                        foreach (string identity in resolver.GetMembers(resource))
                            available.Add(new(resource, identity));
                }
                catch (Exception ex) when (IsAuthoringException(ex))
                {
                }
            }
        }

        var matches = available.Where(address => DefinitionReferenceQuery.MembersEqual(type, address.Member!, member))
            .ToArray();

        var loose = matches.Where(address => address.Location.AssetEntryName is null).ToArray();
        var preferred = loose.Length > 0 ? loose : matches;
        return preferred.Length == 1 ? preferred[0] : null;
    }

    private static bool Owns(ISceneSpriteOwner owner, ResourceAddress address) =>
        owner.Location is { } location &&
        new ResourceAddress(location) == address with { Member = null, FieldPath = null };

    private IReadOnlyList<ISceneSpriteOwner> LiveOwners() => _getSpriteOwners?.Invoke() ?? [];

    private IEnumerable<SpriteCandidate> Candidates(IReadOnlyList<ISceneSpriteOwner> owners)
    {
        foreach (var (address, members) in _savedSprites)
            if (!owners.Any(owner => Owns(owner, address)))
                foreach (var candidate in FromMembers(address.Location, members, null))
                    yield return candidate;

        foreach (var owner in owners)
            if (owner.Location is { } location)
                foreach (var candidate in FromMembers(location, owner.Definitions, owner))
                    yield return candidate;

        static IEnumerable<SpriteCandidate> FromMembers(
            AssetLocation location,
            IReadOnlyList<SpriteDefinition> definitions,
            ISceneSpriteOwner? owner) =>
            definitions.Select(member => new SpriteCandidate(new ResourceAddress(location, member.Key), member, owner));
    }

    private SpriteCandidate? FindTemplate(string key, IReadOnlyList<SpriteCandidate> candidates)
    {
        var source = Definition.SpriteSources.SingleOrDefault(item =>
            string.Equals(item.TemplateKey, key, StringComparison.OrdinalIgnoreCase));
        var address = source is null ? null : AuthoringResourceResolver.SceneSpriteSource(source, Document.BaseDirectory);
        var matches = candidates.Where(item => string.Equals(item.Member.Key, key, StringComparison.OrdinalIgnoreCase) &&
                                              (address is null || address == item.Address)).ToArray();

        if (matches.Length > 1)
            throw new InvalidDataException($"Multiple GSPR members claim template '{key}'. Select an exact GSPR source.");

        return matches.SingleOrDefault();
    }

    private void PopulatePlacements(ToolStripDropDownButton menu)
    {
        menu.DropDownItems.Clear();

        if (_selectedLayer is not { } layer)
            return;

        menu.DropDownItems.Add("New inline sprite", null, (_, _) =>
        {
            EditPlacement(layer, new() { Configuration = new() }, null, newInline: true);
        });

        var available = new ToolStripMenuItem("Place template");
        menu.DropDownItems.Add(available);
        var templates = Candidates(LiveOwners()).ToArray();

        foreach (var template in templates)
        {
            available.DropDownItems.Add(template.Address.ToString(), null, (_, _) =>
            {
                try
                {
                    Document.PlaceTemplate(layer, template.Address, PointF.Empty);
                    RefreshSpriteVisuals();
                }
                catch (Exception ex) when (IsAuthoringException(ex))
                {
                    UpdateSpriteStatus(ex.Message);
                }
            });
        }

        foreach (var placement in layer.Sprites)
        {
            var item = new ToolStripMenuItem(placement.Nickname ?? placement.TemplateKey ?? placement.Id.ToString());
            menu.DropDownItems.Add(item);
            item.DropDownItems.Add("Edit", null, (_, _) =>
            {
                SpriteCandidate? template = null;

                try
                {
                    if (placement.TemplateKey is { } key)
                        template = FindTemplate(key, templates);
                }
                catch (Exception ex) when (IsAuthoringException(ex))
                {
                    UpdateSpriteStatus(ex.Message);
                }

                EditPlacement(layer, placement, template?.Member);
            });
            item.DropDownItems.Add("Remove", null, (_, _) =>
            {
                Document.RemovePlacement(layer, placement);
                RefreshSpriteVisuals();
            });
        }
    }

    private void RefreshSpriteVisuals()
    {
        var owners = LiveOwners();
        var root = Document.BaseDirectory;

        if (!ReferenceEquals(_spriteScene, Definition))
        {
            CancelSpritePlacement();
            ClearPreviewSpriteSelection();
            _spriteScene = Definition;
            _spriteSourcesScanned = false;
        }

        var signature = Newtonsoft.Json.JsonConvert.SerializeObject(Definition.SpriteSources);

        if (_displayedSpriteSources != signature)
        {
            _displayedSpriteSources = signature;
            _spriteSourcesScanned = false;
        }

        _placementDiagnostics.Clear();
        var visuals = new List<SceneSpriteVisual>();

        try
        {
            if (!_spriteSourcesScanned || !string.Equals(root, _spriteContentRoot, StringComparison.OrdinalIgnoreCase))
                ScanSavedSprites(root, owners);

            var templates = Candidates(owners).ToArray();

            foreach (var layer in Definition.Layers)
            {
                foreach (var placement in layer.Sprites)
                {
                    try
                    {
                        var template = placement.TemplateKey is { } key ? FindTemplate(key, templates) : null;
                        var visual = CreateVisual(placement, layer, template);

                        foreach (var error in SpriteDefinitionValidator.ValidateConfiguration(visual.Sprite))
                            _placementDiagnostics.Add($"ERROR: Layer '{layer.ID}' placement '{placement.Nickname ?? placement.TemplateKey}': {error}");

                        if (visual.Artwork is null && (visual.Sprite.Frame is not null || visual.Sprite.AnimationKey is not null))
                            _placementDiagnostics.Add($"WARNING: Layer '{layer.ID}' placement '{placement.Nickname ?? placement.TemplateKey}' has unresolved artwork.");

                        if (visual.Sprite.Visible)
                            visuals.Add(visual);
                    }
                    catch (Exception ex) when (IsAuthoringException(ex))
                    {
                        _placementDiagnostics.Add("WARNING: " + ex.Message);
                    }
                }
            }
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            _spriteDiscoveryWarning = ex.Message;
        }

        _spriteVisuals = visuals;
        _selectedSprite = _spriteSelection is { } previous ? visuals.FirstOrDefault(previous.SameInstance) : null;
        _spriteSelection = _selectedSprite;
        _preview.SetSprites(visuals);
        _preview.SelectSprite(_selectedSprite);
        UpdateSpriteStatus();
        UpdateValidation();
    }

    private SceneSpriteVisual CreateVisual(SpritePlacementDefinition placement, SceneLayerDefinition layer, SpriteCandidate? template)
    {
        var settings = placement.Configuration ?? (template is not null
            ? placement.Overrides?.Apply(template.Member) ?? template.Member
            : throw new InvalidDataException($"Missing GSPR template '{placement.TemplateKey}' on layer '{layer.ID}'."));

        var art = _spriteArtwork.Find(
            template?.Address.Location,
            template?.Member,
            settings,
            _packages,
            FindTilesheet,
            FindAnimation,
            FindNeighborArtwork,
            out var initialFrameSize);
        return new(placement, settings, layer, art, initialFrameSize);
    }

    private bool SelectPreviewSprite(SceneSpriteVisual? visual)
    {
        _selectedSprite = _spriteSelection = visual;
        _spriteMove = visual is null ? null : (visual, new LayerPlacementGeometry(visual.Layer));
        UpdateSpriteStatus();
        return visual is not null;
    }

    private void ClearPreviewSpriteSelection()
    {
        _selectedSprite = _spriteSelection = null;
        _spriteMove = null;
        _preview.SelectSprite(null);
        UpdateSpriteStatus();
    }

    private void UpdateSpriteStatus(string? message = null)
    {
        _preview.SpriteStatus = message ?? _spriteDiscoveryWarning ?? _placementDiagnostics.FirstOrDefault() ?? (_selectedSprite is { } selected
            ? $"{selected.Placement.Nickname ?? selected.Placement.TemplateKey ?? "Inline sprite"}  {selected.Placement.Position}"
            : null);
        _preview.Invalidate();
    }

    private bool PlacementTargetIsCurrent(PlacementGesture gesture, bool requireSelection) =>
        !IsDisposed && !Disposing && Enabled && _preview.Visible && !_preview.HasGesture &&
        !Document.History.InTransaction && !Document.History.IsExecuting &&
        ReferenceEquals(Definition, gesture.Scene) && SceneAddress() == gesture.Target &&
        Definition.Layers.Contains(gesture.Layer) && gesture.Layer.Columns > 0 && gesture.Layer.Rows > 0 &&
        IsLayerVisibleInPreview(gesture.Layer) && new LayerPlacementGeometry(gesture.Layer) == gesture.Geometry &&
        (!requireSelection || ReferenceEquals(_selectedLayer, gesture.Layer));

    private SpriteCandidate? ResolveLiveSprite(SpriteTemplateDrag drag)
    {
        var owner = LiveOwners().SingleOrDefault(item => Owns(item, drag.Address));

        if (owner is null || !owner.CanPlace || !ReferenceEquals(owner.Session, drag.Session) || owner.Revision != drag.Revision)
            return null;

        var member = owner.Definitions.SingleOrDefault(item => string.Equals(item.Key, drag.Address.Member, StringComparison.OrdinalIgnoreCase));
        return member is null ? null : new(drag.Address, member, owner);
    }

    private bool SpriteOwnerIsCurrent(PlacementGesture gesture) =>
        !gesture.Data.IsImported
            ? gesture.Data.Payload is { } live && ResolveLiveSprite(live) is not null
            : gesture.ImportedOwner is { } local
                ? ResolveLiveSprite(local) is not null
                : !LiveOwners().Any(owner => Owns(owner, gesture.Data.Address));

    private SpriteCandidate? ResolveDraggedSprite(PlacementGesture gesture)
    {
        var data = gesture.Data;

        if (data.Payload is not { } drag)
            return null;

        if (!data.IsImported)
            return ResolveLiveSprite(drag);

        var address = drag.Address;

        if (address.Location.AssetType != AssetTypes.SpriteDefinition || string.IsNullOrWhiteSpace(address.Member) ||
            !SpriteOwnerIsCurrent(gesture))
            return null;

        var resolver = new AuthoringResourceResolver(_packages, gesture.Reads.Observe);
        var member = resolver.LoadTemplates(address.Resource).SingleOrDefault(item =>
            string.Equals(item.Key, address.Member, StringComparison.OrdinalIgnoreCase));

        if (member is null)
            return null;

        // A local editor remains authoritative for its live content and session guards.
        return gesture.ImportedOwner is { } owner ? ResolveLiveSprite(owner) : new(address, member, null);
    }

    private bool CommitSpritePlacement(PlacementGesture gesture, PointF position, bool requireSelection)
    {
        try
        {
            gesture.Reads.Verify();

            if (!PlacementTargetIsCurrent(gesture, requireSelection) ||
                ResolveDraggedSprite(gesture) is not { } template)
                return false;

            // A saved packed template can prompt for credentials while it is resolved.
            gesture.Reads.Verify();

            if (!PlacementTargetIsCurrent(gesture, requireSelection) || !SpriteOwnerIsCurrent(gesture))
                return false;

            var placement = Document.PlaceTemplate(gesture.Layer, template.Address, position);
            _spriteSelection = CreateVisual(placement, gesture.Layer, template);
            RefreshSpriteVisuals();
            return true;
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            UpdateSpriteStatus(ex.Message);
            return false;
        }
    }

    private void SpriteDragEnter(ResourceDragData<SpriteTemplateDrag> data, DragEventArgs e)
    {
        if (_preview.HasGesture || _preview.HasSpriteGesture || (e.AllowedEffect & DragDropEffects.Copy) == 0 ||
            _selectedLayer is not { } layer || !IsLayerVisibleInPreview(layer))
            return;

        try
        {
            var reads = data.BeginRead();
            var target = SceneAddress();
            var owner = data.IsImported ? LiveOwners().SingleOrDefault(item => Owns(item, data.Address)) : null;
            var guard = owner is null ? null : new SpriteTemplateDrag(data.Address, owner.Session, owner.Revision);
            var gesture = new PlacementGesture(data, reads, Definition, target, layer, new(layer), ImportedOwner: guard);

            if (target is not null)
                reads.Observe(target.Location.Path);

            if (ResolveDraggedSprite(gesture) is not { } template ||
                !PlacementTargetIsCurrent(gesture, requireSelection: true))
                return;

            var visual = CreateVisual(new() { TemplateKey = template.Member.Key }, layer, template);
            reads.Verify();

            if (!PlacementTargetIsCurrent(gesture, requireSelection: true) || !SpriteOwnerIsCurrent(gesture))
                return;

            _spriteDrop = gesture with { SavedTemplate = data.IsImported ? template : null };
            _dropSpriteVisual = visual;
            SpriteDragOver(e);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            UpdateSpriteStatus(ex.Message);
        }
    }

    private SceneSpriteVisual? _dropSpriteVisual;

    private bool SpriteDropPosition(PlacementGesture? gesture, DragEventArgs e, out PointF position)
    {
        const int AltKey = 32;
        position = default;

        try
        {
            if (gesture is null || !gesture.Data.Matches(ResourceDragData.Read(e.Data)) ||
                (e.AllowedEffect & DragDropEffects.Copy) == 0 ||
                !PlacementTargetIsCurrent(gesture, requireSelection: true) || !SpriteOwnerIsCurrent(gesture))
                return false;

            if (gesture.Data.IsImported)
            {
                gesture.Reads.Verify();

                if (gesture.SavedTemplate is null)
                    return false;
            }

            return _preview.TryGetSpriteDropPosition(
                gesture.Layer,
                new Point(e.X, e.Y),
                (e.KeyState & AltKey) == 0,
                out position);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            UpdateSpriteStatus(ex.Message);
            return false;
        }
    }

    private void SpriteDragOver(DragEventArgs e)
    {
        bool valid = SpriteDropPosition(_spriteDrop, e, out var position);
        _preview.SetSpriteGhost(valid ? _dropSpriteVisual : null, position);
        e.Effect = valid ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void SpriteDragDrop(DragEventArgs e)
    {
        var gesture = _spriteDrop;
        bool valid = SpriteDropPosition(gesture, e, out var position);
        ClearSpriteDrop();

        e.Effect = valid && CommitSpritePlacement(gesture!, position, requireSelection: true)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void ClearSpriteDrop()
    {
        if (_spriteDrop is null)
            return;

        _spriteDrop = null;
        _dropSpriteVisual = null;
        _preview.SetSpriteGhost(null);
        UpdateSpriteStatus();
    }

    private void DisposeSpritePreview()
    {
        CancelSpritePlacement();
        _spriteArtwork.Dispose();
        _spriteDiscoveryPackages.Dispose();
    }
}
