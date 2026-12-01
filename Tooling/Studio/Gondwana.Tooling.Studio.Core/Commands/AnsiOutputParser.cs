using System.Globalization;
using System.Text;

namespace Gondwana.Tooling.Studio.Core.Commands;

/// <summary>An ANSI foreground/background color, either an indexed palette entry or RGB.</summary>
public readonly record struct AnsiColor(int Value, bool IsRgb);

/// <summary>Text presentation state for the console transcript.</summary>
public readonly record struct AnsiTextStyle(
    AnsiColor? Foreground = null,
    AnsiColor? Background = null,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false,
    bool Inverse = false);

/// <summary>A consecutive run of display text with a single style.</summary>
public sealed record AnsiTextRun(string Text, AnsiTextStyle Style);

/// <summary>Incrementally interprets SGR sequences; discards terminal controls instead of executing them.</summary>
public sealed class AnsiOutputParser
{
    private enum ParseState { Text, Escape, Csi, ControlString, ControlStringEscape }

    private readonly StringBuilder _sequence = new();
    private ParseState _state;
    private AnsiTextStyle _style;
    private bool _previousCr;

    /// <summary>Decodes a chunk while retaining style and incomplete escape sequences for the next chunk.</summary>
    public IReadOnlyList<AnsiTextRun> Parse(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        var result = new List<AnsiTextRun>();
        var text = new StringBuilder();

        void Flush()
        {
            if (text.Length == 0)
                return;

            result.Add(new(text.ToString(), _style));
            text.Clear();
        }

        foreach (char c in chunk)
        {
            switch (_state)
            {
                case ParseState.Text:
                    if (c == '\u001b')
                    {
                        Flush();
                        _state = ParseState.Escape;
                    }
                    else if (c == '\r')
                    {
                        text.Append('\n');
                        _previousCr = true;
                    }
                    else if (c == '\n')
                    {
                        if (!_previousCr)
                            text.Append(c);

                        _previousCr = false;
                    }
                    else
                    {
                        _previousCr = false;

                        if (!char.IsControl(c) || c == '\t')
                            text.Append(c);
                    }

                    break;
                case ParseState.Escape:
                    _sequence.Clear();
                    _state = c switch
                    {
                        '[' => ParseState.Csi,
                        ']' or 'P' or '^' or '_' => ParseState.ControlString,
                        _ => ParseState.Text
                    };
                    break;
                case ParseState.Csi:
                    if (c is >= '@' and <= '~')
                    {
                        if (c == 'm' && _sequence.Length <= 128)
                            ApplySgr(_sequence.ToString());

                        _state = ParseState.Text;
                    }
                    else if (_sequence.Length <= 128)
                        _sequence.Append(c);

                    break;
                case ParseState.ControlString:
                    if (c == '\a')
                        _state = ParseState.Text;
                    else if (c == '\u001b')
                        _state = ParseState.ControlStringEscape;

                    break;
                case ParseState.ControlStringEscape:
                    _state = c == '\\' ? ParseState.Text : ParseState.ControlString;
                    break;
            }
        }

        Flush();
        return result;
    }

    private void ApplySgr(string sequence)
    {
        var values = sequence.Split(';');
        var codes = new int[values.Length];

        for (int i = 0; i < values.Length; i++)
        {
            if (values[i].Length == 0)
                codes[i] = 0;
            else if (!int.TryParse(values[i], NumberStyles.None, CultureInfo.InvariantCulture, out codes[i]))
                return;
        }

        for (int i = 0; i < codes.Length; i++)
        {
            int code = codes[i];

            if (code is 38 or 48)
            {
                AnsiColor? color = null;

                if (i + 2 < codes.Length && codes[i + 1] == 5)
                {
                    color = new(Math.Clamp(codes[i + 2], 0, 255), false);
                    i += 2;
                }
                else if (i + 4 < codes.Length && codes[i + 1] == 2)
                {
                    int r = Math.Clamp(codes[i + 2], 0, 255);
                    int g = Math.Clamp(codes[i + 3], 0, 255);
                    int b = Math.Clamp(codes[i + 4], 0, 255);
                    color = new((r << 16) | (g << 8) | b, true);
                    i += 4;
                }
                else
                    break;

                _style = code == 38 ? _style with { Foreground = color } : _style with { Background = color };
                continue;
            }

            _style = code switch
            {
                0 => default,
                1 => _style with { Bold = true },
                3 => _style with { Italic = true },
                4 => _style with { Underline = true },
                7 => _style with { Inverse = true },
                22 => _style with { Bold = false },
                23 => _style with { Italic = false },
                24 => _style with { Underline = false },
                27 => _style with { Inverse = false },
                >= 30 and <= 37 => _style with { Foreground = new(code - 30, false) },
                39 => _style with { Foreground = null },
                >= 40 and <= 47 => _style with { Background = new(code - 40, false) },
                49 => _style with { Background = null },
                >= 90 and <= 97 => _style with { Foreground = new(code - 90 + 8, false) },
                >= 100 and <= 107 => _style with { Background = new(code - 100 + 8, false) },
                _ => _style
            };
        }
    }
}
