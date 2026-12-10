using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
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

    internal DataObject CreateAddressDrag(ResourceAddress address) => CreateResourceDrag(address) is { } resource
        ? resource
        : new ConsoleResourceDrag(address);

    internal ResourceDragData? CreateResourceDrag(ResourceAddress address) => address.Location.AssetType switch
    {
        AssetTypes.TilesheetDefinition => new ResourceDragData<TilesheetFrameDrag>(
            address,
            (owner, resolver) =>
                PickFrame(owner, address, resolver),
            (owner, resolver) =>
                PickMember(owner, address, resolver)),
        AssetTypes.AnimationDefinition when address.Member is not null => new ResourceDragData<AnimationDrag>(
            new(address)),
        AssetTypes.AnimationDefinition => new ResourceDragData<AnimationDrag>(
            address,
            (owner, resolver) =>
                PickMember(owner, address, resolver) is { } selected ? new(selected) : null),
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
    internal Func<IWin32Window, long, long, Point?> ChooseDragCoordinates { get; set; } = ChooseCoordinates;

    private ResourceAddress? PickMember(IWin32Window owner, ResourceAddress address, AuthoringResourceResolver resolver)
    {
        if (address.Member is not null)
            return address;

        var members = resolver.GetMembers(address.Resource);

        if (members.Count == 0)
            throw new InvalidDataException("The dragged resource contains no saved definitions.");

        var member = members.Count == 1 ? members[0] : ChooseDragItem(owner, "Choose a definition to assign", members);
        return member is null ? null : address with { Member = member };
    }

    private TilesheetFrameDrag? PickFrame(
        IWin32Window owner,
        ResourceAddress address,
        AuthoringResourceResolver resolver)
    {
        if (PickMember(owner, address, resolver) is not { } selected)
            return null;

        var sheet = resolver.LoadValidatedTilesheet(selected);
        var regions = sheet.Regions.Select(region => region.Name).ToArray();

        if (regions.Length == 0)
            throw new InvalidDataException("The tilesheet has no frame regions.");

        string? regionName = regions.Length == 1 ? regions[0] : ChooseDragItem(owner, "Choose a frame region", regions);

        if (regionName is null)
            return null;

        var region = sheet.Regions.Single(item => item.Name == regionName);
        var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);

        return ChooseDragCoordinates(owner, columns, rows) is { } frame
            ? new(
                selected,
                region.Name,
                frame.X,
                frame.Y)
            : null;
    }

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

    private static Point? ChooseCoordinates(IWin32Window owner, long columns, long rows)
    {
        int dpi = owner is Control parent ? parent.DeviceDpi : 96;
        using var dialog = CreateCoordinatePicker(dpi, columns, rows, out var x, out var y);
        return dialog.ShowDialog(owner) == DialogResult.OK ? new Point((int)x.Value, (int)y.Value) : null;
    }

    internal static Form CreateCoordinatePicker(
        int dpi,
        long columns,
        long rows,
        out NumericUpDown x,
        out NumericUpDown y)
    {
        if (columns <= 0 || rows <= 0)
            throw new InvalidDataException("The selected region contains no frames.");

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        int Px(int logical) => (int)Math.Round(logical * dpi / 96d, MidpointRounding.AwayFromZero);

        // Scale dimensions once against the owner, like the shared definition rename dialog.
        var dialog = new Form
        {
            Text = "Choose frame coordinates",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.None,
            ClientSize = new Size(Px(460), Px(180)),
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            Padding = new Padding(Px(16), Px(12), Px(16), Px(16))
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(128)));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(120)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(44)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(44)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        x = new NumericUpDown
        {
            Name = "FrameColumn",
            Maximum = Math.Min(columns - 1, int.MaxValue),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = Padding.Empty,
            TabIndex = 0
        };

        y = new NumericUpDown
        {
            Name = "FrameRow",
            Maximum = Math.Min(rows - 1, int.MaxValue),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = Padding.Empty,
            TabIndex = 1
        };

        var columnLabel = new Label
        {
            Text = "Column (X)",
            TextAlign = ContentAlignment.MiddleLeft,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        var rowLabel = new Label
        {
            Text = "Row (Y)",
            TextAlign = ContentAlignment.MiddleLeft,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        var accept = new Button
        {
            Text = "Assign",
            DialogResult = DialogResult.OK,
            Size = new Size(Px(112), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = new Padding(0, 0, Px(8), 0),
            TabIndex = 2
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Size = new Size(Px(112), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = Padding.Empty,
            TabIndex = 3
        };

        layout.Controls.Add(columnLabel, 0, 0);
        layout.Controls.Add(x, 1, 0);
        layout.SetColumnSpan(x, 2);
        layout.Controls.Add(rowLabel, 0, 1);
        layout.Controls.Add(y, 1, 1);
        layout.SetColumnSpan(y, 2);
        layout.Controls.Add(accept, 1, 2);
        layout.Controls.Add(cancel, 2, 2);

        dialog.Controls.Add(layout);
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = accept;
        ToolingAppearance.Apply(dialog);
        return dialog;
    }

}
