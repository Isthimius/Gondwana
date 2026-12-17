using System.Drawing.Drawing2D;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private sealed record SpriteSourceRow(
        string Key,
        ResourceAddress? Address,
        SpriteCandidate? Candidate,
        SpritePlacementNode[] Placements,
        bool Associated,
        string? Diagnostic)
    {
        public int Uses => Placements.Length;
    }

    private Dictionary<string, SpriteCandidate> _contentTemplates = new(StringComparer.OrdinalIgnoreCase);

    internal (SpriteDefinition? Template, ResourceAddress? Address) ContentTemplate(string? key)
    {
        var match = key is null ? null : _contentTemplates.GetValueOrDefault(key);
        return (match?.Member, match?.Address);
    }

    private readonly TreeView _spriteSourcesTree = new()
    {
        Name = "SpriteSources",
        Dock = DockStyle.Fill,
        HideSelection = false,
        ShowNodeToolTips = true
    };

    private readonly List<string> _spriteSourceDiagnostics = [];
    private readonly ToolStripButton _spriteSourceChange = new("Change source…") { Name = "ChangeSpriteSource" };
    private readonly ToolStripButton _spriteSourceRemove = new("Remove sprite source") { Name = "RemoveSpriteSource" };
    private readonly ToolStripButton _spriteSourcePlace = new("Place") { Name = "PlaceSpriteTemplate" };
    private ImageList? _spriteSourceImages;
    private readonly List<Bitmap> _spriteSourceThumbnailBitmaps = [];
    private bool _refreshingSpriteSources;
    private SceneDefinition? _spriteSourcesScene;

    /// <summary>Requests navigation to the exact GSPR document and logical template selected in Sprites.</summary>
    public event Action<ResourceAddress>? OpenSourceRequested;

    private ResourceAddress? SelectedSpriteSourceAddress =>
        (_spriteSourcesTree.SelectedNode as SourceNavigationNode)?.Address ?? SelectedSpriteSource?.Address;

    private SpriteSourceRow? SelectedSpriteSource => _spriteSourcesTree.SelectedNode?.Tag as SpriteSourceRow
        ?? _spriteSourcesTree.SelectedNode?.Parent?.Tag as SpriteSourceRow;

    private Control BuildSpriteSourcesContent()
    {
        var content = new Panel { Dock = DockStyle.Fill, Name = "SpriteSourcesContent" };
        var split = new SplitContainer
        {
            Name = "SpriteSourcesSplit",
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            Size = new Size(360, 500),
            SplitterDistance = 230,
            Panel1MinSize = 75,
            Panel2MinSize = 100
        };

        split.Panel1.Controls.Add(_spriteSourcesTree);
        split.Panel2.Controls.Add(BuildSpriteSourcePreview());
        content.Controls.Add(split);
        content.Controls.Add(BuildSpriteSourcesToolbar());
        _spriteSourcesTree.AfterSelect += (_, e) =>
        {
            if (_refreshingSpriteSources)
                return;

            CancelSpriteClickPlacement();

            if (e.Node?.Tag is SpritePlacementNode placement)
                SelectStructureSprite(placement);

            UpdateSpriteSourceCommands();
            RefreshSpriteSourcePreview();
        };
        _spriteSourcesTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                _spriteSourcesTree.SelectedNode = e.Node;
        };
        _spriteSourcesTree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ActivateSpriteSourceNode(e.Node);
        };
        _spriteSourcesTree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                ActivateSpriteSourceNode(_spriteSourcesTree.SelectedNode);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        _spriteSourcesTree.ItemDrag += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.Item is not TreeNode { Tag: SpriteSourceRow { Candidate: { } candidate } row } ||
                row.Diagnostic is not null)
                return;

            var data = candidate.Owner is { } owner
                ? new ResourceDragData<SpriteTemplateDrag>(new SpriteTemplateDrag(candidate.Address, owner.Session, owner.Revision),
                    allowSavedTemplateTransfer: SavedSpriteMatches(candidate))
                : ResourceDragData.CreateSavedTemplateSource(candidate.Address);

            _spriteSourcesTree.DoDragDrop(data, DragDropEffects.Copy);
        };

        var menu = new ContextMenuStrip();
        var open = menu.Items.Add("Open source", null, (_, _) => OpenSelectedSpriteSource());
        var place = menu.Items.Add("Place", null, (_, _) => PlaceSelectedSpriteSource());
        var change = menu.Items.Add(_spriteSourceChange.Text, null, (_, _) => ChangeSelectedSpriteSource());
        var remove = menu.Items.Add("Remove source", null, (_, _) => RemoveSelectedSpriteSource());
        menu.Opening += (_, _) =>
        {
            UpdateSpriteSourceCommands();
            open.Enabled = SelectedSpriteSourceAddress is not null;
            place.Enabled = _spriteSourcePlace.Enabled;
            change.Enabled = _spriteSourceChange.Enabled;
            change.ToolTipText = _spriteSourceChange.ToolTipText;
            remove.Enabled = _spriteSourceRemove.Enabled;
            remove.ToolTipText = _spriteSourceRemove.ToolTipText;
        };
        _spriteSourcesTree.ContextMenuStrip = menu;
        _spriteSourcesTree.Disposed += (_, _) => menu.Dispose();
        NavigationSizing.Attach(_spriteSourcesTree, pixels =>
            _spriteSourceImages is { } sourceImages
                ? NavigationSizing.CopyImages(sourceImages, pixels)
                : new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit });

        SourcePaneDrop.Attach(
            content,
            AssetTypes.SpriteDefinition,
            _packages,
            CaptureSpriteSourceDropTarget,
            ImportSpriteSourceDrop,
            SetSpriteSourceError,
            data => data.IsSavedTemplateSource || data is ResourceDragData<SpriteTemplateDrag> { Payload: { } payload } &&
                ResolveLiveSprite(payload) is not null,
            acceptsWholeFile: true);
        _spriteSourcesTree.DpiChangedAfterParent += (_, _) => RefreshSpriteSources();
        return content;
    }

    private void EditPlacementStates()
    {
        if (_selectionProperties.SelectedObject is not SpritePlacementProperties placement)
        {
            MessageBox.Show(this, "Select a placed sprite in the scene first.", "Placement states");
            return;
        }
        var template = placement.TemplateDefinition;
        var directory = placement.TemplateAddress?.Resource.BaseDirectory ?? Document.BaseDirectory;
        var inherited = template?.AnimationSources.Where(s => s.IsStateMachine)
            .Select(s => StateMachineSource.From(s, directory)).ToList() ?? [];
        var sources = Document.Definition.AnimationSources;
        var scene = sources.Where(s => s.IsStateMachine).Select(s => StateMachineSource.From(s, Document.BaseDirectory));
        using var dialog = new SpriteStateDialog(_packages, Document.BaseDirectory, inherited.Concat(scene),
            template ?? new SpriteConfigurationDefinition(), placement.PlacementDefinition.Overrides, placement: true);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        using var change = Document.History.BeginTransaction("Edit placement states");
        if (dialog.Source is { } selected)
        {
            if (scene.Concat(inherited).Any(s => s != selected && StringComparer.OrdinalIgnoreCase.Equals(s.Key, selected.Key)))
                throw new InvalidDataException($"Machine '{selected.Key}' already has a different source.");
            if (!inherited.Contains(selected) && !scene.Contains(selected))
                Document.History.Insert("Add scene machine source", sources, sources.Count, selected.ForScene(Document.BaseDirectory));
        }
        placement.ApplyStates(dialog.Selection);
        change.Commit();
    }

    private PaneToolStrip BuildSpriteSourcesToolbar()
    {
        var bar = new PaneToolStrip("GscnSpriteSourcesToolbar")
        {
            LayoutStyle = ToolStripLayoutStyle.Flow,
            AutoSize = true,
            CanOverflow = false
        };
        ((FlowLayoutSettings)bar.LayoutSettings!).WrapContents = true;
        bar.AddCommand("Add GSPR…", ToolbarGlyphs.EditingCommand.Add, (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Add sprite templates",
                Filter = "Sprite definitions (*.gspr)|*.gspr",
                InitialDirectory = Document.BaseDirectory,
                Multiselect = true
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
                ExecuteSpriteSourceAction(() => AddSpriteSources(dialog.FileNames));
        }, showText: true);
        bar.AddCommand("Add from GAF…", ToolbarGlyphs.EditingCommand.GafImage, (_, _) =>
        {
            var current = CaptureSpriteSourceDropTarget();
            PackedResourcePicker.PickAndApply(this, _packages, Document.BaseDirectory,
                AssetTypes.SpriteDefinition, selection =>
                {
                    if (!current())
                        return;

                    AddPackedSpriteSource(selection);
                });
        }, showText: true);
        bar.Items.Add("Placement states…", null, (_, _) => ExecuteSpriteSourceAction(EditPlacementStates));
        bar.Items.Add(_spriteSourceChange);
        bar.SetCommandGlyph(_spriteSourceChange, ToolbarGlyphs.EditingCommand.Replace, showText: true);
        _spriteSourceChange.Click += (_, _) => ChangeSelectedSpriteSource();
        bar.Items.Add(_spriteSourceRemove);
        bar.SetCommandGlyph(_spriteSourceRemove, ToolbarGlyphs.EditingCommand.Remove);
        _spriteSourceRemove.Click += (_, _) => RemoveSelectedSpriteSource();
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(_spriteSourcePlace);
        bar.SetCommandGlyph(_spriteSourcePlace, pixels =>
            ToolingIconResources.TryCreateBitmap(IconProvider.Icons8, ToolingIconResources.SpriteFileName, pixels) ?? new Bitmap(pixels, pixels),
            showText: true);
        _spriteSourcePlace.Click += (_, _) => PlaceSelectedSpriteSource();
        UpdateSpriteSourceCommands();
        ToolingAppearance.Apply(bar);
        bar.ShowItemToolTips = true;
        return bar;
    }

    /// <summary>Adds selected GSPR members as persistent, undoable sources without placing sprites.</summary>
    public void AddSpriteSources(IEnumerable<string> paths)
    {
        var targetCurrent = CaptureSpriteSourceDropTarget();
        var addresses = new List<ResourceAddress>();
        var files = paths.Select(Path.GetFullPath).ToArray();

        if (files.Length == 0)
            return;

        var initialFile = new FileInfo(files[0]);
        var reads = new AuthoringResourceReadSnapshot(files[0], (initialFile.Length, initialFile.LastWriteTimeUtc));
        var resolver = new AuthoringResourceResolver(_packages, reads.Observe);

        foreach (string path in files)
        {
            var resource = new AuthoringResource(Path.GetFullPath(path), AssetTypes.SpriteDefinition);
            var members = resolver.LoadTemplates(resource);
            var selected = ChooseSpriteMembers(resource, members);

            if (selected is null)
                return;

            addresses.AddRange(selected.Select(member => new ResourceAddress(resource, member.Key)));
        }

        reads.Verify();

        if (!targetCurrent())
            return;

        Document.AddSpriteSources(addresses);
        _spriteSourcesScanned = false;
        RefreshSpriteVisuals();

        if (addresses.LastOrDefault()?.Member is { } key)
            SelectSpriteSource(key);
    }

    /// <summary>Adds an exact packed GSPR member to the selected scene's saved source associations.</summary>
    public void AddPackedSpriteSource(PackedResourceSelection selection)
    {
        var current = CaptureSpriteSourceDropTarget();
        var file = new FileInfo(selection.Resource.Path);
        var reads = new AuthoringResourceReadSnapshot(file.FullName, (file.Length, file.LastWriteTimeUtc));
        selection.Validate(_packages, AssetTypes.SpriteDefinition);
        var address = new ResourceAddress(selection.Resource, selection.Member);
        var resolver = new AuthoringResourceResolver(_packages, reads.Observe);
        SceneDocument.RequireSavedSpriteMember(address, resolver);
        reads.Verify();

        if (!current())
            return;

        Document.AddSpriteSource(address);
        _spriteSourcesScanned = false;
        RefreshSpriteVisuals();
        SelectSpriteSource(address.Member!);
    }

    private IReadOnlyList<SpriteDefinition>? ChooseSpriteMembers(
        AuthoringResource resource,
        IReadOnlyList<SpriteDefinition> members)
    {
        if (members.Count <= 1)
            return members;

        using var dialog = new Form
        {
            Text = $"Add sprite templates — {Path.GetFileName(resource.Path)}",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(520, 380),
            MinimumSize = new Size(400, 280),
            AutoScaleMode = AutoScaleMode.Dpi,
            ShowInTaskbar = false,
            MinimizeBox = false
        };
        var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };

        foreach (var member in members)
            list.Items.Add(member.Key, true);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(6)
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var add = new Button { Text = "Add", AutoSize = true, DialogResult = DialogResult.OK };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        ToolbarGlyphs.SetEditingGlyph(add, ToolbarGlyphs.EditingCommand.Add);
        buttons.Controls.AddRange([cancel, add]);
        dialog.Controls.AddRange([list, buttons]);
        dialog.AcceptButton = add;
        dialog.CancelButton = cancel;
        ToolingAppearance.Apply(dialog);
        return dialog.ShowDialog(this) == DialogResult.OK
            ? list.CheckedIndices.Cast<int>().Select(index => members[index]).ToArray()
            : null;
    }

    private bool SavedSpriteMatches(SpriteCandidate candidate)
    {
        try
        {
            var saved = SceneDocument.RequireSavedSpriteMember(candidate.Address, new AuthoringResourceResolver(_packages));
            return Newtonsoft.Json.JsonConvert.SerializeObject(saved) == Newtonsoft.Json.JsonConvert.SerializeObject(candidate.Member);
        }
        catch (Exception ex) when (IsAuthoringException(ex) || ex is OperationCanceledException)
        {
            return false;
        }
    }

    private Func<bool> CaptureSpriteSourceDropTarget()
    {
        var current = CaptureSourceDropTarget();
        long sources = Document.SpriteRevision;
        return () => current() && sources == Document.SpriteRevision;
    }

    private bool ImportSpriteSourceDrop(ResourceAddress address, AuthoringResourceResolver resolver, Func<bool> current)
    {
        IReadOnlyList<ResourceAddress> addresses;

        if (address.Member is not null)
        {
            SceneDocument.RequireSavedSpriteMember(address, resolver);
            addresses = [address];
        }
        else
        {
            var choices = resolver.GetMembers(address.Resource);
            var keys = ResourceDragItemPicker.ChooseSourceMembers(this, address.Location.AssetType, choices);
            addresses = keys.Select(key => address with { Member = key }).ToArray();
        }

        if (addresses.Count == 0 || !current())
            return false;

        bool added = Document.AddSpriteSources(addresses) > 0;

        if (added)
        {
            _spriteSourcesScanned = false;
            RefreshSpriteVisuals();
        }

        SelectSpriteSource(addresses[^1].Member!);
        return added;
    }

    private void RefreshSpriteSources()
    {
        if (IsDisposed || Disposing)
            return;

        bool sameScene = ReferenceEquals(_spriteSourcesScene, Definition);
        string? selected = sameScene ? SelectedSpriteSource?.Key : null;
        var selectedInstance = sameScene ? (_spriteSourcesTree.SelectedNode?.Tag as SpritePlacementNode)?.Placement : null;
        var collapsed = _spriteSourcesTree.Nodes.Cast<TreeNode>()
            .SelectMany(file => file.Nodes.Cast<TreeNode>())
            .Where(node => sameScene && node.Nodes.Count > 0 && !node.IsExpanded)
            .Select(node => ((SpriteSourceRow)node.Tag!).Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _spriteSourcesScene = Definition;
        var rows = new List<SpriteSourceRow>();
        _spriteSourceDiagnostics.Clear();
        var templates = Candidates(LiveOwners()).ToArray();
        var instances = Definition.Layers.OrderBy(layer => layer.ZOrder)
            .SelectMany(layer => layer.Sprites.Select(sprite => new SpritePlacementNode(layer, sprite)))
            .ToLookup(instance => instance.Placement.TemplateKey, StringComparer.OrdinalIgnoreCase);
        var keys = Definition.SpriteSources.Select(source => source.TemplateKey)
            .Concat(instances.Select(group => group.Key))
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase);

        foreach (string key in keys!)
        {
            ResourceAddress? address = null;
            SpriteCandidate? candidate = null;
            string? diagnostic = null;
            var associations = Definition.SpriteSources.Where(source =>
                string.Equals(source.TemplateKey, key, StringComparison.OrdinalIgnoreCase)).ToArray();

            try
            {
                if (associations.Length > 1)
                    throw new InvalidDataException("Multiple source associations use this template key.");

                if (associations.SingleOrDefault() is { } source)
                    address = AuthoringResourceResolver.SceneSpriteSource(source, Document.BaseDirectory);

                candidate = FindTemplate(key, templates);

                if (candidate is null)
                {
                    string? error = address is null ? null : _spriteSourceReadErrors.GetValueOrDefault(address with { Member = null });
                    error ??= address is null ? null : _spriteSourcePathErrors.GetValueOrDefault(address.Location.Path);
                    diagnostic = error ?? "GSPR template could not be resolved. Add its exact source.";
                }
                else
                {
                    address ??= candidate.Address;
                    var errors = SpriteDefinitionValidator.Validate(candidate.Member);

                    if (errors.Count > 0)
                        diagnostic = string.Join(Environment.NewLine, errors);
                }
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                diagnostic = ex.Message;
            }

            if (diagnostic is not null)
                _spriteSourceDiagnostics.Add($"WARNING: Sprite source '{key}': {diagnostic}");

            rows.Add(new(key, address, candidate, instances[key].ToArray(), associations.Length > 0, diagnostic));
        }

        _contentTemplates = rows.Where(row => row.Candidate is not null)
            .ToDictionary(row => row.Key, row => row.Candidate!, StringComparer.OrdinalIgnoreCase);
        _refreshingSpriteSources = true;
        _spriteSourcesTree.BeginUpdate();

        try
        {
            _sourcePlacements.Clear();
            _spriteSourcesTree.Nodes.Clear();
            var previousImages = _spriteSourceImages;
            int pixels = Math.Clamp(ToolbarSizing.Pixels(28, _spriteSourcesTree.DeviceDpi), 16, 128);
            _spriteSourceImages = new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit };
            previousImages?.Dispose();

            foreach (var thumbnail in _spriteSourceThumbnailBitmaps)
                thumbnail.Dispose();

            _spriteSourceThumbnailBitmaps.Clear();
            var icon = ToolingIconResources.TryCreateBitmap(IconProvider.Icons8, ToolingIconResources.SpriteFileName, pixels) ?? new Bitmap(pixels, pixels);
            _spriteSourceThumbnailBitmaps.Add(icon);
            _spriteSourceImages.Images.Add("sprite", icon);
            var groups = new Dictionary<string, TreeNode>(StringComparer.Ordinal);

            foreach (var row in rows)
            {
                string groupKey = row.Address is { } exact ? new ResourceAddress(exact.Location).ToString() : "Unresolved templates";

                if (!groups.TryGetValue(groupKey, out var parent))
                {
                    string label = row.Address is { } known
                        ? Path.GetFileName(known.Location.Path) + (known.Location.AssetEntryName is { } entry ? $" :: {entry}" : "")
                        : groupKey;
                    parent = new SourceNavigationNode(label, row.Address is { } source ? new ResourceAddress(source.Location) : null) { ToolTipText = groupKey, ImageIndex = 0, SelectedImageIndex = 0 };
                    groups.Add(groupKey, parent);
                    _spriteSourcesTree.Nodes.Add(parent);
                }

                int imageIndex = AddSpriteSourceThumbnail(row, pixels);
                string labelText = $"{row.Key}  ·  {row.Uses} placement{(row.Uses == 1 ? "" : "s")}";

                if (row.Diagnostic is not null)
                    labelText += "  ⚠";
                else if (!row.Associated)
                    labelText += "  (source not saved)";

                var node = new TreeNode(labelText)
                {
                    Tag = row,
                    ImageIndex = imageIndex,
                    SelectedImageIndex = imageIndex,
                    ToolTipText = $"{row.Address}\n{row.Diagnostic ?? (row.Associated ? "Saved scene source" : "Resolved from nearby files; add source to save this association.")}"
                };
                parent.Nodes.Add(node);
                TreeNode? selectedChild = null;

                foreach (var instance in row.Placements)
                {
                    var child = CreateSpritePlacementNode(instance);
                    _sourcePlacements[instance.Placement] = child;
                    node.Nodes.Add(child);

                    if (ReferenceEquals(instance.Placement, selectedInstance))
                        selectedChild = child;
                }

                parent.Expand();

                if (row.Uses > 0 && !collapsed.Contains(row.Key))
                    node.Expand();

                if (string.Equals(row.Key, selected, StringComparison.OrdinalIgnoreCase))
                    _spriteSourcesTree.SelectedNode = selectedChild ?? node;
            }

            if (rows.Count == 0)
                _spriteSourcesTree.Nodes.Add(new TreeNode("Add GSPR templates to place sprites."));
        }
        finally
        {
            _spriteSourcesTree.EndUpdate();
            _refreshingSpriteSources = false;
        }

        NavigationSizing.RefreshImages(_spriteSourcesTree);
        UpdateSpriteSourceCommands();
        RefreshSpriteSourcePreview();
    }

    private int AddSpriteSourceThumbnail(SpriteSourceRow row, int pixels)
    {
        if (row.Candidate is not { } candidate)
            return 0;

        try
        {
            var art = _spriteArtwork.Find(candidate.Address.Location, candidate.Member, candidate.Member,
                _packages, FindTilesheet, FindAnimation, FindNeighborArtwork, out _)?.Artwork;

            if (art is null || art.Bounds.Width <= 0 || art.Bounds.Height <= 0)
                return 0;

            var bitmap = new Bitmap(pixels, pixels);
            _spriteSourceThumbnailBitmaps.Add(bitmap);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            float scale = Math.Min((float)pixels / art.Bounds.Width, (float)pixels / art.Bounds.Height);
            var destination = new RectangleF((pixels - art.Bounds.Width * scale) / 2,
                (pixels - art.Bounds.Height * scale) / 2, art.Bounds.Width * scale, art.Bounds.Height * scale);
            graphics.DrawImage(art.Image, destination, art.Bounds, GraphicsUnit.Pixel);
            int index = _spriteSourceImages!.Images.Count;
            _spriteSourceImages.Images.Add(bitmap);
            return index;
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            _spriteSourceDiagnostics.Add($"WARNING: Sprite source '{row.Key}' preview: {ex.Message}");
            return 0;
        }
    }

    private void SelectSpriteSource(string templateKey)
    {
        var node = _spriteSourcesTree.Nodes.Cast<TreeNode>().SelectMany(group => group.Nodes.Cast<TreeNode>())
            .FirstOrDefault(item => item.Tag is SpriteSourceRow row &&
                string.Equals(row.Key, templateKey, StringComparison.OrdinalIgnoreCase));

        if (node is null)
            return;

        ShowPane("Sprites");
        _spriteSourcesTree.SelectedNode = node;
        node.EnsureVisible();
    }

    private void UpdateSpriteSourceCommands()
    {
        var row = SelectedSpriteSource;
        bool ready = !IsDisposed && !Disposing && Enabled && !Document.History.InTransaction && !Document.History.IsExecuting;
        _spriteSourceChange.Enabled = ready && row is { Associated: true };
        _spriteSourceChange.ToolTipText = row is { Associated: true }
            ? $"Choose a new GSPR file or GAF entry for '{row.Key}' and all its placements."
            : "Select a template with a saved source to change its location.";
        _spriteSourceRemove.Enabled = ready && row is { Associated: true, Uses: 0 };
        _spriteSourceRemove.ToolTipText = row is { Uses: > 0 }
            ? $"Used by {row.Uses} sprite placements."
            : "Remove the unused source association from this scene.";
        _spriteSourcePlace.Enabled = ready && row is { Candidate: { } candidate, Diagnostic: null } &&
            (candidate.Owner is null || candidate.Owner.CanPlace) && _selectedLayer is { } layer &&
            Definition.Layers.Contains(layer) && layer.Columns > 0 && layer.Rows > 0 && IsLayerVisibleInPreview(layer);
        _spriteSourcePlace.ToolTipText = "Place the selected template: click a destination in Scene preview. Escape cancels; Alt disables snapping.";
    }

    private void PlaceSelectedSpriteSource()
    {
        UpdateSpriteSourceCommands();

        if (_spriteSourcePlace.Enabled && SelectedSpriteSource?.Candidate is { } candidate)
            BeginSpriteTemplatePlacement(candidate);
    }

    private void ChangeSelectedSpriteSource() => ExecuteSpriteSourceAction(() =>
    {
        if (SelectedSpriteSource is not { Associated: true } row || !CommitEdits())
            return;

        var current = CaptureSpriteSourceDropTarget();
        using var open = new OpenFileDialog
        {
            Title = $"Change source for '{row.Key}'",
            Filter = "Sprite definitions and asset packages|*.gspr;*.gaf;*.zip",
            InitialDirectory = Document.BaseDirectory
        };

        if (open.ShowDialog(this) != DialogResult.OK)
            return;

        void Apply(ResourceAddress address)
        {
            Document.ChangeSpriteSource(row.Key, address, _packages, current);
            InvalidateSpriteOwners(reloadSaved: true);
        }

        if (Path.GetExtension(open.FileName).Equals(".gspr", StringComparison.OrdinalIgnoreCase))
        {
            Apply(new ResourceAddress(new AuthoringResource(open.FileName, AssetTypes.SpriteDefinition), row.Key));
        }
        else
        {
            using var picker = PackedResourcePicker.CreateDialog(_packages, open.FileName, AssetTypes.SpriteDefinition,
                selection => Apply(new ResourceAddress(selection.Resource, selection.Member)), row.Key);
            picker.ShowDialog(this);
        }
    });

    private void RemoveSelectedSpriteSource() => ExecuteSpriteSourceAction(() =>
    {
        if (SelectedSpriteSource is not { } row)
            return;

        Document.RemoveSpriteSource(row.Key);
        RefreshSpriteVisuals();
    });

    private void ActivateSpriteSourceNode(TreeNode? node)
    {
        if (node?.Tag is SpritePlacementNode placement)
            FocusPlacementProperties(placement);
        else if (node is SourceNavigationNode { Address: { } file })
            OpenSourceRequested?.Invoke(file);
        else if (node?.Tag is SpriteSourceRow { Address: { } member })
            OpenSourceRequested?.Invoke(member);
    }

    private void OpenSelectedSpriteSource()
    {
        if (SelectedSpriteSourceAddress is { } address)
            OpenSourceRequested?.Invoke(address);
    }

    private void ExecuteSpriteSourceAction(Action action)
    {
        try
        {
            action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (IsAuthoringException(ex) || ex is Newtonsoft.Json.JsonException)
        {
            SetSpriteSourceError(ex.Message);
            ShowError(ex);
        }
    }

    private void SetSpriteSourceError(string? message)
    {
        if (message is not null)
            _spriteSourceDetails.Text = message;

        UpdateSpriteStatus(message);
    }

    private void DisposeSpriteSources()
    {
        ClearSpriteSourcePreview();
        _spriteSourcePlayback.Dispose();
        _spriteSourcesTree.ImageList = null;
        _spriteSourceImages?.Dispose();
        _spriteSourceImages = null;

        foreach (var bitmap in _spriteSourceThumbnailBitmaps)
            bitmap.Dispose();

        _spriteSourceThumbnailBitmaps.Clear();
    }
}
