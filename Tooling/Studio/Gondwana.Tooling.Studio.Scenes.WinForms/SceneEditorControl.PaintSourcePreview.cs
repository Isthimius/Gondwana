using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private readonly AnimationPreviewControl _paintSourcePreview = new() { AccessibleName = "Active paint source" };
    private readonly ToolStripButton _paintSourcePlay = new("Play") { Enabled = false };
    private readonly List<(ToolStripButton Button, PaintSourceKind? RequiredSource)> _applyToSelectionButtons = [];
    private SceneAnimationSource? _paintSourceAnimation;
    private bool _paintSourcePlaybackRequested = true;

    private void UpdateApplyToSelectionCommands()
    {
        bool hasFrame = _paintSourceKind == PaintSourceKind.Frame && SelectedPaintFrame() is not null;
        bool hasAnimation = _paintSourceKind == PaintSourceKind.Animation && SelectedPaintAnimation() is not null;

        foreach (var (button, requiredSource) in _applyToSelectionButtons)
        {
            button.Enabled = requiredSource switch
            {
                PaintSourceKind.Frame => hasFrame,
                PaintSourceKind.Animation => hasAnimation,
                _ => hasFrame || hasAnimation
            };
        }
    }

    private ToolStrip BuildPaintSourcePreviewToolbar()
    {
        var bar = BuildFramePreviewToolbar(
            "GscnPaintSourcePreviewToolbar",
            _paintSourcePreview,
            _paintSourcePlay,
            playing => _paintSourcePlaybackRequested = playing);
        bar.Items.Add(new ToolStripSeparator());
        AddApplyToSelectionCommand(bar);
        _paintSourcePreview.VisibleChanged += (_, _) => UpdatePaintSourcePreviewVisibility();
        return bar;
    }

    private void UpdatePaintSourcePreviewVisibility()
    {
        if (!IsFramePreviewVisible(_paintSourcePreview))
            _paintSourcePreview.Pause();
        else if (_paintSourceAnimation is not null && _paintSourcePlaybackRequested)
            _paintSourcePreview.Play();
    }

    // DockPanelSuite can hide a pane without changing the child control's Visible flag.
    private static bool IsFramePreviewVisible(AnimationPreviewControl preview) =>
        preview.Visible && preview.Parent is DockContent { IsHidden: false, DockState: DockState.Document };

    private void RefreshPaintSourcePreview()
    {
        if (IsDisposed || Disposing || _restoringSourceSelection)
            return;

        UpdateApplyToSelectionCommands();

        if (_paintSourceKind == PaintSourceKind.Animation && SelectedPaintAnimation() is { } animation)
        {
            bool restart = !ReferenceEquals(animation, _paintSourceAnimation);
            _paintSourceAnimation = animation;
            _paintSourcePlay.Enabled = animation.Definition.Frames.Count > 0;
            _paintSourcePreview.Configure(animation.Definition,
                frame => ResolveAnimationBrowserFrame(animation, frame), animation.Definition.Key);
            _paintSourcePreview.ClearSourceFrame();

            if (restart)
            {
                _paintSourcePreview.Restart();

                if (_paintSourcePlaybackRequested && IsFramePreviewVisible(_paintSourcePreview))
                    _paintSourcePreview.Play();
                else
                    _paintSourcePreview.Pause();
            }

            return;
        }

        _paintSourceAnimation = null;
        _paintSourcePlay.Enabled = false;

        if (_paintSourceKind == PaintSourceKind.Frame && SelectedPaintFrame() is { } selected)
        {
            var frame = selected.Source.CreateFrame(selected.Region, selected.X, selected.Y);
            FramePreview? image = selected.Source.Image is not null && selected.Source.TryResolve(frame, out _, out var bounds)
                ? new FramePreview(selected.Source.Image, bounds)
                : null;

            _paintSourcePreview.ShowSourceFrame(image,
                $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})");
            return;
        }

        _paintSourcePreview.ShowSourceFrame(null, "paint source. Select a tilesheet frame or animation");
    }

    private static PaneToolStrip BuildFramePreviewToolbar(
        string name,
        AnimationPreviewControl preview,
        ToolStripButton play,
        Action<bool> playbackChanged)
    {
        var bar = new PaneToolStrip(name)
        {
            LayoutStyle = ToolStripLayoutStyle.Flow,
            AutoSize = true,
            CanOverflow = false,
            ShowItemToolTips = true
        };
        ((FlowLayoutSettings)bar.LayoutSettings!).WrapContents = true;

        play.Click += (_, _) =>
        {
            // Automatic stops for static sources or hidden panes must not change this preference.
            bool playing = !preview.IsPlaying;
            playbackChanged(playing);

            if (playing && IsFramePreviewVisible(preview))
                preview.Play();
            else
                preview.Pause();
        };

        bar.Items.Add(play);
        bar.SetCommandGlyph(play, pixels => ToolbarGlyphs.CreateEditingBitmap(
            preview.IsPlaying ? ToolbarGlyphs.EditingCommand.Pause : ToolbarGlyphs.EditingCommand.Play,
            pixels) ?? new Bitmap(pixels, pixels));

        preview.PlaybackChanged += (_, _) =>
        {
            play.Text = preview.IsPlaying ? "Pause" : "Play";
            play.ToolTipText = play.Text;
            play.AccessibleName = play.Text;
            bar.RefreshGlyph(play);
        };

        var zoom = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        zoom.Items.AddRange(["Fit", "1x", "2x", "4x"]);
        zoom.SelectedIndex = 0;
        zoom.SelectedIndexChanged += (_, _) => preview.SetZoom(zoom.SelectedIndex switch
        {
            1 => 1f,
            2 => 2f,
            3 => 4f,
            _ => null
        });

        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(new ToolStripLabel("Zoom"));
        bar.Items.Add(zoom);
        bar.SetLogicalWidth(zoom, 80);
        return bar;
    }

    private static Control BuildPreviewRoleHeader(string role, ToolbarGlyphs.EditingCommand command, Color accent)
    {
        var palette = ToolingAppearance.Palette;
        var header = new Panel
        {
            Dock = DockStyle.Top,
            BackColor = Color.FromArgb(
                (palette.Surface.R * 4 + accent.R) / 5,
                (palette.Surface.G * 4 + accent.G) / 5,
                (palette.Surface.B * 4 + accent.B) / 5),
            ForeColor = palette.Foreground
        };

        var label = new Label
        {
            Dock = DockStyle.Fill,
            Text = role,
            AccessibleName = role + " preview role",
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        var icon = new PictureBox { Dock = DockStyle.Left, SizeMode = PictureBoxSizeMode.CenterImage };
        var stripe = new Panel { Dock = DockStyle.Left, BackColor = accent };
        header.Controls.AddRange([label, icon, stripe]);
        ToolingAppearance.PreserveColors(header);

        void ScaleHeader()
        {
            int dpi = header.DeviceDpi;
            header.Height = Math.Max(ToolbarSizing.Pixels(28, dpi), header.Font.Height + ToolbarSizing.Pixels(8, dpi));
            icon.Width = ToolbarSizing.Pixels(30, dpi);
            stripe.Width = ToolbarSizing.Pixels(4, dpi);
            var previous = icon.Image;
            icon.Image = ToolbarGlyphs.CreateEditingBitmap(command, ToolbarSizing.Pixels(16, dpi));
            previous?.Dispose();
        }

        header.DpiChangedAfterParent += (_, _) => ScaleHeader();
        header.FontChanged += (_, _) => ScaleHeader();
        header.Disposed += (_, _) => icon.Image?.Dispose();
        ScaleHeader();
        return header;
    }
}
