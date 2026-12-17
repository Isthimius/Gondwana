using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Shared tilesheet/region navigation and virtual frame thumbnails. Editors own sources and editing actions.</summary>
internal sealed class TilesheetSourceBrowser : UserControl
{
    internal TreeView SourceTree { get; } = new()
    {
        Dock = DockStyle.Top,
        Height = 140,
        HideSelection = false,
        ShowNodeToolTips = true,
        AccessibleName = "Tilesheets and regions"
    };

    internal ListView Frames { get; } = new()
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

    private readonly Label _regionCaption = new()
    {
        Dock = DockStyle.Top,
        Height = 28,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        Text = "Select a region to browse its frames."
    };

    private readonly ImageList _frameImages = new()
    {
        ColorDepth = ColorDepth.Depth32Bit,
        TransparentColor = Color.Transparent
    };

    private readonly Dictionary<int, int> _thumbnailIndices = [];
    private TilesheetRegionDefinition? _region;
    private Bitmap? _image;
    private Func<int, int, object>? _createFrameTag;
    private Func<int, int, Rectangle>? _frameBounds;
    private long _columns;
    private bool _changingRegion;

    internal event EventHandler? FrameSelected;
    internal event EventHandler? FrameActivated;

    internal object? SelectedFrameTag => Frames.SelectedIndices.Count == 1
        ? FrameTagAt(Frames.SelectedIndices[0])
        : null;

    internal TilesheetSourceBrowser()
    {
        Dock = DockStyle.Fill;
        var frames = new Panel { Dock = DockStyle.Fill };
        frames.Controls.Add(Frames);
        frames.Controls.Add(_regionCaption);
        Controls.Add(frames);
        Controls.Add(new Splitter { Dock = DockStyle.Top, Height = 4, MinSize = 45, MinExtra = 100 });
        Controls.Add(SourceTree);
        int thumbnailSize = ToolbarSizing.Pixels(40, Frames.DeviceDpi);
        _frameImages.ImageSize = new Size(thumbnailSize, thumbnailSize);
        Frames.LargeImageList = _frameImages;
        Frames.HandleCreated += (_, _) => UpdateSourceFrameSpacing();
        Frames.FontChanged += (_, _) => UpdateSourceFrameSpacing();
        Frames.DrawItem += DrawSourceFrame;
        Frames.RetrieveVirtualItem += RetrieveFrame;
        Frames.SelectedIndexChanged += (_, _) => NotifyFrameSelection();

        // Clicking the highlighted thumbnail still chooses this source pane.
        Frames.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && Frames.GetItemAt(e.X, e.Y) is not null)
                NotifyFrameSelection();
        };

        Frames.ItemActivate += (_, _) => FrameActivated?.Invoke(this, EventArgs.Empty);
        NavigationSizing.Attach(SourceTree, CreateSourceTreeImages);
    }

    private void NotifyFrameSelection()
    {
        if (!_changingRegion)
            FrameSelected?.Invoke(this, EventArgs.Empty);
    }

    private object? FrameTagAt(int index) =>
        _columns > 0 && index >= 0 && index < Frames.VirtualListSize
            ? _createFrameTag?.Invoke((int)(index % _columns), (int)(index / _columns))
            : null;

    private void RetrieveFrame(object? sender, RetrieveVirtualItemEventArgs e)
    {
        var item = new ListViewItem(e.ItemIndex.ToString()) { Tag = FrameTagAt(e.ItemIndex) };

        if (_region is not null && _columns > 0 && item.Tag is not null)
        {
            int x = (int)(e.ItemIndex % _columns);
            int y = (int)(e.ItemIndex / _columns);
            item.ToolTipText = $"{_region.Name} · Frame {e.ItemIndex} ({x}, {y})";

            if (!_thumbnailIndices.TryGetValue(e.ItemIndex, out int imageIndex))
            {
                imageIndex = -1;

                try
                {
                    if (_image is not null && _frameBounds is not null)
                        imageIndex = AddFrameThumbnail(_frameImages, _image, _frameBounds(x, y));
                }
                catch (OverflowException)
                {
                    // Invalid geometry remains inspectable without crashing the browser.
                }

                _thumbnailIndices.Add(e.ItemIndex, imageIndex);
            }

            item.ImageIndex = imageIndex;
        }

        e.Item = item;
    }

    /// <summary>Displays a region using borrowed artwork and editor-specific frame identities.</summary>
    internal void ShowRegion(
        TilesheetRegionDefinition? region,
        Bitmap? image = null,
        Func<int, int, object>? createFrameTag = null,
        Func<int, int, Rectangle>? frameBounds = null)
    {
        _changingRegion = true;
        Frames.BeginUpdate();

        try
        {
            Frames.SelectedIndices.Clear();
            Frames.VirtualListSize = 0;
            _region = region;
            _image = image;
            _createFrameTag = createFrameTag;
            _frameBounds = frameBounds;
            _columns = 0;
            _thumbnailIndices.Clear();
            _frameImages.Images.Clear();

            if (region is null)
            {
                _regionCaption.Text = "Select a region to browse its frames.";
                return;
            }

            var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);
            _columns = columns;
            Frames.VirtualListSize = (int)Math.Clamp(columns * rows, 0, int.MaxValue);
            UpdateSourceFrameSpacing();
            _regionCaption.Text = $"{region.Name} · {columns * rows} frames · {region.TileSize.Width} × {region.TileSize.Height} px";
        }
        finally
        {
            Frames.EndUpdate();
            _changingRegion = false;
        }
    }

    internal bool SelectFrame(int x, int y)
    {
        long index = y * _columns + x;

        if (x < 0 || y < 0 || x >= _columns || index < 0 || index >= Frames.VirtualListSize)
            return false;

        Frames.SelectedIndices.Clear();
        Frames.Items[(int)index].Selected = true;
        Frames.Items[(int)index].Focused = true;
        Frames.EnsureVisible((int)index);
        return true;
    }

    internal static TreeNode CreateSourceNode(
        TilesheetDefinition definition,
        AuthoringResource resource,
        object sourceTag,
        Func<TilesheetRegionDefinition, object> regionTag)
    {
        var address = new ResourceAddress(resource, definition.Name);
        var root = new SourceNavigationNode($"{definition.Name}  [{Path.GetFileName(resource.Path)}]", address)
        {
            Tag = sourceTag,
            ToolTipText = address.ToString(),
            ImageKey = "tilesheet",
            SelectedImageKey = "tilesheet"
        };

        foreach (var region in definition.Regions)
        {
            var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);

            root.Nodes.Add(new SourceNavigationNode($"{region.Name}  ({columns} × {rows})", address with { Region = region.Name })
            {
                Tag = regionTag(region),
                ImageKey = "region",
                SelectedImageKey = "region"
            });
        }

        return root;
    }

    internal static PaneToolStrip CreateToolbar(
        string name,
        Action reload,
        Action addLoose,
        Action addPacked,
        Action remove,
        bool showReload = true)
    {
        var bar = new PaneToolStrip(name);

        if (showReload)
            bar.AddCommand("Reload sources", ToolbarGlyphs.EditingCommand.Reload, (_, _) => reload());

        bar.AddCommand("Add GTS…", ToolbarGlyphs.EditingCommand.Add, (_, _) => addLoose(), showText: true);
        bar.AddCommand("Add from GAF…", ToolbarGlyphs.EditingCommand.GafImage, (_, _) => addPacked(), showText: true);
        bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => remove());
        return bar;
    }

    private void UpdateSourceFrameSpacing()
    {
        if (!Frames.IsHandleCreated || Frames.VirtualListSize == 0)
            return;

        const int SetIconSpacing = 0x1035;
        const int GetItemSpacing = 0x1033;

        // Keep sixteen pixels between thumbnail images and compact the native row gap.
        SendListMessage(Frames.Handle, SetIconSpacing, 0, -1);
        int spacing = (int)SendListMessage(Frames.Handle, GetItemSpacing, 0, 0);
        int width = _frameImages.ImageSize.Width + 16;
        int height = (spacing >> 16) & 0xffff;
        int itemHeight = Frames.GetItemRect(0).Height;
        int gap = Math.Max(0, height - itemHeight);
        int rowHeight = itemHeight + Math.Max(1, (int)Math.Round(gap / 4d));
        SendListMessage(Frames.Handle, SetIconSpacing, 0, (rowHeight << 16) | width);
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
        int size = _frameImages.ImageSize.Width;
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
            _frameImages.Draw(e.Graphics, icon.X, icon.Y, e.Item.ImageIndex);

        var caption = Rectangle.FromLTRB(card.Left, icon.Bottom + 2, card.Right, card.Bottom);

        TextRenderer.DrawText(
            e.Graphics,
            e.Item.Text,
            Frames.Font,
            caption,
            selected ? palette.SelectionForeground : palette.Foreground,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (e.Item.Focused && Frames.Focused)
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

    internal static int AddFrameThumbnail(
        ImageList imageList,
        Bitmap image,
        Rectangle sourceBounds,
        int replaceIndex = -1)
    {
        if (sourceBounds.Width <= 0 ||
            sourceBounds.Height <= 0 ||
            sourceBounds.X < 0 ||
            sourceBounds.Y < 0 ||
            (long)sourceBounds.X + sourceBounds.Width > image.Width ||
            (long)sourceBounds.Y + sourceBounds.Height > image.Height)
        {
            return -1;
        }

        int thumbnailSize = imageList.ImageSize.Width;
        using var thumbnail = new Bitmap(thumbnailSize, thumbnailSize);

        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.SmoothingMode = SmoothingMode.None;

            float scale = Math.Min(
                (float)thumbnailSize / sourceBounds.Width,
                (float)thumbnailSize / sourceBounds.Height);

            int width = Math.Max(
                1,
                (int)Math.Round(sourceBounds.Width * scale));

            int height = Math.Max(
                1,
                (int)Math.Round(sourceBounds.Height * scale));

            var destination = new Rectangle(
                (thumbnailSize - width) / 2,
                (thumbnailSize - height) / 2,
                width,
                height);

            graphics.DrawImage(
                image,
                destination,
                sourceBounds,
                GraphicsUnit.Pixel);
        }

        _ = imageList.Handle;

        if (replaceIndex >= 0)
        {
            imageList.Images[replaceIndex] = thumbnail;
            return replaceIndex;
        }

        imageList.Images.Add(thumbnail);
        return imageList.Images.Count - 1;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image = null;
            _createFrameTag = null;
            _frameBounds = null;
            Frames.LargeImageList = null;
            _frameImages.Dispose();
        }

        base.Dispose(disposing);
    }
}
