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

    internal ResourceDragData<SpriteTemplateDrag> CreateSpriteSourceDrag(string path)
    {
        var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, Path.GetFullPath(path)));
        return ResourceDragData.CreateSavedTemplateSource(address, (owner, resolver) =>
        {
            var members = resolver.GetMembers(address.Resource);

            if (members.Count == 0)
                throw new InvalidDataException("The dragged GSPR contains no saved templates.");

            var selected = members.Count == 1 ? members[0] : ChooseDragItem(owner, "Choose a sprite template", members);
            return selected is null ? null : address with { Member = selected };
        });
    }

    private void OpenSource(ResourceAddress address)
    {
        try
        {
            LaunchSource(address);
            _statusBar.Report($"Opened GSPR source in Studio: {address}");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or
                                      UnauthorizedAccessException or NotSupportedException or Win32Exception)
        {
            ShowError(ex);
        }
    }
}
