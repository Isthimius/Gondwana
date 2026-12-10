using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Selects one named resource member after a deferred drag reaches its target.</summary>
internal static class ResourceDragItemPicker
{
    internal static string? Choose(IWin32Window owner, string title, IReadOnlyList<string> choices)
    {
        using var dialog = new Form
        {
            Text = title,
            ClientSize = new Size(440, 300),
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var items = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        items.Items.AddRange(choices.Cast<object>().ToArray());
        var bar = new FlowLayoutPanel
        { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var accept = new Button { Text = "Assign", DialogResult = DialogResult.OK, AutoSize = true, Enabled = false };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        bar.Controls.AddRange([cancel, accept]);
        dialog.Controls.Add(bar);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = accept;
        items.SelectedIndexChanged += (_, _) => accept.Enabled = items.SelectedIndex >= 0;
        items.DoubleClick += (_, _) => accept.PerformClick();
        dialog.Controls.Add(items);
        items.BringToFront();
        ToolingAppearance.Apply(dialog);
        return dialog.ShowDialog(owner) == DialogResult.OK ? items.SelectedItem as string : null;
    }
}
