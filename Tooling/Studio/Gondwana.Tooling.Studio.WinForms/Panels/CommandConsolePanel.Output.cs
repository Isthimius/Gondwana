using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class CommandConsolePanel
{
    internal const int TranscriptLimit = 250_000;
    private const int PendingLimit = 128_000;
    private readonly object _outputGate = new();
    private readonly Queue<CliOutputChunk> _pending = new();
    private int _pendingCharacters;
    private bool _outputDropped;
    private AnsiOutputParser _stdout = new();
    private AnsiOutputParser _stderr = new();
    private readonly Dictionary<FontStyle, Font> _styleFonts = new();

    private void QueueOutput(CliOutputChunk chunk)
    {
        lock (_outputGate)
        {
            if (_pendingCharacters + chunk.Text.Length > PendingLimit)
            {
                _pending.Clear();
                _pendingCharacters = 0;
                _outputDropped = true;
            }

            if (chunk.Text.Length <= PendingLimit)
            {
                _pending.Enqueue(chunk);
                _pendingCharacters += chunk.Text.Length;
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
        }

        _stdout = new();
        _stderr = new();
    }

    private void ClearTranscript()
    {
        ResetOutputState();
        _transcript.Clear();
    }

    private void DrainOutput()
    {
        CliOutputChunk[] chunks;
        bool dropped;

        lock (_outputGate)
        {
            chunks = _pending.ToArray();
            dropped = _outputDropped;
            _pending.Clear();
            _pendingCharacters = 0;
            _outputDropped = false;
        }

        if (dropped)
        {
            _stdout = new();
            _stderr = new();
            AppendNotice("Output backlog exceeded its limit; some output was discarded.", OutputSeverity.Warning);
        }

        if (chunks.Length == 0)
            return;

        int start = _transcript.SelectionStart;
        int length = _transcript.SelectionLength;
        bool follow = length == 0 && start == _transcript.TextLength;

        foreach (var chunk in chunks)
        {
            var parser = chunk.Stream == CliOutputStream.StandardOutput ? _stdout : _stderr;

            foreach (var run in parser.Parse(chunk.Text))
                AppendRun(run, chunk.Stream);
        }

        TrimAndRestoreSelection(start, length, follow);
    }

    internal void AppendNotice(string message, OutputSeverity severity = OutputSeverity.Normal)
    {
        int start = _transcript.SelectionStart;
        int length = _transcript.SelectionLength;
        bool follow = length == 0 && start == _transcript.TextLength;
        _transcript.Select(_transcript.TextLength, 0);
        _transcript.SelectionFont = _consoleFont;
        _transcript.SelectionColor = OutputPanel.ColorFor(severity, ToolingAppearance.Current);
        _transcript.SelectionBackColor = _transcript.BackColor;
        _transcript.SelectedText = message + "\n";
        TrimAndRestoreSelection(start, length, follow);
    }

    private void AppendRun(AnsiTextRun run, CliOutputStream stream)
    {
        var style = run.Style;
        var foreground = style.Foreground is { } fg
            ? ResolveColor(fg, ToolingAppearance.Current)
            : stream == CliOutputStream.StandardError
                ? OutputPanel.ColorFor(OutputSeverity.Warning, ToolingAppearance.Current)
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

        _transcript.Select(_transcript.TextLength, 0);
        _transcript.SelectionFont = font;
        _transcript.SelectionColor = foreground;
        _transcript.SelectionBackColor = background;
        _transcript.SelectedText = run.Text;
    }

    private void TrimAndRestoreSelection(int start, int length, bool follow)
    {
        int removed = Math.Max(0, _transcript.TextLength - TranscriptLimit);

        if (removed > 0)
        {
            _transcript.Select(0, removed);
            _transcript.SelectedText = "";
        }

        if (follow)
        {
            _transcript.Select(_transcript.TextLength, 0);
            _transcript.ScrollToCaret();
        }
        else
        {
            int first = Math.Clamp(start - removed, 0, _transcript.TextLength);
            int last = Math.Clamp(start + length - removed, first, _transcript.TextLength);
            _transcript.Select(first, last - first);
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
