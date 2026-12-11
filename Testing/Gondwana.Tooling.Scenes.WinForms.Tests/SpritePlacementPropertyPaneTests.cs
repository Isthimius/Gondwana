using System.ComponentModel;
using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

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
        Assert.False(view.CanInherit(nameof(view.Rotation)));

        properties["Rotation"].SetValue(view, 35f);
        Assert.Equal(35f, placement.Overrides!.Rotation);
        Assert.True(view.ShouldSerializeRotation());
        Assert.True(view.CanInherit(nameof(view.Rotation)));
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
                    Descendants(dialog).OfType<PropertyGrid>().SingleOrDefault()?.SelectedObject is SpritePlacementProperties &&
                    !Descendants(dialog).OfType<Button>().Any(button => button.Text is
                        "Set frame" or "Edit collision insets" or "Clear optional value" or "Inherit selected property");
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

    [Fact]
    public void FrameAddressIsReadOnlyAndCollisionInsetsExpandWithoutAuxiliaryButtons()
    {
        var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var template = new SpriteDefinition
        {
            Key = "guard",
            Frame = new SpriteFrameDefinition { Tilesheet = "atlas", RegionName = "body", XTile = 0, YTile = 0 },
            AdjustCollisionArea = new CollisionAdjust(1, 2, 3, 4)
        };
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "guard" };
        layer.Sprites.Add(placement);
        document.History.ResetSaved();
        var view = new SpritePlacementProperties(document, layer, placement, template);
        var properties = TypeDescriptor.GetProperties(view);
        var frame = properties[nameof(view.Frame)]!;
        var details = frame.Converter.GetProperties(view.Frame!)!.Cast<PropertyDescriptor>().ToArray();

        Assert.Equal(["Tilesheet", "RegionName", "XTile", "YTile"],
            details.Select(property => property.Name).OrderBy(name =>
                name switch { "Tilesheet" => 0, "RegionName" => 1, "XTile" => 2, _ => 3 }));
        Assert.All(details, property =>
        {
            Assert.True(property.IsReadOnly);
            Assert.False(string.IsNullOrWhiteSpace(property.Description));
        });
        Assert.Contains("GTS region", details.Single(property => property.Name == nameof(SpriteFrameDefinition.RegionName)).Description);
        Assert.Contains("Zero-based", details.Single(property => property.Name == nameof(SpriteFrameDefinition.XTile)).Description);
        Assert.Equal("atlas:body (0,0)", frame.Converter.ConvertToString(view.Frame));

        var renderSize = properties[nameof(view.RenderSize)]!;
        Assert.IsType<SpritePlacementRenderSizeConverter>(renderSize.Converter);
        var dimensions = renderSize.Converter.GetProperties(view.RenderSize)!.Cast<PropertyDescriptor>().ToArray();
        Assert.Equal(["Width", "Height"], dimensions.Select(property => property.Name));
        Assert.All(dimensions, property => Assert.False(string.IsNullOrWhiteSpace(property.Description)));
        Assert.Contains("pixels", dimensions.Single(property => property.Name == "Width").Description);
        Assert.Contains("pixels", dimensions.Single(property => property.Name == "Height").Description);
        Assert.True(SpritePlacementProperties.CanResetToTemplate(nameof(view.RenderSize)));
        Assert.False(view.CanInherit(nameof(view.RenderSize)));

        var insets = properties[nameof(view.AdjustCollisionArea)]!;
        Assert.IsType<SpritePlacementCollisionInsetsConverter>(insets.Converter);
        Assert.Equal("1, 4, 2, 3", insets.Converter.ConvertToString(view.AdjustCollisionArea));
        var adjusted = new CollisionAdjust(4, 5, 6, 7);
        view.AdjustCollisionArea = adjusted;
        Assert.Equal(adjusted, placement.Overrides!.AdjustCollisionArea);
        Assert.True(view.CanInherit(nameof(view.AdjustCollisionArea)));
        view.Inherit(nameof(view.AdjustCollisionArea));
        Assert.Equal(template.AdjustCollisionArea, view.AdjustCollisionArea);
        Assert.Null(placement.Overrides);

        view.AdjustCollisionAreaByFrame = true;
        view.AdjustCollisionArea = adjusted;
        Assert.Null(placement.Overrides!.AdjustCollisionArea);
        Assert.False(view.ShouldSerializeAdjustCollisionArea());
    }

    [Fact]
    public void TemplateFrameDropdownUsesExactGtsSourceAndPreservesInheritedValues() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            WriteSpritePreviewAnimation(root, Color.Orange);
            string path = Path.Combine(root, "guard.gspr");
            var template = new SpriteDefinition
            {
                Key = "guard",
                Frame = new SpriteFrameDefinition { Tilesheet = "atlas", RegionName = "body" },
                Visible = true,
                TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("atlas", "atlas.gts")]
            };
            SpriteDefinitionSerializer.Instance.Save(path, template);
            var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard");
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            var placement = document.PlaceTemplate(layer, address, new PointF(2, 2));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var structure = SpriteStructureTree(editor);
            structure.SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            var grid = Descendants(editor).OfType<PropertyGrid>()
                .Single(candidate => candidate.SelectedObject is SpritePlacementProperties);
            var view = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            var source = (IThumbnailPropertySource)view;
            Assert.True(source.ThumbnailContextIsCurrent);

            var choices = source.GetThumbnailChoices(nameof(view.Frame), view.Frame);
            Assert.Equal(3, choices.Count);
            Assert.Equal(1, choices.IndexOf(view.Frame));
            Assert.Contains("atlas:body (0,0)", choices[1].Text);
            Assert.NotNull(choices[1].Preview);
            Assert.NotNull(source.GetThumbnailPreview(nameof(view.Frame), view.Frame));
            Assert.False(view.ShouldSerializeFrame());

            // Explicitly reselecting the current inherited frame must not create an override.
            view.Frame = Assert.IsType<SpriteFrameDefinition>(choices[1].Value);
            Assert.Null(placement.Overrides);
            Assert.False(document.IsDirty);

            view.Frame = Assert.IsType<SpriteFrameDefinition>(choices[2].Value);
            Assert.Equal(1, placement.Overrides!.Frame!.XTile);
            Assert.True(view.CanInherit(nameof(view.Frame)));
            Assert.True(document.IsDirty);
            document.History.Undo();
            Application.DoEvents();
            Assert.Null(placement.Overrides);
            Assert.Equal(0, view.Frame!.XTile);
        });

}
