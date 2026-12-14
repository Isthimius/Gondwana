using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Assets;

/// <summary>An exact GANI machine member selected for a sprite template or scene placement.</summary>
public sealed record StateMachineSource(string Key, AuthoringResource Resource)
{
    public static StateMachineSource From(SpriteAnimationSourceDefinition source, string directory) =>
        new(source.AnimationKey, AuthoringResourceResolver.DefinitionSource(AssetTypes.AnimationDefinition,
            source.GaniPath, source.AssetsFilePath, source.AssetEntryName, directory));

    public static StateMachineSource From(SceneAnimationSourceDefinition source, string directory) =>
        new(source.AnimationKey, AuthoringResourceResolver.DefinitionSource(AssetTypes.AnimationDefinition,
            source.GaniPath, source.AssetsFilePath, source.AssetEntryName, directory));

    public SpriteAnimationSourceDefinition ForTemplate(string directory)
    {
        var path = Path.GetRelativePath(directory, Resource.Path);
        var source = Resource.EntryName is { } entry ? SpriteAnimationSourceDefinition.Packed(Key, path, entry) :
            SpriteAnimationSourceDefinition.Loose(Key, path);
        source.IsStateMachine = true;
        return source;
    }

    public SceneAnimationSourceDefinition ForScene(string directory)
    {
        var path = Path.GetRelativePath(directory, Resource.Path);
        var source = Resource.EntryName is { } entry ? SceneAnimationSourceDefinition.Packed(Key, path, entry) :
            SceneAnimationSourceDefinition.Loose(Key, path);
        source.IsStateMachine = true;
        return source;
    }

    public override string ToString() => $"{Key} — {Resource.Path}{(Resource.EntryName is null ? "" : " / " + Resource.EntryName)}";
}
