using System.Drawing.Drawing2D;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Physical GANI sources, their member keys, and the selected cycle's ordered frames.</summary>
internal sealed class AnimationSourceBrowser : UserControl
{
    internal TreeView SourceTree { get; } = new()
    {
        Dock = DockStyle.Top,
        Height = 140,
        HideSelection = false,
        ShowNodeToolTips = true,
        AccessibleName = "Animation sources and keys"
    };

    private readonly AnimationFrameStrip _frames = new();
    internal SceneAnimationSource? SelectedSource => SourceTree.SelectedNode?.Tag as SceneAnimationSource;
    internal event Action<SceneAnimationSource, AnimationFrameDefinition>? FrameDragged;

    internal AnimationSourceBrowser(Func<SceneAnimationSource, AnimationFrameDefinition, FramePreview?> resolve)
    {
        Dock = DockStyle.Fill;
        Controls.Add(_frames);
        Controls.Add(new Splitter { Dock = DockStyle.Top, Height = 4, MinSize = 45, MinExtra = 100 });
        Controls.Add(SourceTree);
        NavigationSizing.Attach(SourceTree, CreateTreeImages, NavigationIconSize.Medium);
        SourceTree.AfterSelect += (_, _) => _frames.Configure(SelectedSource,
            frame => SelectedSource is { } source ? resolve(source, frame) : null);
        _frames.FrameDragged += frame =>
        {
            if (SelectedSource is { } source)
                FrameDragged?.Invoke(source, frame);
        };
    }

    internal void RefreshSources(IEnumerable<SceneAnimationSource> sources)
    {
        string? selected = SelectedSource?.Definition.Key;
        var collapsed = SourceTree.Nodes.Cast<TreeNode>().Where(node => !node.IsExpanded)
            .Select(node => node.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _frames.Configure(null, null);
        SourceTree.BeginUpdate();

        try
        {
            SourceTree.Nodes.Clear();

            foreach (var group in sources.GroupBy(source => source.Resource)
                         .OrderBy(group => group.Key.Path, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(group => group.Key.EntryName, StringComparer.OrdinalIgnoreCase))
            {
                var resource = group.Key;
                string identity = resource.Path + "|" + resource.EntryName;
                var root = new TreeNode(resource.EntryName is { } entry
                    ? $"{entry} [{Path.GetFileName(resource.Path)}]"
                    : Path.GetFileName(resource.Path))
                {
                    Name = identity,
                    ImageKey = "source",
                    SelectedImageKey = "source",
                    ToolTipText = resource.EntryName is null ? resource.Path : $"{resource.Path} :: {resource.EntryName}"
                };

                foreach (var source in group.OrderBy(source => source.Definition.Key, StringComparer.OrdinalIgnoreCase))
                    root.Nodes.Add(new TreeNode(source.Definition.Key)
                    {
                        Tag = source,
                        ImageKey = "animation",
                        SelectedImageKey = "animation",
                        ToolTipText = $"{source.Definition.Frames.Count} frames · {root.ToolTipText}"
                    });

                SourceTree.Nodes.Add(root);

                if (!collapsed.Contains(identity))
                    root.Expand();
            }

            Select(selected);
        }
        finally
        {
            SourceTree.EndUpdate();
        }
    }

    private static ImageList CreateTreeImages(int pixels)
    {
        var images = new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit };
        using var source = ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Animation, pixels) ?? new Bitmap(pixels, pixels);
        using var animation = ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Play, pixels) ?? new Bitmap(pixels, pixels);
        images.Images.Add("source", source);
        images.Images.Add("animation", animation);
        _ = images.Handle;
        return images;
    }

    internal void Select(string? key)
    {
        foreach (TreeNode root in SourceTree.Nodes)
        {
            foreach (TreeNode node in root.Nodes)
            {
                if ((node.Tag as SceneAnimationSource)?.Definition.Key != key)
                    continue;

                SourceTree.SelectedNode = node;
                node.EnsureVisible();
                return;
            }
        }
    }

    private sealed class AnimationFrameStrip : ScrollableControl
    {
        private SceneAnimationSource? _source;
        private Func<AnimationFrameDefinition, FramePreview?>? _resolve;
        private readonly ToolTip _tooltip = new();
        private Point _mouseDown;
        private int _dragIndex = -1;
        private int CellWidth => Math.Max(64, Font.Height * 4);
        private int ImageSize => Math.Max(40, Font.Height * 3);
        internal event Action<AnimationFrameDefinition>? FrameDragged;

        internal AnimationFrameStrip()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "Animation frames in cycle order";
        }

        internal void Configure(SceneAnimationSource? source, Func<AnimationFrameDefinition, FramePreview?>? resolve)
        {
            _source = source;
            _resolve = resolve;
            _dragIndex = -1;
            AutoScrollPosition = Point.Empty;
            UpdateMetrics();
            Invalidate();
        }

        private void UpdateMetrics()
        {
            int count = _source?.Definition.Frames.Count ?? 0;
            AutoScrollMinSize = new Size(count * CellWidth, count == 0 ? 0 : ImageSize + Font.Height + 16);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var frames = _source?.Definition.Frames;

            if (frames is null || frames.Count == 0)
            {
                TextRenderer.DrawText(e.Graphics, "Select an animation to browse its frames.", Font, ClientRectangle,
                    ForeColor, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
                return;
            }

            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            int first = Math.Max(0, -AutoScrollPosition.X / CellWidth);
            int last = Math.Min(frames.Count, first + ClientSize.Width / CellWidth + 2);
            using var checker = new HatchBrush(HatchStyle.LargeCheckerBoard,
                ToolingAppearance.Palette.Surface, ToolingAppearance.Palette.Background);

            for (int i = first; i < last; i++)
            {
                var box = new Rectangle(
                    i * CellWidth + AutoScrollPosition.X + (CellWidth - ImageSize) / 2,
                    AutoScrollPosition.Y + 6,
                    ImageSize,
                    ImageSize);
                e.Graphics.FillRectangle(checker, box);

                if (_resolve?.Invoke(frames[i]) is { } preview)
                {
                    float scale = Math.Min((float)box.Width / preview.SourceBounds.Width, (float)box.Height / preview.SourceBounds.Height);
                    var size = new Size(Math.Max(1, (int)(preview.SourceBounds.Width * scale)), Math.Max(1, (int)(preview.SourceBounds.Height * scale)));
                    e.Graphics.DrawImage(preview.Image,
                        new Rectangle(box.X + (box.Width - size.Width) / 2, box.Y + (box.Height - size.Height) / 2, size.Width, size.Height),
                        preview.SourceBounds, GraphicsUnit.Pixel);
                }

                TextRenderer.DrawText(e.Graphics, (i + 1).ToString(), Font,
                    new Rectangle(box.X, box.Bottom + 4, box.Width, Font.Height + 4), ForeColor, TextFormatFlags.HorizontalCenter);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _mouseDown = e.Location;
            _dragIndex = e.Button == MouseButtons.Left ? (e.X - AutoScrollPosition.X) / CellWidth : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var frames = _source?.Definition.Frames;
            int index = (e.X - AutoScrollPosition.X) / CellWidth;
            _tooltip.SetToolTip(this, frames is not null && index >= 0 && index < frames.Count
                ? $"{index + 1}: {frames[index].Tilesheet}:{frames[index].RegionName} ({frames[index].XTile},{frames[index].YTile})"
                : null);

            if (e.Button != MouseButtons.Left || frames is null || _dragIndex < 0 || _dragIndex >= frames.Count ||
                new Rectangle(_mouseDown.X - SystemInformation.DragSize.Width / 2,
                    _mouseDown.Y - SystemInformation.DragSize.Height / 2,
                    SystemInformation.DragSize.Width, SystemInformation.DragSize.Height).Contains(e.Location))
                return;

            var frame = frames[_dragIndex];
            _dragIndex = -1;
            FrameDragged?.Invoke(frame);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _tooltip.Dispose();

            base.Dispose(disposing);
        }
    }
}
