using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed class LayerAnimations(SceneLayerDefinition layer, SceneEditorControl? host)
{
    internal sealed record Assignment(string Animation, string Owner, string? Nickname, Guid Id, PointF Position);

    internal IEnumerable<Assignment> Assignments()
    {
        foreach (var tile in layer.Tiles)
        {
            if (!string.IsNullOrWhiteSpace(tile.AnimationKey))
                yield return new(tile.AnimationKey, "Tile", tile.Nickname, tile.Id, new(tile.X, tile.Y));
        }

        foreach (var sprite in layer.Sprites)
        {
            var key = sprite.Overrides is { AnimationKeySpecified: true } overrides
                ? overrides.AnimationKey : host?.ContentTemplate(sprite.TemplateKey).Template?.AnimationKey;

            if (!string.IsNullOrWhiteSpace(key))
                yield return new(key, "Sprite", sprite.Nickname, sprite.Id, sprite.Position);
        }
    }

    public override string ToString() => "(Collection)";
}

internal sealed class LayerAnimationsEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (value is not LayerAnimations animations ||
            provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
            return value;

        using var dialog = new Form
        {
            Text = "Layer animations",
            Size = new Size(800, 440),
            MinimumSize = new Size(480, 280),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            AccessibleName = "Layer animation assignments"
        };
        list.Columns.Add("Animation", 160);
        list.Columns.Add("Owner", 70);
        list.Columns.Add("Nickname", 140);
        list.Columns.Add("ID", 255);
        list.Columns.Add("Position", 100);

        foreach (var row in animations.Assignments())
            list.Items.Add(new ListViewItem(new[] { row.Animation, row.Owner, row.Nickname ?? "",
                row.Id == Guid.Empty ? "(no ID)" : row.Id.ToString(), $"({row.Position.X:g}, {row.Position.Y:g})" }));

        var close = new Button { Text = "Close", DialogResult = DialogResult.OK, AutoSize = true };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        buttons.Controls.Add(close);
        dialog.AcceptButton = close;
        dialog.CancelButton = close;
        if (list.Items.Count == 0)
        {
            list.Dispose();
            dialog.Controls.Add(new Label
            {
                Text = "No animations are assigned to tiles or sprites on this layer.",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            });
        }
        else
        {
            dialog.Controls.Add(list);
        }

        dialog.Controls.Add(buttons);
        ToolingAppearance.Apply(dialog);
        service.ShowDialog(dialog);
        return value;
    }
}
