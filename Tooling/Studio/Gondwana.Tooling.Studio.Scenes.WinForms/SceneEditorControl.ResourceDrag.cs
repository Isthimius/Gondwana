using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private sealed record ResourceHover(
        ResourceDragData Data,
        SceneDefinition Scene,
        SceneLayerDefinition Layer,
        string? FilePath,
        AssetLocation? PackedLocation,
        Rectangle? Selection);

    private sealed record DropAssignment(
        SceneFrameDefinition Frame,
        TilesheetDefinition? Tilesheet,
        AnimationDefinition? Animation)
    {
        internal bool Matches(SceneLayerTileDefinition? tile) =>
            tile is not null && SceneDocument.FramesMatch(tile.Frame, Frame) &&
            (Animation is null
                ? tile.AnimationKey is null
                : tile.AnimationKey == Animation.Key && tile.EnableAnimator && tile.StartAnimation);
    }

    private ResourceHover? _resourceHover;
    private string? _resourceDropError;

    private void WireResourceDragDrop()
    {
        _sourceFrames.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is ListViewItem item && CreateSourceFrameDrag(item) is { } payload)
                _sourceFrames.DoDragDrop(new ResourceDragData<TilesheetFrameDrag>(payload), DragDropEffects.Copy);
        };

        AnimationTree.ItemDrag += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.Item is not TreeNode { Tag: SceneAnimationSource source })
                return;

            var payload = new AnimationDrag(new ResourceAddress(source.Resource, source.Definition.Key));
            AnimationTree.DoDragDrop(new ResourceDragData<AnimationDrag>(payload), DragDropEffects.Copy);
        };

        _animationBrowser.FrameDragged += DragAnimationFrame;

        _structure.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is TreeNode { Tag: SceneLayerDefinition layer } &&
                CreateSceneLayerDrag(layer) is { } payload)
                _structure.DoDragDrop(new ResourceDragData<SceneLayerDrag>(payload), DragDropEffects.Copy);
        };

        _preview.AllowDrop = true;
        _preview.DragEnter += ResourceDragEnter;
        _preview.DragOver += ResourceDragOver;
        _preview.DragLeave += (_, _) => ClearResourceDrop();
        _preview.DragDrop += ResourceDragDrop;
        _selectionPreview.AllowDrop = true;
        _selectionPreview.DragEnter += ResourceDragEnter;
        _selectionPreview.DragOver += ResourceDragOver;
        _selectionPreview.DragLeave += (_, _) => ClearResourceDrop();
        _selectionPreview.DragDrop += ResourceDragDrop;

        SourcePaneDrop.Attach(
            _sourceBrowser,
            AssetTypes.TilesheetDefinition,
            _packages,
            CaptureSourceDropTarget,
            ImportTilesheetSourceDrop,
            SetResourceDropError,
            acceptsWholeFile: true);
        SourcePaneDrop.Attach(
            _animationBrowser,
            AssetTypes.AnimationDefinition,
            _packages,
            CaptureSourceDropTarget,
            ImportAnimationSourceDrop,
            SetResourceDropError,
            acceptsWholeFile: true);
    }

    private Func<bool> CaptureSourceDropTarget()
    {
        var definition = Definition;
        var filePath = Document.FilePath;
        var packedLocation = Document.PackedLocation;
        long sources = Document.PreviewRevision;

        return () => !IsDisposed && !Disposing && Enabled && !_preview.HasGesture &&
                     !_preview.HasSpriteGesture && !Document.History.InTransaction && !Document.History.IsExecuting &&
                     ReferenceEquals(definition, Definition) && filePath == Document.FilePath &&
                     ReferenceEquals(packedLocation, Document.PackedLocation) && sources == Document.PreviewRevision;
    }

    private bool ImportTilesheetSourceDrop(
        ResourceAddress address,
        AuthoringResourceResolver resolver,
        Func<bool> ready)
    {
        var resource = address.Resource;
        IReadOnlyList<string> additions;

        if (address.Member is { } member)
        {
            if (!NeedsSource(address))
                return false;

            resolver.LoadValidatedTilesheet(address);
            additions = [member];
        }
        else
        {
            var sheets = resolver.LoadTilesheets(resource).ToDictionary(sheet => sheet.Name, StringComparer.Ordinal);
            var selected = ResourceDragItemPicker.ChooseSourceMembers(this, resource.AssetType, sheets.Keys.ToArray());
            additions = selected.Where(key => NeedsSource(address with { Member = key })).ToArray();

            foreach (string key in additions)
                resolver.ValidateTilesheetImage(resource, sheets[key]);
        }

        if (additions.Count == 0 || !ready())
            return false;

        using var transaction = Document.History.BeginTransaction(
            additions.Count == 1 ? "Add tilesheet source" : "Add tilesheet sources");

        foreach (string key in additions)
        {
            if (resource.EntryName is { } entry)
                Document.AddPackedTilesheetSource(key, resource.Path, entry);
            else
                Document.SetLooseTilesheetSource(key, resource.Path);
        }

        transaction.Commit();
        return true;
    }

    private bool ImportAnimationSourceDrop(ResourceAddress address, AuthoringResourceResolver resolver, Func<bool> ready)
    {
        var resource = address.Resource;
        IReadOnlyList<string> keys;

        if (address.Member is { } member)
        {
            if (!NeedsSource(address))
                return false;

            keys = [resolver.LoadAnimation(resource, member).Key];
        }
        else
        {
            keys = ResourceDragItemPicker.ChooseSourceMembers(this, resource.AssetType, resolver.GetMembers(resource));
        }

        if (keys.Count == 0 || !ready())
            return false;

        var additions = keys.Where(key => NeedsSource(address with { Member = key })).ToArray();

        if (additions.Length == 0)
            return false;

        using var transaction = Document.History.BeginTransaction(
            additions.Length == 1 ? "Add animation source" : "Add animation sources");

        foreach (string key in additions)
        {
            if (resource.EntryName is { } entry)
                Document.AddPackedAnimationSource(key, resource.Path, entry);
            else
                Document.SetLooseAnimationSource(key, resource.Path);
        }

        transaction.Commit();
        return true;
    }

    internal static TilesheetFrameDrag? CreateSourceFrameDrag(ListViewItem item) =>
        item.Tag is FrameTag frame
            ? new(
                new ResourceAddress(frame.Source.Resource, frame.Source.Definition.Name),
                frame.Region.Name,
                frame.X,
                frame.Y)
            : null;

    internal SceneLayerDrag? CreateSceneLayerDrag(SceneLayerDefinition layer)
    {
        if (Document.IsDirty || !Definition.Layers.Contains(layer) ||
            string.IsNullOrWhiteSpace(Definition.ID) || string.IsNullOrWhiteSpace(layer.ID))
            return null;

        var location = Document.PackedLocation;

        if (location is null && Document.FilePath is { } path)
            location = new AssetLocation(AssetTypes.SceneDefinition, path);

        return location is null ? null : new(new ResourceAddress(location, Definition.ID), layer.ID);
    }

    private static ResourceDragData? GetResourceData(DragEventArgs e) =>
        (e.AllowedEffect & DragDropEffects.Copy) == 0
            ? null
            : ResourceDragData.Read(e.Data) switch
            {
                ResourceDragData<TilesheetFrameDrag> { CanResolvePayload: true } frame => frame,
                ResourceDragData<AnimationDrag> animation => animation,
                _ => null
            };

    private void ResourceDragEnter(object? sender, DragEventArgs e)
    {
        CancelSpriteClickPlacement();
        ClearResourceDrop();
        e.Effect = DragDropEffects.None;

        if (ResourceDragData.Read(e.Data) is ResourceDragData<SpriteTemplateDrag> sprite)
        {
            if (ReferenceEquals(sender, _preview))
                SpriteDragEnter(sprite, e);

            return;
        }

        if (_preview.HasSpriteGesture || _preview.HasGesture || _selectedLayer is not { } layer ||
            GetResourceData(e) is not { } data)
            return;

        try
        {
            var address = data.Address;

            var type = data is ResourceDragData<TilesheetFrameDrag>
                ? AssetTypes.TilesheetDefinition
                : AssetTypes.AnimationDefinition;

            if (address.Location.AssetType != type)
                throw new InvalidDataException("Drag a specific saved tilesheet frame or animation member.");

            // Authentication and member selection happen on release.
            if (address.Member is not null)
                NeedsSource(address);

            data.BeginRead();

            _resourceHover = new(
                data,
                Definition,
                layer,
                Document.FilePath,
                Document.PackedLocation,
                ReferenceEquals(sender, _selectionPreview) ? _selectedCells : null);

            SetResourceDropError(null);
            ResourceDragOver(sender, e);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            SetResourceDropError(ex.Message);
        }
    }

    private void ResourceDragOver(object? sender, DragEventArgs e)
    {
        if (ResourceDragData.Read(e.Data) is ResourceDragData<SpriteTemplateDrag>)
        {
            e.Effect = DragDropEffects.None;

            if (ReferenceEquals(sender, _preview))
                SpriteDragOver(e);

            return;
        }

        bool valid = TryGetDropCell(_resourceHover, e, out var cell);
        _preview.SetResourceDropCell(valid ? _resourceHover!.Layer : null, cell);
        e.Effect = valid ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private bool TryGetDropCell(ResourceHover? hover, DragEventArgs e, out Point cell)
    {
        cell = default;

        bool valid = hover is not null && hover.Data.Matches(GetResourceData(e)) &&
                     !IsDisposed && !Disposing && Enabled && !_preview.HasGesture && !_preview.HasSpriteGesture &&
                     !Document.History.InTransaction && !Document.History.IsExecuting &&
                     ReferenceEquals(Definition, hover.Scene) && ReferenceEquals(_selectedLayer, hover.Layer) &&
                     ReferenceEquals(_structure.SelectedNode?.Tag, hover.Layer) && Definition.Layers.Contains(hover.Layer) &&
                     Document.FilePath == hover.FilePath && ReferenceEquals(Document.PackedLocation, hover.PackedLocation);

        if (!valid || hover is null)
            return false;

        if (hover.Selection is not { } selection)
            return _preview.TryGetResourceDropCell(hover.Layer, new Point(e.X, e.Y), out cell);

        cell = selection.Location;
        return selection.Width > 0 && selection.Height > 0 && selection == _selectedCells &&
               new Rectangle(0, 0, hover.Layer.Columns, hover.Layer.Rows).Contains(selection) &&
               IsLayerVisibleInPreview(hover.Layer) && _selectionPreview.Visible && _selectionPreview.Enabled &&
               _selectionPreview.ClientRectangle.Contains(_selectionPreview.PointToClient(new Point(e.X, e.Y)));
    }

    private void ClearResourceDrop()
    {
        _resourceHover = null;
        _preview.SetResourceDropCell(null);
        ClearSpriteDrop();
    }

    private void ResourceDragDrop(object? sender, DragEventArgs e)
    {
        if (ResourceDragData.Read(e.Data) is ResourceDragData<SpriteTemplateDrag>)
        {
            e.Effect = DragDropEffects.None;

            if (ReferenceEquals(sender, _preview))
                SpriteDragDrop(e);

            return;
        }

        var hover = _resourceHover;
        bool valid = TryGetDropCell(hover, e, out var cell);
        ClearResourceDrop();
        e.Effect = DragDropEffects.None;

        if (!valid || hover is null)
            return;

        long beforeSources = Document.PreviewRevision;
        bool previewsCurrent = ReferenceEquals(_displayedDefinition, Definition) && _displayedSources == beforeSources;
        IDisposable? newPreview = null;
        bool committed = false;

        try
        {
            var reads = hover.Data.BeginRead();
            var resolver = new AuthoringResourceResolver(_packages, reads.Observe);

            if (hover.Data.Resolve(this, resolver) is not { } payload ||
                !TryGetDropCell(hover, e, out var selectedCell) || selectedCell != cell ||
                Document.PreviewRevision != beforeSources)
                return;

            var address = payload.Address;
            var assignment = ResolveDropAssignment(payload, resolver);
            bool needsSource = NeedsSource(address);

            if (!TryGetDropCell(hover, e, out var currentCell) || currentCell != cell ||
                Document.PreviewRevision != beforeSources)
                return;

            var cells = hover.Selection ?? new Rectangle(cell, new Size(1, 1));

            if (!needsSource && SelectionMatchesDrop(hover.Layer.Tiles, cells, assignment.Matches))
                return;

            if (!ConfirmArea((long)cells.Width * cells.Height))
                return;

            if (previewsCurrent)
                newPreview = PrepareDropPreview(address.Resource, assignment);

            // Resolving an archive can ask for credentials and pump messages.
            // Recheck every dependency used by validation, along with the drop target.
            reads.Verify();

            if (!TryGetDropCell(hover, e, out currentCell) || currentCell != cell || Document.PreviewRevision != beforeSources)
                return;

            Action<SceneLayerTileDefinition> apply = assignment.Animation is { } animation
                ? AnimationAssignment(animation.Key, assignment.Frame)
                : FrameAssignment(assignment.Frame);

            const string description = "Drop scene resource";

            using (var transaction = Document.History.BeginTransaction(description))
            {
                if (needsSource)
                    RegisterDropSource(address.Resource, assignment);

                foreach (var target in RectangleCells(cells))
                    Document.EditTile(
                        hover.Layer,
                        target.X,
                        target.Y,
                        description,
                        apply);

                transaction.Commit();
            }

            committed = true;
            e.Effect = DragDropEffects.Copy;

            // The scheduled history refresh can reuse the previews that match this
            // source list. Only the dropped member needed a new preview.
            if (previewsCurrent && ReferenceEquals(Definition, hover.Scene))
            {
                var prepared = newPreview;
                newPreview = null;
                InstallDropPreview(prepared);
                _displayedSources = Document.PreviewRevision;
            }

            SetResourceDropError(null);

            if (_structureSpriteSelection is not null)
                SelectLayerNode(hover.Layer);

            if (hover.Selection is null)
                SetSelectedTile(hover.Layer, cell.X, cell.Y);
            else
                RefreshSelectionProperties();

            (hover.Selection is null ? (Control)_preview : _selectionPreview).Focus();
        }
        catch (OperationCanceledException) when (!committed)
        {
        }
        catch (Exception ex) when (!committed && IsAuthoringException(ex))
        {
            SetResourceDropError(ex.Message);
        }
        finally
        {
            newPreview?.Dispose();
        }
    }

    internal static bool SelectionMatchesDrop(
        IEnumerable<SceneLayerTileDefinition> tiles,
        Rectangle cells,
        Func<SceneLayerTileDefinition, bool> matches)
    {
        long remaining = (long)cells.Width * cells.Height;

        if (remaining == 0)
            return true;

        var seen = new HashSet<Point>();

        // Match FindTile's first-entry semantics without scanning the sparse list
        // for every cell or visiting empty cells before the large-edit prompt.
        foreach (var tile in tiles)
        {
            var cell = new Point(tile.X, tile.Y);

            if (!cells.Contains(cell) || !seen.Add(cell))
                continue;

            if (!matches(tile))
                return false;

            if (--remaining == 0)
                return true;
        }

        return false;
    }

    private DropAssignment ResolveDropAssignment(IAuthoringResourceDrag payload, AuthoringResourceResolver resolver)
    {
        if (payload is TilesheetFrameDrag drag)
        {
            var region = resolver.ResolveTilesheetFrame(drag, out var definition);

            return new(
                new SceneFrameDefinition
                {
                    Tilesheet = definition.Name,
                    RegionName = region.Name,
                    XTile = drag.X,
                    YTile = drag.Y
                },
                definition,
                null);
        }

        var animation = resolver.ResolveAnimation((AnimationDrag)payload, DeclaredTilesheet);
        return new(SceneAnimationSource.FirstPreviewFrame(animation)!, null, animation);
    }

    private bool NeedsSource(ResourceAddress address)
    {
        var existing = address.Location.AssetType == AssetTypes.TilesheetDefinition
            ? DeclaredTilesheet(address.Member!)
            : DeclaredAnimation(address.Member!);

        if (existing is not null && existing != address with { FieldPath = null })
            throw new InvalidDataException($"'{address.Member}' is already registered from a different source.");

        return existing is null;
    }

    private ResourceAddress? DeclaredTilesheet(string name) => DeclaredAddress(
        Definition.TilesheetSources.Where(source => source.Tilesheet == name),
        name,
        source => source.Kind switch
        {
            SceneTilesheetSourceKind.LooseDefinitionFile =>
                new AssetLocation(AssetTypes.TilesheetDefinition, Document.ResolveReferencePath(source.GtsPath!)),
            SceneTilesheetSourceKind.PackedDefinitionFile when !string.IsNullOrWhiteSpace(source.AssetEntryName) =>
                new AssetLocation(
                    AssetTypes.TilesheetDefinition,
                    Document.ResolveReferencePath(source.AssetsFilePath!),
                    source.AssetEntryName),
            _ => throw new InvalidDataException($"'{name}' has an incomplete GTS source reference.")
        });

    private ResourceAddress? DeclaredAnimation(string key) => DeclaredAddress(
        Definition.AnimationSources.Where(source => !source.IsStateMachine && string.Equals(
            source.AnimationKey,
            key,
            StringComparison.OrdinalIgnoreCase)),
        key,
        source => source.Kind switch
        {
            SceneAnimationSourceKind.LooseDefinitionFile =>
                new AssetLocation(AssetTypes.AnimationDefinition, Document.ResolveReferencePath(source.GaniPath!)),
            SceneAnimationSourceKind.PackedDefinitionFile when !string.IsNullOrWhiteSpace(source.AssetEntryName) =>
                new AssetLocation(
                    AssetTypes.AnimationDefinition,
                    Document.ResolveReferencePath(source.AssetsFilePath!),
                    source.AssetEntryName),
            _ => throw new InvalidDataException($"'{key}' has an incomplete GANI source reference.")
        });

    private static ResourceAddress? DeclaredAddress<T>(
        IEnumerable<T> matches,
        string member,
        Func<T, AssetLocation> location)
    {
        using var sources = matches.GetEnumerator();

        if (!sources.MoveNext())
            return null;

        var first = sources.Current;

        if (sources.MoveNext())
            throw new InvalidDataException($"Multiple sources are registered for '{member}'.");

        return new(location(first), member);
    }

    private void RegisterDropSource(AuthoringResource resource, DropAssignment assignment)
    {
        if (assignment.Animation is { } animation)
        {
            if (resource.EntryName is { } entry)
                Document.AddPackedAnimationSource(animation.Key, resource.Path, entry);
            else
                Document.SetLooseAnimationSource(animation.Key, resource.Path);
        }
        else if (resource.EntryName is { } entry)
            Document.AddPackedTilesheetSource(assignment.Frame.Tilesheet, resource.Path, entry);
        else
            Document.SetLooseTilesheetSource(assignment.Frame.Tilesheet, resource.Path);
    }

    private IDisposable? PrepareDropPreview(AuthoringResource resource, DropAssignment assignment)
    {
        if (assignment.Animation is { } animation)
        {
            var cached = FindAnimation(animation.Key);

            if (cached is null || cached.Diagnostics.Count != 0 || cached.Tilesheets.Any(sheet => !sheet.IsCurrent(_packages)) ||
                AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [cached.Definition] }) !=
                AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [animation] }))
                return new SceneAnimationSource(resource, animation, _packages);
        }

        if (assignment.Tilesheet is { } sheet)
        {
            var cached = FindTilesheet(sheet.Name);

            if (cached is null || !cached.IsCurrent(_packages) ||
                TilesheetDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [cached.Definition] }) !=
                TilesheetDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [sheet] }))
                return new SceneTilesheetSource(resource, sheet, _packages);
        }

        return null;
    }

    private void InstallDropPreview(IDisposable? preview)
    {
        if (preview is null)
            return;

        _restoringSourceSelection = true;

        try
        {
            DetachSceneArtwork();

            if (preview is SceneTilesheetSource sheet)
            {
                var cached = FindTilesheet(sheet.Definition.Name);

                var selectedFrame = _sourceBrowser.SelectedFrameTag is FrameTag frame &&
                                    ReferenceEquals(frame.Source, cached)
                    ? frame
                    : (FrameTag?)null;

                if (cached is not null)
                {
                    if (_sourceTree.SelectedNode?.Tag is RegionTag region && ReferenceEquals(region.Source, cached))
                        _sourceBrowser.ShowRegion(null);

                    _tilesheetSources.Remove(cached);

                    var oldNode = _sourceTree.Nodes.Cast<TreeNode>()
                        .FirstOrDefault(node => ReferenceEquals(node.Tag, cached));

                    oldNode?.Remove();
                    cached.Dispose();
                }

                _tilesheetSources.Add(sheet);
                var node = CreateTilesheetSourceNode(sheet);

                int index = _sourceTree.Nodes.Cast<TreeNode>().TakeWhile(existing =>
                    StringComparer.OrdinalIgnoreCase.Compare(
                        ((SceneTilesheetSource)existing.Tag!).Definition.Name,
                        sheet.Definition.Name) <= 0).Count();

                _sourceTree.Nodes.Insert(index, node);
                node.Expand();

                if (selectedFrame is { } selection)
                    RestoreDropFrameSelection(node, selection);

                var declaration =
                    Definition.TilesheetSources.FirstOrDefault(source => source.Tilesheet == sheet.Definition.Name);

                if (declaration is not null)
                    _declaredSourceDiagnostics.Remove(declaration);
            }
            else if (preview is SceneAnimationSource animation)
            {
                var cached = FindAnimation(animation.Definition.Key);

                bool wasSelected = cached is not null && ReferenceEquals(_animationBrowser.SelectedSource, cached);

                if (cached is not null)
                {
                    _animationSources.Remove(cached);
                    cached.Dispose();
                }

                _animationSources.Add(animation);
                RefreshAnimationList();

                if (wasSelected)
                    SelectAnimation(animation);

                var declaration = Definition.AnimationSources.FirstOrDefault(source => !source.IsStateMachine &&
                    string.Equals(source.AnimationKey, animation.Definition.Key, StringComparison.OrdinalIgnoreCase));

                if (declaration is not null)
                    _declaredSourceDiagnostics.Remove(declaration);
            }
        }
        finally
        {
            _restoringSourceSelection = false;
            UpdatePaintSourceLabel();

            // Even a tile-only transaction can install different pixels at the same address.
            // Merge the physical replacement into the same completion as history replay.
            QueueEditCompletion(EventArgs.Empty);
        }
    }

    private void RestoreDropFrameSelection(TreeNode root, FrameTag selection)
    {
        var regionNode = root.Nodes.Cast<TreeNode>().FirstOrDefault(node => node.Tag is RegionTag tag &&
                                                                            string.Equals(
                                                                                tag.Region.Name,
                                                                                selection.Region.Name,
                                                                                StringComparison.OrdinalIgnoreCase));

        if (regionNode?.Tag is not RegionTag region)
            return;

        var (columns, rows) = TilesheetDefinitionValidator.GridSize(region.Region);

        if (selection.X >= columns || selection.Y >= rows)
            return;

        _sourceTree.SelectedNode = regionNode;
        regionNode.EnsureVisible();
        _sourceBrowser.SelectFrame(selection.X, selection.Y);
    }

    private void SetResourceDropError(string? error)
    {
        if (IsDisposed || Disposing || _resourceDropError == error)
            return;

        _resourceDropError = error;
        UpdateValidation();
    }
}
