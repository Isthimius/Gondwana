using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private void EditPlacement(SceneLayerDefinition layer, SpritePlacementDefinition placement, SpriteDefinition? template, bool newInline = false)
    {
        var original = JsonConvert.SerializeObject(placement);
        var draft = JsonConvert.DeserializeObject<SpritePlacementDefinition>(original)!;
        var fields = new PlacementFields { Nickname = draft.Nickname, Position = draft.Position };
        using var dialog = new Form
        {
            Text = draft.TemplateKey is { } key ? $"Sprite placement — {key}" : "Inline sprite placement",
            Size = new Size(720, 600),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var placementPage = new TabPage("Placement");
        var settingsPage = new TabPage(draft.Configuration is null ? "Overrides" : "Configuration");
        var location = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = fields };
        var layers = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "ID" };
        layers.Items.AddRange(Definition.Layers.Cast<object>().ToArray());
        layers.SelectedItem = layer;
        placementPage.Controls.Add(location);
        placementPage.Controls.Add(layers);
        var settings = new PropertyGrid { Dock = DockStyle.Fill, PropertySort = PropertySort.Alphabetical };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true };
        var overrides = draft.Configuration is null ? draft.Overrides ?? new SpriteOverrideDefinition() : null;
        settings.SelectedObject = (object?)draft.Configuration ?? overrides;
        settingsPage.Controls.Add(settings);
        settingsPage.Controls.Add(actions);
        tabs.TabPages.Add(placementPage);
        tabs.TabPages.Add(settingsPage);

        if (overrides is not null)
        {
            var effective = new PropertyGrid { Dock = DockStyle.Fill, Enabled = false };
            var effectivePage = new TabPage("Effective configuration");
            effectivePage.Controls.Add(effective);
            tabs.TabPages.Add(effectivePage);
            tabs.SelectedIndexChanged += (_, _) =>
                effective.SelectedObject = template is null ? null : overrides.Apply(template);

            var inherit = new Button { Text = "Inherit selected property", AutoSize = true };
            inherit.Click += (_, _) =>
            {
                ResetOverride(overrides, settings.SelectedGridItem?.PropertyDescriptor?.Name);
                settings.Refresh();
            };
            var clear = new Button { Text = "Clear optional value", AutoSize = true };
            clear.Click += (_, _) =>
            {
                ClearOptional(overrides, settings.SelectedGridItem?.PropertyDescriptor?.Name);
                settings.Refresh();
            };
            actions.Controls.Add(inherit);
            actions.Controls.Add(clear);
        }

        var frameButton = new Button { Text = "Set frame", AutoSize = true };
        frameButton.Click += (_, _) =>
        {
            if (draft.Configuration is { } inline)
                inline.Frame ??= new SpriteFrameDefinition();
            else
                overrides!.Frame ??= template?.Frame is { } frame ? frame with { } : new SpriteFrameDefinition();

            settings.Refresh();
        };
        actions.Controls.Add(frameButton);
        var insets = new Button { Text = "Edit collision insets", AutoSize = true };
        insets.Click += (_, _) =>
        {
            var current = draft.Configuration is { } config ? config.AdjustCollisionArea
                : overrides!.AdjustCollisionAreaSpecified ? overrides.AdjustCollisionArea : template?.AdjustCollisionArea;

            if (!CollisionInsetsEditor.TryEdit(dialog, current, out var value))
                return;

            if (draft.Configuration is { } inline)
                inline.AdjustCollisionArea = value;
            else
                overrides!.AdjustCollisionArea = value;

            settings.Refresh();
        };
        actions.Controls.Add(insets);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var save = new Button { Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        dialog.Controls.Add(tabs);
        dialog.Controls.Add(buttons);
        ToolingAppearance.Apply(dialog);

        if (dialog.ShowDialog(this) != DialogResult.OK || layers.SelectedItem is not SceneLayerDefinition destination)
            return;

        draft.Position = fields.Position;
        draft.Nickname = fields.Nickname;
        var serialization = new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore };
        draft.Overrides = overrides is not null && JsonConvert.SerializeObject(overrides, serialization) != "{}"
            ? overrides
            : null;

        if (newInline)
            Document.PlaceInline(destination, draft.Position, draft.Nickname, draft.Configuration);
        else if (!ReferenceEquals(destination, layer) || JsonConvert.SerializeObject(draft) != original)
            Document.UpdatePlacement(layer, destination, placement, draft);

        RefreshSpriteVisuals();
    }

    private sealed class PlacementFields
    {
        public string? Nickname { get; set; }
        public PointF Position { get; set; }
    }

    private static void ClearOptional(SpriteOverrideDefinition overrides, string? name)
    {
        switch (name)
        {
            case nameof(overrides.Frame):
                overrides.Frame = null;
                break;
            case nameof(overrides.AnimationKey):
                overrides.AnimationKey = null;
                break;
            case nameof(overrides.CollisionProfileName):
                overrides.CollisionProfileName = null;
                break;
            case nameof(overrides.AdjustCollisionArea):
                overrides.AdjustCollisionArea = null;
                break;
            case nameof(overrides.CollisionType):
                overrides.CollisionType = null;
                break;
            case nameof(overrides.CollisionsEnabled):
                overrides.CollisionsEnabled = null;
                break;
        }
    }

    private static void ResetOverride(SpriteOverrideDefinition overrides, string? name)
    {
        switch (name)
        {
            case nameof(overrides.Frame):
                overrides.FrameSpecified = false;
                break;
            case nameof(overrides.RenderSize):
                overrides.RenderSize = null;
                break;
            case nameof(overrides.Visible):
                overrides.Visible = null;
                break;
            case nameof(overrides.ZOrder):
                overrides.ZOrder = null;
                break;
            case nameof(overrides.Rotation):
                overrides.Rotation = null;
                break;
            case nameof(overrides.HorizAlign):
                overrides.HorizAlign = null;
                break;
            case nameof(overrides.VertAlign):
                overrides.VertAlign = null;
                break;
            case nameof(overrides.NudgeX):
                overrides.NudgeX = null;
                break;
            case nameof(overrides.NudgeY):
                overrides.NudgeY = null;
                break;
            case nameof(overrides.EnableFog):
                overrides.EnableFog = null;
                break;
            case nameof(overrides.AnimationKey):
                overrides.AnimationKeySpecified = false;
                break;
            case nameof(overrides.StartAnimation):
                overrides.StartAnimation = null;
                break;
            case nameof(overrides.CollisionProfileName):
                overrides.CollisionProfileNameSpecified = false;
                break;
            case nameof(overrides.AdjustCollisionArea):
                overrides.AdjustCollisionAreaSpecified = false;
                break;
            case nameof(overrides.AdjustCollisionAreaByFrame):
                overrides.AdjustCollisionAreaByFrame = null;
                break;
            case nameof(overrides.CollisionType):
                overrides.CollisionTypeSpecified = false;
                break;
            case nameof(overrides.CollisionTypeByFrame):
                overrides.CollisionTypeByFrame = null;
                break;
            case nameof(overrides.CollisionsEnabled):
                overrides.CollisionsEnabledSpecified = false;
                break;
        }
    }
}
