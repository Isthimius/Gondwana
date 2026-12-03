using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private readonly TilesheetSourceBrowser _sourceBrowser = new();
    private readonly ListView _sourceFrames;

    private readonly PropertyGrid _sourceProperties = new()
    {
        Dock = DockStyle.Fill,
        ToolbarVisible = false,
        HelpVisible = true,
        PropertySort = PropertySort.NoSort,
        AccessibleName = "Inherited frame properties"
    };

    private RegionTag? _sourceRegion;
    private FrameTag? SelectedSourceFrame => _sourceBrowser.SelectedFrameTag as FrameTag;

    private void ConfigureSourceBrowser()
    {
        _sourceBrowser.FrameSelected += (_, _) => SourceFrameSelected();
        _sourceBrowser.FrameActivated += (_, _) => AddSelectedSourceFrame();
    }

    private void ShowSourceRegion(RegionTag? region)
    {
        _sourceRegion = region;
        _sourceProperties.SelectedObject = null;
        _preview.ClearSourceFrame();

        if (region is null)
            _sourceBrowser.ShowRegion(null);
        else
            _sourceBrowser.ShowRegion(
                region.Region,
                region.Source.Image,
                (x, y) => new FrameTag(region.Source, region.Region, x, y),
                (x, y) => TilesheetSource.FrameBounds(region.Region, x, y));
    }

    private void SourceFrameSelected()
    {
        if (SelectedSourceFrame is not { } frame)
        {
            _sourceProperties.SelectedObject = null;
            _preview.ClearSourceFrame();
            return;
        }

        if (!_syncingSourceTreeSelection)
            ClearAnimationFrameSelection();

        ShowSourceFrame(frame);
    }

    private void ShowSourceFrame(FrameTag frame)
    {
        _sourceProperties.SelectedObject = new SourceFramePropertyAdapter(frame.Source.Definition, frame.Region, frame.X, frame.Y);
        var definition = frame.Source.CreateFrame(frame.Region, frame.X, frame.Y);

        _preview.ShowSourceFrame(
            ResolveFramePreview(definition),
            $"{definition.Tilesheet}:{definition.RegionName} ({definition.XTile},{definition.YTile})");
    }

    private void ShowPreviewFrameProperties()
    {
        int index = _preview.CurrentFrameIndex;

        if (index >= 0 && index < Definition.Frames.Count)
        {
            var frame = Definition.Frames[index];
            var source = FindSource(frame.Tilesheet);

            if (source is not null && source.TryResolve(frame, out var region, out _))
            {
                _sourceProperties.SelectedObject = new SourceFramePropertyAdapter(
                    source.Definition,
                    region!,
                    frame.XTile,
                    frame.YTile);

                return;
            }
        }

        _sourceProperties.SelectedObject = null;
    }

    private void ShowSelectedAnimationFrameSource()
    {
        if (_frames.SelectedIndices.Count != 1 ||
            _frames.Items[_frames.SelectedIndices[0]].Tag is not AnimationFrameDefinition frame)
        {
            return;
        }

        _syncingSourceTreeSelection = true;

        try
        {
            var source = FindSource(frame.Tilesheet);
            var regionNode = _sourceTree.Nodes.Cast<TreeNode>()
                .Where(node => ReferenceEquals(node.Tag, source))
                .SelectMany(node => node.Nodes.Cast<TreeNode>())
                .FirstOrDefault(node => node.Tag is RegionTag tag &&
                    string.Equals(tag.Region.Name, frame.RegionName, StringComparison.OrdinalIgnoreCase));

            if (regionNode?.Tag is not RegionTag region ||
                !region.Source.TryResolve(frame, out _, out _))
            {
                _sourceTree.SelectedNode = null;
                ShowSourceRegion(null);

                _preview.ShowSourceFrame(
                    null,
                    $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})");

                return;
            }

            _sourceTree.SelectedNode = regionNode;
            regionNode.EnsureVisible();

            if (_sourceRegion != region)
                ShowSourceRegion(region);

            _sourceBrowser.SelectFrame(frame.XTile, frame.YTile);
            ShowSourceFrame(new FrameTag(region.Source, region.Region, frame.XTile, frame.YTile));
        }
        finally
        {
            _syncingSourceTreeSelection = false;
        }
    }

    private void ClearAnimationFrameSelection()
    {
        foreach (ListViewItem item in _frames.SelectedItems.Cast<ListViewItem>().ToList())
            item.Selected = false;
    }
}
