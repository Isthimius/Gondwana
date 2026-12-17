using System.Runtime.InteropServices;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

public abstract partial class ResourceDragData
{
    internal const string ResourceTransferFormat = "Gondwana.Authoring.Resource.v1";

    private sealed record TransferFrame(string Region, int X, int Y);

    private sealed record ResourceTransfer(
        Guid Id,
        AssetTypes Type,
        string Path,
        string? Entry,
        string? Member,
        long Length,
        DateTime Modified,
        TransferFrame? Frame);

    private static readonly object SavedTemplateSession = new();
    private ResourceTransfer? _importedResource;
    private ResourceTransfer? _outgoingFile;
    private bool _savedTemplateSource;

    /// <summary>Whether a template drag resolves saved content instead of carrying a live editor session.</summary>
    internal bool IsSavedTemplateSource => _savedTemplateSource || _importedResource?.Type == AssetTypes.SpriteDefinition;

    /// <summary>Creates a saved GSPR drag, deferring an unspecified logical member until release.</summary>
    internal static ResourceDragData<SpriteTemplateDrag> CreateSavedTemplateSource(
        ResourceAddress address,
        Func<IWin32Window, AuthoringResourceResolver, ResourceAddress?>? selectMember = null)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.Location.AssetType != AssetTypes.SpriteDefinition ||
            address.Member is not null && string.IsNullOrWhiteSpace(address.Member) ||
            address.Member is null && selectMember is null)
            throw new ArgumentException("A saved template drag requires a GSPR member or a member picker.", nameof(address));

        if (address.Member is null)
            return (ResourceDragData<SpriteTemplateDrag>)CreateSavedFileDrag(address, selectMember!);

        var source = new ResourceDragData<SpriteTemplateDrag>(new SpriteTemplateDrag(address, SavedTemplateSession, 0));
        source._savedTemplateSource = true;
        source.WriteSavedTemplateTransfer(address);
        return source;
    }

    // Working-directory rows identify a file. A native OLE wrapper must preserve that identity
    // and the original file stamp until the destination selects its members on release.
    internal static ResourceDragData CreateSavedFileDrag(ResourceAddress address,
        Func<IWin32Window, AuthoringResourceResolver, ResourceAddress?> selectMember) =>
        CreateSavedFileDrag(address, selectMember, null);

    private static ResourceDragData CreateSavedFileDrag(ResourceAddress address,
        Func<IWin32Window, AuthoringResourceResolver, ResourceAddress?> selectMember,
        (long Length, DateTime Modified)? stamp)
    {
        if (address.Member is not null)
            throw new ArgumentException("Expected a whole definition file.", nameof(address));

        ResourceDragData source = address.Location.AssetType switch
        {
            AssetTypes.AnimationDefinition =>
                new ResourceDragData<AnimationDrag>(address, stamp, selectMember, member => new(member)),
            AssetTypes.SpriteDefinition => new ResourceDragData<SpriteTemplateDrag>(address, stamp, selectMember,
                member => new(member, SavedTemplateSession, 0))
            { _savedTemplateSource = true },
            AssetTypes.TilesheetDefinition => new ResourceDragData<TilesheetFrameDrag>(address, stamp, selectMember,
                (owner, resolver) => ResourceDragItemPicker.ChooseFrame(owner, selectMember(owner, resolver), resolver,
                    ResourceDragItemPicker.Choose, ResourceDragItemPicker.ChooseCoordinates)),
            _ => throw new ArgumentException("Expected a GANI, GSPR or GTS file.", nameof(address))
        };

        if (stamp is null)
            source.WriteResourceTransfer(address, null, wholeFile: true);

        return source;
    }

    /// <summary>Creates a saved tilesheet source drag without inventing a frame assignment.</summary>
    internal static ResourceDragData<TilesheetFrameDrag> CreateTilesheetSource(ResourceAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.Location.AssetType != AssetTypes.TilesheetDefinition || string.IsNullOrWhiteSpace(address.Member))
            throw new ArgumentException("A tilesheet source drag requires an exact saved GTS member.", nameof(address));

        var data = new ResourceDragData<TilesheetFrameDrag>(address, initialStamp: null);
        data.WriteTilesheetTransfer(address, null);
        return data;
    }

    private protected void WriteTilesheetTransfer(ResourceAddress address, TilesheetFrameDrag? frame)
    {
        if (address.Location.AssetType != AssetTypes.TilesheetDefinition ||
            frame is not null && (string.IsNullOrWhiteSpace(frame.RegionName) || frame.X < 0 || frame.Y < 0))
            return;

        WriteResourceTransfer(address, frame is null ? null : new(frame.RegionName, frame.X, frame.Y), wholeFile: address.Member is null && frame is null);
    }

    private protected void WriteSavedTemplateTransfer(ResourceAddress address)
    {
        if (address.Location.AssetType == AssetTypes.SpriteDefinition)
            WriteResourceTransfer(address, null);
    }

    private void WriteResourceTransfer(ResourceAddress address, TransferFrame? frame, bool wholeFile = false)
    {
        if (_initialStamp is not { } stamp || !wholeFile && string.IsNullOrWhiteSpace(address.Member))
            return;

        var transfer = new ResourceTransfer(
            Guid.NewGuid(),
            address.Location.AssetType,
            address.Location.Path,
            address.Location.AssetEntryName,
            address.Member,
            stamp.Length,
            stamp.Modified,
            frame);

        if (address.Member is null)
            _outgoingFile = transfer;

        SetData(ResourceTransferFormat, autoConvert: false, JsonSerializer.Serialize(transfer));
    }

    private static ResourceDragData? ReadResourceTransfer(IDataObject data)
    {
        try
        {
            // Import only a bounded string through the typed OLE API. Session objects never cross this boundary.
            if (data is not ITypedDataObject typed ||
                !typed.TryGetData<string>(ResourceTransferFormat, autoConvert: false, out var json) ||
                json.Length > MaximumTransferLength)
                return null;

            var transfer = JsonSerializer.Deserialize<ResourceTransfer>(json);

            if (transfer is null || transfer.Id == Guid.Empty || transfer.Length < 0 ||
                transfer.Modified.Kind != DateTimeKind.Utc ||
                transfer.Member is { } member && string.IsNullOrWhiteSpace(member))
                return null;

            var location = new AssetLocation(transfer.Type, transfer.Path, transfer.Entry);
            var address = new ResourceAddress(location, transfer.Member);
            var stamp = (transfer.Length, transfer.Modified);
            ResourceDragData? imported = (transfer.Type, transfer.Member, transfer.Frame) switch
            {
                (AssetTypes.AnimationDefinition or AssetTypes.SpriteDefinition or AssetTypes.TilesheetDefinition, null, null) =>
                    CreateSavedFileDrag(address, (owner, resolver) =>
                        ResourceDragItemPicker.ChooseMember(owner, address, resolver, ResourceDragItemPicker.Choose), stamp),
                (AssetTypes.SpriteDefinition, not null, null) =>
                    new ResourceDragData<SpriteTemplateDrag>(new SpriteTemplateDrag(address, SavedTemplateSession, 0), stamp),
                (AssetTypes.TilesheetDefinition, not null, null) => new ResourceDragData<TilesheetFrameDrag>(address, stamp),
                (AssetTypes.TilesheetDefinition, not null, { X: >= 0, Y: >= 0 } frame) when !string.IsNullOrWhiteSpace(frame.Region) =>
                    new ResourceDragData<TilesheetFrameDrag>(new TilesheetFrameDrag(address, frame.Region, frame.X, frame.Y), stamp),
                _ => null
            };

            if (imported is not null)
                imported._importedResource = transfer;

            return imported;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException or COMException or
                                   InvalidOperationException)
        {
            return null;
        }
    }
}
