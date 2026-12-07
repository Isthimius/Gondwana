using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Newtonsoft.Json.Linq;

namespace Gondwana.Serialization;

/// <summary>Removes only known, optional root metadata from an owned comparison token.</summary>
/// <remarks>Required image/audio locations and logical dependency identities remain in the projection.</remarks>
internal static class DefinitionRuntimeProjection
{
    internal static (string? Directory, string? Archive) Context(object definition)
    {
        var (stamp, file, archive) = definition switch
        {
            TilesheetDefinition sheet => (sheet.LoadStamp, sheet.Source.GtsFilePath, sheet.Source.AssetsFilePath),
            AudioDefinition audio => (audio.LoadStamp, audio.Source.GsndFilePath, audio.Source.AssetsFilePath),
            _ => ((DefinitionLoadStamp?)null, (string?)null, (string?)null)
        };

        string? origin = file ?? archive;
        string? directory = stamp?.ReferenceBaseDirectory ??
                            (string.IsNullOrWhiteSpace(origin) || !Path.IsPathFullyQualified(origin)
                                ? null
                                : Path.GetDirectoryName(origin));

        return (directory, stamp?.AssetsFilePath ?? archive);
    }

    internal static JToken Create(object definition) =>
        Create(JToken.FromObject(definition), definition.GetType(), Context(definition));

    internal static JToken Create(
        JToken token,
        Type definitionType,
        (string? Directory, string? Archive) context)
    {
        if (token is not JObject root)
            return token;

        if (definitionType == typeof(AnimationDefinition) ||
            definitionType == typeof(SceneDefinition) ||
            definitionType == typeof(SpriteDefinition))
        {
            root.Remove("TilesheetSources");

            if (definitionType != typeof(AnimationDefinition))
                root.Remove("AnimationSources");

            if (definitionType == typeof(SceneDefinition))
                root.Remove("SpriteSources");

            root.Remove("Source");
        }
        else if (definitionType == typeof(TilesheetDefinition))
        {
            if (root["Image"] is JObject image)
            {
                ResolvePath(image, "FilePath", context.Directory);
                ResolvePath(image, "AssetsFilePath", context.Directory);

                if (string.IsNullOrWhiteSpace((string?)image["AssetsFilePath"]) &&
                    string.IsNullOrWhiteSpace((string?)image["FilePath"]) &&
                    !string.IsNullOrWhiteSpace((string?)image["AssetEntryName"]) &&
                    !string.IsNullOrWhiteSpace(context.Archive))
                    image["AssetsFilePath"] = Path.GetFullPath(context.Archive);
            }

            root.Remove("Source");
        }
        else if (definitionType == typeof(AudioDefinition))
        {
            foreach (var resource in (root["Resources"] as JArray ?? []).OfType<JObject>())
            {
                ResolvePath(resource, "FilePath", context.Directory);
                ResolvePath(resource, "AssetsFilePath", context.Directory);
            }

            root.Remove("Source");
        }

        return token;
    }

    private static void ResolvePath(JObject reference, string property, string? directory)
    {
        if (reference[property]?.Type != JTokenType.String ||
            string.IsNullOrWhiteSpace((string?)reference[property]))
            return;

        string path = (string)reference[property]!;

        if (Path.IsPathFullyQualified(path))
            reference[property] = Path.GetFullPath(path);
        else if (directory is not null)
            reference[property] = Path.GetFullPath(path, directory);
    }
}
