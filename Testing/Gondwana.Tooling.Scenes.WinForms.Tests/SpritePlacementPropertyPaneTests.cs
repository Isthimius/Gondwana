using System.ComponentModel;
using System.Reflection;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void SpriteInstancePropertiesGroupEffectiveValuesAndUndoOverrides()
    {
        var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var template = new SpriteDefinition { Key = "guard", Visible = true, Rotation = 18 };
        var placement = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            TemplateKey = "guard",
            Nickname = "Gate guard",
            Position = new PointF(2.25f, 4.5f)
        };
        layer.Sprites.Add(placement);
        document.History.ResetSaved();

        var view = new SpritePlacementProperties(document, layer, placement, template);
        var properties = TypeDescriptor.GetProperties(view).Cast<PropertyDescriptor>().ToDictionary(item => item.Name);
        Assert.Equal("Identity", properties["TemplateKey"].Category);
        Assert.Equal("Placement", properties["Position"].Category);
        Assert.Equal("Source", properties["Frame"].Category);
        Assert.Equal("Animation", properties["AnimationKey"].Category);
        Assert.Equal("Rendering", properties["Rotation"].Category);
        Assert.Equal("Alignment", properties["NudgeX"].Category);
        Assert.Equal("Collision", properties["CollisionType"].Category);
        Assert.DoesNotContain(properties.Values, item => item.Category == "Misc");
        Assert.Equal(18f, view.Rotation);
        Assert.False(view.ShouldSerializeRotation());

        properties["Rotation"].SetValue(view, 35f);
        Assert.Equal(35f, placement.Overrides!.Rotation);
        Assert.True(view.ShouldSerializeRotation());
        document.History.Undo();
        Assert.Equal(18f, view.Rotation);
        Assert.False(view.ShouldSerializeRotation());

        view.Rotation = 35;
        view.ResetRotation();
        Assert.Equal(18f, view.Rotation);
        Assert.Null(placement.Overrides);
        document.History.ResetSaved();

        // A dialog edits a separate draft. A cancel cannot change the authored instance.
        var draft = SpritePlacementProperties.Clone(placement);
        var staged = new SpritePlacementProperties(document, layer, draft, template, staged: true);
        staged.Nickname = "Sentinel";
        staged.StartAnimation = true;
        Assert.True(staged.HasChanges);
        Assert.Equal("Gate guard", placement.Nickname);
        Assert.Null(placement.Overrides);
        Assert.Equal("Sentinel", draft.Nickname);
        Assert.True(draft.Overrides!.StartAnimation);
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void SpriteTreeAndCanvasSelectionShowTheInstanceProperties() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            var source = PreparePlacementSource(editor, root);
            var placement = document.PlaceTemplate(layer, source, new PointF(2, 2));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var structure = SpriteStructureTree(editor);
            structure.SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            var properties = Descendants(editor).OfType<PropertyGrid>()
                .Single(grid => grid.SelectedObject is SpritePlacementProperties);
            var view = Assert.IsType<SpritePlacementProperties>(properties.SelectedObject);
            Assert.Equal(placement.Id, view.Id);
            Assert.Equal("guard", view.TemplateKey);
            Assert.Same(layer, view.LayerDefinition);

            // The ordinary click selection already synchronizes canvas and tree.
            preview.SetZoom(1);
            var anchor = SpriteProjection(preview, layer).GridToWorldPx(placement.Position);
            ClickPreview(preview, SpriteClient(preview, new PointF(anchor.X + 16, anchor.Y + 22)));
            Application.DoEvents();
            Assert.Same(SpriteStructureNode(editor, placement), structure.SelectedNode);
            Assert.IsType<SpritePlacementProperties>(properties.SelectedObject);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void SpriteCanvasDoubleClickOpensOneCategorizedPlacementEditor() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            var source = PreparePlacementSource(editor, root);
            var placement = document.PlaceTemplate(layer, source, new PointF(2, 2));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();
            preview.SetZoom(1);
            var anchor = SpriteProjection(preview, layer).GridToWorldPx(placement.Position);
            var point = SpriteClient(preview, new PointF(anchor.X + 16, anchor.Y + 22));

            bool opened = false;
            bool categorized = false;
            using var timer = new System.Windows.Forms.Timer { Interval = 10 };
            timer.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form =>
                    form.Text.StartsWith("Sprite placement —", StringComparison.Ordinal));

                if (dialog is null)
                    return;

                opened = true;
                categorized = !Descendants(dialog).OfType<TabControl>().Any() &&
                    Descendants(dialog).OfType<PropertyGrid>().SingleOrDefault()?.SelectedObject is SpritePlacementProperties;
                dialog.DialogResult = DialogResult.Cancel;
                dialog.Close();
            };
            timer.Start();
            typeof(ScenePreviewControl).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 2, point.X, point.Y, 0)]);
            timer.Stop();

            Assert.True(opened);
            Assert.True(categorized);
            Assert.False(document.IsDirty);
            Assert.Same(placement, Assert.Single(layer.Sprites));
        });
}
