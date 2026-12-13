using System.ComponentModel;
using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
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
        Assert.All(properties.Values, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Description));
            Assert.DoesNotContain("override", item.Description, StringComparison.OrdinalIgnoreCase);
        });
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
    }

    [Fact]
    public void SceneAndActiveLayerHaveDedicatedPropertiesAcrossSpriteAndTileSelections() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var firstLayer = document.Definition.Layers[0];
            var spriteLayer = document.AddLayer();
            var source = PreparePlacementSource(editor, root);
            var placement = document.PlaceTemplate(spriteLayer, source, new PointF(2, 2));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var structure = SpriteStructureTree(editor);
            var grids = Descendants(editor).OfType<PropertyGrid>().ToArray();
            var sceneGrid = grids.Single(grid => grid.Parent?.Text == "Scene properties");
            var scene = Assert.IsType<ScenePropertyView>(sceneGrid.SelectedObject);
            Assert.Same(document.Definition, scene.GetPropertyOwner(null));
            var layerGrid = grids.Single(grid => grid.Parent?.Text == "Scene Layer properties");
            var properties = grids.Single(grid => grid.Parent?.Text == "Tile properties");
            var selectionPane = Assert.IsType<PersistentDockContent>(properties.Parent);
            var tileToolbar = selectionPane.Controls.OfType<ToolStrip>().Single();

            Assert.Same(firstLayer, Assert.IsType<ScenePropertyView>(layerGrid.SelectedObject).GetPropertyOwner(null));

            structure.SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            Assert.Equal("Sprite properties", selectionPane.Text);
            Assert.Same(scene, sceneGrid.SelectedObject);
            var view = Assert.IsType<SpritePlacementProperties>(properties.SelectedObject);
            Assert.Equal(placement.Id, view.Id);
            Assert.Equal("guard", view.TemplateKey);
            Assert.Same(spriteLayer, view.LayerDefinition);
            Assert.Same(spriteLayer, Assert.IsType<ScenePropertyView>(layerGrid.SelectedObject).GetPropertyOwner(null));

            preview.SetZoom(1);
            ClickPreview(preview, PreviewCellPoint(preview, spriteLayer, 0, 0));
            Assert.IsType<TilePropertyAdapter>(properties.SelectedObject);
            Assert.Equal("Tile properties", selectionPane.Text);
            Assert.True(tileToolbar.Visible);
            Assert.Same(scene, sceneGrid.SelectedObject);

            SelectDropLayer(editor, firstLayer);
            Assert.Same(firstLayer, Assert.IsType<ScenePropertyView>(layerGrid.SelectedObject).GetPropertyOwner(null));
            var anchor = SpriteProjection(preview, spriteLayer).GridToWorldPx(placement.Position);
            ClickPreview(preview, SpriteClient(preview, new PointF(anchor.X + 16, anchor.Y + 22)));
            Application.DoEvents();
            Assert.Same(SpriteStructureNode(editor, placement), structure.SelectedNode);
            Assert.IsType<SpritePlacementProperties>(properties.SelectedObject);
            Assert.Equal("Sprite properties", editor.GetPaneTitle("Tile properties"));
            Assert.False(tileToolbar.Visible);
            Assert.Same(scene, sceneGrid.SelectedObject);
            Assert.Same(spriteLayer, Assert.IsType<ScenePropertyView>(layerGrid.SelectedObject).GetPropertyOwner(null));
            Assert.False(document.IsDirty);

            var originalScene = document.Definition;
            var emptyScene = document.AddDefinition();
            Application.DoEvents();
            Assert.Same(emptyScene, Assert.IsType<ScenePropertyView>(sceneGrid.SelectedObject).GetPropertyOwner(null));
            Assert.Null(layerGrid.SelectedObject);
            Assert.Null(properties.SelectedObject);
            Assert.Equal("Tile properties", selectionPane.Text);

            editor.SelectDefinition(originalScene);
            Application.DoEvents();
            Assert.Same(originalScene, Assert.IsType<ScenePropertyView>(sceneGrid.SelectedObject).GetPropertyOwner(null));
            Assert.Same(firstLayer, Assert.IsType<ScenePropertyView>(layerGrid.SelectedObject).GetPropertyOwner(null));
            Assert.IsType<TilePropertyAdapter>(properties.SelectedObject);
        });

    [Fact]
    public void SpriteCanvasDoubleClickFocusesDockedProperties() =>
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

            var selectionPane = Descendants(editor).OfType<PersistentDockContent>()
                .Single(pane => pane.Text == "Tile properties");
            selectionPane.Hide();
            Assert.False(editor.IsPaneVisible("Tile properties"));

            typeof(ScenePreviewControl).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 2, point.X, point.Y, 0)]);
            Application.DoEvents();

            Assert.True(editor.IsPaneVisible("Sprite properties"));
            var grid = Descendants(editor).OfType<PropertyGrid>().Single(grid => grid.SelectedObject is SpritePlacementProperties);
            Assert.Same(placement, ((SpritePlacementProperties)grid.SelectedObject!).PlacementDefinition);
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

    [Theory]
    [InlineData("NudgeX")]
    [InlineData("NudgeY")]
    [InlineData("ZOrder")]
    [InlineData("Rotation")]
    public void WholeNumberFieldsRestoreTheTemplateWhenCleared(string name)
    {
        var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "guard" };
        layer.Sprites.Add(placement);
        var template = new SpriteDefinition { Key = "guard", NudgeX = -7, NudgeY = 5, ZOrder = 6, Rotation = 12.5f };
        var view = new SpritePlacementProperties(document, layer, placement, template);
        var property = TypeDescriptor.GetProperties(view)[name]!;
        var inherited = property.GetValue(view);
        Assert.Throws<FormatException>(() => property.Converter.ConvertFromInvariantString("3.5"));
        Assert.Throws<FormatException>(() => property.Converter.ConvertFromInvariantString("0x04"));
        property.SetValue(view, property.Converter.ConvertFromInvariantString("-42"));
        Assert.True(view.CanInherit(name));
        property.SetValue(view, property.Converter.ConvertFromInvariantString(""));
        Assert.Equal(inherited, property.GetValue(view));
        Assert.Null(placement.Overrides);
        document.History.Undo();
        Assert.True(view.CanInherit(name));
    }

    [Fact]
    public void ExpandedFieldsPreserveSiblingCoordinatesAndInsets()
    {
        var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "guard", Position = new(4, 5) };
        layer.Sprites.Add(placement);
        var template = new SpriteDefinition { Key = "guard", AdjustCollisionArea = new CollisionAdjust(1, 2, 3, 4) };
        var view = new SpritePlacementProperties(document, layer, placement, template);
        var properties = TypeDescriptor.GetProperties(view);
        var position = properties[nameof(view.Position)]!;
        var context = new TilePropertyContext(view, position);
        var axes = position.Converter.GetProperties(context, view.Position)!;
        Assert.False(position.Converter.CanConvertFrom(context, typeof(string)));
        Assert.Equal(["X", "Y"], axes.Cast<PropertyDescriptor>().Select(field => field.Name));
        var coordinate = axes["Y"]!.Converter;
        Assert.Throws<FormatException>(() => coordinate.ConvertFromInvariantString("NaN"));
        Assert.Throws<FormatException>(() => coordinate.ConvertFromInvariantString("1e100"));
        var values = new System.Collections.Hashtable { ["X"] = null, ["Y"] = coordinate.ConvertFromInvariantString("-2.75") };
        position.SetValue(view, position.Converter.CreateInstance(context, values));
        Assert.Equal(new PointF(0, -2.75f), placement.Position);

        var insets = properties[nameof(view.AdjustCollisionArea)]!;
        context = new TilePropertyContext(view, insets);
        var edges = insets.Converter.GetProperties(context, view.AdjustCollisionArea!)!;
        Assert.False(insets.Converter.CanConvertFrom(context, typeof(string)));
        Assert.Equal(["Top", "Right", "Bottom", "Left"], edges.Cast<PropertyDescriptor>().Select(field => field.Name));
        Assert.Throws<FormatException>(() => edges["Top"]!.Converter.ConvertFromInvariantString("1.5"));
        values = new() { ["Top"] = 8, ["Right"] = 9, ["Bottom"] = 2, ["Left"] = 3 };
        insets.SetValue(view, insets.Converter.CreateInstance(context, values));
        values["Top"] = edges["Top"]!.Converter.ConvertFromInvariantString("");
        insets.SetValue(view, insets.Converter.CreateInstance(context, values));
        Assert.Equal(new CollisionAdjust(1, 2, 3, 9), view.AdjustCollisionArea);
        values["Right"] = null;
        insets.SetValue(view, insets.Converter.CreateInstance(context, values));
        Assert.Null(placement.Overrides);
        view.AdjustCollisionAreaByFrame = true;
        Assert.All(insets.Converter.GetProperties(context, view.AdjustCollisionArea!)!.Cast<PropertyDescriptor>(),
            edge => Assert.True(edge.IsReadOnly));
    }

    [Fact]
    public void AnimationAndCollisionChoicesPreserveInheritance()
    {
        var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        document.Definition.AnimationSources.Add(SceneAnimationSourceDefinition.Loose("walk", "walk.gani"));
        var template = new SpriteDefinition
        {
            Key = "guard",
            AnimationKey = "idle",
            StartAnimation = true,
            CollisionType = TileCollisionType.Trigger,
            AnimationSources = [SpriteAnimationSourceDefinition.Loose("idle", "idle.gani")]
        };
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "guard" };
        layer.Sprites.Add(placement);
        var view = new SpritePlacementProperties(document, layer, placement, template);
        var properties = TypeDescriptor.GetProperties(view);
        var key = properties[nameof(view.AnimationKey)]!;
        var context = new TilePropertyContext(view, key);
        Assert.True(key.Converter.GetStandardValuesExclusive(context));
        Assert.Equal([null, "idle", "walk"], key.Converter.GetStandardValues(context)!.Cast<string?>());
        view.AnimationKey = null;
        Assert.False(view.StartAnimation);
        Assert.Null(view.AnimationKey);
        document.History.Undo();
        Assert.True(view.StartAnimation);
        Assert.Equal("idle", view.AnimationKey);
        Assert.Equal(typeof(bool), properties[nameof(view.CollisionsEnabled)]!.PropertyType);
        Assert.True(view.CollisionsEnabled);
        view.CollisionsEnabled = false;
        Assert.False(view.CollisionsEnabled);
        view.ResetCollisionsEnabled();
        Assert.Null(placement.Overrides);
        template.CollisionType = TileCollisionType.None;
        Assert.False(view.CollisionsEnabled);
        template.CollisionsEnabled = true;
        Assert.True(view.CollisionsEnabled);
    }

    [Fact]
    public void AnimationOnlyPlacementGetsCollisionDefaultsWhenPlaybackStarts() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            WriteSpritePreviewAnimation(root, Color.Orange);
            string sheetPath = Path.Combine(root, "atlas.gts");
            var sheet = TilesheetDefinitionSerializer.Instance.Load(sheetPath);
            var insets = new CollisionAdjust(1, 2, 3, 4);
            sheet.Regions[0].CollisionType = TileCollisionType.Trigger;
            sheet.Regions[0].CollisionAdjust = insets;
            TilesheetDefinitionSerializer.Instance.Save(sheetPath, sheet);
            string path = Path.Combine(root, "walker.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, new SpriteDefinition
            {
                Key = "walker",
                AnimationKey = "walk",
                StartAnimation = true,
                AnimationSources = [SpriteAnimationSourceDefinition.Loose("walk", "walk.gani")]
            });
            var placement = editor.Document.PlaceTemplate(editor.Document.Definition.Layers[0],
                new(new AssetLocation(AssetTypes.SpriteDefinition, path), "walker"), PointF.Empty);
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            SpriteStructureTree(editor).SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            var view = Assert.Single(Descendants(editor).OfType<PropertyGrid>().Select(grid => grid.SelectedObject)
                .OfType<SpritePlacementProperties>());
            Assert.False(view.AdjustCollisionAreaByFrame);
            Assert.False(view.CollisionTypeByFrame);
            Assert.True(view.CollisionsEnabled);
            Assert.Equal(insets, view.AdjustCollisionArea);
            view.StartAnimation = false;
            Assert.False(view.CollisionsEnabled);
            Assert.Equal(CollisionAdjust.None, view.AdjustCollisionArea);
        });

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
