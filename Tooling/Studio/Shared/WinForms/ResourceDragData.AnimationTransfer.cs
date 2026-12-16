using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

public abstract partial class ResourceDragData
{
    internal const string AnimationTransferFormat = "Gondwana.Authoring.Animation.v1";
    private const int MaximumTransferLength = 64 * 1024;

    private sealed record AnimationTransfer(
        Guid Id,
        string Path,
        string? Entry,
        string Member,
        long Length,
        DateTime Modified);

    private sealed record ImportedResource(ResourceDragData? Data);

    private AnimationTransfer? _importedAnimation;

    // Avoid repeated OLE reads during DragOver. Windows can supply a new wrapper for Drop.
    private static readonly ConditionalWeakTable<IDataObject, ImportedResource> ImportedResources = new();

    internal static ResourceDragData? Read(IDataObject? data) => data switch
    {
        ResourceDragData resource => resource,
        null => null,
        _ => ImportedResources.GetValue(data, ReadImportedResource).Data
    };

    /// <summary>Whether the payload describes saved content imported from a versioned drag transfer.</summary>
    internal bool IsImported => _importedAnimation is not null || _importedResource is not null;

    internal bool Matches(ResourceDragData? other) => ReferenceEquals(this, other) ||
        _importedAnimation is { } animation && animation == other?._importedAnimation ||
        (_importedResource ?? _outgoingFile) is { } resource && resource == (other?._importedResource ?? other?._outgoingFile);

    private static ImportedResource ReadImportedResource(IDataObject data) =>
        new(ReadAnimationTransfer(data) ?? ReadResourceTransfer(data));

    private protected void WriteAnimationTransfer(AnimationDrag animation)
    {
        if (animation.Address.Location.AssetType != AssetTypes.AnimationDefinition ||
            string.IsNullOrWhiteSpace(animation.Address.Member) || _initialStamp is not { } stamp)
            return;

        var transfer = new AnimationTransfer(
            Guid.NewGuid(),
            animation.Address.Location.Path,
            animation.Address.Location.AssetEntryName,
            animation.Address.Member,
            stamp.Length,
            stamp.Modified);

        SetData(AnimationTransferFormat, autoConvert: false, JsonSerializer.Serialize(transfer));
    }

    private static ResourceDragData? ReadAnimationTransfer(IDataObject data)
    {
        try
        {
            // Request only a string through the typed OLE API; never deserialize an arbitrary CLR object.
            if (data is not ITypedDataObject typed ||
                !typed.TryGetData<string>(AnimationTransferFormat, autoConvert: false, out var json) ||
                json.Length > MaximumTransferLength)
                return null;

            var transfer = JsonSerializer.Deserialize<AnimationTransfer>(json);

            if (transfer is null || transfer.Id == Guid.Empty ||
                string.IsNullOrWhiteSpace(transfer.Member) || transfer.Length < 0 ||
                transfer.Modified.Kind != DateTimeKind.Utc)
                return null;

            var location = new AssetLocation(AssetTypes.AnimationDefinition, transfer.Path, transfer.Entry);
            var animation = new AnimationDrag(new ResourceAddress(location, transfer.Member));
            var imported = new ResourceDragData<AnimationDrag>(animation, (transfer.Length, transfer.Modified));
            imported._importedAnimation = transfer;
            return imported;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException or COMException or
                                   InvalidOperationException)
        {
            return null;
        }
    }
}
