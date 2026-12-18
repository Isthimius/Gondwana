using System.Text;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Assets;

/// <summary>Typed access to native documents; serialization and relocation remain owned by Core.</summary>
internal sealed class PackDefinitionDocument
{
    private object _document;
    private PackDefinitionDocument(object document) => _document = document;

    /// <summary>GANI-only dependencies shared by all logical animation members.</summary>
    internal List<AnimationCycleSourceDefinition>? SharedAnimationSources =>
        (_document as AnimationDefinitionDocument)?.AnimationSources;

    /// <summary>Recognizes the native document types supported by the shared format handlers.</summary>
    /// <param name="type">Typed physical resource classification.</param>
    /// <returns>Whether the resource contains a native definition document.</returns>
    internal static bool IsNative(AssetTypes type) => type is AssetTypes.TilesheetDefinition
        or AssetTypes.AnimationDefinition or AssetTypes.SceneDefinition or AssetTypes.SpriteDefinition
        or AssetTypes.AudioDefinition or AssetTypes.VideoDefinition;

    /// <summary>Reads a native document or returns null for a binary asset.</summary>
    /// <param name="type">The planned asset type.</param>
    /// <param name="bytes">The original document bytes.</param>
    /// <param name="identity">The physical file or entry name for legacy singleton identity inference.</param>
    /// <returns>A complete typed document, or null for binary content.</returns>
    internal static PackDefinitionDocument? Read(AssetTypes type, byte[] bytes, string identity)
    {
        if (!IsNative(type))
            return null;

        using var reader = new StreamReader(
            new MemoryStream(bytes),
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);

        var json = reader.ReadToEnd();

        object document = type switch
        {
            AssetTypes.TilesheetDefinition => TilesheetDefinitionSerializer.Instance.FromDocumentJson(json, identity),
            AssetTypes.AnimationDefinition => AnimationDefinitionSerializer.Instance.FromDocumentJson(json, identity),
            AssetTypes.SceneDefinition => SceneDefinitionSerializer.Instance.FromDocumentJson(json, identity),
            AssetTypes.SpriteDefinition => SpriteDefinitionSerializer.Instance.FromDocumentJson(json),
            AssetTypes.VideoDefinition => VideoDefinitionSerializer.Instance.FromDocumentJson(json),
            AssetTypes.AudioDefinition => AudioDefinitionSerializer.Instance.FromDocumentJson(json, identity),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        return new(document);
    }

    /// <summary>Enumerates every logical member without conflating its identity with the entry name.</summary>
    /// <returns>Logical identity and typed member pairs.</returns>
    internal IEnumerable<(string Identity, object Member)> Members() => _document switch
    {
        TilesheetDefinitionDocument document => document.Definitions.Select(member => (member.Name, (object)member)),
        AnimationDefinitionDocument document => document.Definitions.Select(member => (member.Key, (object)member))
            .Concat(document.StateMachines.Select(machine => (machine.Key, (object)machine))),
        SceneDefinitionDocument document => document.Definitions.Select(member => (member.ID, (object)member)),
        SpriteDefinitionDocument document => document.Definitions.Select(member => (member.Key, (object)member)),
        AudioDefinitionDocument document => document.Definitions.Select(member => (member.Key, (object)member)),
        VideoDefinitionDocument document => document.Definitions.Select(member => (member.Key, (object)member)),
        _ => throw new InvalidOperationException("Unknown native document.")
    };

    internal bool ContainsMember(string key, StringComparer comparer, bool stateMachine) =>
        Members().Any(member => (member.Member is AnimationStateMachineDefinition) == stateMachine &&
                                comparer.Equals(member.Identity, key));

    internal IEnumerable<string> ExternalMachineCycles()
    {
        if (_document is not AnimationDefinitionDocument document)
            return [];

        return document.StateMachines.SelectMany(machine => machine.ReferencedCycleKeys())
            .Except(document.Definitions.Select(cycle => cycle.Key), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Enumerates only this document's explicit physical dependencies, without opening or resolving them.</summary>
    /// <remarks>Strict by default. Monitoring may record invalid references and continue discovering later valid sources.</remarks>
    internal IEnumerable<AssetLocation> References(AssetLocation owner, Action<Exception>? invalid = null)
    {
        AssetLocation Physical(
            AssetTypes type,
            string? file,
            string? archive,
            string? entry)
        {
            if (string.IsNullOrWhiteSpace(file) && string.IsNullOrWhiteSpace(archive) &&
                !string.IsNullOrWhiteSpace(entry))
                archive = owner.Path;

            bool loose = !string.IsNullOrWhiteSpace(file);
            bool packed = !string.IsNullOrWhiteSpace(archive) && !string.IsNullOrWhiteSpace(entry);

            if (loose == packed || loose && (!string.IsNullOrWhiteSpace(archive) || !string.IsNullOrWhiteSpace(entry)))
                throw new InvalidDataException("Missing or conflicting physical dependency source.");

            return new(
                type,
                Path.GetFullPath(loose ? file! : archive!, Path.GetDirectoryName(owner.Path)!),
                packed ? entry : null);
        }

        IEnumerable<AssetLocation> Resolve(
            AssetTypes type,
            string? file,
            string? archive,
            string? entry)
        {
            AssetLocation? location = null;

            try
            {
                location = Physical(
                    type,
                    file,
                    archive,
                    entry);
            }
            catch (Exception ex) when (invalid is not null &&
                                       ex is InvalidDataException or ArgumentException or IOException)
            {
                invalid(ex);
            }

            if (location is not null)
                yield return location;
        }

        if (_document is AnimationDefinitionDocument animationDocument)
            foreach (var source in animationDocument.AnimationSources)
                foreach (var reference in Resolve(
                             AssetTypes.AnimationDefinition,
                             source.GaniPath,
                             source.AssetsFilePath,
                             source.AssetEntryName))
                    yield return reference;

        foreach (var (_, member) in Members())
        {
            switch (member)
            {
                case TilesheetDefinition sheet:
                    foreach (var reference in Resolve(
                                 AssetTypes.Image,
                                 sheet.Image?.FilePath,
                                 sheet.Image?.AssetsFilePath,
                                 sheet.Image?.AssetEntryName))
                        yield return reference;

                    break;
                case AnimationDefinition animation:
                    foreach (var source in animation.TilesheetSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.TilesheetDefinition,
                                     source.GtsPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    break;
                case SceneDefinition scene:
                    foreach (var source in scene.TilesheetSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.TilesheetDefinition,
                                     source.GtsPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    foreach (var source in scene.AnimationSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.AnimationDefinition,
                                     source.GaniPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    foreach (var source in scene.SpriteSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.SpriteDefinition,
                                     source.GsprPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    break;
                case SpriteDefinition sprites:
                    foreach (var source in sprites.TilesheetSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.TilesheetDefinition,
                                     source.GtsPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    foreach (var source in sprites.AnimationSources)
                        foreach (var reference in Resolve(
                                     AssetTypes.AnimationDefinition,
                                     source.GaniPath,
                                     source.AssetsFilePath,
                                     source.AssetEntryName))
                            yield return reference;

                    break;
                case VideoDefinition video:
                    foreach (var clip in video.Resources.Where(item => item.SourceKind != VideoResourceSourceKind.Uri))
                    {
                        bool packed = clip.SourceKind == VideoResourceSourceKind.PackedAsset;

                        foreach (var reference in Resolve(
                                     AssetTypes.Video,
                                     packed ? null : clip.FilePath,
                                     packed ? clip.AssetsFilePath : null,
                                     packed ? clip.AssetEntryName : null))
                            yield return reference;
                    }

                    break;
                case AudioDefinition audio:
                    foreach (var resource in audio.Resources.Where(r => r.SourceKind != AudioResourceSourceKind.Uri))
                        foreach (var reference in Resolve(
                                     AssetTypes.Audio,
                                     resource.FilePath,
                                     resource.AssetsFilePath,
                                     resource.AssetEntryName))
                            yield return reference;

                    break;
            }
        }
    }

    /// <summary>Runs Core document and member validation before any archive write.</summary>
    /// <param name="label">Physical document diagnostic context.</param>
    internal void Validate(string label)
    {
        var errors = _document switch
        {
            TilesheetDefinitionDocument document => TilesheetDefinitionSerializer.Instance.ValidateDocument(document),
            AnimationDefinitionDocument document => AnimationDefinitionSerializer.Instance.ValidateDocument(document),
            SceneDefinitionDocument document => SceneDefinitionSerializer.Instance.ValidateDocument(document),
            SpriteDefinitionDocument document => SpriteDefinitionSerializer.Instance.ValidateDocument(document),
            AudioDefinitionDocument document => AudioDefinitionSerializer.Instance.ValidateDocument(document),
            VideoDefinitionDocument document => VideoDefinitionSerializer.Instance.ValidateDocument(document),
            _ => throw new InvalidOperationException("Unknown native document.")
        };

        if (errors.Count != 0)
            throw new InvalidDataException($"{label}: {string.Join("; ", errors)}");
    }

    /// <summary>Uses Phase 1 to transform complete documents and emits canonical bytes once.</summary>
    /// <param name="source">The actual input location.</param>
    /// <param name="destination">The final archive location, never a staging filename.</param>
    /// <param name="mappings">Resolved dependency mappings.</param>
    /// <param name="requireAllMappings">Whether mappings unused by this document are rejected.</param>
    /// <returns>The canonical document bytes.</returns>
    internal byte[] Relocate(
        AssetLocation source,
        AssetLocation destination,
        IEnumerable<ReferenceRelocation> mappings,
        bool requireAllMappings = true)
    {
        _document = _document switch
        {
            TilesheetDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            AnimationDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            SceneDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            SpriteDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            AudioDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            VideoDefinitionDocument document => DefinitionReferenceRelocator.Relocate(
                document,
                source,
                destination,
                mappings,
                requireAllMappings),
            _ => throw new InvalidOperationException("Unknown native document.")
        };

        Validate(destination.ToString());

        var json = _document switch
        {
            TilesheetDefinitionDocument document => TilesheetDefinitionSerializer.Instance.ToDocumentJson(document),
            AnimationDefinitionDocument document => AnimationDefinitionSerializer.Instance.ToDocumentJson(document),
            SceneDefinitionDocument document => SceneDefinitionSerializer.Instance.ToDocumentJson(document),
            SpriteDefinitionDocument document => SpriteDefinitionSerializer.Instance.ToDocumentJson(document),
            AudioDefinitionDocument document => AudioDefinitionSerializer.Instance.ToDocumentJson(document),
            VideoDefinitionDocument document => VideoDefinitionSerializer.Instance.ToDocumentJson(document),
            _ => throw new InvalidOperationException("Unknown native document.")
        };

        return Encoding.UTF8.GetBytes(json);
    }
}
