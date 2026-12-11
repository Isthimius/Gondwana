using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    /// <summary>Edits placement and effective template properties in one categorized grid.</summary>
    private void EditPlacement(
        SceneLayerDefinition layer,
        SpritePlacementDefinition placement,
        SpriteDefinition? template,
        ResourceAddress? templateAddress)
    {
        // Keep dialog changes isolated until Apply, including layer changes and overrides.
        var draft = SpritePlacementProperties.Clone(placement);
        var view = new SpritePlacementProperties(
            Document, layer, draft, template, staged: true, templateAddress: templateAddress)
        {
            Visuals = this
        };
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
        AttachPlacementResetMenu(grid);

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
        dialog.Controls.Add(buttons);
        ToolingAppearance.Apply(dialog);

        DialogResult result;
        _modalPlacementProperties = view;

        try
        {
            result = dialog.ShowDialog(this);
        }
        finally
        {
            _modalPlacementProperties = null;
        }

        if (result != DialogResult.OK || !view.HasChanges)
            return;

        Document.UpdatePlacement(layer, view.LayerDefinition, placement, draft);
        RefreshSpriteVisuals();
    }
}
