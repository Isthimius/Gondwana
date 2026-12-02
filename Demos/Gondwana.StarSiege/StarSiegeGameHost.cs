using System.Numerics;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Direct.Particles;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Input.Keyboard;
using Gondwana.Scenes;
using Gondwana.WinForms.Hosting;
using Gondwana.WinForms.Rendering;
using SkiaSharp;
using SpriteHorizontalAlignment = Gondwana.Drawing.Sprites.HorizontalAlignment;
using SpriteVerticalAlignment = Gondwana.Drawing.Sprites.VerticalAlignment;

namespace Gondwana.Demos.StarSiege;

/// <summary>One complete vertical-scrolling arcade mission using Gondwana sprites and particles.</summary>
internal sealed partial class StarSiegeGameHost(WinFormGpuRenderSurfaceControl surface) : WinFormsGpuGameHost(surface)
{
    internal const int Width = 720;
    internal const int Height = 840;
    private const int TileSize = 20;
    private const int WaveCount = 5;
    private readonly HashSet<string> _pressed = new(StringComparer.Ordinal);
    private readonly List<Enemy> _enemies = [];
    private readonly List<Shot> _shots = [];
    private readonly List<BossPart> _bossParts = [];
    private Tilesheet _sheet = null!;
    private SceneLayer _layer = null!;
    private Sprite _player = null!;
    private ParticleSurface _effects = null!;
    private TextBlock _hud = null!;
    private TextBlock _message = null!;
    private CompositeSprite? _boss;
    private KeyboardEventPoller? _keyboard;
    private Vector2 _playerPosition;
    private Vector2 _bossPosition;
    private Phase _phase = Phase.Ready;
    private float _waveTime;
    private float _fireTimer;
    private float _invulnerable;
    private float _bossTime;
    private float _bossFire;
    private float _trailTimer;
    private int _wave;
    private int _spawned;
    private int _score;
    private int _lives;
    private int _serial;
    private string _lastHud = "";
    private string _lastMessage = "";

    private enum Phase { Ready, Playing, Paused, Victory, Defeat }

    private sealed class Enemy(Sprite sprite, Vector2 origin, int kind, int health)
    {
        internal Sprite Sprite { get; } = sprite;
        internal Vector2 Origin { get; } = origin;
        internal Vector2 Position { get; set; } = origin;
        internal int Kind { get; } = kind;
        internal int Health { get; set; } = health;
        internal float Age { get; set; }
        internal float FireTimer { get; set; } = 1.1f + Random.Shared.NextSingle();
        internal float Radius => Kind == 3 ? 23 : 17;
    }

    private sealed class Shot(Sprite sprite, Vector2 position, Vector2 velocity, bool friendly)
    {
        internal Sprite Sprite { get; } = sprite;
        internal Vector2 Position { get; set; } = position;
        internal Vector2 Velocity { get; } = velocity;
        internal bool Friendly { get; } = friendly;
    }

    private sealed class BossPart(Sprite sprite, Vector2 offset, int health, float radius, bool core)
    {
        internal Sprite Sprite { get; } = sprite;
        internal Vector2 Offset { get; } = offset;
        internal int Health { get; set; } = health;
        internal float Radius { get; } = radius;
        internal bool Core { get; } = core;
    }

    protected override void LoadTilesheets()
    {
        _sheet = Engine.Managers.Tilesheets.LoadFromBitmap("star-siege-art", StarSiegeArt.CreateBitmap());
        _sheet.DefaultRegion.TileSize = new Size(StarSiegeArt.FrameSize, StarSiegeArt.FrameSize);
    }

    protected override Scene CreateInitialScene()
    {
        var scene = new Scene();
        _layer = scene.AddLayer(Width / TileSize, Height / TileSize, TileSize, TileSize, 10, 1f, CoordinateSystemTypes.Orthogonal);
        return scene;
    }

    protected override void OnSceneBound()
    {
        RenderSurface.Host.Backbuffer.ClearColor = new SKColor(5, 9, 25);
        var camera = RenderSurface.Host.ViewManager.Views[0].Camera;
        camera.WorldBoundsPx = Scene!.GetWorldBoundsPx();
        camera.SnapTo(PointF.Empty);
    }

    protected override void CreateSprites()
    {
        _playerPosition = new Vector2(Width / 2f, Height - 90);
        _player = CreateSprite(0, _playerPosition, 52, 40);
    }

    protected override void CreateDirectDrawings()
    {
        var view = RenderSurface.Host.ViewManager.Views[0];
        var bounds = new Rectangle(0, 0, Width, Height);
        var stars = new ParticleSurface(RenderSurface.Host, _layer, bounds, "starfield", 600)
        {
            GravityY = 0,
            ZOrder = -10
        };
        AddStarEmitter(stars, 30, 80, new SKColor(100, 139, 198), 1, 2);
        AddStarEmitter(stars, 18, 165, new SKColor(190, 222, 255), 2, 4);
        _effects = new ParticleSurface(RenderSurface.Host, _layer, bounds, "combat-particles", 3500)
        {
            GravityY = 0,
            ZOrder = 80
        };
        _hud = new TextBlock(RenderSurface.Host, view, new Rectangle(8, 8, Width - 16, 70), "star-siege-hud")
            .SetFont(SKTypeface.Default, 20f, 15f)
            .SetColors(SKColors.White, new SKColor(8, 15, 36, 225))
            .SetAlignment(SKTextAlign.Center, TextBlock.VerticalAlign.Center)
            .SetMaxLines(2);
        _hud.ZOrder = 1000;
        _message = new TextBlock(RenderSurface.Host, view, new Rectangle(45, 270, Width - 90, 235), "star-siege-message")
            .SetFont(SKTypeface.Default, 27f, 18f)
            .SetColors(new SKColor(205, 240, 255), new SKColor(8, 15, 36, 235))
            .SetAlignment(SKTextAlign.Center, TextBlock.VerticalAlign.Center)
            .SetMaxLines(6);
        _message.ZOrder = 1001;
        UpdateHud();
    }

    private static void AddStarEmitter(ParticleSurface stars, float rate, float speed, SKColor color, float minSize, float maxSize)
    {
        var emitter = new ParticleEmitter
        {
            Position = new PointF(Width / 2f, 0),
            EmitRate = rate,
            JitterX = Width / 2f,
            VelocityRangeX = (0, 0),
            VelocityRangeY = (speed, speed),
            LifeRange = (Height / speed + 1, Height / speed + 1),
            SizeRange = (minSize, maxSize),
            Color = color
        };
        stars.Emitters.Add(emitter);

        for (int i = 0; i < 10; i++)
        {
            emitter.Position = new PointF(Width / 2f, i * Height / 10f);
            stars.Burst(emitter, 12);
        }

        emitter.Position = new PointF(Width / 2f, 0);
    }

    protected override void OnKeyboardAdapterInitialized()
    {
        _keyboard = Engine.Input.KeyboardEventPoller!;
        _keyboard.KeyDown += HandleKey;
        (Keys Key, string Name)[] bindings =
        [
            (Keys.Left, "left"), (Keys.Right, "right"), (Keys.Up, "up"), (Keys.Down, "down"),
            (Keys.A, "a"), (Keys.D, "d"), (Keys.W, "w"), (Keys.S, "s"),
            (Keys.Space, "space"), (Keys.P, "p"), (Keys.R, "r")
        ];

        foreach (var (key, name) in bindings)
            _keyboard.StartMonitoringKey((int)key, name);
    }

    private void HandleKey(KeyDownEventArgs args)
    {
        string key = args.KeyConfig.Key;

        if (args.KeyAction == KeyAction.Released)
        {
            _pressed.Remove(key);
            return;
        }

        if (args.KeyAction != KeyAction.Pressed || !_pressed.Add(key))
            return;

        if (key == "r" || (key == "space" && _phase is Phase.Ready or Phase.Defeat or Phase.Victory))
            Restart();
        else if (key == "p" && _phase == Phase.Playing)
            _phase = Phase.Paused;
        else if (key == "p" && _phase == Phase.Paused)
            _phase = Phase.Playing;
    }

    protected override void OnEngineInitialized()
    {
        Engine.Configuration.TargetFPS = 60;
        Engine.Configuration.VSync = true;
        Engine.SimulationUpdating += Update;
    }

    protected override void UnhookEvents()
    {
        Engine.SimulationUpdating -= Update;

        if (_keyboard is not null)
            _keyboard.KeyDown -= HandleKey;

        _pressed.Clear();
    }

    private void Restart()
    {
        foreach (Enemy enemy in _enemies)
            RemoveSprite(enemy.Sprite);

        foreach (Shot shot in _shots)
            RemoveSprite(shot.Sprite);

        foreach (BossPart part in _bossParts)
        {
            _boss?.Remove(part.Sprite);
            RemoveSprite(part.Sprite);
        }

        _enemies.Clear();
        _shots.Clear();
        _bossParts.Clear();
        _boss = null;
        _score = 0;
        _lives = 3;
        _wave = 1;
        _spawned = 0;
        _waveTime = -1.5f;
        _fireTimer = 0;
        _invulnerable = 1.2f;
        _trailTimer = 0;
        _playerPosition = new Vector2(Width / 2f, Height - 90);
        Place(_player, _playerPosition);
        _player.Visible = true;
        _phase = Phase.Playing;
    }

    private void Update(double deltaSeconds)
    {
        double remaining = Math.Clamp(deltaSeconds, 0, 0.1);

        while (remaining > 0 && _phase == Phase.Playing)
        {
            float dt = (float)Math.Min(remaining, 1d / 120);
            remaining -= dt;
            Step(dt);
        }

        UpdateHud();
    }

    private void Step(float dt)
    {
        MovePlayer(dt);
        UpdateWaves(dt);
        UpdateEnemies(dt);
        UpdateBoss(dt);
        UpdateShots(dt);

        if (_phase == Phase.Playing && _wave > WaveCount && _boss is not null && _bossParts.Count == 0)
        {
            _score += 2500;
            _phase = Phase.Victory;

            foreach (Shot shot in _shots)
                RemoveSprite(shot.Sprite);

            _shots.Clear();
        }
    }

    private void MovePlayer(float dt)
    {
        var direction = new Vector2(
            (Held("right", "d") ? 1 : 0) - (Held("left", "a") ? 1 : 0),
            (Held("down", "s") ? 1 : 0) - (Held("up", "w") ? 1 : 0));

        if (direction.LengthSquared() > 1)
            direction = Vector2.Normalize(direction);

        _playerPosition = Vector2.Clamp(_playerPosition + direction * (320 * dt), new Vector2(27, 100), new Vector2(Width - 27, Height - 30));
        Place(_player, _playerPosition);
        _invulnerable = Math.Max(0, _invulnerable - dt);
        _player.Visible = _invulnerable <= 0 || (int)(_invulnerable * 12) % 2 == 0;
        _fireTimer -= dt;

        if (_pressed.Contains("space") && _fireTimer <= 0)
        {
            _fireTimer = 0.14f;
            Fire(_playerPosition + new Vector2(-13, -24), new Vector2(0, -700), true);
            Fire(_playerPosition + new Vector2(13, -24), new Vector2(0, -700), true);
        }

        _trailTimer -= dt;

        if (_trailTimer <= 0)
        {
            _trailTimer = 0.035f;
            Burst(_playerPosition + new Vector2(0, 24), SKColors.DeepSkyBlue, 4, 65, 0.28f, 4);
        }
    }

    private bool Held(string a, string b) => _pressed.Contains(a) || _pressed.Contains(b);

    private Sprite CreateSprite(int frame, Vector2 position, int size, int zOrder)
    {
        Sprite sprite = Engine.Managers.Sprites.CreateSprite(_layer, _sheet[frame, 0], $"star-siege-{++_serial}");
        sprite.RenderSize = new Size(size, size);
        sprite.HorizAlign = SpriteHorizontalAlignment.Center;
        sprite.VertAlign = SpriteVerticalAlignment.Middle;
        sprite.ZOrder = zOrder;
        sprite.Visible = true;
        Place(sprite, position);
        return sprite;
    }

    private static void Place(Sprite sprite, Vector2 center)
        => sprite.SetPosition(center / TileSize - new Vector2(0.5f, 0.5f));

    private void RemoveSprite(Sprite sprite) => Engine.Managers.Sprites.Remove(sprite);

    private static bool Touches(Vector2 a, float ar, Vector2 b, float br)
        => Vector2.DistanceSquared(a, b) <= (ar + br) * (ar + br);

    private void Burst(Vector2 position, SKColor color, int count, float speed, float life, float size)
    {
        _effects.Burst(new ParticleEmitter
        {
            Position = new PointF(position.X, position.Y),
            EmitRate = 0,
            LifeRange = (life * 0.4f, life),
            VelocityRangeX = (-speed, speed),
            VelocityRangeY = (-speed, speed),
            SizeRange = (1, size),
            Color = color
        }, count);
    }

    private void Explode(Vector2 position, bool large)
    {
        Burst(position, SKColors.OrangeRed, large ? 150 : 36, large ? 300 : 160, 0.9f, large ? 10 : 6);
        Burst(position, SKColors.Gold, large ? 90 : 18, large ? 220 : 100, 0.55f, 5);
        Burst(position, SKColors.White, large ? 35 : 8, 120, 0.25f, 4);
    }

    private void UpdateHud()
    {
        string stage = _wave > WaveCount ? "BOSS: DREADNOUGHT" : $"WAVE {Math.Max(1, _wave)} / {WaveCount}";
        string bossStatus = _bossParts.Count > 0
            ? $"   BOSS HP {_bossParts.Sum(part => part.Health)}   MODULES {_bossParts.Count - 1}"
            : "";
        string hud = $"STAR SIEGE     SCORE {_score:000000}     LIVES {(_phase == Phase.Ready ? 3 : _lives)}\n{stage}{bossStatus}";

        if (hud != _lastHud)
        {
            _hud.SetText(hud);
            _lastHud = hud;
        }

        string message = _phase switch
        {
            Phase.Ready => "STAR SIEGE\nBreak the enemy fleet. Destroy the Dreadnought.\nSPACE to launch / fire\nWASD or arrows to move\nP pause   R restart   ESC exit",
            Phase.Paused => "PAUSED\nP to resume   R to restart",
            Phase.Victory => $"MISSION COMPLETE\nDREADNOUGHT DESTROYED\nSCORE {_score:000000}\nSPACE to fly again",
            Phase.Defeat => $"MISSION FAILED\nSCORE {_score:000000}\nSPACE to try again",
            _ when _waveTime < 0 && _wave <= WaveCount => $"INCOMING\nWAVE {_wave} / {WaveCount}",
            _ when _boss is not null && _bossTime < 2.5f => "WARNING\nDREADNOUGHT INBOUND\nDestroy all four modules to expose its core",
            _ => ""
        };

        if (message != _lastMessage)
        {
            _message.SetText(message);
            _message.Visible = message.Length > 0;
            _lastMessage = message;
        }
    }
}
