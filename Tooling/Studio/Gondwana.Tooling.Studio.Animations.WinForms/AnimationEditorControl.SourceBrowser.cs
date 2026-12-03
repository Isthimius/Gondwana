using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private readonly ListView _sourceFrames = new()
    {
        Dock = DockStyle.Fill,
        View = View.LargeIcon,
        VirtualMode = true,
        MultiSelect = false,
        HideSelection = false,
        ShowItemToolTips = true,
        OwnerDraw = true,
        BorderStyle = BorderStyle.None,
        AccessibleName = "Region frames"
    };

    private readonly PropertyGrid _sourceProperties = new()
    {
        Dock = DockStyle.Fill,
        ToolbarVisible = false,
        HelpVisible = true,
        PropertySort = PropertySort.NoSort,
        AccessibleName = "Inherited frame properties"
    };

    private readonly Label _sourceRegionCaption = new()
    {
        Dock = DockStyle.Top,
        AutoSize = false,
        Height = 28,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        Text = "Select a region to browse its frames."
    };

    private readonly Dictionary<int, int> _sourceThumbnailIndices = [];
    private RegionTag? _sourceRegion;
    private int _sourceColumns;

    private FrameTag? SelectedSourceFrame => _sourceFrames.SelectedIndices.Count == 1
        ? SourceFrameAt(_sourceFrames.SelectedIndices[0])
        : null;

    private Control BuildSourceBrowser()
    {
        var browser = new Panel { Dock = DockStyle.Fill };
        var frames = new Panel { Dock = DockStyle.Fill };
        frames.Controls.Add(_sourceFrames);
        frames.Controls.Add(_sourceRegionCaption);
        _sourceTree.Dock = DockStyle.Top;
        _sourceTree.Height = 140;
        browser.Controls.Add(frames);
        browser.Controls.Add(new Splitter { Dock = DockStyle.Top, Height = 4, MinSize = 45, MinExtra = 100 });
        browser.Controls.Add(_sourceTree);
        return browser;
    }

    private void ConfigureSourceBrowser()
    {
        int thumbnailSize = ToolbarSizing.Pixels(40, _sourceFrames.DeviceDpi);
        _sourceFrameImages.ImageSize = new Size(thumbnailSize, thumbnailSize);
        _sourceFrames.LargeImageList = _sourceFrameImages;
        _sourceFrames.HandleCreated += (_, _) => UpdateSourceFrameSpacing();
        _sourceFrames.FontChanged += (_, _) => UpdateSourceFrameSpacing();
        _sourceFrames.DrawItem += DrawSourceFrame;
        _sourceFrames.RetrieveVirtualItem += (_, e) =>
        {
            var frame = SourceFrameAt(e.ItemIndex);
            var item = new ListViewItem(e.ItemIndex.ToString()) { Tag = frame };

            if (frame is not null)
            {
                item.ToolTipText = $"{frame.Region.Name} · Frame {e.ItemIndex} ({frame.X}, {frame.Y})";

                if (!_sourceThumbnailIndices.TryGetValue(e.ItemIndex, out int imageIndex))
                {
                    imageIndex = frame.Source.Image is { } image
                        ? AddFrameThumbnail(_sourceFrameImages, image, TilesheetSource.FrameBounds(frame.Region, frame.X, frame.Y))
                        : -1;

                    _sourceThumbnailIndices.Add(e.ItemIndex, imageIndex);
                }

                item.ImageIndex = imageIndex;
            }

            e.Item = item;
        };

        _sourceFrames.SelectedIndexChanged += (_, _) => SourceFrameSelected();

        // Selecting an already-highlighted thumbnail is still a source-side gesture.
        _sourceFrames.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _sourceFrames.GetItemAt(e.X, e.Y) is not null)
                SourceFrameSelected();
        };

        _sourceFrames.ItemActivate += (_, _) => AddSelectedSourceFrame();
    }

    private void UpdateSourceFrameSpacing()
    {
        if (!_sourceFrames.IsHandleCreated || _sourceFrames.VirtualListSize == 0)
            return;

        const int SetIconSpacing = 0x1035;
        const int GetItemSpacing = 0x1033;

        // Keep sixteen pixels between thumbnail images and compact the native row gap.
        SendListMessage(_sourceFrames.Handle, SetIconSpacing, 0, -1);
        int spacing = (int)SendListMessage(_sourceFrames.Handle, GetItemSpacing, 0, 0);
        int width = _sourceFrameImages.ImageSize.Width + 16;
        int height = (spacing >> 16) & 0xffff;
        int itemHeight = _sourceFrames.GetItemRect(0).Height;
        int gap = Math.Max(0, height - itemHeight);
        int rowHeight = itemHeight + Math.Max(1, (int)Math.Round(gap / 4d));
        SendListMessage(_sourceFrames.Handle, SetIconSpacing, 0, (rowHeight << 16) | width);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern nint SendListMessage(nint window, int message, nint wParam, nint lParam);

    private void DrawSourceFrame(object? sender, DrawListViewItemEventArgs e)
    {
        var palette = ToolingAppearance.Palette;
        bool selected = e.Item.Selected;
        var card = Rectangle.Inflate(e.Bounds, -2, -2);
        using var background = new SolidBrush(selected ? palette.Selection : palette.Background);
        e.Graphics.FillRectangle(background, e.Bounds);
        int size = _sourceFrameImages.ImageSize.Width;
        var icon = new Rectangle(card.Left + (card.Width - size) / 2, card.Top + 4, size, size);
        using var light = new SolidBrush(palette.Surface);
        using var dark = new SolidBrush(palette.Hover);

        for (int y = 0; y < size; y += 8)
        {
            for (int x = 0; x < size; x += 8)
            {
                e.Graphics.FillRectangle(
                    (x / 8 + y / 8) % 2 == 0 ? light : dark,
                    icon.X + x,
                    icon.Y + y,
                    Math.Min(8, size - x),
                    Math.Min(8, size - y));
            }
        }

        if (e.Item.ImageIndex >= 0)
            _sourceFrameImages.Draw(e.Graphics, icon.X, icon.Y, e.Item.ImageIndex);

        var caption = Rectangle.FromLTRB(card.Left, icon.Bottom + 2, card.Right, card.Bottom);

        TextRenderer.DrawText(
            e.Graphics,
            e.Item.Text,
            _sourceFrames.Font,
            caption,
            selected ? palette.SelectionForeground : palette.Foreground,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (e.Item.Focused && _sourceFrames.Focused)
            e.DrawFocusRectangle();
    }

    private static ImageList CreateSourceTreeImages(int pixels)
    {
        var images = new ImageList
        {
            ImageSize = new Size(pixels, pixels),
            ColorDepth = ColorDepth.Depth32Bit
        };

        using var tilesheet = ToolingIconResources.CreateBitmap(IconProvider.Icons8, "icons8-small-icons.png", pixels);
        using var region = new Bitmap(pixels, pixels);

        using (var graphics = Graphics.FromImage(region))
        using (var pen = new Pen(ToolingAppearance.Palette.Foreground, 1.7f))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.ScaleTransform(pixels / 24f, pixels / 24f);
            graphics.DrawRectangle(pen, 3, 3, 12, 12);
            graphics.DrawRectangle(pen, 9, 9, 12, 12);
        }

        images.Images.Add("tilesheet", tilesheet);
        images.Images.Add("region", region);
        _ = images.Handle;
        return images;
    }

    private FrameTag? SourceFrameAt(int index) =>
        _sourceRegion is { } region && _sourceColumns > 0 && index >= 0 && index < _sourceFrames.VirtualListSize
            ? new FrameTag(region.Source, region.Region, index % _sourceColumns, index / _sourceColumns)
            : null;

    private void ShowSourceRegion(RegionTag? region)
    {
        _sourceFrames.BeginUpdate();

        try
        {
            _sourceFrames.SelectedIndices.Clear();
            _sourceFrames.VirtualListSize = 0;
            _sourceRegion = region;
            _sourceColumns = 0;
            _sourceThumbnailIndices.Clear();
            _sourceFrameImages.Images.Clear();
            _sourceProperties.SelectedObject = null;
            _preview.ClearSourceFrame();

            if (region is null)
            {
                _sourceRegionCaption.Text = "Select a region to browse its frames.";
                return;
            }

            var (columns, rows) = TilesheetDefinitionValidator.GridSize(region.Region);
            _sourceColumns = checked((int)columns);
            _sourceFrames.VirtualListSize = checked((int)Math.Min(columns * rows, int.MaxValue));
            UpdateSourceFrameSpacing();
            _sourceRegionCaption.Text = $"{region.Region.Name} · {columns * rows} frames · {region.Region.TileSize.Width} × {region.Region.TileSize.Height} px";
        }
        finally
        {
            _sourceFrames.EndUpdate();
        }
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

            int index = checked(frame.YTile * _sourceColumns + frame.XTile);
            _sourceFrames.SelectedIndices.Clear();
            _sourceFrames.Items[index].Selected = true;
            _sourceFrames.Items[index].Focused = true;
            _sourceFrames.EnsureVisible(index);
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
