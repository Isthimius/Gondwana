using Gondwana.Avalonia.Hosting;
using Gondwana.Avalonia.Rendering;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;

namespace MyGame;

/// <summary>
/// The main game host for MyGame. Override the methods below to load assets,
/// build the scene graph, and wire up input.
/// </summary>
/// <remarks>
/// Full lifecycle documentation:
/// <see href="https://github.com/Isthimius/Gondwana/wiki">Gondwana Wiki</see>
/// and the 1-hour guide at
/// <see href="https://github.com/Isthimius/Gondwana/wiki/Make-Your-First-Game-in-1-Hour">Make Your First Game in 1 Hour</see>.
/// </remarks>
//#if (UseGpuBackbuffer)
internal sealed class MyGameHost : AvaloniaGpuGameHost
{
    internal MyGameHost(AvaloniaGpuRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#else
internal sealed class MyGameHost : AvaloniaBitmapGameHost
{
    internal MyGameHost(AvaloniaBitmapRenderSurfaceControl renderSurface)
        : base(renderSurface) { }
//#endif

    #region GameHostBase overrides

    // TODO: Run pre-initialization setup here, such as choosing config paths,
    // toggling feature flags, or preparing services before assets begin loading.
    /// <inheritdoc/>
    protected override void OnInitializing()
    {
        // To use audio, configure a compatible backend here before LoadAssets.
        // This cross-platform net10.0 template has no default desktop audio backend.
        // Gondwana.Audio.NAudio and Gondwana.Audio.Midi require Windows targeting.
    }

    // TODO: Load non-tilesheet assets such as audio, fonts, and data files.
    // Engine.Managers.Assets.LoadOrCreate(...) loads a registered archive.
    // Engine.Managers also exposes Scenes, Animations, Timers and RenderSurfaces.
    /// <inheritdoc/>
    protected override void LoadAssets()
    {
    }

    // TODO: Load tilesheets from the assets\ folder.
    // A Tilesheet is an image atlas; TileSize tells Gondwana the size of one frame.
    // Example:
    //   var sheet = new Tilesheet("mySprite", @"assets\my-sprite.png");
    //   sheet.TileSize = new System.Drawing.Size(64, 64);
    /// <inheritdoc/>
    protected override void LoadTilesheets()
    {
    }

    // TODO: Load animation cycle definitions after tilesheets are available.
    /// <inheritdoc/>
    protected override void LoadAnimationCycles()
    {
    }

    // TODO: Run after the initial scene and views are created, but before the scene is bound.
    /// <inheritdoc/>
    protected override void OnSceneGraphCreated()
    {
    }

    // TODO: Build and return the initial Scene.
    // Example:
    //   var scene = new Scene();
    //   scene.AddLayer(columnCount: 8, rowCount: 8, width: 64, height: 64,
    //                  zOrder: 10, parallax: 1f,
    //                  coordinateSystem: CoordinateSystemTypes.Orthogonal);
    //   return scene;
    /// <inheritdoc/>
    protected override Scene CreateInitialScene()
    {
        return Scene.Empty;
    }

    // TODO: Create initial camera/view objects after the Scene has been created.
    /// <inheritdoc/>
    protected override void CreateInitialViews()
    {
    }

//#if !(UseGpuBackbuffer)
    // TODO: Run after the current scene has been bound to the render surface.
    // This shell is generated only for non-GPU template builds.
    /// <inheritdoc/>
    protected override void OnSceneBound()
    {
    }
//#endif

    // TODO: Place sprites into the scene.
    // Scene is already created and bound when this runs.
    // Example:
    //   var frame = new Frame(mySheet, 0, 0);
    //   var sprite = SpriteManager.Instance.CreateSprite(Scene![0], frame);
    //   sprite.SetPosition(new(0, 0));
    //   sprite.Visible = true;
    /// <inheritdoc/>
    protected override void CreateSprites()
    {
    }

    // TODO: Create direct-drawing primitives such as UI overlays or debug shapes.
    /// <inheritdoc/>
    protected override void CreateDirectDrawings()
    {
    }

    // TODO: Run after Engine.Initialize() completes but before the engine starts.
    /// <inheritdoc/>
    protected override void OnEngineInitialized()
    {
        // For continuous gameplay, subscribe before the engine starts.
        // Engine.SimulationUpdating += UpdateGame;
    }

    // Uncomment together with the subscription and cleanup below.
    // private void UpdateGame(double deltaSeconds)
    // {
    //     // Advance game state using simulation seconds, not rendered frames.
    // }

    // TODO: Run after the engine has started. Start gameplay, timers, or music here.
    /// <inheritdoc/>
    protected override void OnEngineStarted()
    {
    }

    // TODO: Run after the full host initialization sequence has completed.
    /// <inheritdoc/>
    protected override void OnInitialized()
    {
    }

    // TODO: Unsubscribe any events subscribed during initialization to avoid memory leaks.
    /// <inheritdoc/>
    protected override void UnhookEvents()
    {
        // Engine.SimulationUpdating -= UpdateGame;
    }

    // TODO: Run just before the host begins disposing managed resources.
    /// <inheritdoc/>
    protected override void OnDisposing()
    {
    }

    // TODO: Run after disposal is complete.
    /// <inheritdoc/>
    protected override void OnDisposed()
    {
    }

    #endregion

    #region Avalonia host overrides

    // TODO: Configure Avalonia-specific platform services after the default setup runs.
    /// <inheritdoc/>
    protected override void OnConfigurePlatform()
    {
    }

    // TODO: Subscribe to keyboard events here after the adapter is initialized.
    // Key codes correspond to Avalonia.Input.Key values cast to int.
    // Example:
    //   Engine.Input.KeyboardEventPoller!.KeyDown += OnKeyDown;
    //   Engine.Input.KeyboardEventPoller.StartMonitoringKey((int)Avalonia.Input.Key.Left);
    /// <inheritdoc/>
    protected override void OnKeyboardAdapterInitialized()
    {
    }

    // TODO: Subscribe to mouse events here after the adapter is initialized.
    /// <inheritdoc/>
    protected override void OnMouseAdapterInitialized()
    {
    }

//#if (UseGpuBackbuffer)
    // TODO: Attach gamepad behavior here after gamepad support is initialized.
    /// <inheritdoc/>
    protected override void OnGamepadManagerInitialized()
    {
    }
//#else
    // TODO: Configure Avalonia gamepad support after the default setup runs.
    /// <inheritdoc/>
    protected override void OnConfigureGamepads()
    {
    }
//#endif

    // TODO: Subscribe to touch/gesture events here after the adapter is initialized.
    // Example:
    //   var tap = new TapGestureRecognizer(Engine.Input.TouchEventPoller!);
    //   tap.Tapped += (_, e) => { /* handle tap at e.Position */ };
    /// <inheritdoc/>
    protected override void OnTouchAdapterInitialized()
    {
    }

    #endregion
}
