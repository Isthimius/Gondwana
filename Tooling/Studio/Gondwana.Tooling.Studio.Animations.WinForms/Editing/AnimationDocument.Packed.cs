using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;

namespace Gondwana.Tooling.Animations.Editing;

public sealed partial class AnimationDocument
{
    /// <summary>Physical packed origin, or null for a loose/unsaved document.</summary>
    public AssetLocation? PackedLocation { get; private set; }

    /// <summary>Opens all members of an exact typed GANI entry without extracting a loose file.</summary>
    /// <param name="archive">Borrowed archive with a physical source path; it is not retained or disposed by the document.</param>
    /// <param name="entryName">Entry name matched without case in the AnimationDefinition asset type.</param>
    /// <returns>A clean editing session with the first member selected and the packed origin recorded.</returns>
    /// <exception cref="FileNotFoundException">The typed entry does not exist.</exception>
    /// <exception cref="ArgumentException">The archive has no physical source path.</exception>
    /// <exception cref="InvalidDataException">The entry contains no definitions.</exception>
    public static AnimationDocument Open(AssetsFile archive, string entryName)
    {
        if (!archive.GetAllEntries().Any(entry => entry.AssetType == AssetTypes.AnimationDefinition &&
                                                  string.Equals(
                                                      entry.AssetName,
                                                      entryName,
                                                      StringComparison.OrdinalIgnoreCase)))
            throw new FileNotFoundException(
                $"AnimationDefinition entry '{entryName}' not found in '{archive.SourcePath}'.");

        var path = Path.GetFullPath(
            archive.SourcePath ?? throw new ArgumentException("Archive requires a physical source path."));

        var directory = Path.GetDirectoryName(path)!;
        var loaded = AnimationDefinitionSerializer.Instance.LoadDocument(archive, entryName);
        var definitions = loaded.Definitions.ToList();

        if (definitions.Count == 0 && loaded.StateMachines.Count == 0)
            throw new InvalidDataException("Document contains no definitions.");

        var document = new AnimationDocument(
            definitions.FirstOrDefault() ?? new AnimationDefinition(),
            null,
            directory,
            false)
        {
            _definitions = definitions,
            _animationSources = loaded.AnimationSources,
            _stateMachines = loaded.StateMachines,
            PackedLocation = new(AssetTypes.AnimationDefinition, path, entryName)
        };

        document.RememberReferenceOrigins();
        document.History.MarkSaved();
        return document;
    }

    /// <summary>Serializes all members without rebasing or changing document state. The host validates before persistence.</summary>
    /// <returns>A new UTF-8 JSON byte array for the complete definition document.</returns>
    public byte[] SerializePacked() => Encoding.UTF8.GetBytes(
        AnimationDefinitionSerializer.Instance.ToDocumentJson(new()
        {
            Definitions = _definitions,
            AnimationSources = _animationSources,
            StateMachines = _stateMachines
        }));

    /// <summary>Clears the dirty flag and raises <see cref="Changed"/> after the host persists the original packed entry.</summary>
    /// <remarks>Does not write the archive; call only after successful persistence.</remarks>
    /// <exception cref="InvalidOperationException">The document has no packed location.</exception>
    public void AcceptPackedSave()
    {
        if (PackedLocation is null)
            throw new InvalidOperationException("This document is not packed.");

        RememberReferenceOrigins();
        History.MarkSaved();
    }
}
