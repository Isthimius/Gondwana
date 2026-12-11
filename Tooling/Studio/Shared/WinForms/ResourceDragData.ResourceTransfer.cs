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
        string Member,
        long Length,
        DateTime Modified,
        TransferFrame? Frame);

    private static readonly object SavedTemplateSession = new();
    private ResourceTransfer? _importedResource;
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

        var source = address.Member is not null
            ? new ResourceDragData<SpriteTemplateDrag>(new SpriteTemplateDrag(address, SavedTemplateSession, 0))
            : new ResourceDragData<SpriteTemplateDrag>(
                address,
                (owner, resolver) => selectMember!(owner, resolver) is { } selected
                    ? new SpriteTemplateDrag(selected, SavedTemplateSession, 0)
                    : null,
                selectMember!);
        source._savedTemplateSource = true;
        source.WriteSavedTemplateTransfer(address);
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

        WriteResourceTransfer(address, frame is null ? null : new(frame.RegionName, frame.X, frame.Y));
    }

    private protected void WriteSavedTemplateTransfer(ResourceAddress address)
    {
        if (address.Location.AssetType == AssetTypes.SpriteDefinition)
            WriteResourceTransfer(address, null);
    }

    private void WriteResourceTransfer(ResourceAddress address, TransferFrame? frame)
    {
        if (string.IsNullOrWhiteSpace(address.Member) || _initialStamp is not { } stamp)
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

            if (transfer is null || transfer.Id == Guid.Empty || string.IsNullOrWhiteSpace(transfer.Member) ||
                transfer.Length < 0 || transfer.Modified.Kind != DateTimeKind.Utc ||
                transfer.Type is not (AssetTypes.TilesheetDefinition or AssetTypes.SpriteDefinition) ||
                transfer.Frame is { } frame &&
                (transfer.Type != AssetTypes.TilesheetDefinition || string.IsNullOrWhiteSpace(frame.Region) ||
                 frame.X < 0 || frame.Y < 0))
                return null;

            var location = new AssetLocation(transfer.Type, transfer.Path, transfer.Entry);
            var address = new ResourceAddress(location, transfer.Member);
            var stamp = (transfer.Length, transfer.Modified);
            ResourceDragData imported;

            if (transfer.Type == AssetTypes.SpriteDefinition)
            {
                var template = new SpriteTemplateDrag(address, SavedTemplateSession, 0);
                imported = new ResourceDragData<SpriteTemplateDrag>(template, stamp);
            }
            else if (transfer.Frame is { } selected)
            {
                var tilesheet = new TilesheetFrameDrag(address, selected.Region, selected.X, selected.Y);
                imported = new ResourceDragData<TilesheetFrameDrag>(tilesheet, stamp);
            }
            else
            {
                imported = new ResourceDragData<TilesheetFrameDrag>(address, stamp);
            }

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
