using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed partial class MainForm
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<ResourceAddress> LaunchSource { get; set; } = StudioSourceLauncher.Launch;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string, IReadOnlyList<string>, string?> ChooseDragItem { get; set; } = ResourceDragItemPicker.Choose;

    internal ResourceDragData? CreateSourceFileDrag(string path)
    {
        var type = AssetImportPlan.InferType(path);

        if (type is not (AssetTypes.SpriteDefinition or AssetTypes.AnimationDefinition or AssetTypes.TilesheetDefinition))
            return null;

        var address = new ResourceAddress(new AssetLocation(type, Path.GetFullPath(path)));
        return ResourceDragData.CreateSavedFileDrag(address, (owner, resolver) =>
            ResourceDragItemPicker.ChooseMember(owner, address, resolver, ChooseDragItem));
    }

    private void OpenSource(ResourceAddress address) =>
        StudioSourceLauncher.Open(address, _statusBar.Report, ShowError, LaunchSource);
}
