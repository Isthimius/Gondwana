using Gondwana.Avalonia.Hosting;
using Gondwana.Avalonia.Rendering;
using Gondwana.Scenes;
using Microsoft.Extensions.Logging;
using GameRuntime = MyGame.Shared.Game;
using MyGame.Shared;

namespace MyGame.Avalonia;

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
internal sealed class GameHost : AvaloniaGpuGameHost
{
    internal GameHost(AvaloniaGpuRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#else
internal sealed class GameHost : AvaloniaBitmapGameHost
{
    internal GameHost(AvaloniaBitmapRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#endif

    private readonly GameRuntime _game = new();

    #region Platform and input

    /// <inheritdoc/>
    protected override void OnInitializing()
    {
        // To use audio, configure a compatible backend here before LoadAssets.
        // This cross-platform net10.0 template has no default desktop audio backend.
        // Gondwana.Audio.NAudio and Gondwana.Audio.Midi require Windows targeting.
        _game.OnInitializing();
    }

    // TODO: Configure Avalonia-specific platform services after the default setup runs.
    /// <inheritdoc/>
    protected override void OnConfigurePlatform()
        => base.OnConfigurePlatform();

    // TODO: Subscribe to keyboard events here after the adapter is initialized.
    // Key codes correspond to Avalonia.Input.Key values cast to int.
    // Example:
    //   Engine.Input.KeyboardEventPoller!.KeyDown += OnKeyDown;
    //   Engine.Input.KeyboardEventPoller.StartMonitoringKey((int)global::Avalonia.Input.Key.Left);
    /// <inheritdoc/>
    protected override void OnKeyboardAdapterInitialized()
        => _game.Input.OnKeyboardAdapterInitialized();

    /// <inheritdoc/>
    protected override void OnMouseAdapterInitialized()
        => _game.Input.OnMouseAdapterInitialized();

//#if (UseGpuBackbuffer)
    /// <inheritdoc/>
    protected override void OnGamepadManagerInitialized()
        => _game.Input.OnGamepadManagerInitialized();
//#else
    // TODO: Configure Avalonia gamepad support after the default setup runs.
    /// <inheritdoc/>
    protected override void OnConfigureGamepads()
        => _game.Input.OnGamepadManagerInitialized();
//#endif

    // TODO: Subscribe to touch/gesture events here after the adapter is initialized.
    // Example:
    //   var tap = new TapGestureRecognizer(Engine.Input.TouchEventPoller!);
    //   tap.Tapped += (_, e) => { /* handle tap at e.Position */ };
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

    // The original bitmap-only shell also works with the GPU backbuffer.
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
