using System.Runtime.InteropServices;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class CommandConsolePanel
{
    internal const int TranscriptLimit = 250_000;
    private const int PendingLimit = 128_000;
    private readonly object _outputGate = new();
    private readonly Queue<(AnsiTextRun Run, CliOutputStream Stream)> _pending = new();
    private int _pendingCharacters;
    private bool _outputDropped;
    private AnsiOutputParser _stdout = new();
    private AnsiOutputParser _stderr = new();
    private readonly Dictionary<FontStyle, Font> _styleFonts = new();

    private bool _assetPlan;
    private string? _linePrefix = "";
    private MessageSeverity _lineSeverity;
    private CliOutputStream? _lineStream;

    internal void QueueOutput(CliOutputChunk chunk)
    {
        lock (_outputGate)
        {
            // Decode every byte before applying the backlog limit. Discarding a
            // decoded run must never discard the parser's partial escape/style state.
            var parser = chunk.Stream == CliOutputStream.StandardOutput ? _stdout : _stderr;

            foreach (var run in parser.Parse(chunk.Text))
            {
                if (_pendingCharacters + run.Text.Length > PendingLimit)
                {
                    _pending.Clear();
                    _pendingCharacters = 0;
                    _outputDropped = true;
                }

                if (run.Text.Length <= PendingLimit)
                {
                    _pending.Enqueue((run, chunk.Stream));
                    _pendingCharacters += run.Text.Length;
                }
                else
                    _outputDropped = true;
            }
        }
    }

    private void ResetOutputState()
    {
        lock (_outputGate)
        {
            _pending.Clear();
            _pendingCharacters = 0;
            _outputDropped = false;
            _stdout = new();
            _stderr = new();
        }
    }

    internal void ClearTranscript()
    {
        // Clear the visible and queued text, not an in-flight parser's state.
        lock (_outputGate)
        {
            _pending.Clear();
            _pendingCharacters = 0;
            _outputDropped = false;
        }

        ResetLine();
        _transcript.Clear();
    }

    internal void DrainOutput()
    {
        (AnsiTextRun Run, CliOutputStream Stream)[] runs;
        bool dropped;

        lock (_outputGate)
        {
            runs = _pending.ToArray();
            dropped = _outputDropped;
            _pending.Clear();
            _pendingCharacters = 0;
            _outputDropped = false;
        }

        if (dropped)
            AppendNotice("Output backlog exceeded its limit; some output was discarded.", MessageSeverity.Warning);

        if (runs.Length == 0)
            return;

        var viewport = CaptureViewport();

        foreach (var (run, stream) in runs)
            AppendRun(run, stream);

        TrimAndRestoreSelection(viewport);
    }

    internal void AppendCommand(string label)
    {
        _assetPlan = label is "assets delete" or "assets move";
        AppendNotice("gondwana> " + label, MessageSeverity.Info);
    }

    internal void AppendNotice(string message, MessageSeverity severity = MessageSeverity.Normal)
    {
        ResetLine();
        var viewport = CaptureViewport();
        _transcript.Select(_transcript.TextLength, 0);
        _transcript.SelectionFont = _consoleFont;
        _transcript.SelectionColor = MessageColors.For(severity);
        _transcript.SelectionBackColor = _transcript.BackColor;
        _transcript.SelectedText = message + "\n";
        TrimAndRestoreSelection(viewport);
    }

    private void AppendRun(AnsiTextRun run, CliOutputStream stream)
    {
        var style = run.Style;
        var foreground = style.Foreground is { } fg
            ? ResolveColor(fg, ToolingAppearance.Current)
            : stream == CliOutputStream.StandardError
                ? MessageColors.For(MessageSeverity.Warning)
                : _transcript.ForeColor;
        var background = style.Background is { } bg
            ? ResolveColor(bg, ToolingAppearance.Current)
            : _transcript.BackColor;

        if (style.Inverse)
            (foreground, background) = (background, foreground);

        // A literal black-on-dark or white-on-light ANSI color must remain readable.
        if (Contrast(foreground, background) < 3.0)
            foreground = Contrast(Color.White, background) > Contrast(Color.Black, background) ? Color.White : Color.Black;

        var fontStyle = FontStyle.Regular;

        if (style.Bold)
            fontStyle |= FontStyle.Bold;

        if (style.Italic)
            fontStyle |= FontStyle.Italic;

        if (style.Underline)
            fontStyle |= FontStyle.Underline;

        if (!_styleFonts.TryGetValue(fontStyle, out var font))
        {
            font = new Font(_consoleFont, fontStyle);
            _styleFonts.Add(fontStyle, font);
        }

        int start = _transcript.TextLength;
        _transcript.Select(start, 0);
        _transcript.SelectionFont = font;
        _transcript.SelectionColor = foreground;
        _transcript.SelectionBackColor = background;
        _transcript.SelectedText = run.Text;
        ColorMessages(run, stream, start);
    }

    private void ResetLine()
    {
        _linePrefix = "";
        _lineSeverity = MessageSeverity.Normal;
        _lineStream = null;
    }

    // The parser normalizes CR/LF to LF, but a single read can contain many lines
    // or just part of a marker. Keep only a bounded prefix between reads. Never
    // recolor explicit ANSI colors or combine prefixes from different streams.
    private void ColorMessages(AnsiTextRun run, CliOutputStream stream, int start)
    {
        const int prefixLimit = 160;
        bool plain = run.Style is { Foreground: null, Background: null, Inverse: false };
        var text = run.Text.AsSpan();

        foreach (var range in text.Split('\n'))
        {
            if (range.Start.Value != 0)
                ResetLine();

            var part = text[range];

            if (part.IsEmpty)
                continue;

            if (!plain || (_lineStream.HasValue && _lineStream != stream))
            {
                _linePrefix = null;
                _lineSeverity = MessageSeverity.Normal;
                continue;
            }

            _lineStream = stream;
            int preceding = 0;

            if (_linePrefix is { } prefix)
            {
                preceding = prefix.Length;
                var candidate = preceding == 0
                    ? part
                    : string.Concat(prefix.AsSpan(), part[..Math.Min(part.Length, prefixLimit - preceding)]).AsSpan();
                _lineSeverity = ClassifyLine(candidate.TrimStart(), stream);
                _linePrefix = _lineSeverity == MessageSeverity.Normal && candidate.Length < prefixLimit &&
                    range.Start.Value + part.Length == text.Length
                    ? candidate.ToString()
                    : null;
            }

            if (_lineSeverity != MessageSeverity.Normal)
            {
                _transcript.Select(start + range.Start.Value - preceding, part.Length + preceding);
                _transcript.SelectionColor = MessageColors.For(_lineSeverity);
            }
        }
    }

    private MessageSeverity ClassifyLine(ReadOnlySpan<char> text, CliOutputStream stream)
    {
        var severity = OutputPanel.ClassifyMarker(text);

        if (severity != MessageSeverity.Normal || !_assetPlan || stream != CliOutputStream.StandardOutput)
            return severity;

        if (text.StartsWith("Deletion committed.", StringComparison.Ordinal) || text.StartsWith("Move committed;", StringComparison.Ordinal))
            return MessageSeverity.Success;

        if (text.StartsWith("Preview only.", StringComparison.Ordinal) || text.StartsWith("Preview only;", StringComparison.Ordinal))
            return MessageSeverity.Info;

        return AssetPlanMessages.SeverityFor(text);
    }

    private const int EmGetScrollPos = 0x04DD;
    private const int EmSetScrollPos = 0x04DE;
    private const int SbVert = 1;
    private const uint SifAll = 0x17;

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint Size;
        public uint Mask;
        public int Min;
        public int Max;
        public uint Page;
        public int Position;
        public int TrackPosition;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetScrollInfo(nint window, int bar, ref ScrollInfo info);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendScrollMessage(nint window, int message, nint unused, ref Point point);

    private readonly record struct TranscriptViewport(int Start, int Length, bool Follow, Point Scroll);

    private TranscriptViewport CaptureViewport()
    {
        int start = _transcript.SelectionStart;
        int length = _transcript.SelectionLength;
        var scroll = Point.Empty;
        bool atBottom = true;

        if (_transcript.IsHandleCreated)
        {
            var info = new ScrollInfo { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = SifAll };

            if (GetScrollInfo(_transcript.Handle, SbVert, ref info))
                atBottom = info.Position >= Math.Max(info.Min, info.Max - Math.Max(0, (long)info.Page - 1));

            SendScrollMessage(_transcript.Handle, EmGetScrollPos, 0, ref scroll);
        }

        return new(start, length, atBottom && length == 0, scroll);
    }

    private void TrimAndRestoreSelection(TranscriptViewport viewport)
    {
        int removed = Math.Max(0, _transcript.TextLength - TranscriptLimit);
        var scroll = viewport.Scroll;

        if (removed > 0)
        {
            // Keep the same surviving line in view after the oldest text is removed.
            int offset = _transcript.GetPositionFromCharIndex(removed).Y -
                         _transcript.GetPositionFromCharIndex(0).Y;
            scroll.Y = Math.Max(0, scroll.Y - Math.Max(0, offset));
            _transcript.Select(0, removed);
            _transcript.SelectedText = "";
        }

        if (viewport.Follow)
        {
            _transcript.Select(_transcript.TextLength, 0);
            _transcript.ScrollToCaret();
        }
        else
        {
            int first = Math.Clamp(viewport.Start - removed, 0, _transcript.TextLength);
            int last = Math.Clamp(viewport.Start + viewport.Length - removed, first, _transcript.TextLength);
            _transcript.Select(first, last - first);

            if (_transcript.IsHandleCreated)
                SendScrollMessage(_transcript.Handle, EmSetScrollPos, 0, ref scroll);
        }
    }

    internal static Color ResolveColor(AnsiColor color, ToolingTheme theme)
    {
        if (color.IsRgb)
            return Color.FromArgb((color.Value >> 16) & 255, (color.Value >> 8) & 255, color.Value & 255);

        int index = Math.Clamp(color.Value, 0, 255);

        if (index < 16)
        {
            int[] dark = [0x161616, 0xf07178, 0x83c98f, 0xffce63, 0x72baff, 0xd5a6f2, 0x76d9e6, 0xd0d0d0,
                0x8a8a8a, 0xff9797, 0x9ce8a6, 0xffdf8a, 0x99ceff, 0xe2bfff, 0x9cecf4, 0xffffff];
            int[] light = [0x161616, 0xa82020, 0x166534, 0x8f5f00, 0x0056ad, 0x812b91, 0x006b75, 0xd0d0d0,
                0x686868, 0xb22222, 0x21783a, 0x885500, 0x0056ad, 0x812b91, 0x006b75, 0xffffff];
            return Color.FromArgb(unchecked((int)0xff000000) | (theme == ToolingTheme.Light ? light[index] : dark[index]));
        }

        if (index >= 232)
        {
            int gray = 8 + (index - 232) * 10;
            return Color.FromArgb(gray, gray, gray);
        }

        int cube = index - 16;

        static int Level(int value) => value == 0 ? 0 : 55 + value * 40;

        return Color.FromArgb(Level(cube / 36), Level(cube / 6 % 6), Level(cube % 6));
    }

    private static double Contrast(Color first, Color second)
    {
        static double Luminance(Color color)
        {
            static double Channel(byte value)
            {
                double s = value / 255.0;
                return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
            }

            return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        }

        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
}
