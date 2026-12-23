using System.Runtime.Versioning;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using SkiaSharp;
using SkiaSharp.Views.Blazor;

namespace Gondwana.Blazor.Rendering;

/// <summary>
/// A Blazor WebGL render surface that draws Gondwana scenes through an
/// <see cref="GpuBackbuffer"/> without transferring frame pixels through JavaScript.
/// </summary>
/// <remarks>
/// <para>
/// The component uses <see cref="SKGLView"/>'s built-in animation loop as the single browser
/// <c>requestAnimationFrame</c> source for the WebGL path. Each paint callback advances the
/// timer-driven engine and, when the engine's foreground cadence requests a new scene frame,
/// renders that frame immediately while the WebGL context is current.
/// </para>
/// <para>
/// Browser animation frames that do not require a new Gondwana scene render simply re-blit the
/// current GPU backbuffer. This preserves <see cref="Gondwana.Configuration.EngineConfiguration.TargetFPS"/>
/// semantics without introducing a second animation-frame scheduler or a CPU pixel transfer.
/// </para>
/// <para>
/// The GPU context is obtained from <see cref="SKPaintGLSurfaceEventArgs.Surface"/> while the
/// WebGL context is current. Scene rendering and the final GPU-to-GPU surface draw both occur
/// synchronously inside that callback. Linear scaling uses a scoped GPU texture snapshot;
/// unscaled and nearest-neighbor presentation draw the surface directly. No frame pixels are read back.
/// </para>
/// </remarks>
[SupportedOSPlatform("browser")]
public sealed partial class BlazorGpuRenderSurfaceComponent : BlazorRenderSurfaceComponentBase
{
    [Inject] private ILogger<BlazorGpuRenderSurfaceComponent> Logger { get; set; } = null!;

    private readonly string _generatedCanvasId = $"gondwana-webgl-{Guid.NewGuid():N}";
    private BlazorSkiaGlView? _glView;
    private IJSObjectReference? _module;
    private GRContext? _grContext;
    private IReadOnlyDictionary<string, object>? _gpuCanvasAttributes;
    private string _canvasId = string.Empty;
    private bool _backbufferNeedsRender = true;
    private bool _disposed;

    /// <summary>
    /// Raised after a WebGL frame has been successfully presented on the browser canvas.
    /// The boolean indicates whether the callback rendered a new Gondwana scene rather
    /// than re-blitting the cached GPU backbuffer.
    /// The callback runs on the browser render thread and must remain lightweight.
    /// </summary>
    public event Action<bool>? FramePresented;

    /// <summary>Gets the adapter that coordinates engine frame requests with this component.</summary>
    public BlazorGpuRenderSurfaceAdapter Adapter { get; private set; } = null!;

    /// <summary>Gets the GPU render-surface host bound to this component.</summary>
    public RenderSurfaceHost<GpuBackbuffer> Host { get; private set; } = null!;

    /// <summary>Gets the HTML attributes applied to the <see cref="SKGLView"/> canvas.</summary>
    private IReadOnlyDictionary<string, object>? GpuCanvasAttributes => _gpuCanvasAttributes;

    internal override ValueTask<CanvasOffset> GetCanvasOffsetAsync()
        => _module is null
            ? ValueTask.FromResult(default(CanvasOffset))
            : _module.InvokeAsync<CanvasOffset>("getCanvasOffset", _canvasId);

    internal override RenderSurfaceAdapterBase? InputSurfaceAdapter => Adapter;

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        try
        {
            Adapter = new BlazorGpuRenderSurfaceAdapter();
            Host = new RenderSurfaceHost<GpuBackbuffer>(Adapter);
            Adapter.AttachToEngine();
        }
        catch (Exception ex) when (SkiaNativeInitializationDiagnostic.IsMissingSkiaNativeLibrary(ex))
        {
            Logger.LogError(ex, "{Guidance}", SkiaNativeInitializationDiagnostic.Guidance);
            throw;
        }
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        base.OnParametersSet();

        var attributes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        if (CanvasAttributes is not null)
        {
            foreach (var attribute in CanvasAttributes)
                attributes[attribute.Key] = attribute.Value;
        }

        if (attributes.TryGetValue("id", out var id) && id is not null)
            _canvasId = id.ToString() ?? _generatedCanvasId;
        else
            attributes["id"] = _canvasId = _generatedCanvasId;

        attributes[nameof(SKGLView.OnPaintSurface)] =
            (Action<SKPaintGLSurfaceEventArgs>)HandlePaintSurface;

        _gpuCanvasAttributes = attributes;
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        _module = await JS.InvokeAsync<IJSObjectReference>(
            "import",
            "./_content/Gondwana.Blazor/gondwana-blazor.js");

        try
        {
            await _module.InvokeVoidAsync("focusElementById", _canvasId);
            await _module.InvokeVoidAsync("suppressBrowserInputDefaultsById", _canvasId);
        }
        catch
        {
            // Focus is best-effort; browser policy may reject programmatic focus.
        }
    }

    private void HandlePaintSurface(SKPaintGLSurfaceEventArgs e)
    {
        if (_disposed || Host is null)
            return;

        var telemetry = Host.Telemetry;
        long telemetryGeneration = telemetry?.BeginSample() ?? 0;

        var width = e.Info.Width;
        var height = e.Info.Height;
        Adapter.BeginPaint(width, height);

        if (width <= 0 || height <= 0 || e.Surface.Context is not GRContext grContext)
        {
            e.Surface.Canvas.Clear(SKColors.Black);
            return;
        }

        var backbuffer = (GpuBackbuffer)Host.Backbuffer;
        _grContext = grContext;

        if (backbuffer.EnsureInitialized(grContext))
            _backbufferNeedsRender = true;

        var engine = Engine.Instance;

        if (!engine.IsRunning)
        {
            e.Surface.Canvas.Clear(backbuffer.ClearColor);
            return;
        }

        // SKGLView owns the browser rAF for the GPU path. Advance simulation first so a
        // foreground frame request, when due, can be rendered in this same paint callback.
        engine.Tick();

        bool engineFrameRequested = Adapter.ConsumeFrameRequest();
        bool renderScene = _backbufferNeedsRender || engineFrameRequested;

        bool presented = renderScene
            ? Host.GlRenderToCanvas(e.Surface.Canvas)
            : Host.GlDrawCurrentFrameToCanvas(e.Surface.Canvas);

        if (!presented)
        {
            e.Surface.Canvas.Clear(backbuffer.ClearColor);
            return;
        }

        if (renderScene)
            _backbufferNeedsRender = false;

        // Count successful WebGL paint/presentation callbacks. This intentionally measures the
        // browser GPU presentation cadence, which may differ from the engine's TargetFPS.
        backbuffer.RecordFrame();

        if (telemetryGeneration != 0)
            telemetry?.Record(telemetryGeneration, "presentation.count", 1);

        FramePresented?.Invoke(renderScene);
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        Adapter?.Dispose();
        Host?.Dispose();

        _grContext = null;
        _glView = null;

        if (_module is not null)
        {
            _ = _module.DisposeAsync();
            _module = null;
        }
    }
}
