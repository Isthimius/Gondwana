using System.Runtime.InteropServices;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private sealed record SpritePlacementNode(SceneLayerDefinition Layer, SpritePlacementDefinition Placement);

    private SpritePlacementNode? _structureSpriteSelection;
    private PlacementGesture? _spriteClickPlacement;
    private SceneSpriteVisual? _spriteClickVisual;

    private void WireSpriteClickPlacement()
    {
        _preview.SpritePlacementHovered += HoverSpriteClickPlacement;
        _preview.SpritePlacementRequested += CommitSpriteClickPlacement;
        _preview.SpritePlacementCanceled += () =>
        {
            _spriteClickPlacement = null;
            _spriteClickVisual = null;
            UpdateSpriteStatus();
        };
    }

    private void BeginSpriteTemplatePlacement(SpriteCandidate candidate)
    {
        CancelSpritePlacement();
        ClearResourceDrop();
        _preview.CancelGesture();

        if (!CommitEdits() || _selectedLayer is not { } layer || !IsLayerVisibleInPreview(layer))
            return;

        try
        {
            var data = candidate.Owner is { } live
                ? new ResourceDragData<SpriteTemplateDrag>(new(candidate.Address, live.Session, live.Revision))
                : ResourceDragData.CreateSavedTemplateSource(candidate.Address);
            var reads = data.BeginRead();
            var target = SceneAddress();
            var owner = data.IsSavedTemplateSource ? LiveOwners().SingleOrDefault(item => Owns(item, data.Address)) : null;
            var guard = owner is null ? null : new SpriteTemplateDrag(data.Address, owner.Session, owner.Revision);
            var gesture = new PlacementGesture(data, reads, Definition, target, layer, new(layer), ImportedOwner: guard);

            if (target is not null)
                reads.Observe(target.Location.Path);

            if (!PlacementTargetIsCurrent(gesture, requireSelection: true) ||
                ResolveDraggedSprite(gesture) is not { } template)
                return;

            var visual = CreateVisual(new() { TemplateKey = template.Member.Key }, layer, template);
            reads.Verify();

            if (!PlacementTargetIsCurrent(gesture, requireSelection: true) || !SpriteOwnerIsCurrent(gesture))
                return;

            _preview.BeginSpritePlacement();
            _spriteClickPlacement = gesture with { SavedTemplate = data.IsSavedTemplateSource ? template : null };
            _spriteClickVisual = visual;
            UpdateSpriteStatus($"Click to place '{template.Member.Key}' on '{layer.ID}'. Alt: free position. Esc: cancel.");
            HoverSpriteClickPlacement(_preview.PointToClient(Cursor.Position), snap: (ModifierKeys & Keys.Alt) == 0);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            CancelSpriteClickPlacement();
            UpdateSpriteStatus(ex.Message);
        }
    }

    private bool TrySpriteClickPosition(PlacementGesture gesture, Point point, bool snap, out PointF position)
    {
        position = default;

        try
        {
            gesture.Reads.Verify();

            return PlacementTargetIsCurrent(gesture, requireSelection: true) && SpriteOwnerIsCurrent(gesture) &&
                   _preview.TryGetSpriteDropPosition(gesture.Layer, _preview.PointToScreen(point), snap, out position);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            UpdateSpriteStatus(ex.Message);
            return false;
        }
    }

    private void HoverSpriteClickPlacement(Point point, bool snap)
    {
        PointF position = default;
        bool valid = _spriteClickPlacement is { } gesture && TrySpriteClickPosition(gesture, point, snap, out position);
        _preview.SetSpriteGhost(valid ? _spriteClickVisual : null, position);
    }

    private void CommitSpriteClickPlacement(Point point, bool snap)
    {
        var gesture = _spriteClickPlacement;
        PointF position = default;
        bool valid = gesture is not null && TrySpriteClickPosition(gesture, point, snap, out position);
        CancelSpriteClickPlacement();

        if (valid)
            CommitSpritePlacement(gesture!, position, requireSelection: true);
        else if (gesture is not null)
            UpdateSpriteStatus("Sprite placement canceled because its source or destination changed.");
    }

    private void CancelSpriteClickPlacement()
    {
        _spriteClickPlacement = null;
        _spriteClickVisual = null;
        _preview.CancelSpritePlacement();
    }

    private void WireSpriteStructure()
    {
        _structure.BeforeCheck += (_, e) =>
        {
            if (e.Node?.Tag is SpritePlacementNode)
                e.Cancel = true;
        };
        _structure.AfterExpand += (_, _) => HideSpriteStructureCheckboxes();
        _structure.HandleCreated += (_, _) =>
        {
            _structure.BeginInvoke(() =>
            {
                if (!_structure.IsDisposed && !_structure.Disposing)
                    HideSpriteStructureCheckboxes();
            });
        };
        _structure.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                _structure.SelectedNode = e.Node;
        };
        _structure.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is SpritePlacementNode placement)
                FocusPlacementProperties(placement);
        };

        var menu = new ContextMenuStrip();
        menu.Opening += (_, e) =>
        {
            menu.Items.Clear();

            if (_structure.SelectedNode?.Tag is not SpritePlacementNode selected ||
                CurrentSpritePlacement(selected) is not { } placement)
            {
                e.Cancel = true;
                return;
            }

            menu.Items.Add("Properties", null, (_, _) => FocusPlacementProperties(placement));
            menu.Items.Add("Duplicate placement", null, (_, _) => DuplicateStructurePlacement(placement));
            menu.Items.Add("Remove placement", null, (_, _) => RemoveStructurePlacement(placement));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Select template source", null, (_, _) => SelectSpriteSource(placement.Placement.TemplateKey!));
            ToolingAppearance.Apply(menu);
        };
        _structure.ContextMenuStrip = menu;
        _structure.Disposed += (_, _) => menu.Dispose();
    }

    /// <summary>Bind sprite selections to their own categorized properties, not layer metadata.</summary>
    private void ShowPlacementProperties(SpritePlacementNode selected)
    {
        if (CurrentSpritePlacement(selected) is not { } placement)
            return;

        var source = ContentTemplate(placement.Placement.TemplateKey);

        if (_selectionProperties.SelectedObject is SpritePlacementProperties existing &&
            existing.IsFor(placement.Placement) &&
            ReferenceEquals(existing.LayerDefinition, placement.Layer))
        {
            existing.RefreshTemplate(source.Template, source.Address);
            _selectionProperties.Refresh();
        }
        else
        {
            _selectionProperties.SelectedObject = new SpritePlacementProperties(
                Document, placement.Layer, placement.Placement, source.Template,
                templateAddress: source.Address)
            {
                Visuals = this
            };
        }
    }

    private readonly Dictionary<SpritePlacementDefinition, TreeNode> _structurePlacements = [];
    private readonly Dictionary<SpritePlacementDefinition, TreeNode> _sourcePlacements = [];

    private void AddSpriteStructureNodes(TreeNode parent, SceneLayerDefinition layer)
    {
        foreach (var placement in layer.Sprites)
        {
            var node = CreateSpritePlacementNode(new(layer, placement));
            _structurePlacements[placement] = node;
            parent.Nodes.Add(node);
        }
    }

    private static string PlacementLabel(SpritePlacementDefinition placement) =>
        string.IsNullOrWhiteSpace(placement.Nickname)
            ? $"{placement.TemplateKey}  ({placement.Position.X:0.###}, {placement.Position.Y:0.###})"
            : $"{placement.Nickname} — {placement.TemplateKey}";

    private static TreeNode CreateSpritePlacementNode(SpritePlacementNode sprite)
    {
        var placement = sprite.Placement;
        string label = PlacementLabel(placement);
        return new TreeNode(label)
        {
            Tag = sprite,
            ImageKey = "sprite",
            SelectedImageKey = "sprite",
            ToolTipText = $"{LayerLabel(sprite.Layer)}\nSprite placement: {placement.Id}\nDouble-click to edit placement and overrides."
        };
    }

    private SpritePlacementNode? CurrentSpritePlacement(SpritePlacementNode? candidate)
    {
        if (candidate is null)
            return null;

        foreach (var layer in Definition.Layers)
        {
            var placement = layer.Sprites.FirstOrDefault(item => ReferenceEquals(item, candidate.Placement));

            if (placement is not null)
                return new(layer, placement);
        }

        return null;
    }

    private TreeNode? FindSpriteStructureNode(SpritePlacementNode placement) =>
        _structurePlacements.GetValueOrDefault(placement.Placement);

    private void SelectSpriteStructureNode(SpritePlacementNode placement)
    {
        if (FindSpriteStructureNode(placement) is not { } node)
            return;

        bool refreshing = _refreshingStructure;
        _refreshingStructure = true;

        try
        {
            _structure.SelectedNode = node;
            node.EnsureVisible();
        }
        finally
        {
            _refreshingStructure = refreshing;
        }
    }

    private void SelectStructureSprite(SpritePlacementNode selected)
    {
        if (CurrentSpritePlacement(selected) is not { } placement)
            return;

        CancelSpritePlacement();
        ClearResourceDrop();
        _structureSpriteSelection = placement;

        if (!ReferenceEquals(_selectedLayer, placement.Layer))
            SetSelectedTile(placement.Layer, 0, 0);

        _selectedSprite = _visualIndexes.TryGetValue(placement.Placement, out int index)
            ? _spriteVisuals[index]
            : null;
        _preview.SelectSprite(_selectedSprite);
        ShowPlacementProperties(placement);
        SelectSpriteStructureNode(placement);
        UpdateSpriteStatus();
        UpdateSpriteSourceCommands();
    }

    private void SynchronizeSpriteStructureSelection(SceneSpriteVisual? visual)
    {
        if (visual is not null)
        {
            var placement = new SpritePlacementNode(visual.Layer, visual.Placement);

            if (CurrentSpritePlacement(placement) is null)
                return;

            _structureSpriteSelection = placement;

            if (!ReferenceEquals(_selectedLayer, visual.Layer))
            {
                ClearResourceDrop();
                SetSelectedTile(visual.Layer, 0, 0);
            }

            SelectSpriteStructureNode(placement);
            ShowPlacementProperties(placement);
        }
        else if (_structureSpriteSelection is not null)
        {
            _structureSpriteSelection = null;
            bool refreshing = _refreshingStructure;
            _refreshingStructure = true;

            try
            {
                if (_selectedLayer is { } layer && Definition.Layers.Contains(layer))
                    SelectLayerNode(layer);
            }
            finally
            {
                _refreshingStructure = refreshing;
            }

            RefreshSelectionProperties();
        }

        UpdateSpriteSourceCommands();
    }

    private void RefreshSpriteStructureNodes()
    {
        if (_refreshingStructure || _structure.Nodes.Count == 0)
            return;

        var selected = _selectedSprite is { } visual
            ? new SpritePlacementNode(visual.Layer, visual.Placement)
            : CurrentSpritePlacement(_structureSpriteSelection);
        bool removedSelection = selected is null && _structureSpriteSelection is not null;
        _structureSpriteSelection = selected;
        _refreshingStructure = true;
        _structure.BeginUpdate();

        try
        {
            // A full structure refresh may already have built these rows. Discovery
            // changes artwork independently of layer membership and ordering.
            _structurePlacements.Clear();

            foreach (TreeNode node in _structure.Nodes[0].Nodes)
            {
                if (node.Tag is not SceneLayerDefinition layer)
                    continue;

                if (node.Nodes.Count == layer.Sprites.Count &&
                    node.Nodes.Cast<TreeNode>().Select(child => (child.Tag as SpritePlacementNode)?.Placement)
                        .SequenceEqual(layer.Sprites))
                {
                    foreach (TreeNode child in node.Nodes)
                    {
                        var placement = ((SpritePlacementNode)child.Tag!).Placement;
                        _structurePlacements[placement] = child;
                        var label = PlacementLabel(placement);

                        if (child.Text != label)
                            child.Text = label;
                    }

                    continue;
                }

                bool expanded = node.IsExpanded;
                node.Nodes.Clear();
                AddSpriteStructureNodes(node, layer);

                if (expanded)
                    node.Expand();
            }

            HideSpriteStructureCheckboxes();

            if (selected is not null)
                SelectSpriteStructureNode(selected);
            else if (removedSelection && _selectedLayer is { } layer)
                SelectLayerNode(layer);
        }
        finally
        {
            _structure.EndUpdate();
            _refreshingStructure = false;
        }

        if (selected is not null)
        {
            if (!ReferenceEquals(_selectedLayer, selected.Layer))
                SetSelectedTile(selected.Layer, 0, 0);

            ShowPlacementProperties(selected);
        }
        else if (removedSelection)
        {
            RefreshSelectionProperties();
        }

        UpdateSpriteSourceCommands();
    }

    private void FocusPlacementProperties(SpritePlacementNode selected)
    {
        if (CurrentSpritePlacement(selected) is not { } placement || !CommitEdits())
            return;

        SelectStructureSprite(placement);
        ShowPane("Sprite properties");
        _selectionProperties.Focus();
    }

    private void DuplicateStructurePlacement(SpritePlacementNode selected)
    {
        if (CurrentSpritePlacement(selected) is not { } placement || !CommitEdits())
            return;

        CancelSpritePlacement();

        try
        {
            var position = placement.Placement.Position;
            var duplicate = Document.DuplicatePlacement(placement.Layer, placement.Placement, new(position.X + 1, position.Y + 1));
            _selectedSprite = null;
            _structureSpriteSelection = new(placement.Layer, duplicate);
            RefreshSpriteVisuals();
            SelectStructureSprite(_structureSpriteSelection!);
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            UpdateSpriteStatus(ex.Message);
        }
    }

    private void RemoveStructurePlacement(SpritePlacementNode selected)
    {
        if (CurrentSpritePlacement(selected) is not { } placement || !CommitEdits())
            return;

        CancelSpritePlacement();
        Document.RemovePlacement(placement.Layer, placement.Placement);
        RefreshSpriteVisuals();
    }

    private void HideSpriteStructureCheckboxes()
    {
        if (!_structure.IsHandleCreated || _structure.Nodes.Count == 0)
            return;

        foreach (TreeNode layer in _structure.Nodes[0].Nodes)
        {
            foreach (TreeNode node in layer.Nodes)
            {
                if (node.Tag is not SpritePlacementNode)
                    continue;

                var item = new NativeTreeItem { Mask = 8, Item = node.Handle, StateMask = 0xF000 };
                SendTreeMessage(_structure.Handle, 0x113F, 0, ref item);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeTreeItem
    {
        public uint Mask;
        public nint Item;
        public uint State;
        public uint StateMask;
        public nint Text;
        public int TextLength;
        public int Image;
        public int SelectedImage;
        public int Children;
        public nint Parameter;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern nint SendTreeMessage(nint window, int message, nint parameter, ref NativeTreeItem item);
}
