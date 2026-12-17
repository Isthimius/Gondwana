using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private readonly TilesheetSourceBrowser _sourceBrowser = new();
    private readonly ListView _sourceFrames;

    private readonly Label _framePlaybackHint = new()
    {
        Dock = DockStyle.Fill,
        Text = "Pause to inspect the current frame",
        TextAlign = ContentAlignment.MiddleCenter,
        Visible = false
    };

    private readonly PropertyGrid _sourceProperties = new()
    {
        Dock = DockStyle.Fill,
        ToolbarVisible = false,
        HelpVisible = true,
        PropertySort = PropertySort.Categorized,
        AccessibleName = "Inherited frame properties"
    };

    private RegionTag? _sourceRegion;
    private bool _restoringSourceSelection;
    private FrameTag? SelectedSourceFrame => _sourceBrowser.SelectedFrameTag as FrameTag;

    private void ConfigureSourceBrowser()
    {
        SourceNavigationNode.Attach(_sourceTree, address => OpenSourceRequested?.Invoke(address));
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
        if (_restoringSourceSelection)
            return;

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

    private void RefreshSourcesPreservingSelection()
    {
        var selectedRegion = _sourceTree.SelectedNode?.Tag as RegionTag;
        var selectedSource = selectedRegion?.Source ?? _sourceTree.SelectedNode?.Tag as TilesheetSource;
        var selectedFrame = SelectedSourceFrame;
        bool showingSource = _preview.IsShowingSourceFrame;
        _syncingSourceTreeSelection = true;
        _syncingPreviewSelection = true;
        _restoringSourceSelection = true;

        try
        {
            _preview.ClearSourceFrame();
            RefreshSelectedDefinition();

            if (selectedSource is not null)
            {
                var root = _sourceTree.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                    node.Tag is TilesheetSource candidate &&
                    candidate.Resource == selectedSource.Resource &&
                    candidate.Definition.Name == selectedSource.Definition.Name);

                if (root is not null)
                {
                    var region = root.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                        node.Tag is RegionTag tag && string.Equals(
                            tag.Region.Name, selectedRegion?.Region.Name, StringComparison.OrdinalIgnoreCase));

                    if (selectedRegion is null)
                        _sourceTree.SelectedNode = root;
                    else if (region is not null)
                    {
                        _sourceTree.SelectedNode = region;
                        region.EnsureVisible();

                        if (selectedFrame is not null)
                            _sourceBrowser.SelectFrame(selectedFrame.X, selectedFrame.Y);
                    }
                }
            }
        }
        finally
        {
            _restoringSourceSelection = false;
            _syncingPreviewSelection = false;
            _syncingSourceTreeSelection = false;
        }

        if (showingSource && _frames.SelectedIndices.Count == 1)
            ShowSelectedAnimationFrameSource();
        else if (showingSource && SelectedSourceFrame is { } frame)
            ShowSourceFrame(frame);
        else if (!PreviewIsPlaying && _frames.SelectedIndices.Count == 1)
            ShowPreviewFrameProperties();
    }

    private void ShowSourceFrame(FrameTag frame, AnimationFrameDefinition? animationFrame = null)
    {
        EndPreviewSession();
        _sourceProperties.SelectedObject = animationFrame is null
            ? new SourceFramePropertyAdapter(frame.Source.Definition, frame.Region, frame.X, frame.Y)
            : new AnimationFramePropertyAdapter(Document, animationFrame,
                frame.Source.Definition, frame.Region, frame.X, frame.Y);
        var definition = frame.Source.CreateFrame(frame.Region, frame.X, frame.Y);

        _preview.ShowSourceFrame(
            ResolveFramePreview(definition),
            $"{definition.Tilesheet}:{definition.RegionName} ({definition.XTile},{definition.YTile})");
    }

    private void ShowPreviewFrameProperties()
    {
        if (_preview.IsShowingSourceFrame)
        {
            // Tilesheet selections supply their own inspector. An unavailable machine clip has no frame.
            if (_previewSession is not null)
                _sourceProperties.SelectedObject = null;

            return;
        }

        var cycle = _preview.DisplayedAnimation;
        int index = _preview.CurrentFrameIndex;

        if (cycle is not null && index >= 0 && index < cycle.Frames.Count)
        {
            var frame = cycle.Frames[index];
            var source = _previewSession is { } session ? session.FindFrameSource(frame.Tilesheet) : FindSource(frame.Tilesheet);

            if (source is not null && source.TryResolve(frame, out var region, out _))
            {
                _sourceProperties.SelectedObject = ReferenceEquals(cycle, Definition)
                    ? new AnimationFramePropertyAdapter(Document, frame, source.Definition, region!, frame.XTile, frame.YTile)
                    : new ReadOnlyAnimationFramePropertyAdapter(frame, source.Definition, region!);
                return;
            }
        }

        _sourceProperties.SelectedObject = null;
    }

    private void ShowSelectedAnimationFrameSource()
    {
        if (!CanEditListedFrames || _frames.SelectedIndices.Count != 1 ||
            _frames.Items[_frames.SelectedIndices[0]].Tag is not AnimationFrameDefinition frame ||
            !Definition.Frames.Contains(frame))
        {
            return;
        }

        EndPreviewSession();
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
            ShowSourceFrame(new FrameTag(region.Source, region.Region, frame.XTile, frame.YTile), frame);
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
