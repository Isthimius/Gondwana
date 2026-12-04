using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Rendering;
using Gondwana.Rendering.Text;
using Gondwana.Scenes;
using Gondwana.Timers;

namespace Gondwana;

/// <summary>
/// Provides discoverable access to independent subsystem singletons.
/// This facade owns no registry state and performs no lifecycle operations.
/// </summary>
public sealed class EngineManagers
{
    internal EngineManagers() { }

    /// <summary>Gets global scene membership and cleanup.</summary>
    public SceneManager Scenes { get; } = SceneManager.Instance;

    /// <summary>Gets canonical cycles and active animation coordination.</summary>
    public AnimationManager Animations { get; } = AnimationManager.Instance;

    /// <summary>Gets registered asset archives; detached archives remain caller-owned.</summary>
    public AssetManager Assets { get; } = AssetManager.Instance;

    /// <summary>Gets timer registration, global pause and dispatch.</summary>
    public TimerManager Timers { get; } = TimerManager.Instance;

    /// <summary>Gets registered render surfaces. Hosts retain their own disposal lifecycle.</summary>
    public RenderSurfaceHostRegistry RenderSurfaces { get; } = RenderSurfaceHostRegistry.Instance;

    /// <summary>
    /// Gets the audio resource manager for loading and managing audio assets.
    /// </summary>
    public AudioResourceManager AudioResources { get; } = AudioResourceManager.Instance;

    /// <summary>
    /// Gets the direct drawing manager for immediate-mode rendering operations.
    /// </summary>
    public DirectDrawingManager DirectDrawings { get; } = DirectDrawingManager.Instance;

    /// <summary>
    /// Gets the font manager for loading and managing font resources.
    /// </summary>
    public FontManager Fonts { get; } = FontManager.Instance;

    /// <summary>
    /// Gets the sprite manager for managing sprite assets and rendering.
    /// </summary>
    public SpriteManager Sprites { get; } = SpriteManager.Instance;

    /// <summary>
    /// Gets the tilesheet registry for managing tilesheet resources.
    /// </summary>
    public TilesheetRegistry Tilesheets { get; } = TilesheetRegistry.Instance;

    /// <summary>
    /// Gets the SVG resource manager for loading and managing SVG assets.
    /// </summary>
    public SvgResourceManager SvgResources { get; } = SvgResourceManager.Instance;
}
