using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SpriteSourcePlaceUsesThePreviewGhostAndCommitsOneUndoableInstance(bool snap, bool visible) =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            var address = PreparePlacementSource(editor, root, visible);
            SelectDropLayer(editor, layer);
            SelectSpriteSourceForPlacement(editor, address.Member!);
            document.History.ResetSaved();
            var place = Tool(editor, "Place", "GscnSpriteSourcesToolbar");
            Assert.True(place.Enabled);
            place.PerformClick();
            Assert.True(preview.HasSpritePlacement);
            Assert.Empty(layer.Sprites);
            Assert.False(document.IsDirty);

            preview.SetZoom(1f);
            var requested = new PointF(2.25f, 3.5f);
            var point = SpriteClient(preview, SpriteProjection(preview, layer).GridToWorldPx(requested));
            Assert.True(preview.ClientRectangle.Contains(point));
            InvokeSpritePlacementPointer(preview, "HoverSpritePlacement", point, snap);
            var ghost = ((SceneSpriteVisual Visual, PointF Position))typeof(ScenePreviewControl)
                .GetField("_spriteGhost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(preview)!;
            var expected = snap ? new PointF(2, 4) : requested;
            Assert.Equal(expected, ghost.Position);
            Assert.Empty(layer.Sprites);
            Assert.False(document.IsDirty);

            InvokeSpritePlacementPointer(preview, "RequestSpritePlacement", point, snap);
            Application.DoEvents();
            var placement = Assert.Single(layer.Sprites);
            Assert.Equal("guard", placement.TemplateKey);
            Assert.NotEqual(Guid.Empty, placement.Id);
            Assert.Equal(expected, placement.Position);
            Assert.False(preview.HasSpritePlacement);
            Assert.False(preview.HasGesture);
            Assert.Empty(layer.Tiles);
            Assert.Same(SpriteStructureNode(editor, placement), SpriteStructureTree(editor).SelectedNode);
            Assert.True(document.IsDirty);
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(layer.Sprites);
            Assert.Single(document.Definition.SpriteSources);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
        });

    [Fact]
    public void SpriteSourcePlacementCancelsOnEscapeLayerSwitchIncomingDragAndSourceRevisionChange() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var first = document.Definition.Layers[0];
            var second = document.AddLayer();
            var address = PreparePlacementSource(editor, root);
            SelectDropLayer(editor, first);
            SelectSpriteSourceForPlacement(editor, "guard");
            document.History.ResetSaved();
            var place = Tool(editor, "Place", "GscnSpriteSourcesToolbar");
            place.PerformClick();
            Assert.True(preview.HasSpritePlacement);
            var shortcut = typeof(SceneEditorControl).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Assert.True((bool)shortcut.Invoke(editor, [new Message(), Keys.Escape])!);
            Assert.False(preview.HasSpritePlacement);
            Assert.Empty(first.Sprites);
            Assert.False(document.IsDirty);

            place.PerformClick();
            Assert.True(preview.HasSpritePlacement);
            SelectDropLayer(editor, second);
            Assert.False(preview.HasSpritePlacement);
            Assert.Empty(second.Sprites);
            Assert.False(document.IsDirty);

            SelectDropLayer(editor, first);
            place.PerformClick();
            Assert.True(preview.HasSpritePlacement);
            preview.SetZoom(1);
            var point = SpriteClient(preview, SpriteProjection(preview, first).GridToWorldPx(new PointF(2, 3)));
            var drag = SceneDragAt(preview, ResourceDragData.CreateSavedTemplateSource(address), point);
            RaiseSceneDrag(preview, "Enter", drag);
            Assert.False(preview.HasSpritePlacement);
            Assert.Equal(DragDropEffects.Copy, drag.Effect);
            Assert.Empty(first.Sprites);
            Assert.False(document.IsDirty);
            RaiseSceneDrag(preview, "Leave", EventArgs.Empty);

            place.PerformClick();
            Assert.True(preview.HasSpritePlacement);
            File.AppendAllText(address.Location.Path, " ");
            preview.SetZoom(1);
            ClickPreview(preview, point);
            Application.DoEvents();
            Assert.False(preview.HasSpritePlacement);
            Assert.Empty(first.Sprites);
            Assert.Empty(first.Tiles);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
        });

    [Fact]
    public void SpriteStructureSynchronizesSelectionAndKeepsHiddenMissingInstancesEditable() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var first = document.Definition.Layers[0];
            var second = document.AddLayer();
            second.Visible = false;
            var address = PreparePlacementSource(editor, root);
            var visible = document.PlaceTemplate(first, address, new(2, 2));
            visible.Nickname = "gate guard";
            var missing = document.PlaceTemplate(second,
                new(new AssetLocation(AssetTypes.SpriteDefinition, Path.Combine(root, "missing.gspr")), "missing.guard"),
                new(2.25f, 4.5f));
            missing.Overrides = new() { Visible = false, AnimationKey = null, Rotation = 0 };
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();
            SelectDropLayer(editor, second);
            preview.SetZoom(1);
            var anchor = SpriteProjection(preview, first).GridToWorldPx(visible.Position);
            ClickPreview(preview, SpriteClient(preview, new(anchor.X + 16, anchor.Y + 22)));
            var structure = SpriteStructureTree(editor);
            Assert.Same(SpriteStructureNode(editor, visible), structure.SelectedNode);
            Assert.Same(first, typeof(SceneEditorControl).GetField("_selectedLayer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor));
            Assert.Contains("gate guard", structure.SelectedNode!.Text);
            Assert.Contains("guard", structure.SelectedNode.Text);
            Assert.False(document.IsDirty);

            structure.SelectedNode = SpriteStructureNode(editor, missing);
            Assert.Same(second, typeof(SceneEditorControl).GetField("_selectedLayer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor));
            Assert.Contains("2.25", structure.SelectedNode!.Text);
            structure.SelectedNode.Checked = true;
            Assert.False(structure.SelectedNode.Checked);
            Assert.False(second.Visible);
            Assert.False(document.IsDirty);

            var menu = OpenSpritePlacementMenu(editor, missing);
            Assert.Equal(["Edit placement", "Duplicate placement", "Remove placement", "Select template source"],
                menu.Items.OfType<ToolStripMenuItem>().Select(item => item.Text));
            menu.Items.Cast<ToolStripItem>().Single(item => item.Text == "Duplicate placement").PerformClick();
            Application.DoEvents();
            var duplicate = Assert.Single(second.Sprites, item => !ReferenceEquals(item, missing));
            Assert.NotEqual(missing.Id, duplicate.Id);
            Assert.Equal(new PointF(3.25f, 5.5f), duplicate.Position);
            Assert.NotSame(missing.Overrides, duplicate.Overrides);
            Assert.True(duplicate.Overrides!.AnimationKeySpecified);
            Assert.False(duplicate.Overrides.Visible);
            Assert.Equal(0f, duplicate.Overrides.Rotation);
            Assert.Same(SpriteStructureNode(editor, duplicate), structure.SelectedNode);

            menu = OpenSpritePlacementMenu(editor, duplicate);
            menu.Items.Cast<ToolStripItem>().Single(item => item.Text == "Select template source").PerformClick();
            var sources = Descendants(editor).OfType<TreeView>().Single(tree => tree.Name == "SpriteSources");
            Assert.Contains("missing.guard", sources.SelectedNode!.Text);
            menu = OpenSpritePlacementMenu(editor, duplicate);
            menu.Items.Cast<ToolStripItem>().Single(item => item.Text == "Remove placement").PerformClick();
            Application.DoEvents();
            Assert.Same(missing, Assert.Single(second.Sprites));
            Assert.Equal(2, document.Definition.SpriteSources.Count);
            document.History.Undo();
            Assert.Contains(duplicate, second.Sprites);
            document.History.Undo();
            Assert.Same(missing, Assert.Single(second.Sprites));
            Assert.Equal(2, document.Definition.SpriteSources.Count);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
        });

    private static ResourceAddress PreparePlacementSource(SceneEditorControl editor, string root, bool visible = true)
    {
        var document = editor.Document;
        var layer = document.Definition.Layers[0];
        layer.Columns = 12;
        layer.Rows = 12;
        layer.TileWidth = 32;
        layer.TileHeight = 32;
        var path = Path.Combine(root, "guard.gspr");
        SpriteDefinitionSerializer.Instance.Save(path, new() { Key = "guard", Visible = visible, RenderSize = new(20, 20) });
        var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard");
        document.AddSpriteSource(address);
        editor.InvalidateSpriteOwners(reloadSaved: true);
        Application.DoEvents();
        return address;
    }

    private static void SelectSpriteSourceForPlacement(SceneEditorControl editor, string key)
    {
        typeof(SceneEditorControl).GetMethod("SelectSpriteSource", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, [key]);
        Application.DoEvents();
    }

    private static void InvokeSpritePlacementPointer(ScenePreviewControl preview, string method, Point point, bool snap) =>
        typeof(ScenePreviewControl).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(preview, [point, snap]);
}
