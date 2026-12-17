using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal static partial class ResourceDragItemPicker
{
    internal static TilesheetFrameDrag? ChooseFrame(
        IWin32Window owner,
        ResourceAddress? selected,
        AuthoringResourceResolver resolver,
        Func<IWin32Window, string, IReadOnlyList<string>, string?> chooseItem,
        Func<IWin32Window, long, long, Point?> chooseCoordinates)
    {
        if (selected is null)
            return null;

        var sheet = resolver.LoadValidatedTilesheet(selected);
        var regions = sheet.Regions.Select(region => region.Name).ToArray();

        if (regions.Length == 0)
            throw new InvalidDataException("The tilesheet has no frame regions.");

        string? regionName = regions.Length == 1 ? regions[0] : chooseItem(owner, "Choose a frame region", regions);

        if (regionName is null)
            return null;

        var region = sheet.Regions.Single(item => item.Name == regionName);
        var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);

        return chooseCoordinates(owner, columns, rows) is { } frame
            ? new(
                selected,
                region.Name,
                frame.X,
                frame.Y)
            : null;
    }

    internal static Point? ChooseCoordinates(IWin32Window owner, long columns, long rows)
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
