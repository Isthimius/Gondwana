using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Physics.Collisions;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Edits the four edges of an optional sprite collision adjustment.</summary>
internal sealed class CollisionInsetsEditor : UITypeEditor
{
    internal sealed class Edges(CollisionAdjust insets)
    {
        public int Top { get; set; } = insets.Top;
        public int Right { get; set; } = insets.Right;
        public int Bottom { get; set; } = insets.Bottom;
        public int Left { get; set; } = insets.Left;

        internal CollisionAdjust ToAdjustment() => new(Top, Bottom, Left, Right);
    }

    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) =>
        TryEdit(Form.ActiveForm, (CollisionAdjust?)value, out var edited) ? edited : value;

    internal static bool TryEdit(IWin32Window? owner, CollisionAdjust? current, out CollisionAdjust? result)
    {
        using var dialog = new Form
        {
            Text = "Collision insets in pixels",
            Size = new Size(390, 320),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var edges = new Edges(current.GetValueOrDefault());
        var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = edges, PropertySort = PropertySort.NoSort };
        var useDefault = new CheckBox { Text = "Use frame insets", Dock = DockStyle.Top, Checked = current is null };
        grid.Enabled = !useDefault.Checked;
        useDefault.CheckedChanged += (_, _) => grid.Enabled = !useDefault.Checked;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var apply = new Button { Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(apply);
        buttons.Controls.Add(cancel);
        dialog.Controls.Add(grid);
        dialog.Controls.Add(useDefault);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = apply;
        dialog.CancelButton = cancel;
        Theming.ToolingAppearance.Apply(dialog);
        bool accepted = dialog.ShowDialog(owner) == DialogResult.OK;
        result = accepted && !useDefault.Checked ? edges.ToAdjustment() : null;
        return accepted;
    }
}
