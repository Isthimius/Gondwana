using Gondwana.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Studio artwork for loose assets and typed entries in an asset archive.</summary>
internal static class AssetTypeIcons
{
    internal static string FileName(AssetTypes type) => type switch
    {
        AssetTypes.TilesheetDefinition => "icons8-small-icons.png",
        AssetTypes.AnimationDefinition => "icons8-video.png",
        AssetTypes.VideoDefinition or AssetTypes.Video => "icons8-movies-folder.png",
        AssetTypes.SceneDefinition => "icons8-nature.png",
        AssetTypes.SpriteDefinition => ToolingIconResources.SpriteFileName,
        AssetTypes.AudioDefinition or AssetTypes.Audio => "icons8-sound.png",
        AssetTypes.Image or AssetTypes.Svg => "icons8-insert-raster-image.png",
        _ => "icons8-deployment.png"
    };
}
