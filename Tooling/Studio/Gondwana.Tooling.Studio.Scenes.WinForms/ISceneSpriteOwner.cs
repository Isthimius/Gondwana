using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Read-only access to a host's live GSPR templates for drag validation and previews.</summary>
public interface ISceneSpriteOwner
{
    /// <summary>The current saved loose or packed identity, or null before the first save.</summary>
    AssetLocation? Location { get; }

    /// <summary>Opaque identity of the current live editing session.</summary>
    object Session { get; }

    /// <summary>Changes when the live content, member selection or save location changes.</summary>
    long Revision { get; }

    /// <summary>The live members, including unsaved edits.</summary>
    IReadOnlyList<SpriteDefinition> Definitions { get; }

    /// <summary>Whether the host currently permits edits to the live owner.</summary>
    bool CanPlace { get; }

}
