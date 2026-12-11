using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    /// <summary>Opens one categorized property editor for a scene-owned sprite placement.</summary>
    private void EditPlacement(SceneLayerDefinition layer, SpritePlacementDefinition placement, SpriteDefinition? template)
    {
        // Dialog edits remain staged: Cancel never modifies the scene or its undo history.
        var draft = SpritePlacementProperties.Clone(placement);
        var view = new SpritePlacementProperties(Document, layer, draft, template, staged: true);
        using var dialog = new Form
        {
            Text = $"Sprite placement — {placement.Nickname ?? placement.TemplateKey}",
            Size = new Size(720, 650),
            MinimumSize = new Size(560, 480),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var grid = new PropertyGrid
        {
            Dock = DockStyle.Fill,
            ToolbarVisible = false,
            HelpVisible = true,
            PropertySort = PropertySort.Categorized,
            SelectedObject = view
        };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            WrapContents = true
        };
        var inherit = new Button { Text = "Inherit selected property", AutoSize = true };
        inherit.Click += (_, _) =>
        {
            view.Inherit(grid.SelectedGridItem?.PropertyDescriptor?.Name);
            grid.Refresh();
        };
        var clear = new Button { Text = "Clear optional value", AutoSize = true };
        clear.Click += (_, _) =>
        {
            view.ClearOptional(grid.SelectedGridItem?.PropertyDescriptor?.Name);
            grid.Refresh();
        };
        var frame = new Button { Text = "Set frame", AutoSize = true };
        frame.Click += (_, _) =>
        {
            view.Frame = view.Frame is { } current
                ? current with { }
                : template?.Frame is { } inherited ? inherited with { } : new SpriteFrameDefinition();
            grid.Refresh();
        };
        var insets = new Button { Text = "Edit collision insets", AutoSize = true };
        insets.Click += (_, _) =>
        {
            if (!CollisionInsetsEditor.TryEdit(dialog, view.AdjustCollisionArea, out var value))
                return;

            view.AdjustCollisionArea = value;
            grid.Refresh();
        };
        insets.Enabled = !view.AdjustCollisionAreaByFrame;
        grid.PropertyValueChanged += (_, _) =>
        {
            view.CommitEditedFrame();
            insets.Enabled = !view.AdjustCollisionAreaByFrame;
        };
        actions.Controls.Add(inherit);
        actions.Controls.Add(clear);
        actions.Controls.Add(frame);
        actions.Controls.Add(insets);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = new Button { Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        dialog.Controls.Add(grid);
        dialog.Controls.Add(actions);
        dialog.Controls.Add(buttons);
        ToolingAppearance.Apply(dialog);

        if (dialog.ShowDialog(this) != DialogResult.OK || !view.HasChanges)
            return;

        Document.UpdatePlacement(layer, view.LayerDefinition, placement, draft);
        RefreshSpriteVisuals();
    }
}
