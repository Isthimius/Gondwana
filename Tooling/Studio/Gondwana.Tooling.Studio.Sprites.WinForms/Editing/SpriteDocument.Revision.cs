using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Sprites.Editing;

public sealed partial class SpriteDocument
{
    /// <summary>Tracks in-memory edits, member switches and save-location changes for active gestures.</summary>
    public long Revision { get; private set; }

    /// <summary>The exact saved identity of this authoring session, if available.</summary>
    public AssetLocation? Location => PackedLocation ??
                                      (FilePath is { } path
                                          ? new AssetLocation(AssetTypes.SpriteDefinition, path)
                                          : null);

    private void NotifyChanged()
    {
        Revision++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

}
