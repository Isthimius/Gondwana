using System.Collections.ObjectModel;
using System.Drawing;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

public partial class TextBlock
{
    /// <summary>
    /// Vertical alignment options for multi-line text within the control's bounds.
    /// </summary>
    public enum VerticalAlign
    {
        /// <summary>Align text to the top of the inner content area.</summary>
        Top,

        /// <summary>Center text vertically within the inner content area.</summary>
        Center,

        /// <summary>Align text to the bottom of the inner content area.</summary>
        Bottom
    }

    private readonly List<string> _lines = new();
    private readonly List<int> _lineSourceStarts = new();
    private float _lineHeight;
    private bool _layoutDirty = true;
    private float _layoutTextSize;
    private (float FontSize, float? MinFontSize, float Width, float Height, float Spacing, int? MaxLines)? _drawLayoutInputs;
    private ReadOnlyCollection<string>? _readOnlyLines;

    private float _fontSize = 16f;
    private float? _minFontSize = null;
    private SKTypeface? _typeface = null;
    private bool _wrapText = true;
    private int? _maxLines = null;

    private SKTextAlign _hAlign = SKTextAlign.Left;
    private VerticalAlign _vAlign = VerticalAlign.Top;
    private float _verticalScrollOffsetPx;
    private float _verticalScrollEndPaddingPx;

    /// <summary>
    /// Gets or sets a scale factor applied to the computed line height (1.0 = natural spacing).
    /// </summary>
    public float LineSpacingMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Gets or sets the horizontal padding (in pixels) on both left and right sides of the text.
    /// </summary>
    public float HorizontalPadding { get; set; } = 0f;

    /// <summary>
    /// Gets or sets the vertical padding (in pixels) on both top and bottom sides of the text.
    /// </summary>
    public float VerticalPadding { get; set; } = 0f;

    /// <summary>
    /// Gets or sets the vertical text-content scroll offset in native pixels.
    /// </summary>
    /// <remarks>
    /// The offset is applied after text layout and is clipped to this text block's bounds.
    /// Use <see cref="MeasureMaximumVerticalScrollOffsetPx"/> to determine the valid upper bound.
    /// </remarks>
    public float VerticalScrollOffsetPx
    {
        get => _verticalScrollOffsetPx;
        set
        {
            if (!float.IsFinite(value) || value < 0f)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (Math.Abs(_verticalScrollOffsetPx - value) < 0.001f)
                return;

            _verticalScrollOffsetPx = value;
            ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets extra scrollable space after the final laid-out line.
    /// </summary>
    /// <remarks>
    /// Applied only when the text already exceeds the available height. This lets dense
    /// diagnostics and log views move the final glyph descent clear of the clip edge.
    /// </remarks>
    public float VerticalScrollEndPaddingPx
    {
        get => _verticalScrollEndPaddingPx;
        set
        {
            if (!float.IsFinite(value) || value < 0f)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (Math.Abs(_verticalScrollEndPaddingPx - value) < 0.001f)
                return;

            _verticalScrollEndPaddingPx = value;
            ForceRefresh();
        }
    }

    /// <summary>
    /// Measures the maximum vertical scroll offset required to expose all currently laid-out text.
    /// </summary>
    /// <returns>
    /// The maximum scroll offset in the text block's native coordinate units, or zero when the
    /// laid-out text fits within the available content height.
    /// </returns>
    public float MeasureMaximumVerticalScrollOffsetPx()
    {
        Rectangle bounds = Mode == DirectDrawingMode.View ? ScreenBounds : WorldBounds;
        float innerWidth = Math.Max(0f, bounds.Width - HorizontalPadding * 2f);
        float innerHeight = Math.Max(0f, bounds.Height - VerticalPadding * 2f);

        _typeface ??= SKTypeface.Default;

        using var paint = new SKPaint
        {
            Typeface = _typeface,
            TextSize = _fontSize,
            TextAlign = _hAlign
        };

        float fontSize = _fontSize;
        float minimumFontSize = _minFontSize ?? 0f;

        while (true)
        {
            paint.TextSize = fontSize;
            RebuildLayout(paint, innerWidth);

            int drawableLines = _maxLines.HasValue
                ? Math.Min(_lines.Count, _maxLines.Value)
                : _lines.Count;

            float contentHeight = drawableLines * _lineHeight;
            bool exceedsHeight = contentHeight > innerHeight;
            bool exceedsWidth = _lines.Any(line => paint.MeasureText(line) > innerWidth);

            if (_minFontSize.HasValue &&
                (exceedsHeight || exceedsWidth) &&
                fontSize > minimumFontSize)
            {
                fontSize = Math.Max(minimumFontSize, fontSize - 1f);
                continue;
            }

            float maximumOffset = Math.Max(0f, contentHeight - innerHeight);

            if (maximumOffset > 0f)
                maximumOffset += VerticalScrollEndPaddingPx;

            // Measurement may have laid out at an auto-shrunk font size. Force the next draw
            // to rebuild from the configured font settings rather than reusing measurement state.
            _layoutDirty = true;
            return maximumOffset;
        }
    }

    /// <summary>
    /// Sets symmetric horizontal and vertical padding and invalidates cached layout.
    /// </summary>
    /// <param name="horizontal">Horizontal padding in pixels for both left and right sides.</param>
    /// <param name="vertical">Vertical padding in pixels for both top and bottom sides.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetPadding(float horizontal, float vertical)
    {
        if (!float.IsFinite(horizontal) || horizontal < 0f)
            throw new ArgumentOutOfRangeException(nameof(horizontal));

        if (!float.IsFinite(vertical) || vertical < 0f)
            throw new ArgumentOutOfRangeException(nameof(vertical));

        HorizontalPadding = horizontal;
        VerticalPadding = vertical;
        _layoutDirty = true;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the text-block size while preserving its current position and invalidates cached layout.
    /// </summary>
    /// <param name="size">The new text-block size.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetSize(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(size), size, "Text block size must be positive.");

        if (Mode == DirectDrawingMode.View)
            ScreenBounds = new Rectangle(ScreenBounds.Location, size);
        else
            WorldBounds = new Rectangle(WorldBounds.Location, size);

        _layoutDirty = true;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the font face and size (and optional minimum size for auto-shrink).
    /// </summary>
    /// <param name="typeface">Typeface to use; defaults to <see cref="SKTypeface.Default"/> if null.</param>
    /// <param name="size">Requested font size in pixels.</param>
    /// <param name="minSize">Optional minimum size for auto-shrink; if set, layout will step down to fit height.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetFont(SKTypeface typeface, float size, float? minSize = null)
    {
        _typeface = typeface;
        _fontSize = size;
        _minFontSize = minSize;
        _layoutDirty = true;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the horizontal and vertical alignment used when drawing the laid-out lines within the bounds.
    /// </summary>
    /// <param name="h">Horizontal alignment (Left, Center, Right).</param>
    /// <param name="v">Vertical alignment (Top, Center, Bottom).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetAlignment(SKTextAlign h, VerticalAlign v)
    {
        _hAlign = h;
        _vAlign = v;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Enables or disables word wrapping when laying out paragraphs.
    /// </summary>
    /// <param name="enable">True to wrap text to the available width; false to keep each paragraph on one line.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock EnableWrapping(bool enable = true)
    {
        _wrapText = enable;
        _layoutDirty = true;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets a maximum number of lines to draw. If null, all laid-out lines are drawn.
    /// </summary>
    /// <param name="maxLines">Maximum visible lines, or null for no limit.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetMaxLines(int? maxLines)
    {
        _maxLines = maxLines;
        ForceRefresh();
        return this;
    }

    internal static float ResolveTextScale(DirectDrawingMode mode, float viewportZoom)
    {
        if (mode != DirectDrawingMode.SceneLayer)
            return 1f;

        return viewportZoom > 0f ? viewportZoom : 1f;
    }

    private void RebuildLayout(SKPaint paint, float maxWidth)
    {
        _lines.Clear();
        _lineSourceStarts.Clear();

        var fm = paint.FontMetrics;
        _lineHeight = ((fm.Descent - fm.Ascent) + fm.Leading) * LineSpacingMultiplier;

        var paragraphs = _text.Replace("\r\n", "\n").Split('\n');
        int nextParagraphStart = 0;

        foreach (var para in paragraphs)
        {
            int paragraphStart = nextParagraphStart;
            int newline = _text.IndexOf('\n', paragraphStart);
            nextParagraphStart = newline < 0 ? _text.Length : newline + 1;

            if (string.IsNullOrEmpty(para))
            {
                AddLayoutLine(string.Empty, paragraphStart);
                continue;
            }

            if (!_wrapText)
            {
                AddLayoutLine(para, paragraphStart);
                continue;
            }

            var words = para.Split(' ', StringSplitOptions.None);
            var current = string.Empty;
            int currentStart = paragraphStart;
            int nextWordStart = paragraphStart;

            foreach (var word in words)
            {
                int wordStart = nextWordStart;
                nextWordStart += word.Length + 1;
                string candidate = string.IsNullOrEmpty(current) ? word : current + " " + word;
                float candidateWidth = paint.MeasureText(candidate);

                if (candidateWidth <= maxWidth)
                {
                    if (string.IsNullOrEmpty(current))
                        currentStart = wordStart;

                    current = candidate;
                    continue;
                }

                // If current already has content, commit it first and retry this word on a new line.
                if (!string.IsNullOrEmpty(current))
                {
                    AddLayoutLine(current, currentStart);
                    current = string.Empty;
                }

                // If the single word fits on its own line, use it.
                if (paint.MeasureText(word) <= maxWidth)
                {
                    current = word;
                    currentStart = wordStart;
                    continue;
                }

                // Fallback: hard-break an overlong word by character.
                var chunk = string.Empty;
                int chunkStart = wordStart;

                foreach (char ch in word)
                {
                    string next = chunk + ch;

                    if (paint.MeasureText(next) <= maxWidth || string.IsNullOrEmpty(chunk))
                    {
                        chunk = next;
                    }
                    else
                    {
                        AddLayoutLine(chunk, chunkStart);
                        chunkStart += chunk.Length;
                        chunk = ch.ToString();
                    }
                }

                if (!string.IsNullOrEmpty(chunk))
                {
                    current = chunk;
                    currentStart = chunkStart;
                }
            }

            if (!string.IsNullOrEmpty(current))
                AddLayoutLine(current, currentStart);
        }

        _layoutTextSize = paint.TextSize;
        _layoutDirty = false;
    }

    private void AddLayoutLine(string line, int sourceStart)
    {
        // Wrapping may discard separators; each retained line remains a raw-text slice.
        _lines.Add(line);
        _lineSourceStarts.Add(sourceStart);
    }

    private static string FitLineWithEllipsis(SKPaint paint, string text, float maxWidth)
    {
        const string ellipsis = "...";

        if (string.IsNullOrEmpty(text))
            return text;

        if (paint.MeasureText(text) <= maxWidth)
            return text;

        float ellipsisWidth = paint.MeasureText(ellipsis);

        if (ellipsisWidth > maxWidth)
            return string.Empty;

        int length = text.Length;

        while (length > 0)
        {
            string candidate = text.Substring(0, length).TrimEnd() + ellipsis;

            if (paint.MeasureText(candidate) <= maxWidth)
                return candidate;

            length--;
        }

        return ellipsisWidth <= maxWidth ? ellipsis : string.Empty;
    }

    /// <summary>Gets a cached live read-only view of laid-out lines.</summary>
    /// <remarks>Use SetText to edit content. Lines are recalculated during drawing or measurement.</remarks>
    public ReadOnlyCollection<string> Lines => _readOnlyLines ??= _lines.AsReadOnly();

    /// <summary>Gets the measured line height (in pixels) used for drawing.</summary>
    public float LineHeight => _lineHeight;

    /// <summary>Gets the requested font size (before any auto-shrink adjustments).</summary>
    public float FontSize => _fontSize;

    /// <summary>Gets the optional minimum font size used by auto-shrink (or null if disabled).</summary>
    public float? MinFontSize => _minFontSize;

    /// <summary>Gets the configured typeface (or null to use <see cref="SKTypeface.Default"/>).</summary>
    public SKTypeface? TypeFace => _typeface;

    /// <summary>Gets a value indicating whether word wrapping is enabled.</summary>
    public bool WrapText => _wrapText;

    /// <summary>Gets the optional maximum number of lines to draw (or null for no limit).</summary>
    public int? MaxLines => _maxLines;

    /// <summary>Gets the horizontal alignment used when drawing lines.</summary>
    public SKTextAlign AlignHoriz => _hAlign;

    /// <summary>Gets the vertical alignment used when drawing lines.</summary>
    public VerticalAlign AlignVert => _vAlign;

    private void PrepareLayoutForDraw(SKPaint paint, float zoom, float innerW, float innerH)
    {
        // Auto-shrink: reflow until it fits height (if min size provided)
        float fontSize = _fontSize * zoom;
        float minFontSize = _minFontSize.HasValue ? _minFontSize.Value * zoom : 0f;
        var inputs = (fontSize, _minFontSize.HasValue ? (float?)minFontSize : null,
            innerW, innerH, LineSpacingMultiplier, _maxLines);

        if (!_layoutDirty && _drawLayoutInputs is { } cachedInputs && cachedInputs == inputs)
        {
            paint.TextSize = _layoutTextSize;
            return;
        }

        while (true)
        {
            paint.TextSize = fontSize;
            RebuildLayout(paint, innerW);

            int drawableLines = _maxLines.HasValue ? Math.Min(_lines.Count, _maxLines.Value) : _lines.Count;
            float totalH = drawableLines * _lineHeight;

            bool exceedsHeight = totalH > innerH;
            bool exceedsWidth = _lines.Any(line => paint.MeasureText(line) > innerW);

            if (_minFontSize.HasValue &&
                (exceedsHeight || exceedsWidth) &&
                fontSize > minFontSize)
            {
                fontSize = Math.Max(minFontSize, fontSize - 1f);
                _layoutDirty = true;

                continue;
            }

            break;
        }

        // Cache the completed shrink pass, not an intermediate requested-size layout.
        _drawLayoutInputs = inputs;
    }
}
