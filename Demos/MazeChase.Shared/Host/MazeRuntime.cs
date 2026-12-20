using System.Collections.Concurrent;
using Gondwana.Input.Keyboard;
using Gondwana.Rendering;
using Gondwana.Scenes;
using Gondwana.Widgets.Overlays;

namespace Gondwana.Demos.MazeChase;

/// <summary>Connects host services to one simulation. UI events are consumed on the engine thread.</summary>
internal sealed class MazeRuntime(RenderSurfaceHostBase surface, IScoreStore scores, byte[]? archive = null) : IDisposable
{
    internal const int Width = 1184;
    internal const int Height = Maze.Height * Maze.Pixels;
    private static Engine Engine => Engine.Instance;
    private readonly ConcurrentQueue<char> _commands = new();
    private readonly Dictionary<int, char> _keys = [];
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private MazeContent _content = null!;
    private ArcadeGame _game = null!;
    private ScenePresenter _presenter = null!;
    private BoardDrawing? _board;
    private ArcadeDrawing? _drawing;
    private SplashScreen? _splash;
    private const char Blur = '\u0001';
    private const char Loaded = '\u0002';

    internal void ConnectKeys(int firstLetter, params int[] special)
    {
        for (int i = 0; i < 26; i++)
            _keys.Add(firstLetter + i, (char)('A' + i));

        const string commands = "<>^v12\r\u001b\b";

        for (int i = 0; i < special.Length; i++)
            _keys.Add(special[i], commands[i]);

        var keyboard = Engine.Input.KeyboardEventPoller!;

        foreach (int code in _keys.Keys)
            keyboard.StartMonitoringKey(code);

        keyboard.KeyDown += KeyPressed;
    }

    private void KeyPressed(KeyDownEventArgs args)
    {
        if (args.KeyAction == KeyAction.Pressed && int.TryParse(args.KeyConfig.Key, out int code) &&
            _keys.TryGetValue(code, out char key))
            _commands.Enqueue(key);
    }

    internal void LostFocus(bool stopPowerSoundImmediately = false)
    {
        _commands.Enqueue(Blur);

        // Browser callbacks run on the game thread, but a hidden tab may never get
        // another frame to process Blur. Desktop audio stays on the engine thread.
        if (stopPowerSoundImmediately)
            _content?.SetPowerSound(false);
    }

    internal Scene Open()
    {
        using Stream stream = archive is null
            ? File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", MazeContent.Archive))
            : new MemoryStream(archive, writable: false);
        _content = new MazeContent(stream);
        _content.Layer.Visible = false;
        _game = new ArcadeGame(_content.Maze, new Leaderboard(scores), new Random(), _content.Play);
        return _content.Scene;
    }

    internal void Start()
    {
        var view = surface.ViewManager.Views[0];
        surface.Backbuffer.ClearColor = global::SkiaSharp.SKColors.Black;
        view.Camera.WorldBoundsPx = new System.Drawing.RectangleF(0, 0, Width, Height);
        view.Camera.SnapTo(System.Drawing.PointF.Empty);
        _board = OperatingSystem.IsBrowser() ? BoardDrawing.TryCreate(surface, _content) : null;
        _presenter = new ScenePresenter(_content, _board);
        _drawing = new ArcadeDrawing(surface, view, _content, _game);
        using var logo = _content.Image("gondwana.jpg");
        _splash = SplashScreen.TryCreate(logo, surface, view, holdSec: 1.4f,
            onSplashCompleted: () => _commands.Enqueue(Loaded));

        if (_splash is null)
            _game.Title();

        Engine.SimulationUpdating += Update;
    }

    private void Update(double elapsed)
    {
        PollController();

        while (_commands.TryDequeue(out char key))
        {
            if (key == Loaded)
                _game.Title();
            else if (key == Blur)
                _game.Pause();
            else
                _game.Key(key);

            if (_game.Muted || _game.Mode is Screen.Paused or Screen.ConfirmExit or Screen.Title)
                _content.Silence();
        }

        _game.Advance(elapsed);
        _content.SetPowerSound(_game.PowerSoundActive);
        _presenter.Update(_game);
        _drawing?.Refresh();
    }

    private void PollController()
    {
        var pad = Engine.Input.GamepadManager?.ConnectedAdapters.FirstOrDefault();

        if (pad is null)
        {
            _held.Clear();
            return;
        }

        _held.RemoveWhere(b => !pad.PressedButtons.Contains(b));

        foreach (string button in pad.PressedButtons)
        {
            if (!_held.Add(button))
                continue;

            char key = button switch
            {
                "DPadUp" or "SDL_CONTROLLER_BUTTON_DPAD_UP" => '^',
                "DPadDown" or "SDL_CONTROLLER_BUTTON_DPAD_DOWN" => 'v',
                "DPadLeft" or "SDL_CONTROLLER_BUTTON_DPAD_LEFT" => '<',
                "DPadRight" or "SDL_CONTROLLER_BUTTON_DPAD_RIGHT" => '>',
                "A" or "SDL_CONTROLLER_BUTTON_A" => '\r',
                "B" or "SDL_CONTROLLER_BUTTON_B" => '\u001b',
                "Start" or "SDL_CONTROLLER_BUTTON_START" => 'P',
                _ => '\0'
            };

            if (key != '\0')
                _commands.Enqueue(key);
        }
    }

    public void Dispose()
    {
        Engine.SimulationUpdating -= Update;

        if (Engine.Input.KeyboardEventPoller is { } keyboard)
            keyboard.KeyDown -= KeyPressed;

        _splash?.Dispose();
        _drawing?.Dispose();
        _board?.Dispose();
        _content?.Dispose();
    }
}
