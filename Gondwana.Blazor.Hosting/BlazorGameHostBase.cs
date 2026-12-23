using Gondwana.Blazor.Logging;
using Gondwana.Blazor.Rendering;
using Gondwana.Hosting;
using Gondwana.Rendering;
using Gondwana.Scenes;
using Microsoft.JSInterop;

namespace Gondwana.Blazor.Hosting;

/// <summary>
/// Provides the shared Gondwana lifecycle integration for Blazor bitmap and WebGL game hosts.
/// </summary>
/// <remarks>
/// Browser/WASM targets use timer-driven engine execution. Bitmap hosts are driven by Gondwana's
/// JavaScript <c>requestAnimationFrame</c> loop, while WebGL hosts are driven directly by the
/// <c>SKGLView</c> animation loop so engine advancement and GPU presentation share one browser
/// animation-frame callback. Non-browser targets retain the standard background engine loop
/// supplied by <see cref="GameHostBase"/>.
/// </remarks>
public abstract class BlazorGameHostBase : GameHostBase
{
    private readonly IJSRuntime _jsRuntime;
    private DotNetObjectReference<BlazorGameHostBase>? _dotNetRef;
    private IJSObjectReference? _module;
    private BlazorLogicalResolutionBinding? _logicalResolution;

    /// <summary>
    /// Establishes a minimum logical game size from the first usable Blazor canvas dimensions.
    /// </summary>
    /// <param name="logicalWidth">The requested logical width in pixels.</param>
    /// <param name="logicalHeight">The requested logical height in pixels.</param>
    /// <remarks>
    /// Call after the engine is initialized. The first real canvas size (not the initial
    /// 1x1 placeholder) establishes RenderScale once. Later browser resizes use the
    /// existing presentation/input transform, without resizing the backbuffer.
    /// Browser layout and aspect fitting remain the application's CSS responsibility.
    /// Omit this call to keep the engine's normal render-scale behavior.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A logical size is not positive.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the engine is not initialized or logical resolution was already configured.
    /// </exception>
    public void ConfigureLogicalResolution(int logicalWidth, int logicalHeight)
    {
        EnsureNotDisposed();

        if (!Engine.IsInitialized)
            throw new InvalidOperationException(
                "Logical resolution can only be configured after engine initialization.");

        if (_logicalResolution is not null)
            throw new InvalidOperationException("Logical resolution is already configured for this host.");

        _logicalResolution = new BlazorLogicalResolutionBinding(
            RenderSurfaceHost.RenderSurfaceAdapter ?? throw new InvalidOperationException("Logical resolution requires a render surface adapter."),
            logicalWidth,
            logicalHeight,
            scale => Engine.Configuration.RenderScale = scale);
    }

    /// <summary>
    /// Initializes a new instance of <see cref="BlazorGameHostBase"/>.
    /// </summary>
    /// <param name="jsRuntime">The JavaScript runtime used for browser interop.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="jsRuntime"/> is null.</exception>
    protected BlazorGameHostBase(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime ?? throw new ArgumentNullException(nameof(jsRuntime));
    }

    /// <summary>Gets the concrete Blazor component that supplies DOM input events.</summary>
    protected abstract BlazorRenderSurfaceComponentBase RenderSurfaceComponent { get; }

    /// <summary>Gets the render-surface host used for scene binding and widget input.</summary>
    protected abstract RenderSurfaceHostBase RenderSurfaceHost { get; }

    /// <summary>
    /// Gets a value indicating whether the render surface itself supplies the browser animation
    /// callback that drives the timer-driven engine.
    /// </summary>
    /// <remarks>
    /// The bitmap path returns <see langword="false"/> and uses Gondwana's JavaScript animation
    /// loop. The WebGL path returns <see langword="true"/> because <c>SKGLView</c> owns the browser
    /// <c>requestAnimationFrame</c> loop and calls <see cref="Gondwana.Engine.Tick"/> from its paint
    /// callback.
    /// </remarks>
    protected virtual bool RenderSurfaceDrivesBrowserFrames => false;

    /// <summary>Binds a scene to the concrete typed render-surface host.</summary>
    /// <param name="scene">The scene to bind.</param>
    protected abstract void BindSceneCore(Scene scene);

    /// <inheritdoc/>
    protected sealed override void ConfigurePlatform()
    {
        if (OperatingSystem.IsBrowser())
            BrowserConsoleLogging.AttachToEngineLogger();

        OnConfigurePlatform();
    }

    /// <inheritdoc/>
    protected sealed override void ConfigureKeyboard()
    {
        Engine.InitializeBlazorKeyboardAdapter(RenderSurfaceComponent);
        OnKeyboardAdapterInitialized();
    }

    /// <inheritdoc/>
    protected sealed override void ConfigureMouse()
    {
        Engine.InitializeBlazorMouseAdapter(RenderSurfaceComponent);
        OnMouseAdapterInitialized();
    }

    /// <inheritdoc/>
    protected sealed override void ConfigureGamepads()
    {
        OnConfigureGamepads();
    }

    /// <inheritdoc/>
    protected sealed override void ConfigureTouch()
    {
        Engine.InitializeBlazorTouchAdapter(RenderSurfaceComponent);
        OnTouchAdapterInitialized();
    }

    /// <inheritdoc/>
    protected sealed override void BindScene()
    {
        var scene = Scene
                    ?? throw new InvalidOperationException(
                        $"{nameof(BindScene)} cannot be called before {nameof(Scene)} has been created.");

        BindSceneCore(scene);
    }

    /// <inheritdoc/>
    protected sealed override SynchronizationContext? GetSynchronizationContext()
    {
        var syncContext = base.GetSynchronizationContext();

        if (syncContext is not null)
            return syncContext;

        if (!OperatingSystem.IsBrowser())
            return null;

        syncContext = new SynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(syncContext);

        return syncContext;
    }

    /// <inheritdoc/>
    protected sealed override void StartEngineCore(SynchronizationContext syncContext)
    {
        if (OperatingSystem.IsBrowser())
        {
            Engine.StartTimerDriven(syncContext);

            if (!RenderSurfaceDrivesBrowserFrames)
                _ = StartBrowserRenderLoopAsync();

            return;
        }

        base.StartEngineCore(syncContext);
    }

    private async Task StartBrowserRenderLoopAsync()
    {
        var module = await _jsRuntime.InvokeAsync<IJSObjectReference>(
            "import",
            "./_content/Gondwana.Blazor/gondwana-blazor.js");

        _module = module;
        _dotNetRef = DotNetObjectReference.Create(this);

        await module.InvokeVoidAsync("startRenderLoop", _dotNetRef);
    }

    /// <summary>Advances the timer-driven bitmap path from Gondwana's browser animation loop.</summary>
    [JSInvokable]
    public void OnAnimationFrame()
    {
        if (Engine.IsRunning)
            Engine.Tick();
    }

    /// <inheritdoc/>
    protected sealed override void StopEngineCore()
    {
        if (_module is not null)
            _ = _module.InvokeVoidAsync("stopRenderLoop");

        base.StopEngineCore();
    }

    /// <inheritdoc/>
    protected sealed override void OnInputConfigured()
    {
        base.OnInputConfigured();
        InitializeWidgetInput(RenderSurfaceHost);
    }

    /// <inheritdoc/>
    protected sealed override void OnDisposed()
    {
        _logicalResolution?.Dispose();
        _logicalResolution = null;

        _dotNetRef?.Dispose();
        _dotNetRef = null;

        if (_module is not null)
        {
            _ = _module.DisposeAsync();
            _module = null;
        }

        OnBlazorDisposed();
    }

    /// <summary>Provides a hook for configuring additional Blazor platform settings.</summary>
    protected virtual void OnConfigurePlatform()
    {
    }

    /// <summary>Called after the Blazor keyboard adapter is initialized.</summary>
    protected virtual void OnKeyboardAdapterInitialized()
    {
    }

    /// <summary>Called after the Blazor mouse adapter is initialized.</summary>
    protected virtual void OnMouseAdapterInitialized()
    {
    }

    /// <summary>Provides a hook for configuring browser gamepad support.</summary>
    protected virtual void OnConfigureGamepads()
    {
    }

    /// <summary>Called after the Blazor touch adapter is initialized.</summary>
    protected virtual void OnTouchAdapterInitialized()
    {
    }

    /// <summary>Runs after Blazor interop resources have been released.</summary>
    protected virtual void OnBlazorDisposed()
    {
    }
}
