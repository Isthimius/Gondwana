using System.Text.RegularExpressions;
using Gondwana.Timers;

namespace Gondwana.Drawing.Direct;

public partial class TextBlock
{
    #region events

    /// <summary>
    /// Raised whenever the revealed text portion advances. The argument is the cumulative
    /// text currently revealed (substring from start to visible character count).
    /// </summary>
    public event Action<string>? TextRevealed;

    /// <summary>
    /// Raised once when the reveal completes. Argument is the full text content.
    /// Note: when the final chunk is revealed this class will raise TextRevealed first,
    /// then TextRevealComplete.
    /// </summary>
    public event Action<string>? TextRevealComplete;

    #endregion events

    // --- Text reveal animation ---
    private long _revealLastTick;
    private TextRevealMode _textRevealMode = TextRevealMode.None;
    private int _revealCharCount; // how many chars currently visible
    private int _revealTargetCharCount; // cap (usually Text.Length)
    private float _revealRate; // cps or wps (depending on mode)
    private float _revealAccum; // accumulator for dt-based stepping

    // precomputed for word-based reveal
    private int[]? _wordEndCharIndexes; // end indexes (exclusive) per word
    private int _wordIndex; // words shown so far

    // Punctuation pause tuning
    private bool _pauseEnabled = true;
    private float _pauseLongSec = 0.25f;
    private float _pauseShortSec = 0.10f;

    /// <summary>
    /// Begins a character-by-character reveal (typewriter effect).
    /// </summary>
    /// <param name="charsPerSecond">Characters per second to reveal.</param>
    /// <param name="maxChars">Optional cap on total characters to reveal; defaults to the full text length.</param>
    /// <param name="enablePauses">True to add punctuation pauses during reveal; false for uniform pacing.</param>
    /// <param name="longPauseSec">Pause added after '.', '!', or '?' characters (seconds).</param>
    /// <param name="shortPauseSec">Pause added after ',', ';', or ':' characters (seconds).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock StartTypewriter(
        float charsPerSecond,
        int? maxChars = null,
        bool enablePauses = true,
        float longPauseSec = 0.25f,
        float shortPauseSec = 0.10f)
    {
        _textRevealMode = TextRevealMode.CharactersPerSecond;
        _revealRate = MathF.Max(0f, charsPerSecond);
        _revealCharCount = 0;
        _revealTargetCharCount = maxChars.HasValue ? Math.Min(maxChars.Value, _text.Length) : _text.Length;
        _revealAccum = 0f;
        _wordEndCharIndexes = null;

        _revealLastTick = 0;

        // punctuation tuning
        _pauseEnabled = enablePauses;
        _pauseLongSec = longPauseSec;
        _pauseShortSec = shortPauseSec;

        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Begins a word-by-word reveal. Each word consists of consecutive non-whitespace characters
    /// and any whitespace that follows them.
    /// </summary>
    /// <param name="wordsPerSecond">Words per second to reveal.</param>
    /// <param name="enablePauses">True to add punctuation pauses during reveal; false for uniform pacing.</param>
    /// <param name="longPauseSec">Pause added after '.', '!', or '?' characters (seconds).</param>
    /// <param name="shortPauseSec">Pause added after ',', ';', or ':' characters (seconds).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock StartWordReveal(
        float wordsPerSecond,
        bool enablePauses = true,
        float longPauseSec = 0.25f,
        float shortPauseSec = 0.10f)
    {
        _textRevealMode = TextRevealMode.WordsPerSecond;
        _revealRate = MathF.Max(0f, wordsPerSecond);
        _revealCharCount = 0;
        _revealTargetCharCount = _text.Length;
        _revealAccum = 0f;
        RebuildWordBoundaries();

        _revealLastTick = 0;

        _pauseEnabled = enablePauses;
        _pauseLongSec = longPauseSec;
        _pauseShortSec = shortPauseSec;

        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Configures punctuation pause behavior used by the current or next reveal animation.
    /// </summary>
    /// <param name="enabled">True to enable punctuation pauses; false to disable.</param>
    /// <param name="longPauseSec">Pause after '.', '!', or '?' (seconds).</param>
    /// <param name="shortPauseSec">Pause after ',', ';', or ':' (seconds).</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock SetPunctuationPauses(bool enabled, float longPauseSec = 0.25f, float shortPauseSec = 0.10f)
    {
        _pauseEnabled = enabled;
        _pauseLongSec = longPauseSec;
        _pauseShortSec = shortPauseSec;
        return this;
    }

    /// <summary>
    /// Sets the currently revealed character count directly (manual mode).
    /// </summary>
    /// <param name="charCount">The number of characters (from the start of the text) to show.</param>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock RevealSetCount(int charCount)
    {
        _textRevealMode = TextRevealMode.ManualCount;
        _revealCharCount = Math.Clamp(charCount, 0, _text.Length);
        _revealTargetCharCount = _text.Length;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Stops any active reveal animation and shows the full text immediately.
    /// </summary>
    /// <returns>The current <see cref="TextBlock"/> for chaining.</returns>
    public TextBlock RevealStop()
    {
        _textRevealMode = TextRevealMode.None;
        _revealCharCount = _text.Length;

        // Fire final events: first the revealed text (full), then the completion event
        TextRevealed?.Invoke(_text);
        TextRevealComplete?.Invoke(_text);

        ForceRefresh();
        return this;
    }

    private void RebuildWordBoundaries()
    {
        // Keep trailing whitespace/punctuation with each word, using offsets in the raw text.
        _wordEndCharIndexes = Regex.Matches(_text, @"\S+\s*")
            .Select(m => m.Index + m.Length)
            .ToArray();
        _wordIndex = 0;

        while (_wordIndex < _wordEndCharIndexes.Length && _wordEndCharIndexes[_wordIndex] <= _revealCharCount)
            _wordIndex++;
    }

    private float PauseFor(char c)
    {
        if (!_pauseEnabled)
            return 0f;

        return c switch
        {
            '.' or '!' or '?' => _pauseLongSec,
            ',' or ';' or ':' => _pauseShortSec,
            _ => 0f
        };
    }

    /// <summary>Gets the active text reveal mode.</summary>
    public TextRevealMode TextRevealModeValue => _textRevealMode;

    /// <summary>Gets the configured reveal rate (characters/sec or words/sec depending on mode).</summary>
    public float TextRevealRate => _revealRate;

    /// <summary>Gets a value indicating whether punctuation pauses are enabled.</summary>
    public bool PuctuationPauseEnabled => _pauseEnabled;

    /// <summary>Gets the long punctuation pause duration (seconds) used for '.', '!', '?'.</summary>
    public float PunctuationPauseLongSec => _pauseLongSec;

    /// <summary>Gets the short punctuation pause duration (seconds) used for ',', ';', ':'.</summary>
    public float PunctuationPauseShortSec => _pauseShortSec;

    /// <summary>
    /// Describes the mode used for revealing text over time.
    /// </summary>
    public enum TextRevealMode
    {
        /// <summary>No reveal is active; all text is shown.</summary>
        None,

        /// <summary>Reveal advances by characters per second.</summary>
        CharactersPerSecond,

        /// <summary>Reveal advances by words per second.</summary>
        WordsPerSecond,

        /// <summary>Reveal amount is controlled directly via <see cref="RevealSetCount(int)"/>.</summary>
        ManualCount
    }

    private void AdvanceTextReveal(long tick)
    {
        // --- REVEAL TIMING (independent and clamped) ---
        float dtReveal = 0f;

        if (_revealLastTick == 0)
        {
            _revealLastTick = tick; // warm up: first frame uses 0 dt
        }
        else
        {
            dtReveal = HighResTimer.GetDuration(_revealLastTick, tick);
            _revealLastTick = tick;

            // Clamp to avoid first-frame "time warp" completing the whole text
            if (dtReveal > 0.1f)
                dtReveal = 0.1f; // ~100ms/frame cap

            if (dtReveal < 0f)
                dtReveal = 0f;
        }

        // --- Typewriter / word reveal ---
        if (_textRevealMode == TextRevealMode.CharactersPerSecond)
        {
            _revealAccum += dtReveal;

            if (_revealRate > 0f)
            {
                int step = (int)(_revealAccum * _revealRate);

                if (step > 0)
                {
                    _revealAccum -= step / _revealRate;

                    int old = _revealCharCount;
                    _revealCharCount = Math.Min(_revealCharCount + step, _revealTargetCharCount);

                    // Punctuation pauses for newly revealed chars
                    for (int i = old; i < _revealCharCount; i++)
                        _revealAccum -= PauseFor(_text[i]);

                    // Mark dirty + redraw
                    ForceRefresh();

                    // Fire TextRevealed with the cumulative revealed text
                    if (_revealCharCount > old)
                    {
                        var revealed = _text.Substring(0, _revealCharCount);
                        TextRevealed?.Invoke(revealed);
                    }

                    // If we've reached the target, fire completion (TextRevealed already sent above)
                    if (_revealCharCount >= _revealTargetCharCount)
                    {
                        _textRevealMode = TextRevealMode.None;
                        // Ensure ordering: revealed then complete
                        TextRevealComplete?.Invoke(_text);
                    }
                }
            }
        }
        else if (_textRevealMode == TextRevealMode.WordsPerSecond && _wordEndCharIndexes is not null)
        {
            var wordEndCharIndexes = _wordEndCharIndexes;
            _revealAccum += dtReveal;

            if (_revealRate > 0f)
            {
                int step = (int)(_revealAccum * _revealRate);

                if (step > 0)
                {
                    _revealAccum -= step / _revealRate;

                    int oldCount = _revealCharCount;

                    _wordIndex = Math.Min(_wordIndex + step, wordEndCharIndexes.Length);
                    _revealCharCount = _wordIndex == 0 ? 0 : wordEndCharIndexes[_wordIndex - 1];

                    // Simple frontier pause (cheap). Loop oldCount.._revealCharCount-1 if you want per-char.
                    if (_revealCharCount > 0)
                        _revealAccum -= PauseFor(_text[_revealCharCount - 1]);

                    ForceRefresh();

                    // Fire TextRevealed with the cumulative revealed text
                    if (_revealCharCount > oldCount)
                    {
                        var revealed = _text.Substring(0, _revealCharCount);
                        TextRevealed?.Invoke(revealed);
                    }

                    // A callback may replace the text, restart reveal, or switch modes.
                    // Only complete the animation whose boundaries this step advanced.
                    if (_textRevealMode == TextRevealMode.WordsPerSecond &&
                        ReferenceEquals(_wordEndCharIndexes, wordEndCharIndexes) &&
                        _wordIndex >= wordEndCharIndexes.Length)
                    {
                        _textRevealMode = TextRevealMode.None;
                        // Ensure ordering: revealed then complete
                        TextRevealComplete?.Invoke(_text);
                    }
                }
            }
        }
    }

    private List<string> GetVisibleLines()
    {
        // Determine how many characters are currently visible (content-driven reveal)
        int visibleChars = _textRevealMode != TextRevealMode.None
            ? Math.Clamp(_revealCharCount, 0, _text.Length)
            : _text.Length;

        // Build the set of lines to draw from the already-laid-out _lines,
        // truncating at 'visibleChars' so wrapping and alignment still work.
        List<string> drawLines = new(_lines.Count);

        if (visibleChars <= 0)
        {
            // nothing to show
        }
        else if (visibleChars >= _text.Length)
        {
            drawLines.AddRange(_lines);
        }
        else
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                int sourceStart = _lineSourceStarts[i];

                if (sourceStart >= visibleChars)
                    break;

                var line = _lines[i];
                int visibleLength = Math.Min(line.Length, visibleChars - sourceStart);
                drawLines.Add(visibleLength == line.Length ? line : line.Substring(0, visibleLength));

                if (visibleLength < line.Length)
                    break;
            }
        }

        return drawLines;
    }
}
