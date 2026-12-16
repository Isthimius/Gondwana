using System.Drawing.Drawing2D;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class AnimationPreviewControl : Control
{
    private readonly AnimationPreviewPlayback _playback = new();
    private Func<AnimationFrameDefinition, FramePreview?>? _resolver;
    private AnimationDefinition? _definition;
    private string? _captionPrefix;
    private float? _zoom;
    private bool _sourcePreviewActive;
    private FramePreview? _sourcePreview;
    private string? _sourcePreviewCaption;
    private OverlaySettings? _overlaySettings;
    private readonly Func<OverlayKind, bool> _overlayVisible;

    internal HashSet<OverlayKind> Overlays { get; } =
        [OverlayKind.Frames, OverlayKind.SelectedFrame, OverlayKind.Padding, OverlayKind.Overhang, OverlayKind.Collision];

    /// <summary>Opts the authoring preview into the shared GTS frame overlays and returns its toolbar menu.</summary>
    internal ToolStripDropDownButton CreateAuthoringOverlayMenu(OverlaySettings? settings = null)
    {
        if (_overlaySettings is null)
        {
            _overlaySettings = settings ?? OverlaySettings.Default;
            _overlaySettings.Changed += OverlayColorsChanged;
        }

        return OverlayMenu.Create(this, _overlaySettings,
        [
            (OverlayKind.Frames, "Frames: tile bounds", true),
            (OverlayKind.SelectedFrame, "Selected frame", true),
            (OverlayKind.Padding, "Padding: padded cell", true),
            (OverlayKind.Overhang, "Overhang: world extent at source scale", true),
            (OverlayKind.Collision, "Collision: effective bounds", true)
        ], _overlayVisible, SetOverlayVisible);
    }

    internal void SetOverlayVisible(OverlayKind kind, bool visible)
    {
        if (visible)
            Overlays.Add(kind);
        else
            Overlays.Remove(kind);

        Invalidate();
    }

    private void OverlayColorsChanged(object? sender, EventArgs e) => Invalidate();

    /// <summary>
    /// Gets whether playback is active.
    /// </summary>
    public bool IsPlaying => _playback.IsPlaying;

    /// <summary>
    /// Gets the current frame index.
    /// </summary>
    public int CurrentFrameIndex => _playback.CurrentFrameIndex;

    /// <summary>Gets whether a source selection is displayed instead of the animation playback frame.</summary>
    public bool IsShowingSourceFrame => _sourcePreviewActive;

    internal AnimationDefinition? DisplayedAnimation => _sourcePreviewActive ? null : _definition;

    internal FramePreview? ResolveAnimationFrame(AnimationFrameDefinition frame) => _resolver?.Invoke(frame);

    /// <summary>
    /// Occurs when the current preview frame changes.
    /// </summary>
    public event EventHandler? CurrentFrameChanged;

    internal event EventHandler? CycleCompleted
    {
        add => _playback.Completed += value;
        remove => _playback.Completed -= value;
    }

    /// <summary>Occurs when playback starts or stops, including automatic stops.</summary>
    public event EventHandler? PlaybackChanged;

    /// <summary>Creates a double-buffered animation preview with playback initially paused.</summary>
    public AnimationPreviewControl()
    {
        _overlayVisible = Overlays.Contains;
        ToolingAppearance.PreserveColors(this);
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = ToolingAppearance.Palette.Surface;
        ForeColor = ToolingAppearance.Palette.Foreground;
        _playback.CurrentFrameChanged += (_, e) =>
        {
            CurrentFrameChanged?.Invoke(this, e);
            Invalidate();
        };

        _playback.PlaybackChanged += (_, e) =>
        {
            PlaybackChanged?.Invoke(this, e);
            Invalidate();
        };
    }

    /// <summary>Assigns the preview definition and resolver, clamps the current frame index, and requests a repaint.</summary>
    /// <param name="definition">The mutable definition read during playback.</param>
    /// <param name="resolver">Resolves a frame to borrowed preview data, or null when unavailable.</param>
    /// <param name="captionPrefix">Optional context identifying the selected object.</param>
    public void Configure(
        AnimationDefinition definition,
        Func<AnimationFrameDefinition, FramePreview?> resolver,
        string? captionPrefix = null)
    {
        _definition = definition;
        _resolver = resolver;
        _captionPrefix = captionPrefix;
        _playback.Configure(definition);

        Invalidate();
    }

    internal void RefreshCycleFrames()
    {
        _playback.ClampFrameIndex();
        Invalidate();
    }

    internal void StartCycle(AnimationDefinition definition, Func<AnimationFrameDefinition, FramePreview?> resolver,
        string? captionPrefix, bool play)
    {
        Configure(definition, resolver, captionPrefix);
        Restart();

        if (play)
            Play();
        else
            Pause();
    }

    /// <summary>Pauses playback and displays a source frame independently of the animation frame index.</summary>
    /// <param name="preview">Borrowed preview data, or null for an unavailable frame.</param>
    /// <param name="caption">Text identifying the source selection.</param>
    public void ShowSourceFrame(
        FramePreview? preview,
        string caption)
    {
        _sourcePreviewActive = true;
        _sourcePreview = preview;
        _sourcePreviewCaption = caption;
        Pause();
        _playback.ClearEndState();
        CurrentFrameChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>
    /// Clears the frame displayed from the source tilesheet.
    /// </summary>
    public void ClearSourceFrame()
    {
        if (!_sourcePreviewActive)
            return;

        _sourcePreviewActive = false;
        _sourcePreview = null;
        _sourcePreviewCaption = null;
        Invalidate();
    }

    /// <summary>
    /// Toggles animation preview playback.
    /// </summary>
    public void TogglePlay()
    {
        if (IsPlaying)
            Pause();
        else
            Play();
    }

    /// <summary>Starts playback from the current frame, or stays paused when no frames or a valid positive duration are available.</summary>
    public void Play()
    {
        ClearSourceFrame();
        _playback.Play();
        Invalidate();
    }

    /// <summary>Pauses playback at the current position.</summary>
    public void Pause()
    {
        _playback.Pause();
        Invalidate();
    }

    /// <summary>Resets to the first frame while preserving whether playback is running or paused.</summary>
    public void Restart()
    {
        ClearSourceFrame();
        _playback.Restart();
        Invalidate();
    }

    /// <summary>Pauses playback and advances once using the configured cycle traversal behavior.</summary>
    public void Step()
    {
        ClearSourceFrame();
        _playback.Step();
        Invalidate();
    }

    /// <summary>Sets magnification and requests a repaint.</summary>
    /// <param name="zoom">Explicit scale factor, or null to fit the current preview.</param>
    public void SetZoom(float? zoom)
    {
        _zoom = zoom;
        Invalidate();
    }

    internal float ZoomBy(float factor)
    {
        var frame = _sourcePreview;

        if (!_sourcePreviewActive && _definition is { Frames.Count: > 0 } definition)
            frame = ResolveAnimationFrame(CurrentFrameOf(definition));

        float fit = frame is { } preview ? FitScale(DisplayBounds(preview)) : 1f;
        float current = _zoom ?? fit;
        // Small frames can already exceed 16x in Fit. Allow magnification from that scale too.
        float maximum = Math.Max(current, 16f * Math.Max(1f, fit));
        float next = Math.Clamp(current * factor, 0.01f, maximum);
        SetZoom(next);
        return next;
    }

    private AnimationFrameDefinition CurrentFrameOf(AnimationDefinition definition) =>
        definition.Frames[Math.Clamp(CurrentFrameIndex, 0, definition.Frames.Count - 1)];

    /// <summary>Advances playback deterministically for authoring regression tests.</summary>
    internal bool Advance() => _playback.Advance();

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var graphics = e.Graphics;

        using (var checker = new HatchBrush(
                   HatchStyle.LargeCheckerBoard,
                   ToolingAppearance.Palette.Surface,
                   ToolingAppearance.Palette.Background))
        {
            graphics.FillRectangle(checker, ClientRectangle);
        }

        if (_sourcePreviewActive)
        {
            if (_sourcePreview is not { } sourcePreview)
            {
                DrawMessage(
                    graphics,
                    _sourcePreviewCaption is { Length: > 0 }
                        ? $"No preview source for {_sourcePreviewCaption}."
                        : "No preview source for the selected GTS frame.");

                return;
            }

            DrawFrame(
                graphics,
                sourcePreview,
                _sourcePreviewCaption ?? "Selected GTS frame");

            return;
        }

        if (_definition is null ||
            _definition.Frames.Count == 0)
        {
            DrawMessage(graphics, "Add frames to preview the animation.");
            return;
        }

        if (_playback.IsHiddenAtEnd)
        {
            DrawMessage(graphics, "Tile hidden at end of Simple cycle.");
            return;
        }

        var frame = CurrentFrameOf(_definition);
        var preview = ResolveAnimationFrame(frame);

        if (preview is null)
        {
            DrawMessage(
                graphics,
                $"No preview source for {frame.Tilesheet} / {frame.RegionName} / ({frame.XTile}, {frame.YTile}).");

            return;
        }

        var caption =
            (_captionPrefix is null ? "" : _captionPrefix + " · ") +
            $"Frame {CurrentFrameIndex + 1}/{_definition.Frames.Count}  " +
            $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})";

        DrawFrame(graphics, preview.Value, caption);
    }

    private RectangleF DisplayBounds(FramePreview preview)
    {
        if (_overlaySettings is null || preview.Overlays is not { } overlays)
            return preview.SourceBounds;

        var bounds = overlays.VisibleBounds(_overlayVisible);
        bounds.Inflate(4, 4);
        return bounds;
    }

    private float FitScale(RectangleF bounds) =>
        bounds.Width <= 0 || bounds.Height <= 0 ? 1f : Math.Max(0.01f,
            Math.Min((ClientSize.Width - 40f) / bounds.Width, (ClientSize.Height - 60f) / bounds.Height));

    private void DrawFrame(
        Graphics graphics,
        FramePreview preview,
        string caption)
    {
        var source = preview.SourceBounds;

        if (source.Width <= 0 || source.Height <= 0)
        {
            DrawMessage(graphics, "Selected frame has invalid dimensions.");
            return;
        }

        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.SmoothingMode = SmoothingMode.None;

        var extent = DisplayBounds(preview);
        float scale = _zoom ?? FitScale(extent);

        if (_overlaySettings is not null && preview.Overlays is { } overlays)
        {
            var state = graphics.Save();
            graphics.TranslateTransform(
                (ClientSize.Width - extent.Width * scale) / 2 - extent.X * scale,
                (ClientSize.Height - extent.Height * scale) / 2 - extent.Y * scale);
            graphics.ScaleTransform(scale, scale);
            graphics.DrawImage(preview.Image, source, source, GraphicsUnit.Pixel);
            overlays.Draw(graphics, _overlaySettings, _overlayVisible, scale, selected: true);
            graphics.Restore(state);
        }
        else
        {
            var width = Math.Max(1, (int)Math.Round(source.Width * scale));
            var height = Math.Max(1, (int)Math.Round(source.Height * scale));

            var destination = new Rectangle(
                (ClientSize.Width - width) / 2,
                (ClientSize.Height - height) / 2,
                width,
                height);

            graphics.DrawImage(preview.Image, destination, source, GraphicsUnit.Pixel);
        }

        TextRenderer.DrawText(
            graphics,
            caption,
            Font,
            new Rectangle(
                6,
                ClientSize.Height - 28,
                ClientSize.Width - 12,
                22),
            ForeColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis);
    }

    private void DrawMessage(Graphics graphics, string message)
    {
        TextRenderer.DrawText(
            graphics,
            message,
            Font,
            ClientRectangle,
            ForeColor,
            TextFormatFlags.WordBreak |
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (!Visible)
            Pause();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_overlaySettings is not null)
                _overlaySettings.Changed -= OverlayColorsChanged;

            _playback.Dispose();
            _sourcePreview = null;
            _resolver = null;
            _definition = null;
        }

        base.Dispose(disposing);
    }
}
