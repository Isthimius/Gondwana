using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// A retained-mode text drawable with wrapping, multi-line (\n) support, horizontal/vertical
/// alignment, padding, optional shadow/outline effects, and auto-shrink to fit.
/// </summary>
/// <remarks>
/// <para>
/// <c>TextBlock</c> caches a line layout derived from the current text, font, bounds, and
/// wrapping settings, and only rebuilds when any of those change. Newlines (<c>\n</c>) are
/// respected as hard breaks; long lines wrap to the available width when wrapping is enabled.
/// </para>
/// <para>
/// Horizontal alignment (left/center/right) and vertical alignment (top/center/bottom) are
/// applied per frame. Optional background fill, shadow, and outline can be enabled for
/// readability. When a minimum font size is specified, the control will step down from the
/// requested size until the text fits within the height or the minimum is reached.
/// </para>
/// </remarks>
/// <example>
/// // Centered, wrapped headline with shadow and outline
/// var headline = new TextBlock(surface, new Rectangle(0, 0, 640, 140))
///     .SetText("Gondwana welcomes you\n- render boldly.")
///     .SetFont(SKTypeface.Default, 28f, minSize: 16f)
///     .SetColors(SKColors.White, SKColors.Transparent)
///     .SetAlignment(SKTextAlign.Center, TextBlock.VerticalAlign.Center)
///     .EnableWrapping(true)
///     .SetMaxLines(3)
///     .UseShadow(true)
///     .UseOutline(true);
/// </example>
public partial class TextBlock : DirectDrawingMovableBase
{
    private string _text = string.Empty;

    private SKColor _foreColor = SKColors.White;
    private SKColor _backColor = SKColors.Transparent;

    private bool _useOutline = false;

    private bool _useShadow = false;
    private float _shadowDx = 2f, _shadowDy = 2f;
    private byte _shadowAlpha = 128;
    private float _shadowBlurSigma = 1.5f; // 0 = no blur

    private ColorPulse _textPulse = new();

    // Caller-owned timing retains the text-specific first-frame and large-delta policy.
    private long? _pulseLastTick;
    private float _timeSec;

    // current resolved color used for drawing (defaults to _foreColor)
    private SKColor _resolvedForeColor;

    /// <summary>
    /// Creates a new <see cref="TextBlock"/> bound to a render surface and rectangle.
    /// </summary>
    /// <param name="renderSurfaceHost">The target render surface host responsible for drawing.</param>
    /// <param name="mode">The coordinate space in which the text block is drawn.</param>
    /// <param name="sceneLayer">The scene layer used for world-space drawing, or null for view drawing.</param>
    /// <param name="view">The view used for view-local drawing, or null for scene-layer drawing.</param>
    /// <param name="screenBounds">The bounds in view-local pixels for view drawing.</param>
    /// <param name="worldBounds">The bounds in world pixels for scene-layer drawing.</param>
    /// <param name="nickname">An optional name identifying the text block.</param>
    private TextBlock(
        RenderSurfaceHostBase renderSurfaceHost,
        DirectDrawingMode mode,
        SceneLayer? sceneLayer,
        View? view,
        Rectangle? screenBounds,
        Rectangle? worldBounds,
        string? nickname = null)
        : base(
            renderSurfaceHost,
            mode,
            sceneLayer,
            view,
            screenBounds,
            worldBounds,
            nickname)
    {
        _resolvedForeColor = _foreColor;
    }

    /// <summary>
    /// Creates a new <see cref="TextBlock"/> that draws in world space on the specified scene layer.
    /// </summary>
    /// <param name="renderSurfaceHost">The render surface host that owns this direct drawing.</param>
    /// <param name="sceneLayer">The scene layer used for world-space positioning and refresh.</param>
    /// <param name="view">The optional view associated with the text block.</param>
    /// <param name="worldBounds">The text block bounds in world coordinates.</param>
    /// <param name="nickname">An optional nickname used to identify the text block.</param>
    public TextBlock(
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        View? view,
        Rectangle worldBounds,
        string? nickname = null)
        : this(
            renderSurfaceHost,
            DirectDrawingMode.SceneLayer,
            sceneLayer,
            view,
            screenBounds: null,
            worldBounds: worldBounds,
            nickname: nickname)
    {
    }

    /// <summary>
    /// Creates a new <see cref="TextBlock"/> that draws in screen space relative to a view.
    /// </summary>
    /// <param name="renderSurfaceHost">The render surface host that owns this direct drawing.</param>
    /// <param name="view">The view the text block is associated with.</param>
    /// <param name="screenBounds">The text block bounds in screen coordinates.</param>
    /// <param name="nickname">An optional nickname used to identify the text block.</param>
    public TextBlock(
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        Rectangle screenBounds,
        string? nickname = null)
        : this(
            renderSurfaceHost,
            DirectDrawingMode.View,
            sceneLayer: null,
            view: view,
            screenBounds: screenBounds,
            worldBounds: null,
            nickname: nickname)
    {
    }

    /// <summary>
    /// Sets the current text content and rebuilds layout as needed.
    /// If no reveal animation is active, the text is shown fully.
    /// If a reveal animation is active, the target length is synced to the new text.
    /// </summary>
    /// <remarks>
    /// Active reveals retain their visible character count, clamped to the replacement text.
    /// Word reveal rebuilds its boundaries and continues with the next not-fully-revealed word.
    /// Replacement resets accumulated reveal time and warms up on the next update; it raises no events itself.
    /// </remarks>
    /// <param name="text">The new text to display (null is treated as an empty string).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetText(string text)
    {
        _text = text ?? string.Empty;
        _layoutDirty = true;

        if (_textRevealMode == TextRevealMode.None)
        {
            // when not revealing, default to fully visible
            _revealCharCount = _text.Length;
        }
        else
        {
            // keep the animation's target in sync with the new text
            _revealTargetCharCount = _text.Length;

            // if we had already revealed more than the new length, clamp it
            if (_revealCharCount > _revealTargetCharCount)
                _revealCharCount = _revealTargetCharCount;

            if (_textRevealMode == TextRevealMode.WordsPerSecond)
                RebuildWordBoundaries();

            // optional: smooth start after text swap
            _revealAccum = 0f;
            // if you added a dedicated reveal timer, warm it so first frame doesn't "time-warp"
            _revealLastTick = 0; // keep this if you're using the separate reveal timer
        }

        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the foreground (text) and background colors using Skia colors.
    /// </summary>
    /// <param name="fg">Text color.</param>
    /// <param name="bg">Background color (drawn as a solid rect if alpha &gt; 0).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetColors(SKColor fg, SKColor bg)
    {
        _foreColor = fg;
        _backColor = bg;
        _resolvedForeColor = fg; // keep resolved in sync
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the foreground (text) and background colors using System.Drawing colors.
    /// </summary>
    /// <param name="fg">Text color.</param>
    /// <param name="bg">Background color (drawn as a solid rect if alpha &gt; 0).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetColors(Color fg, Color bg) => SetColors(fg.ToSKColor(), bg.ToSKColor());

    /// <summary>
    /// Enables or disables drawing a drop shadow behind the text (parameters are configured via <see cref="SetShadow(float, float, byte, float)"/>).
    /// </summary>
    /// <param name="enable">True to enable the shadow; false to disable.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock UseShadow(bool enable = true)
    {
        _useShadow = enable;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Configures the drop shadow effect for text rendering.
    /// </summary>
    /// <param name="dx">
    /// Horizontal offset in pixels for the shadow. Positive values move the shadow right, negative left.
    /// </param>
    /// <param name="dy">
    /// Vertical offset in pixels for the shadow. Positive values move the shadow down, negative up.
    /// </param>
    /// <param name="alpha">
    /// Opacity of the shadow (0-255). Higher values make the shadow darker and more opaque.
    /// </param>
    /// <param name="blurSigma">
    /// Blur radius in pixels for the shadow's softness. Set to 0 for a hard shadow. Typical range: 1.0-3.0.
    /// </param>
    /// <remarks>
    /// <para>
    /// Call this after <see cref="UseShadow(bool)"/> to fine-tune the offset, opacity, and blur strength
    /// of the text shadow. This method sets the internal paint values and marks the text block as dirty
    /// so it will be redrawn on the next render pass.
    /// </para>
    /// </remarks>
    /// <returns>The current <see cref="TextBlock"/> instance for method chaining.</returns>
    public TextBlock SetShadow(
        float dx,
        float dy,
        byte alpha = 128,
        float blurSigma = 1.5f)
    {
        _shadowDx = dx;
        _shadowDy = dy;
        _shadowAlpha = alpha;
        _shadowBlurSigma = MathF.Max(0f, blurSigma);
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Enables or disables a 1-pixel outline stroke around the text glyphs.
    /// </summary>
    /// <param name="enable">True to enable an outline; false to disable.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock UseOutline(bool enable = true)
    {
        _useOutline = enable;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Animates the text color between <paramref name="from"/> and <paramref name="to"/> over <paramref name="periodSec"/> seconds.
    /// </summary>
    /// <param name="from">Starting text color.</param>
    /// <param name="to">Ending text color.</param>
    /// <param name="periodSec">Time in seconds for one full pulse cycle.</param>
    /// <param name="enabled">True to enable pulsing; false to disable.</param>
    /// <param name="triangle">True to use a triangle waveform; otherwise a sine wave is used.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock PulseColor(
        Color from,
        Color to,
        float periodSec,
        bool enabled = true,
        bool triangle = false)
    {
        _textPulse.Configure(
            from.ToSKColor(),
            to.ToSKColor(),
            periodSec,
            enabled,
            triangle);

        // start from base time; force a redraw
        _resolvedForeColor = _foreColor;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Stops text color pulsing and restores the base foreground color.
    /// </summary>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock StopColorPulse()
    {
        _textPulse.Stop();
        _resolvedForeColor = _foreColor; // restore base
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Advances internal animations (pulse, typewriter/word reveal) based on the current tick, and
    /// then allows the base class to progress fade and bookkeeping. Called once per frame.
    /// </summary>
    /// <param name="tick">High-resolution tick value for this frame.</param>
    public override void Update(long tick)
    {
        if (tick == _lastTick)
            return;

        AdvanceColorPulse(tick);
        AdvanceTextReveal(tick);

        // Let the base advance fade tween and set _lastTick
        base.Update(tick);
    }

    private void AdvanceColorPulse(long tick)
    {
        // --- PULSE TIMING (independent) ---
        float dtPulse = 0f;

        if (_pulseLastTick.HasValue)
            dtPulse = HighResTimer.GetDuration(_pulseLastTick.Value, tick);

        _pulseLastTick = tick;

        if (dtPulse > 0f && dtPulse < 1f)
            _timeSec += dtPulse;

        if (_textPulse.Enabled)
        {
            var c = _textPulse.GetColor(_timeSec);

            if (c != _resolvedForeColor)
            {
                _resolvedForeColor = c;
                ForceRefresh();
            }
        }
        else
        {
            // keep resolved color at base if not pulsing
            if (_resolvedForeColor != _foreColor)
            {
                _resolvedForeColor = _foreColor;
                ForceRefresh();
            }
        }
    }

    /// <summary>
    /// Draws the laid-out text block contents into the destination rectangle.
    /// </summary>
    /// <param name="backbuffer">The backbuffer that provides the target drawing surface.</param>
    /// <param name="destRectScreen">The destination rectangle in screen space.</param>
    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        var canvas = backbuffer.Canvas;
        var rect = destRectScreen.ToSKRect();

        float zoom = ResolveTextScale(Mode, RenderContext.Current?.ViewportZoom ?? 1f);

        // Scale "pixel-like" adornments with zoom so text behaves like other world-space drawables.
        float hPad = HorizontalPadding * zoom;
        float vPad = VerticalPadding * zoom;
        float shadowDx = _shadowDx * zoom;
        float shadowDy = _shadowDy * zoom;
        float shadowBlur = _shadowBlurSigma * zoom;
        float outlineWidth = 1.5f * zoom;

        // Background
        if (_backColor.Alpha != 0)
        {
            using var bg = new SKPaint { Color = _backColor };
            canvas.DrawRect(rect, bg);
        }

        _typeface ??= SKTypeface.Default;

        // Build a paint we can reuse for layout + draw (TEXT SIZE IS IN SCREEN PIXELS)
        using var paint = new SKPaint
        {
            Typeface = _typeface ?? SKTypeface.Default,
            TextSize = _fontSize * zoom,
            Color = _resolvedForeColor,
            IsAntialias = true,
            IsStroke = false,
            TextAlign = _hAlign
        };

        float innerW = Math.Max(0, rect.Width - hPad * 2f);
        float innerH = Math.Max(0, rect.Height - vPad * 2f);

        PrepareLayoutForDraw(paint, zoom, innerW, innerH);

        List<string> drawLines = GetVisibleLines();

        bool wasTruncatedByMaxLines = _maxLines.HasValue && drawLines.Count > _maxLines.Value;

        // Apply max-lines cap at draw time
        int linesToDraw = _maxLines.HasValue ? Math.Min(drawLines.Count, _maxLines.Value) : drawLines.Count;

        if (linesToDraw > 0 && wasTruncatedByMaxLines)
        {
            drawLines[linesToDraw - 1] = FitLineWithEllipsis(paint, drawLines[linesToDraw - 1], innerW);
        }

        // Vertical start (Skia draws at baseline, so apply ascent shift)
        var fm = paint.FontMetrics;
        float baselineShift = -fm.Ascent;

        float contentH = linesToDraw * _lineHeight;
        float maximumScrollOffset = Math.Max(0f, contentH - innerH);

        if (maximumScrollOffset > 0f)
            maximumScrollOffset += VerticalScrollEndPaddingPx;

        float yStart = maximumScrollOffset > 0f
            ? rect.Top + vPad
            : _vAlign switch
            {
                VerticalAlign.Center => rect.Top + vPad + Math.Max(0, (innerH - contentH) * 0.5f),
                VerticalAlign.Bottom => rect.Bottom - vPad - contentH,
                _ => rect.Top + vPad
            };

        float scrollOffset = Math.Min(_verticalScrollOffsetPx * zoom, maximumScrollOffset);
        yStart -= scrollOffset;

        // Horizontal anchor per line
        float xAnchorLeft = rect.Left + hPad;
        float xAnchorCenter = rect.MidX;
        float xAnchorRight = rect.Right - hPad;

        canvas.Save();
        canvas.ClipRect(rect);

        float y = yStart;

        for (int i = 0; i < linesToDraw; i++)
        {
            var line = drawLines[i];

            float x = _hAlign switch
            {
                SKTextAlign.Center => xAnchorCenter,
                SKTextAlign.Right => xAnchorRight,
                _ => xAnchorLeft
            };

            if (_useShadow)
            {
                using var shadow = paint.Clone();
                shadow.IsStroke = false;

                shadow.MaskFilter = shadowBlur > 0f
                    ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadowBlur)
                    : null;

                shadow.Color = new SKColor(
                    0,
                    0,
                    0,
                    _shadowAlpha);

                // manually offset
                canvas.DrawText(
                    line,
                    x + shadowDx,
                    y + baselineShift + shadowDy,
                    shadow);
            }

            if (_useOutline)
            {
                using var outline = paint.Clone();
                outline.IsStroke = true;
                outline.StrokeWidth = outlineWidth;
                outline.Color = SKColors.Black;

                canvas.DrawText(
                    line,
                    x,
                    y + baselineShift,
                    outline);
            }

            canvas.DrawText(
                line,
                x,
                y + baselineShift,
                paint);

            y += _lineHeight;

            // safety clip
            if (y > rect.Bottom)
                break;
        }

        canvas.Restore();
    }

    #region public readonly properties

    /// <summary>Gets the current raw text content.</summary>
    public string Text => _text;

    /// <summary>Gets the configured foreground (text) color.</summary>
    public SKColor ForeColor => _foreColor;

    /// <summary>Gets the configured background color.</summary>
    public SKColor BackColor => _backColor;

    /// <summary>Gets a value indicating whether an outline stroke is enabled.</summary>
    public bool OutlineEnabled => _useOutline;

    /// <summary>Gets a value indicating whether a drop shadow is enabled.</summary>
    public bool ShadowEnabled => _useShadow;

    /// <summary>Gets the horizontal shadow offset (in pixels).</summary>
    public float ShadowDx => _shadowDx;

    /// <summary>Gets the vertical shadow offset (in pixels).</summary>
    public float ShadowDy => _shadowDy;

    /// <summary>Gets the shadow opacity (0-255).</summary>
    public byte ShadowAlpha => _shadowAlpha;

    /// <summary>Gets the blur radius for the shadow (sigma, in pixels).</summary>
    public float ShadowBlurSigma => _shadowBlurSigma;

    /// <summary>Gets a value indicating whether color pulsing is enabled.</summary>
    public bool PulseTextEnabled => _textPulse.Enabled;

    /// <summary>Gets the starting color for the pulse effect.</summary>
    public SKColor PulseFrom => _textPulse.From;

    /// <summary>Gets the ending color for the pulse effect.</summary>
    public SKColor PulseTo => _textPulse.To;

    /// <summary>Gets the pulse period in seconds.</summary>
    public float PulsePeriodSec => _textPulse.PeriodSec;

    /// <summary>Gets the pulse waveform currently in use.</summary>
    public PulseWave PulseWaveValue => _textPulse.Triangle ? PulseWave.Triangle : PulseWave.Sine;

    /// <summary>Gets the currently resolved (effective) foreground color used for drawing.</summary>
    public SKColor ResolvedForeColor => _resolvedForeColor;

    #endregion public readonly properties

    /// <summary>
    /// Selects the waveform used by <see cref="PulseColor(Color, Color, float, bool, bool)"/>.
    /// </summary>
    public enum PulseWave
    {
        /// <summary>Sine wave: smooth continuous pulse between colors.</summary>
        Sine,

        /// <summary>Triangle wave: linear fade-in/out between colors.</summary>
        Triangle
    }

    private readonly object _eventLock = new();

    /// <summary>
    /// Releases managed resources used by the text block.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when disposing managed resources; otherwise, <see langword="false"/>.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_eventLock)
            {
                TextRevealed = null;
                TextRevealComplete = null;
            }
        }

        base.Dispose(disposing);
    }
}
