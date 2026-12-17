using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Editing;

/// <summary>The live, file-backed member collection used by the five definition editors.</summary>
public interface IDefinitionDocument<T> : IDisposable where T : class
{
    EditHistory History { get; }
    AssetLocation? PackedLocation { get; }
    void AcceptPackedSave();
    string? FilePath { get; }
    string BaseDirectory { get; }
    DocumentSourceVersion? SourceVersion { get; }
    bool IsDirty { get; }
    T Definition { get; }
    IReadOnlyList<T> Definitions { get; }
    void SelectDefinition(T member);
    byte[] SerializePacked();
    event EventHandler? Changed;

    /// <summary>Identifies changes that may affect source discovery across all members of this open document.</summary>
    /// <remarks>By default every history notification invalidates discovery. Member selection alone leaves it current.</remarks>
    string SourceReferenceSignature() => History.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
