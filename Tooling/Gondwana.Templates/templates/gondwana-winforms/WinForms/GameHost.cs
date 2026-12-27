using Gondwana.Input.Keyboard;
using Gondwana.Scenes;
using Gondwana.WinForms.Hosting;
using Gondwana.WinForms.Rendering;
using Microsoft.Extensions.Logging;
using GameRuntime = MyGame.Shared.Game;
using MyGame.Shared;

namespace MyGame.WinForms;

/// <summary>
/// The main game host for MyGame. The overrides below delegate to Shared to load assets,
/// build the scene graph, and wire up input. Keep platform-specific setup here.
/// </summary>
/// <remarks>
/// Full lifecycle documentation:
/// <see href="https://github.com/Isthimius/Gondwana/wiki">Gondwana Wiki</see>
/// and the 30-minute guide at
/// <see href="https://github.com/Isthimius/Gondwana/wiki/Make-Your-First-Game-in-30-Minutes">Make Your First Game in 30 Minutes</see>.
/// </remarks>
//#if (UseGpuBackbuffer)
internal sealed class GameHost : WinFormsGpuGameHost
{
    internal GameHost(WinFormGpuRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#else
internal sealed class GameHost : WinFormsGameHost
{
    internal GameHost(WinFormBitmapRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#endif

    private readonly GameRuntime _game = new();

    #region Platform and input

    /// <inheritdoc/>
    protected override void OnInitializing()
        => _game.OnInitializing();

    // TODO: Configure WinForms-specific platform services after the default setup runs.
    /// <inheritdoc/>
    protected override void OnConfigurePlatform()
        => base.OnConfigurePlatform();

    // TODO: Subscribe to keyboard events here after the adapter is initialized.
    // Example:
    //   Engine.Input.KeyboardEventPoller!.KeyDown += OnKeyDown;
    //   Engine.Input.KeyboardEventPoller.StartMonitoringKey((int)System.Windows.Forms.Keys.Left);
    /// <inheritdoc/>
    protected override void OnKeyboardAdapterInitialized()
        => _game.Input.OnKeyboardAdapterInitialized();

    /// <inheritdoc/>
    protected override void OnMouseAdapterInitialized()
        => _game.Input.OnMouseAdapterInitialized();

    /// <inheritdoc/>
    protected override void OnGamepadManagerInitialized()
        => _game.Input.OnGamepadManagerInitialized();

    // Native touch is opt-in so legacy mouse-only games retain touchscreen mouse
    // emulation. For widget-driven games, uncomment the following property:
    // protected override bool EnableNativeTouch => true;
    // Widgets then consume touch input through WidgetInputRouter. Override this
    // hook only to subscribe to game-specific touch/gesture events.
    // Example:
    //   Engine.Input.TouchEventPoller!.TouchEvent += OnTouchGesture;
    /// <inheritdoc/>
    protected override void OnTouchAdapterInitialized()
        => _game.Input.OnTouchAdapterInitialized();

    #endregion

    #region Content and scene graph

    public bool IsContentLoaded { get; private set; }

//-:cnd:noEmit
#if !GONDWANA_PACK_HOST
    private byte[]? _gameBytes;
#endif
//+:cnd:noEmit

    internal async Task InitializeAsync(LogLevel logLevel, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "assets");
//-:cnd:noEmit
#if GONDWANA_PACK_HOST
        await _game.Content.ReadAssetsAsync(
            (path, token) => File.ReadAllBytesAsync(Path.Combine(directory, path), token),
            File.Exists(Path.Combine(directory, "packs.json")), cancellationToken);
#else
        // Older Shared projects still load the game in GameScene.
        _gameBytes = await File.ReadAllBytesAsync(Path.Combine(directory, GameContent.ArchiveName), cancellationToken);
#endif
//+:cnd:noEmit

        // Resume on the UI thread for registration, binding, and engine startup.
        cancellationToken.ThrowIfCancellationRequested();
        Initialize(logLevel: logLevel);
    }

    /// <inheritdoc/>
    protected override void LoadAssets()
    {
//-:cnd:noEmit
#if GONDWANA_PACK_HOST
        _game.Content.LoadAll(LoadStartupArchive);
#else
        using var stream = new MemoryStream(_gameBytes!, writable: false);
        _gameBytes = null;
        _game.Content.LoadAssets(stream);
#endif
//+:cnd:noEmit
        IsContentLoaded = true;
    }

    /// <inheritdoc/>
    protected override void LoadTilesheets()
        => _game.Content.LoadTilesheets();

    /// <inheritdoc/>
    protected override void LoadAnimationCycles()
        => _game.Content.LoadAnimationCycles();

    /// <inheritdoc/>
    protected override Scene CreateInitialScene()
        => _game.Scene.CreateInitialScene();

    /// <inheritdoc/>
    protected override void CreateInitialViews()
        => _game.Scene.CreateInitialViews();

    /// <inheritdoc/>
    protected override void OnSceneGraphCreated()
        => _game.Scene.OnSceneGraphCreated();

    /// <inheritdoc/>
    protected override void OnSceneBound()
        => _game.Scene.OnSceneBound();

    /// <inheritdoc/>
    protected override void CreateSprites()
        => _game.Objects.CreateSprites();

    /// <inheritdoc/>
    protected override void CreateDirectDrawings()
        => _game.Objects.CreateDirectDrawings();

    #endregion

    #region Engine and cleanup

    /// <inheritdoc/>
    protected override void OnEngineInitialized()
        => _game.OnEngineInitialized();

    /// <inheritdoc/>
    protected override void OnEngineStarted()
        => _game.OnEngineStarted();

    /// <inheritdoc/>
    protected override void OnInitialized()
        => _game.OnInitialized();

    /// <inheritdoc/>
    protected override void OnDisposing()
    {
        IsContentLoaded = false;
        _game.OnDisposing();
        base.OnDisposing();
    }

    /// <inheritdoc/>
    protected override void UnhookEvents()
        => _game.UnhookEvents();

    /// <inheritdoc/>
    protected override void OnDisposed()
        => _game.OnDisposed();

    #endregion
}
