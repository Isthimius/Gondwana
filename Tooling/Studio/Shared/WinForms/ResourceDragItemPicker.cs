using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Selects saved resource members after a deferred drag reaches its target.</summary>
internal static class ResourceDragItemPicker
{
    internal static ResourceAddress? ChooseMember(IWin32Window owner, ResourceAddress address,
        AuthoringResourceResolver resolver, Func<IWin32Window, string, IReadOnlyList<string>, string?> choose)
    {
        if (address.Member is not null)
            return address;

        var members = resolver.GetMembers(address.Resource);

        if (members.Count == 0)
            throw new InvalidDataException("The dragged resource contains no saved definitions.");

        string title = address.Location.AssetType == AssetTypes.SpriteDefinition
            ? "Choose a sprite template"
            : "Choose a definition to assign";
        string? member = members.Count == 1 ? members[0] : choose(owner, title, members);
        return member is null ? null : address with { Member = member };
    }

    internal static string? Choose(IWin32Window owner, string title, IReadOnlyList<string> choices)
    {
        var items = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        items.Items.AddRange(choices.Cast<object>().ToArray());
        using var dialog = CreateDialog(title, items, "Assign", out var accept);
        items.SelectedIndexChanged += (_, _) => accept.Enabled = items.SelectedIndex >= 0;
        items.DoubleClick += (_, _) => accept.PerformClick();
        return dialog.ShowDialog(owner) == DialogResult.OK ? items.SelectedItem as string : null;
    }

    internal static IReadOnlyList<string> ChooseSourceMembers(IWin32Window owner, AssetTypes type, IReadOnlyList<string> choices)
    {
        var (key, label) = type switch
        {
            AssetTypes.AnimationDefinition => ("cycle", "animation cycles"),
            AssetTypes.SpriteDefinition => ("sprite", "sprite templates"),
            AssetTypes.TilesheetDefinition => ("tilesheet", "tilesheets"),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        if (choices.Count == 0)
            throw new InvalidDataException($"The dragged file contains no saved {label}.");

        if (choices.Count == 1)
            return choices;

        int pixels = ToolbarSizing.Pixels(16, owner is Control control ? control.DeviceDpi : 96);
        using var icon = type == AssetTypes.AnimationDefinition
            ? ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Play, pixels)
            : ToolingIconResources.CreateBitmap(IconProvider.Icons8, AssetTypeIcons.FileName(type), pixels);
        using var images = new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit };

        if (icon is not null)
            images.Images.Add(key, icon);

        var items = new ListView
        {
            AccessibleName = label,
            Dock = DockStyle.Fill,
            View = View.Details,
            HeaderStyle = ColumnHeaderStyle.None,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = true,
            ShowItemToolTips = true,
            SmallImageList = images
        };
        var column = items.Columns.Add(label);
        items.Items.AddRange(choices.Select(member => new ListViewItem(member, key) { ToolTipText = member }).ToArray());
        items.ClientSizeChanged += (_, _) => column.Width = items.ClientSize.Width;
        using var dialog = CreateDialog($"Choose {label} to add", items, "Add", out var add);
        var hint = new Label
        {
            Text = "Ctrl-click individual entries, Shift-click a range, or press Ctrl+A for all.",
            Dock = DockStyle.Top,
            AutoSize = true
        };
        dialog.Controls.Add(hint);
        items.BringToFront();
        items.SelectedIndexChanged += (_, _) => add.Enabled = items.SelectedIndices.Count > 0;
        items.ItemActivate += (_, _) => add.PerformClick();
        items.KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.A))
                return;

            foreach (ListViewItem item in items.Items)
                item.Selected = true;

            e.SuppressKeyPress = true;
        };
        dialog.Shown += (_, _) => items.Focus();
        string[] selected = [];
        add.Click += (_, _) => selected = items.SelectedItems.Cast<ListViewItem>().Select(item => item.Text).ToArray();
        return dialog.ShowDialog(owner) == DialogResult.OK ? selected : [];
    }

    private static Form CreateDialog(string title, Control items, string action, out Button accept)
    {
        var dialog = new Form
        {
            Text = title,
            AutoScaleDimensions = new SizeF(96, 96),
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(440, 300),
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(4),
            FlowDirection = FlowDirection.RightToLeft
        };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        accept = new Button { Text = action, DialogResult = DialogResult.OK, AutoSize = true, Enabled = false };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        bar.Controls.AddRange([cancel, accept]);
        dialog.Controls.Add(bar);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = accept;
        dialog.Controls.Add(items);
        items.BringToFront();
        ToolingAppearance.Apply(dialog);
        return dialog;
    }
}
