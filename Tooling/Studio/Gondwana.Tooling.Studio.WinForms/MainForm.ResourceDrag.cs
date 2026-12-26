using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    internal static ResourceAddress? DirectoryDragAddress(TreeNode node)
    {
        if (node.Tag is PackedAssetNodeIdentity packed)
            return new(new AssetLocation(packed.AssetType, packed.ArchivePath, packed.EntryName));

        if (node.Tag is not string path)
            return null;

        // Physical-file inspection is not limited to definition types that have
        // specialized editor drop handlers. Use the shared asset type map.
        return new(new AssetLocation(AssetImportPlan.InferType(path), path));
    }

    private void StartResourceDrag(Control source, ResourceAddress address)
    {
        if (_cliMutation)
            return;

        source.DoDragDrop(CreateAddressDrag(address), DragDropEffects.Copy);
    }

    internal DataObject CreateAddressDrag(ResourceAddress address)
    {
        DataObject data = CreateResourceDrag(address) is { } resource
            ? resource
            : new ConsoleResourceDrag(address);

        // Preserve the specialized editor payload. OLE FileDrop also lets a separate
        // GAF process receive a whole loose file, never a member's containing file.
        var location = address.Location;

        if (address.Member is null && address.FieldPath is null && address.Region is null &&
            location.AssetEntryName is null && !AssetArchiveFormat.IsArchive(location.Path) && File.Exists(location.Path))
        {
            data.SetData(DataFormats.FileDrop, autoConvert: false, new[] { location.Path });
        }

        return data;
    }

    internal ResourceDragData? CreateResourceDrag(ResourceAddress address) => address.Location.AssetType switch
    {
        AssetTypes.TilesheetDefinition => new ResourceDragData<TilesheetFrameDrag>(
            address,
            (owner, resolver) =>
                ResourceDragItemPicker.ChooseFrame(owner, PickMember(owner, address, resolver), resolver, ChooseDragItem, ChooseDragCoordinates),
            (owner, resolver) =>
                PickMember(owner, address, resolver)),
        AssetTypes.AnimationDefinition when address.Member is not null => new ResourceDragData<AnimationDrag>(
            new(address)),
        AssetTypes.AnimationDefinition => ResourceDragData.CreateSavedFileDrag(address,
            (owner, resolver) => PickMember(owner, address, resolver)),
        AssetTypes.SpriteDefinition => ResourceDragData.CreateSavedTemplateSource(
            address,
            (owner, resolver) => PickMember(owner, address, resolver)),
        AssetTypes.SceneDefinition => new ResourceDragData<SceneLayerDrag>(
            address,
            (owner, resolver) =>
                PickLayer(owner, address, resolver)),
        _ => null
    };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string, IReadOnlyList<string>, string?> ChooseDragItem { get; set; } = ResourceDragItemPicker.Choose;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, long, long, Point?> ChooseDragCoordinates { get; set; } = ResourceDragItemPicker.ChooseCoordinates;

    private ResourceAddress? PickMember(IWin32Window owner, ResourceAddress address, AuthoringResourceResolver resolver) =>
        ResourceDragItemPicker.ChooseMember(owner, address, resolver, ChooseDragItem);

    private SceneLayerDrag? PickLayer(IWin32Window owner, ResourceAddress address, AuthoringResourceResolver resolver)
    {
        if (PickMember(owner, address, resolver) is not { } selected)
            return null;

        var scene = resolver.LoadScene(selected.Resource, selected.Member);
        var layers = scene.Layers.Select(layer => layer.ID).ToArray();

        if (layers.Length == 0)
            throw new InvalidDataException("The scene has no layers to assign.");

        return ChooseDragItem(owner, "Choose a scene layer to assign", layers) is { } layer
            ? new(selected, layer)
            : null;
    }
}
