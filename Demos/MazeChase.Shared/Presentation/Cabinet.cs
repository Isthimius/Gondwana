using SkiaSharp;

namespace Gondwana.Demos.MazeChase;

internal sealed partial class Cabinet : IDisposable
{
    private const int Center = MazeRuntime.Width / 2;
    private const int Board = Maze.Width * Maze.Pixels;
    private const int Mid = Board / 2;
    private const uint Ink = 0xff06081a;
    private const uint Panel = 0xff111735;
    private const uint Border = 0xff293472;
    private const uint White = 0xfffff8dd;
    private const uint Gold = 0xffffd337;
    private const uint Coral = 0xffff687c;
    private const uint Sky = 0xff64e9ff;
    private const uint Dim = 0xff9baada;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.:!?+-/<> ";
    private readonly SKPaint _paint = new() { IsAntialias = false };
    private readonly Dictionary<uint, SKColorFilter> _tints = [];
    private readonly Dictionary<string, SKImage> _art = [];
    private readonly List<(string Text, uint Color, SKImage Image)> _lines = [];
    private int _line;
    private readonly MazeContent _content;
    private SKCanvas _canvas = null!;

    internal Cabinet(MazeContent content)
    {
        _content = content;

        string[] names = ["letters", "player", "eyes", "arcade", .. Rules.Ghosts];

        foreach (string name in names)
            _art.Add(name, content.Decode(name + ".png"));
    }

    private void Box(float x, float y, float width, float height, uint color)
    {
        _paint.Color = new SKColor(color);
        _canvas.DrawRect(x, y, width, height, _paint);
    }

    private void Text(string value, int center, int top, int size, uint color)
    {
        if (value.Length == 0)
            return;

        // Keep one native-resolution strip per display slot, never a history of scores.
        if (_line == _lines.Count)
            _lines.Add((value, color, RenderLine(value, color)));
        else if (_lines[_line].Text != value || _lines[_line].Color != color)
        {
            _lines[_line].Image.Dispose();
            _lines[_line] = (value, color, RenderLine(value, color));
        }

        var image = _lines[_line++].Image;
        int width = image.Width * size;
        _canvas.DrawImage(image, SKRect.Create(center - width / 2, top, width, 7 * size), SKSamplingOptions.Default);
    }

    private SKImage RenderLine(string value, uint color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(value.Length * 6 - 1, 7));
        surface.Canvas.Clear(SKColors.Transparent);

        if (!_tints.TryGetValue(color, out var tint))
        {
            tint = SKColorFilter.CreateBlendMode(new SKColor(color), SKBlendMode.SrcIn);
            _tints.Add(color, tint);
        }

        _paint.Color = SKColors.White;
        _paint.ColorFilter = tint;
        int x = 0;

        foreach (char letter in value)
        {
            int u = Alphabet.IndexOf(letter, StringComparison.Ordinal) * 6;

            if (u >= 0 && letter != ' ')
                surface.Canvas.DrawImage(_art["letters"], new SKRect(u, 0, u + 5, 7),
                    SKRect.Create(x, 0, 5, 7), SKSamplingOptions.Default, _paint);

            x += 6;
        }

        _paint.ColorFilter = null;
        return surface.Snapshot();
    }

    private void Icon(string image, int column, int x, int y, int size, int row = 0)
    {
        var source = SKRect.Create(column * 32, row * 32, 32, 32);
        _canvas.DrawImage(_art[image], source, SKRect.Create(x - size / 2, y - size / 2, size, size),
            SKSamplingOptions.Default);
    }

    internal void Draw(SKCanvas canvas, ArcadeGame game)
    {
        _canvas = canvas;
        _line = 0;

        switch (game.Mode)
        {
            case Screen.Splash:
                Box(0, 0, MazeRuntime.Width, MazeRuntime.Height, 0xff000000);
                return;
            case Screen.Title:
                Title(game);
                return;
            case Screen.Scores:
                Scores(game);
                return;
            case Screen.Initials:
                Marquee(game.Seconds);
                Text("HIGH SCORE!", Center, 216, 11, Gold);
                Text($"PLAYER {game.Active + 1}   {game.Current.Score:D7}", Center, 362, 6, White);
                Text("ENTER YOUR INITIALS", Center, 494, 4, Sky);
                Text(game.Initials.PadRight(3, '-'), Center, 590, 14, Gold);
                Text("A-Z   BACKSPACE   ENTER TO SAVE", Center, 800, 3, Dim);
                return;
            default:
                Hud(game);
                break;
        }
    }

    private void Marquee(double seconds)
    {
        Box(0, 0, MazeRuntime.Width, MazeRuntime.Height, Ink);

        for (int i = 0; i < 80; i++)
        {
            int x = (i * 613 + 71) % 1080 + 52;
            int y = (i * 571 + 131) % 880 + 56;
            Box(x, y, 3, 3, (i + (int)(seconds * 3)) % 7 == 0 ? 0xff51569a : 0xff1a2041);
        }

        for (int i = 0; i < 4; i++)
        {
            using var state = new SKAutoCanvasRestore(_canvas);
            _canvas.Translate(i % 2 == 1 ? MazeRuntime.Width : 0, i >= 2 ? MazeRuntime.Height : 0);
            _canvas.Scale(i % 2 == 1 ? -1 : 1, i >= 2 ? -1 : 1);

            for (int j = 0; j < 2; j++)
            {
                int edge = 24 + 12 * j;
                Box(edge, edge, 252 - 12 * j, 4, Border);
                Box(edge, edge, 4, 182 - 12 * j, Border);
                Box(edge, 206, 70 - 12 * j, 4, Border);
                Box(90, 206, 4, 60, Border);
                Box(24, 260, 70, 4, Border);
                Box(24, 260, 4, 135, Border);
            }

            Box(61, 61, 16, 16, Sky);
            Box(289, 24, 8, 16, Gold);
            Box(309, 24, 8, 16, Coral);
        }
    }

    private void Title(ArcadeGame game)
    {
        Marquee(game.Seconds);
        Text("GONDWANA   /   ARCADE", Center, 80, 4, Sky);
        Text("MAZE CHASE", Center, 166, 16, 0xffb2385d);
        Text("MAZE CHASE", Center, 154, 16, Gold);
        Text($"HIGH SCORE   {game.Best:D7}", Center, 318, 4, White);
        int phase = (int)(game.Seconds * 7) % 2;
        int head = 632 + (int)(90 * Math.Sin(game.Seconds * 1.5));

        for (int x = 155; x < 1020; x += 42)
        {
            if (x > head + 45)
                Box(x, 437, 9, 9, Gold);
        }

        Icon("player", phase, head, 440, 82);

        for (int i = 0; i < Rules.Ghosts.Length; i++)
        {
            int x = head - 120 - i * 88;
            int y = 440 + (int)(9 * Math.Sin(5 * game.Seconds + i));
            Icon(Rules.Ghosts[i], phase, x, y, 68);
            Icon("eyes", 1, x, y, 68);
        }

        Icon("arcade", 2, 1060, 439, 78);

        for (int n = 1; n <= 2; n++)
        {
            int x = Center + (n == 1 ? -229 : 229);
            bool selected = n == game.Selection;
            Box(x - 211, 551, 422, 91, selected ? Gold : Border);
            Box(x - 206, 556, 412, 81, selected ? Gold : Panel);
            Text(n == 1 ? "1 PLAYER" : "2 PLAYERS", x, 577, 6, selected ? Ink : White);
        }

        Text("PRESS 1 OR 2 TO START", Center, 693, 4, White);
        Text("ARROWS / WASD   MOVE      P   PAUSE", Center, 778, 3, Dim);
        Text("EAT THE POWER DOTS TO CHASE THE GHOSTS", Center, 829, 3, Dim);
        Text("H   HIGH SCORES", Center - 222, 910, 3, Sky);
        Text(!_content.HasAudio || game.Muted ? "M   SOUND OFF" : "M   SOUND ON", Center + 222, 910, 3, Sky);
    }

    private void Scores(ArcadeGame game)
    {
        Marquee(game.Seconds);
        Text("HIGH SCORES", Center, 102, 10, Gold);
        Text("RANK   NAME     SCORE    LVL       DATE", Center, 243, 3, Sky);

        for (int i = 0; i < Rules.LeaderboardSize; i++)
        {
            var score = game.Scores.Entries.ElementAtOrDefault(i);
            int y = 300 + i * 52;
            uint color = i == 0 ? Gold : White;
            Text($"{i + 1:D2}", 272, y, 4, Dim);
            Text(score?.Initials ?? "---", 392, y, 4, color);
            Text(score?.Score.ToString("D7") ?? "-------", 552, y, 4, color);
            Text(score?.Level.ToString("D2") ?? "--", 692, y, 4, color);
            Text(score?.Date.ToString("yyyy-MM-dd") ?? "----------", 871, y + 4, 3, Dim);
        }

        Text(game.Scores.Temporary ? "LOCAL STORAGE UNAVAILABLE" : "ENTER   RETURN TO TITLE", Center, 882, 4, Sky);
    }

    public void Dispose()
    {
        _paint.Dispose();

        foreach (var entry in _art.Values)
            entry.Dispose();

        foreach (var tint in _tints.Values)
            tint.Dispose();

        foreach (var line in _lines)
            line.Image.Dispose();

        _lines.Clear();
        _art.Clear();
        _tints.Clear();
    }
}
