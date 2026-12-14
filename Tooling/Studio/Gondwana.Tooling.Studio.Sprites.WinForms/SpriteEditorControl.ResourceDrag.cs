using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private sealed record ResourceHover(
        ResourceDragData Data,
        Control Surface,
        SpriteDefinition Definition,
        SpriteDefinition? PreviewSprite,
        string? FilePath,
        AssetLocation? PackedLocation);

    private ResourceHover? _resourceHover;
    private string? _resourceDropError;

    /// <summary>Creates a drag for a template in the active saved GSPR document.</summary>
    public SpriteTemplateDrag? CreateTemplateDrag(SpriteDefinition sprite)
    {
        if (Document.Location is not { } location || !Document.Definitions.Contains(sprite))
            return null;

        return new(
            new ResourceAddress(location, sprite.Key),
            Document,
            Document.Revision);
    }

    private void WireResourceDragDrop()
    {
        _animationBrowser.FrameDragged += (animation, frame) =>
        {
            if (CreateAnimationFrameDrag(animation, frame) is { } payload)
                _animationBrowser.DoDragDrop(new ResourceDragData<TilesheetFrameDrag>(payload), DragDropEffects.Copy);
        };

        _sourceFrames.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is ListViewItem item &&
                CreateSourceFrameDrag(item) is { } payload)
                _sourceFrames.DoDragDrop(new ResourceDragData<TilesheetFrameDrag>(payload), DragDropEffects.Copy);
        };

        var surface = _preview.DropSurface;
        surface.AllowDrop = true;
        surface.DragEnter += ResourceDragEnter;
        surface.DragOver += ResourceDragOver;
        surface.DragLeave += (_, _) => ClearResourceDrop();
        surface.DragDrop += ResourceDragDrop;

        SourcePaneDrop.Attach(
            _sourceBrowser,
            AssetTypes.TilesheetDefinition,
            _packages,
            CaptureSourceDropTarget,
            ImportTilesheetDrop,
            SetResourceDropError);

        SourcePaneDrop.Attach(
            _animationBrowser,
            AssetTypes.AnimationDefinition,
            _packages,
            CaptureSourceDropTarget,
            ImportAnimationDrop,
            SetResourceDropError);
    }

    private ToolStripControlHost CreateTemplateDragHandle()
    {
        var label = new Label { Text = "Drag template", AutoSize = true, Cursor = Cursors.Hand };
        var image = ToolingIconResources.TryCreateBitmap(
            IconProvider.Icons8,
            ToolingIconResources.SpriteFileName,
            ToolbarSizing.Pixels(16, label.DeviceDpi));

        if (image is not null)
        {
            Size textSize = label.GetPreferredSize(Size.Empty);
            label.AutoSize = false;
            label.Size = new Size(textSize.Width + image.Width + 6, Math.Max(textSize.Height, image.Height));
            label.Image = image;
            label.ImageAlign = ContentAlignment.MiddleLeft;
            label.TextAlign = ContentAlignment.MiddleRight;
            label.Disposed += (_, _) => image.Dispose();
        }

        var handle = new ToolStripControlHost(label)
        {
            Name = "DragTemplate",
            ToolTipText = "Save the GSPR, then drag the selected template into a scene."
        };

        if (image is not null)
        {
            handle.AutoSize = false;
            handle.Size = label.Size;
        }

        Point? start = null;
        SpriteDefinition? candidate = null;

        label.MouseDown += (_, e) =>
        {
            candidate = e.Button == MouseButtons.Left ? SelectedTemplate : null;
            start = candidate is null ? null : e.Location;
            label.Capture = candidate is not null;
        };
        label.MouseUp += (_, _) => start = null;
        label.MouseCaptureChanged += (_, _) =>
        {
            if (!label.Capture)
                start = null;
        };
        label.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || start is not { } origin || candidate is not { } sprite)
                return;

            var size = SystemInformation.DragSize;

            if (new Rectangle(origin.X - size.Width / 2, origin.Y - size.Height / 2, size.Width, size.Height)
                .Contains(e.Location))
                return;

            start = null;
            label.Capture = false;

            if (!ReferenceEquals(sprite, SelectedTemplate) || !CommitEdits())
                return;

            if (CreateTemplateDrag(sprite) is { } drag)
                label.DoDragDrop(
                    new ResourceDragData<SpriteTemplateDrag>(drag, allowSavedTemplateTransfer: !Document.IsDirty),
                    DragDropEffects.Copy);
            else
                SetResourceDropError("Save the GSPR document before dragging it into a scene.");
        };
        return handle;
    }

    private Func<bool> CaptureSourceDropTarget()
    {
        var definition = Document.Definition;
        var filePath = Document.FilePath;
        var packedLocation = Document.PackedLocation;
        string sources = DropSourceSignature();

        return () => !IsDisposed && !Disposing && Enabled &&
                     !Document.History.InTransaction && !Document.History.IsExecuting &&
                     ReferenceEquals(definition, Document.Definition) && filePath == Document.FilePath &&
                     ReferenceEquals(packedLocation, Document.PackedLocation) && sources == DropSourceSignature();
    }

    private bool ImportTilesheetDrop(
        ResourceAddress address,
        AuthoringResourceResolver resolver,
        Func<bool> ready)
    {
        if (!NeedsDropSource(address))
            return false;

        var definition = Document.Definition;
        bool previewsCurrent = ReferenceEquals(_historyDefinition, definition) &&
                               _historySources.SequenceEqual(CurrentSources());
        var sheet = resolver.LoadValidatedTilesheet(address);
        SpriteTilesheetSource? prepared = null;

        try
        {
            if (previewsCurrent && !_sources.Any(source => MatchesPreview(source, address, sheet)))
                prepared = new SpriteTilesheetSource(address.Resource, sheet, _packages);

            if (!ready() || !NeedsDropSource(address))
                return false;

            using (var edit = Document.History.BeginTransaction("Add tilesheet source"))
            {
                RegisterDropSource(address);
                edit.Commit();
            }

            if (previewsCurrent && ReferenceEquals(Document.Definition, definition))
            {
                if (prepared is not null)
                {
                    var source = prepared;
                    prepared = null;
                    InstallTilesheetPreview(source);
                }

                RememberDisplayedSources();

                if (_sources.FirstOrDefault(source =>
                        new ResourceAddress(source.Resource, source.Definition.Name) == address with { FieldPath = null })
                    is { } imported)
                    SelectTilesheetRoot(imported);

                RefreshSelection();
            }

            return true;
        }
        finally
        {
            prepared?.Dispose();
        }
    }

    private static ResourceDragData? ResourceData(DragEventArgs e) =>
        (e.AllowedEffect & DragDropEffects.Copy) == 0
            ? null
            : ResourceDragData.Read(e.Data) switch
            {
                ResourceDragData<TilesheetFrameDrag> frame when frame.CanResolvePayload &&
                    frame.Address.Location.AssetType == AssetTypes.TilesheetDefinition => frame,
                ResourceDragData<AnimationDrag> animation when animation.Address.Location.AssetType ==
                                                               AssetTypes.AnimationDefinition => animation,
                _ => null
            };

    private void ResourceDragEnter(object? sender, DragEventArgs e)
    {
        ClearResourceDrop();
        e.Effect = DragDropEffects.None;

        if (sender is not Control surface || ResourceData(e) is not { } data)
            return;

        try
        {
            data.BeginRead();

            if (data.Address.Member is not null)
                NeedsDropSource(data.Address);

            SetResourceDropError(null);

            _resourceHover = new(
                data,
                surface,
                Document.Definition,
                SelectedTemplate,
                Document.FilePath,
                Document.PackedLocation);

            ResourceDragOver(sender, e);
        }
        catch (Exception ex) when (IsDropException(ex))
        {
            SetResourceDropError(ex.Message);
        }
    }

    private SpriteDefinition? DropTarget(ResourceHover? hover, object? sender, DragEventArgs e)
    {
        if (hover is null || !hover.Data.Matches(ResourceData(e)) || !ReferenceEquals(sender, hover.Surface) ||
            IsDisposed || Disposing || !Enabled || !hover.Surface.Visible || Document.History.InTransaction ||
            Document.History.IsExecuting ||
            !ReferenceEquals(Document.Definition, hover.Definition) || Document.FilePath != hover.FilePath ||
            !ReferenceEquals(Document.PackedLocation, hover.PackedLocation))
            return null;

        var point = hover.Surface.PointToClient(new Point(e.X, e.Y));

        if (!hover.Surface.ClientRectangle.Contains(point))
            return null;

        var sprite = ReferenceEquals(SelectedTemplate, hover.PreviewSprite) ? hover.PreviewSprite : null;

        return sprite is not null && ReferenceEquals(hover.Definition, sprite) ? sprite : null;
    }

    private void ResourceDragOver(object? sender, DragEventArgs e)
    {
        var sprite = DropTarget(_resourceHover, sender, e);

        _preview.ShowDropTarget(
            sprite is not null && ReferenceEquals(sender, _preview.DropSurface)
                ? sprite.Key
                : null);

        e.Effect = sprite is null ? DragDropEffects.None : DragDropEffects.Copy;
    }

    private void ClearResourceDrop()
    {
        _resourceHover = null;

        if (IsDisposed || Disposing)
            return;

        _preview.ShowDropTarget(null);
    }

    private void ResourceDragDrop(object? sender, DragEventArgs e)
    {
        var hover = _resourceHover;
        var sprite = DropTarget(hover, sender, e);
        ClearResourceDrop();
        e.Effect = DragDropEffects.None;

        if (hover is null || sprite is null)
            return;

        var sourcesBefore = CurrentSources();
        string sourceSignature = DropSourceSignature();

        bool previewsCurrent = ReferenceEquals(_historyDefinition, Document.Definition) &&
                               _historySources.SequenceEqual(sourcesBefore);

        var preparedSheets = new List<SpriteTilesheetSource>();
        var animationSheets = new List<SpriteTilesheetSource>();
        bool committed = false;

        try
        {
            var reads = hover.Data.BeginRead();
            var resolver = new AuthoringResourceResolver(_packages, reads.Observe);

            if (hover.Data.Resolve(this, resolver) is not { } payload || !SameTarget())
                return;

            var address = payload.Address;
            bool needsSource = NeedsDropSource(address);
            var validatedSheets = new List<(ResourceAddress Address, TilesheetDefinition Sheet)>();
            SpriteFrameDefinition? frame = null;
            AnimationDefinition? animation = null;
            bool changes;

            switch (payload)
            {
                case TilesheetFrameDrag drag:
                    var region = resolver.ResolveTilesheetFrame(drag, out var sheet);
                    validatedSheets.Add((address, sheet));

                    frame = new SpriteFrameDefinition
                    { Tilesheet = sheet.Name, RegionName = region.Name, XTile = drag.X, YTile = drag.Y };

                    changes = !SpriteDocument.FramesMatch(sprite.Frame, frame);
                    break;
                case AnimationDrag drag:
                    animation = resolver.ResolveAnimation(
                        drag,
                        DeclaredTilesheet,
                        (sheetAddress, definition) =>
                            validatedSheets.Add((sheetAddress, definition)));

                    changes = sprite.AnimationKey != animation.Key;
                    break;
                default:
                    return;
            }

            if (!SameTarget())
                return;

            // Preview construction can read images too. Prepare it before the final
            // validation so callbacks cannot invalidate an already committed edit.
            bool replaceAnimation = false;

            if (previewsCurrent)
            {
                var ownedSheets = animation is null
                    ? []
                    : validatedSheets.Where(item =>
                        animation.TilesheetSources.Any(source => source.Tilesheet == item.Sheet.Name)).ToArray();

                replaceAnimation = animation is not null && (NeedsAnimationPreview(animation) ||
                                                             ownedSheets.Any(item =>
                                                                 !_animationTilesheets[animation.Key].Any(source =>
                                                                     MatchesPreview(
                                                                         source,
                                                                         item.Address,
                                                                         item.Sheet))));

                if (replaceAnimation)
                    foreach (var (sheetAddress, definition) in ownedSheets)
                        animationSheets.Add(new SpriteTilesheetSource(sheetAddress.Resource, definition, _packages));

                foreach (var (sheetAddress, definition) in validatedSheets.Except(ownedSheets))
                    if (!_sources.Any(source => MatchesPreview(source, sheetAddress, definition)))
                        preparedSheets.Add(new SpriteTilesheetSource(sheetAddress.Resource, definition, _packages));
            }

            reads.Verify();

            if (!SameTarget())
                return;

            // Source declarations can be edited in place while a password or selector is open.
            if (NeedsDropSource(address) != needsSource)
                return;

            if (changes || needsSource)
            {
                using var edit = Document.History.BeginTransaction("Drop sprite resource");

                if (needsSource)
                    RegisterDropSource(address);

                if (frame is not null)
                    Document.AssignFrame(sprite, frame);
                else if (animation is not null)
                    Document.AssignAnimation(sprite, animation.Key);

                edit.Commit();
            }

            committed = true;
            e.Effect = DragDropEffects.Copy;

            if (previewsCurrent && ReferenceEquals(Document.Definition, hover.Definition))
            {
                foreach (var sheet in preparedSheets)
                    InstallTilesheetPreview(sheet);

                preparedSheets.Clear();

                if (animation is not null && replaceAnimation)
                {
                    InstallAnimationPreview(animation, address.Resource, animationSheets);
                    animationSheets = [];
                }

                RememberDisplayedSources();
            }

            if (frame is not null)
                PreviewFrameAssignment(sprite);
            else
                PreviewAnimationAssignment(sprite);

            _preview.DropSurface.Focus();
        }
        catch (OperationCanceledException) when (!committed)
        {
        }
        catch (Exception ex) when (!committed && IsDropException(ex))
        {
            SetResourceDropError(ex.Message);
        }
        finally
        {
            foreach (var source in preparedSheets.Concat(animationSheets))
                source.Dispose();
        }

        bool SameTarget() => ReferenceEquals(DropTarget(hover, sender, e), sprite) &&
                             CurrentSources().SequenceEqual(sourcesBefore) && DropSourceSignature() == sourceSignature;
    }

    private string DropSourceSignature()
    {
        var definition = Document.Definition;

        return Newtonsoft.Json.JsonConvert.SerializeObject(
            new { definition.TilesheetSources, definition.AnimationSources });
    }

    private bool NeedsDropSource(ResourceAddress address)
    {
        var member = address.Member!;

        var existing = address.Location.AssetType switch
        {
            AssetTypes.TilesheetDefinition => DeclaredTilesheet(member),
            AssetTypes.AnimationDefinition => SingleDeclaredAddress(
                member,
                AssetTypes.AnimationDefinition,
                Document.Definition.AnimationSources.Where(source => !source.IsStateMachine && string.Equals(
                        source.AnimationKey,
                        member,
                        StringComparison.OrdinalIgnoreCase))
                    .Select(source => (source.Kind == SpriteAnimationSourceKind.LooseDefinitionFile, source.GaniPath,
                        source.AssetsFilePath, source.AssetEntryName))),
            _ => throw new InvalidDataException("This resource cannot be assigned to a sprite.")
        };

        if (existing is not null && existing != address with { FieldPath = null })
            throw new InvalidDataException($"'{member}' is already registered from a different source.");

        return existing is null;
    }

    private ResourceAddress? DeclaredTilesheet(string name) => SingleDeclaredAddress(
        name,
        AssetTypes.TilesheetDefinition,
        Document.Definition.TilesheetSources.Where(source => source.Tilesheet == name)
            .Select(source => (source.Kind == SpriteTilesheetSourceKind.LooseDefinitionFile, source.GtsPath,
                source.AssetsFilePath, source.AssetEntryName)));

    private ResourceAddress? SingleDeclaredAddress(
        string member,
        AssetTypes type,
        IEnumerable<(bool Loose, string? Path, string? Archive, string? Entry)> matches)
    {
        using var sources = matches.GetEnumerator();

        if (!sources.MoveNext())
            return null;

        var (loose, path, archive, entry) = sources.Current;

        if (sources.MoveNext())
            throw new InvalidDataException($"Multiple sources are registered for '{member}'.");

        if (string.IsNullOrWhiteSpace(loose ? path : archive) || (!loose && string.IsNullOrWhiteSpace(entry)))
            throw new InvalidDataException($"'{member}' has an incomplete source reference.");

        return new(
            new AssetLocation(type, Document.ResolveReferencePath((loose ? path : archive)!), loose ? null : entry),
            member);
    }

    private void RegisterDropSource(ResourceAddress address)
    {
        string member = address.Member!;
        var resource = address.Resource;

        switch (resource.AssetType)
        {
            case AssetTypes.TilesheetDefinition:
                if (resource.EntryName is { } gts)
                    Document.AddPackedTilesheetSource(member, resource.Path, gts);
                else
                    Document.SetLooseTilesheetSource(member, resource.Path);

                break;
            case AssetTypes.AnimationDefinition:
                if (resource.EntryName is { } gani)
                    Document.AddPackedAnimationSource(member, resource.Path, gani);
                else
                    Document.SetLooseAnimationSource(member, resource.Path);

                break;
        }
    }

    private bool NeedsAnimationPreview(AnimationDefinition animation)
    {
        var cached = _animationDefinitions.FirstOrDefault(item => string.Equals(
            item.Key,
            animation.Key,
            StringComparison.OrdinalIgnoreCase));

        return cached is null || _sourceLoadWarnings.ContainsKey(cached) ||
               !_animationTilesheets.ContainsKey(animation.Key) ||
               AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [cached] }) !=
               AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [animation] });
    }

    private static bool MatchesPreview(
        SpriteTilesheetSource cached,
        ResourceAddress address,
        TilesheetDefinition sheet) =>
        cached.Image is not null && new ResourceAddress(cached.Resource, cached.Definition.Name) ==
        address with { FieldPath = null } &&
        TilesheetDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [cached.Definition] }) ==
        TilesheetDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [sheet] });

    private void InstallTilesheetPreview(SpriteTilesheetSource sheet)
    {
        ClearLoadWarning(
            Document.Definition.TilesheetSources.FirstOrDefault(item => item.Tilesheet == sheet.Definition.Name));

        if (sheet.Resource.EntryName is null)
            _loadedTilesheetPaths.Add(sheet.FilePath + " :: " + sheet.Definition.Name);

        var previous = _sources.Where(source => source.Definition.Name == sheet.Definition.Name).ToArray();

        if (previous.Length == 0)
        {
            AddTilesheetDefinition(sheet);
            return;
        }

        var selectedSource = SelectedTilesheetSource();
        string? region = (_sourceTree.SelectedNode?.Tag as RegionTag)?.Region.Name;
        var frame = _sourceBrowser.SelectedFrameTag as FrameTag;

        if (selectedSource is not null && previous.Contains(selectedSource))
            selectedSource = sheet;

        _sourceTree.BeginUpdate();

        try
        {
            ClearTilesheetBrowser();

            foreach (var source in previous)
            {
                _sources.Remove(source);
                source.Dispose();
            }

            _sources.Add(sheet);

            foreach (var source in _sources)
                AddTilesheetNode(source);

            if (selectedSource is not null)
                SelectTilesheetRoot(selectedSource, region, frame);
        }
        finally
        {
            _sourceTree.EndUpdate();
        }
    }

    private void InstallAnimationPreview(
        AnimationDefinition animation,
        AuthoringResource resource,
        List<SpriteTilesheetSource> sheets)
    {
        if (resource.EntryName is null)
            _loadedAnimationPaths.Add(resource.Path + " :: " + animation.Key);

        ClearLoadWarning(
            Document.Definition.AnimationSources.FirstOrDefault(item => !item.IsStateMachine &&
                string.Equals(item.AnimationKey, animation.Key, StringComparison.OrdinalIgnoreCase)));

        foreach (var cached in _animationDefinitions
                     .Where(item => string.Equals(item.Key, animation.Key, StringComparison.OrdinalIgnoreCase))
                     .ToArray())
        {
            _sourceLoadWarnings.Remove(cached);
            _animationDefinitions.Remove(cached);
        }

        if (_animationTilesheets.Remove(animation.Key, out var previous))
            foreach (var sheet in previous)
                sheet.Dispose();

        _animationDefinitions.Add(animation);
        _animationResources[animation.Key] = resource;
        _animationTilesheets.Add(animation.Key, sheets);
    }

    private void ClearLoadWarning(object? source)
    {
        if (source is not null)
            _sourceLoadWarnings.Remove(source);
    }

    private void SetResourceDropError(string? message)
    {
        if (IsDisposed || Disposing || _resourceDropError == message)
            return;

        _resourceDropError = message;
        UpdateValidation();
    }

    private static bool IsDropException(Exception ex) => ex is IOException or InvalidDataException or ArgumentException
        or UnauthorizedAccessException or InvalidOperationException or NotSupportedException;
}
