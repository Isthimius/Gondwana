using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Sprites.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Owns the prepared image and renderer; source images are borrowed from the session cache.</summary>
internal sealed class AssetPreviewContent : IDisposable
{
    internal string Metadata { get; set; } = "";
    internal Bitmap? Image { get; set; }
    internal AudioPreviewSource? Audio { get; set; }
    internal VideoPreviewSource? Video { get; set; }
    internal AnimationDefinition? Animation { get; set; }
    internal Dictionary<AnimationFrameDefinition, FramePreview?> Frames { get; } = [];
    internal SceneDefinition? Scene { get; set; }
    internal ScenePreviewRenderer? SceneRenderer { get; set; }
    internal RectangleF SceneBounds { get; set; }
    internal SpriteInstanceDefinition? Sprite { get; set; }
    internal SpriteTilesheetSource? SpriteSource { get; set; }
    internal SpriteFrameDefinition? SpriteFrame { get; set; }
    internal SceneLayerDefinition? SpriteLayer { get; set; }

    public void Dispose()
    {
        Image?.Dispose();
        SceneRenderer?.Dispose();
    }
}
