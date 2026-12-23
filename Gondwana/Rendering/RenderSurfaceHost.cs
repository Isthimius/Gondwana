using Gondwana.Extensibility;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Gondwana.Rendering;

/// <summary>
/// Hosts a render surface and manages rendering of a scene to a backbuffer of the specified type. Provides coordination
/// between the scene, views, and the underlying UI adapter for efficient rendering and presentation.
/// </summary>
/// <remarks>
/// RenderSurfaceHost&lt;TBackbuffer&gt; is responsible for managing the lifecycle of the backbuffer, handling
/// scene binding, and coordinating redraws based on scene and view changes. It supports partial or full redraws
/// depending on the state of the scene and the RedrawDirtyRectangleOnly property. Thread safety
/// is not guaranteed; all interactions should occur on the UI thread associated with the render surface
/// adapter.
/// </remarks>
/// <typeparam name="TBackbuffer">
/// The type of backbuffer used for rendering. Must inherit from <see cref="BackbufferBase"/>.
/// </typeparam>
public sealed partial class RenderSurfaceHost<TBackbuffer> : RenderSurfaceHostBase
    where TBackbuffer : BackbufferBase
{
    private TBackbuffer _backbuffer;
    private Scene _scene = Scene.Empty;
    private bool _disposed;

    private readonly RenderSurfaceAdapterBase _renderSurfaceAdapter;
    private readonly ViewManager _viewManager;

    /// <summary>
    /// Occurs when a scene is bound to or unbound from this render surface host.
    /// </summary>
    /// <remarks>
    /// This event fires after the scene binding operation completes. Event handlers receive information
    /// about the previously bound scene (if any) and the newly bound scene. Use this event to respond
    /// to scene changes, such as updating UI elements or resetting state that depends on the active scene.
    /// </remarks>
    public event EventHandler<RenderSurfaceHostBindEventArgs>? BindToScene;

    /// <summary>
    /// Occurs at the beginning of the backbuffer rendering process.
    /// </summary>
    public event Action? RenderBackbufferBegin;

    /// <summary>
    /// Occurs at the end of the backbuffer rendering process.
    /// </summary>
    public event Action? RenderBackbufferEnd;

    /// <summary>
    /// Occurs when a backbuffer render operation is skipped because the scene is not dirty.
    /// </summary>
    public event Action? RenderBackbufferNoOp;

    /// <summary>
    /// Occurs after a full-frame GPU render when at least one subscriber has requested diagnostics.
    /// </summary>
    public event Action<GpuRenderFrameDiagnostics>? GpuRenderFrameDiagnosticsCalculated;

    /// <summary>
    /// Occurs after all scene content (layers, sprites, and direct drawings) has been drawn to the
    /// backbuffer canvas for the current frame, but before the frame is finalised and presented to
    /// the display adapter.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Subscribe to this event to draw post-scene overlays or visual effects — such as color-grading
    /// filters, vignettes, bloom composites, or debug annotations — directly onto the fully-rendered
    /// canvas.  The canvas matrix is reset to identity and the clip covers the full surface at the
    /// point this event fires.  Save and restore canvas state around any operations that modify the
    /// matrix or clip region.
    /// </para>
    /// <para>
    /// <strong>This is the per-surface game-instance hook.</strong>  If you need the same capability
    /// from an engine-wide plugin, implement <see cref="IEnginePlugin.OnPostRenderCanvas"/> instead.
    /// </para>
    /// <para>
    /// Threading:
    /// <list type="bullet">
    /// <item><description>
    ///   <strong>CPU/bitmap surfaces</strong> — raised on the engine background thread.
    /// </description></item>
    /// <item><description>
    ///   <strong>Desktop GPU surfaces</strong> — raised on the Engine thread with a
    ///   recording canvas. Use the supplied canvas and CPU resources; no GRContext
    ///   is current and canvas.Surface is unavailable. Browser WebGL retains its
    ///   synchronous GL callback behavior.
    /// </description></item>
    /// </list>
    /// </para>
    /// <para>
    /// This event is not raised when a frame is skipped (scene not dirty) or when the surface has
    /// no configured views.
    /// </para>
    /// </remarks>
    public event Action<SKCanvas>? RenderBackbufferPostScene;

    /// <summary>
    /// Initializes a new instance of the <see cref="RenderSurfaceHost{TBackbuffer}"/> class with the specified render surface adapter.
    /// </summary>
    /// <param name="renderSurfaceAdapter">The platform-specific adapter that provides the underlying rendering surface.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="renderSurfaceAdapter"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the adapter has non-positive dimensions.</exception>
    public RenderSurfaceHost(RenderSurfaceAdapterBase renderSurfaceAdapter)
    {
        _renderSurfaceAdapter = renderSurfaceAdapter ?? throw new ArgumentNullException(nameof(renderSurfaceAdapter));
        _viewManager = new ViewManager(this);

        var w = RenderSurfaceAdapter.Width;
        var h = RenderSurfaceAdapter.Height;

        if (w <= 0 || h <= 0)
            throw new InvalidOperationException("RenderSurfaceAdapter has non-positive dimensions.");

        // Host layout changes presentation; only the initial valid layout establishes resolution.
        _resolutionEstablished = RenderSurfaceAdapter.InitialSizeAvailable;
        var scale = Engine.Instance.Configuration.RenderScale;
        _logicalWidth = _resolutionEstablished ? PresentationTransform.ScaleDimension(w, scale) : 1;
        _logicalHeight = _resolutionEstablished ? PresentationTransform.ScaleDimension(h, scale) : 1;
        _backbuffer = CreateBackbuffer(_logicalWidth, _logicalHeight);
        Telemetry = Diagnostics.RenderTelemetry.Register(_backbuffer is GpuBackbuffer);
        RenderSurfaceAdapter.SetBackbufferSize(_logicalWidth, _logicalHeight);
        Backbuffer.BeginFrame();

        RenderSurfaceAdapter.Resized += OnRenderSurfaceAdapterResized;
        Backbuffer.SizeChanged += OnBackbufferSizeChanged;
    }

    private static TBackbuffer CreateBackbuffer(int width, int height)
    {
        var logger = Engine.Logger;

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Creating {TypeName} backbuffer with dimensions {Width}x{Height}", typeof(TBackbuffer).FullName, width, height);

        // Use explicit type checking instead of reflection to avoid trimming issues in browser/WASM
        if (typeof(TBackbuffer) == typeof(Backbuffers.BitmapBackbuffer))
        {
            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Using explicit BitmapBackbuffer constructor for type {TypeName}", typeof(TBackbuffer).FullName);

            return (TBackbuffer)(object)new Backbuffers.BitmapBackbuffer(width, height);
        }

        if (typeof(TBackbuffer) == typeof(Backbuffers.GpuBackbuffer))
        {
            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Using explicit GpuBackbuffer constructor for type {TypeName}", typeof(TBackbuffer).FullName);

            return (TBackbuffer)(object)new Backbuffers.GpuBackbuffer(width, height);
        }

        // Fallback to Activator for any other backbuffer types
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Falling back to Activator.CreateInstance for type {TypeName}", typeof(TBackbuffer).FullName);

        return (TBackbuffer)Activator.CreateInstance(typeof(TBackbuffer), width, height)!;
    }

    /// <summary>
    /// Gets the backbuffer used for off-screen rendering before presentation to the adapter.
    /// </summary>
    /// <value>
    /// The <see cref="BackbufferBase"/> instance managing the render target canvas and dirty-rectangle tracking.
    /// </value>
    /// <remarks>
    /// The backbuffer holds the rendered frame content and tracks which regions have changed since the last
    /// presentation. All rendering operations are performed on the backbuffer's canvas before being
    /// copied to the UI adapter during presentation.
    /// </remarks>
    public override BackbufferBase Backbuffer => _backbuffer;

    /// <summary>
    /// Gets the scene currently bound to this render surface host.
    /// </summary>
    /// <value>
    /// The <see cref="Scene"/> instance being rendered, or <see cref="Scene.Empty"/> if no scene is bound.
    /// </value>
    /// <remarks>
    /// The scene contains all layers, sprites, and direct drawings that are rendered each frame.
    /// Use <see cref="Bind"/> to change the active scene.
    /// </remarks>
    public override Scene Scene => _scene;

    /// <summary>
    /// Gets the platform-specific adapter that provides the underlying rendering surface.
    /// </summary>
    /// <value>
    /// The <see cref="RenderSurfaceAdapterBase"/> instance representing the UI control or window
    /// where rendered content is displayed.
    /// </value>
    /// <remarks>
    /// The adapter handles platform-specific presentation details and provides size/resize notifications.
    /// The Backbuffer retains its logical dimensions across adapter resizes.
    /// </remarks>
    public override RenderSurfaceAdapterBase RenderSurfaceAdapter => _renderSurfaceAdapter;

    /// <summary>
    /// Gets the view manager that controls camera positions, viewports, and multi-view rendering.
    /// </summary>
    /// <value>
    /// The <see cref="ViewManager"/> instance managing all views associated with this render surface host.
    /// </value>
    /// <remarks>
    /// Use the view manager to create, configure, and remove views. Each view defines a viewport
    /// rectangle on the backbuffer, a camera position in the scene, and zoom/parallax settings.
    /// Views enable split-screen, picture-in-picture, and minimap rendering.
    /// </remarks>
    public override ViewManager ViewManager => _viewManager;

    /// <summary>
    /// Binds a scene to this render surface host, replacing any previously bound scene.
    /// </summary>
    /// <param name="newScene">The scene to bind. Must not be <see langword="null"/>.</param>
    /// <param name="limitCameraToWorldBoundPx">
    /// <see langword="true"/> to constrain all view cameras to the scene's world bounds;
    /// <see langword="false"/> to allow cameras to move freely beyond the scene boundaries.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="newScene"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="newScene"/> is already bound to a different render surface host.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Binding a scene unregisters event handlers from the previous scene (if any), registers handlers
    /// with the new scene, and triggers a full refresh on the next frame. The <see cref="BindToScene"/>
    /// event fires after the binding operation completes.
    /// </para>
    /// <para>
    /// If the specified scene is already bound, this method returns immediately without performing
    /// any operations.
    /// </para>
    /// </remarks>
    public void Bind(Scene newScene, bool limitCameraToWorldBoundPx = true)
    {
        ArgumentNullException.ThrowIfNull(newScene, "Cannot bind to null Scene.");

        if (ReferenceEquals(newScene, _scene))
            return;

        // Claim the new scene before releasing the old one. If another host owns it,
        // Bind fails without disturbing this host's current scene.
        newScene.BindRenderSurfaceHost(this);

        var oldScene = _scene;

        try
        {
            // Unregister from and release the old scene.
            if (!ReferenceEquals(oldScene, Scene.Empty))
            {
                oldScene.SceneDisposing -= OnSourceDisposing;
                oldScene.UnbindRenderSurfaceHost(this);
            }

            _scene = newScene;
            ViewManager.BindToScene(_scene, limitCameraToWorldBoundPx);

            _scene.SceneDisposing += OnSourceDisposing;
            _scene.FullRefreshNeeded = true;
        }
        catch
        {
            // Release the failed new binding and restore the previous scene.
            newScene.UnbindRenderSurfaceHost(this);
            _scene = oldScene;

            if (!ReferenceEquals(oldScene, Scene.Empty))
            {
                oldScene.BindRenderSurfaceHost(this);
                oldScene.SceneDisposing += OnSourceDisposing;
            }

            throw;
        }

        BindToScene?.Invoke(this, new RenderSurfaceHostBindEventArgs(oldScene, _scene));
    }

    /// <summary>
    /// Renders all visible scene layers for every configured view onto the backbuffer.
    /// Called as part of DoForegroundTasks().
    /// </summary>
    /// <param name="tick">The timestamp for the current simulation or rendering step.</param>
    internal override void RenderToBackbuffer(long tick)
    {
        Backbuffer.BeginFrame();
        RenderBackbufferBegin?.Invoke();

        // For GL-thread-rendered backbuffers (GpuBackbuffer), the RefreshQueue mechanism is
        // unreliable: AddWorldRect and ClearRefreshQueue both post to the engine thread, so
        // enqueued rects are not present when CollectDirtyScreenArea runs, and posted clears
        // can silently discard dirty rects that were added after the last GL frame.
        // Instead, always re-render the entire surface each GL paint callback.
        if (Backbuffer.IsGlThreadRendered)
            RenderToBackbufferGpuFull(tick);
        else
            RenderToBackbufferBitmap(tick);

        RenderBackbufferEnd?.Invoke();
    }

    private void OnSourceDisposing(Scene scene)
    {
        scene.SceneDisposing -= OnSourceDisposing;
        scene.UnbindRenderSurfaceHost(this);
        _scene = Scene.Empty;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            if (_scene != null)
            {
                _scene.SceneDisposing -= OnSourceDisposing;
                _scene.UnbindRenderSurfaceHost(this);
                _scene = Scene.Empty;
            }

            RenderSurfaceAdapter.Resized -= OnRenderSurfaceAdapterResized;
            Backbuffer.SizeChanged -= OnBackbufferSizeChanged;
            _recordingBackbuffer?.Dispose();
            // The adapter owns GPU teardown on its context thread; keep the reference
            // valid for an already acquired replay until that callback returns.
        }

        _disposed = true;

        base.Dispose(disposing);
    }
}
