using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private sealed record RegionTag(SpriteTilesheetSource Source, TilesheetRegionDefinition Region);
    private sealed record FrameTag(SpriteTilesheetSource Source, TilesheetRegionDefinition Region, int X, int Y);

    private void ConfigureSourceBrowser()
    {
        SourceNavigationNode.Attach(_sourceTree, address => OpenSourceRequested?.Invoke(address));
        _sourceTree.AfterSelect += (_, e) => ShowSourceRegion(e.Node?.Tag as RegionTag);
        _sourceBrowser.FrameActivated += (_, _) =>
        {
            if (SelectedTemplate is not { } entry ||
                _sourceBrowser.SelectedFrameTag is not FrameTag frame ||
                !_sources.Contains(frame.Source))
                return;

            Document.AssignFrame(entry, frame.Source.CreateFrame(frame.Region, frame.X, frame.Y));
            PreviewFrameAssignment(entry);
        };
    }

    private void ShowSourceRegion(RegionTag? region)
    {
        if (region is null)
            _sourceBrowser.ShowRegion(null);
        else
            _sourceBrowser.ShowRegion(
                region.Region,
                region.Source.Image,
                (x, y) => new FrameTag(region.Source, region.Region, x, y),
                (x, y) => SpriteTilesheetSource.FrameBounds(region.Region, x, y));
    }

    private ToolStrip BuildSourceToolbar() => TilesheetSourceBrowser.CreateToolbar(
        "GsprGtsSourcesToolbar",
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

    private void ChooseTilesheetSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "GTS|*.gts",
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            TryLoad(() => AddTilesheetSources(dialog.FileNames));
            UpdateValidation();
        }
    }

    private void RemoveSelectedTilesheetSource()
    {
        if (SelectedTilesheetSource() is not { } source ||
            Document.RemoveTilesheetSource(source.Definition.Name) == 0)
            return;

        // Removing a source does not erase an authored frame reference.
        RefreshSelectedDefinition();
    }

    private SpriteTilesheetSource? SelectedTilesheetSource() => _sourceTree.SelectedNode?.Tag switch
    {
        SpriteTilesheetSource source => source,
        RegionTag region => region.Source,
        _ => null
    };

    private void ClearTilesheetBrowser()
    {
        if (_sourceBrowser.IsDisposed)
            return;

        // Release the borrowed bitmap before its owning source is disposed.
        _sourceBrowser.ShowRegion(null);
        _sourceTree.Nodes.Clear();
    }

    private void AddTilesheetNode(SpriteTilesheetSource source)
    {
        var root = TilesheetSourceBrowser.CreateSourceNode(
            source.Definition,
            source.Resource,
            source,
            region => new RegionTag(source, region));

        _sourceTree.Nodes.Add(root);
        root.Expand();
        NavigationSizing.RefreshImages(_sourceTree);

        if (_sourceTree.SelectedNode is null)
            SelectTilesheetRoot(source);
    }

    private void SelectTilesheetRoot(
        SpriteTilesheetSource source,
        string? regionName = null,
        FrameTag? frame = null)
    {
        var root = _sourceTree.Nodes.Cast<TreeNode>()
            .FirstOrDefault(node => ReferenceEquals(node.Tag, source));

        if (root is null)
            return;

        var region = root.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
            node.Tag is RegionTag tag && string.Equals(tag.Region.Name, regionName, StringComparison.OrdinalIgnoreCase));

        var selected = region ?? (root.Nodes.Count > 0 ? root.Nodes[0] : root);
        _sourceTree.SelectedNode = selected;
        selected.EnsureVisible();

        if (region is not null && frame is not null)
            _sourceBrowser.SelectFrame(frame.X, frame.Y);
    }

    internal static TilesheetFrameDrag? CreateSourceFrameDrag(ListViewItem item) =>
        item.Tag is FrameTag frame
            ? new(
                new ResourceAddress(frame.Source.Resource, frame.Source.Definition.Name),
                frame.Region.Name,
                frame.X,
                frame.Y)
            : null;
}
