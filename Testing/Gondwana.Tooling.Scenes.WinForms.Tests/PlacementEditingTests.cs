using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void SpriteInstanceMenuKeepsOverrideEditingAtomic() =>
        WithResourceDropEditor((editor, unusedPreview, root) =>
        {
            var document = editor.Document;
            var layer = Assert.Single(document.Definition.Layers);
            var destination = document.AddLayer();
            var path = Path.Combine(root, "guard.gspr");
            var template = new SpriteDefinition { Key = "guard", RenderSize = new(20, 30), Rotation = 15f };
            SpriteDefinitionSerializer.Instance.Save(path, template);
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            SelectDropLayer(editor, layer);
            document.History.ResetSaved();

            document.PlaceTemplate(layer, new(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard"), PointF.Empty);
            Application.DoEvents();
            var placement = Assert.Single(layer.Sprites);
            Assert.Equal("guard", placement.TemplateKey);
            Assert.Null(placement.Overrides);
            Assert.Equal(new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard"),
                AuthoringResourceResolver.SceneSpriteSource(Assert.Single(document.Definition.SpriteSources), document.BaseDirectory));
            document.History.ResetSaved();

            foreach (bool apply in new[] { false, true })
            {
                var menu = OpenSpritePlacementMenu(editor, placement);
                var edit = menu.Items.Cast<ToolStripItem>().Single(candidate => candidate.Text == "Edit placement");

                InteractWithPlacementDialog(editor, edit, dialog =>
                {
                    Assert.Empty(Descendants(dialog).OfType<TabControl>());
                    var grid = Assert.Single(Descendants(dialog).OfType<PropertyGrid>());
                    var view = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
                    SelectPlacementProperty(grid, nameof(view.Visible));
                    var resetMenu = Assert.IsType<ContextMenuStrip>(grid.ContextMenuStrip);
                    resetMenu.Show(grid, new Point(10, 10));
                    resetMenu.Hide();
                    var reset = Assert.Single(resetMenu.Items.Cast<ToolStripItem>());
                    Assert.Equal("Reset to template", reset.Text);
                    Assert.False(reset.Enabled);
                    Assert.Contains("already inherits", reset.ToolTipText);

                    // An expanded Width child offers the same action for its
                    // owning RenderSize override, even when still inherited.
                    SelectPlacementProperty(grid, nameof(view.RenderSize));
                    var sizeRow = grid.SelectedGridItem!;
                    sizeRow.Expanded = true;
                    grid.SelectedGridItem = sizeRow.GridItems.Cast<GridItem>()
                        .Single(item => item.PropertyDescriptor?.Name == "Width");
                    resetMenu.Show(grid, new Point(10, 10));
                    resetMenu.Hide();
                    Assert.False(Assert.Single(resetMenu.Items.Cast<ToolStripItem>()).Enabled);

                    view.RenderSize = new Size(40, 50);
                    grid.Refresh();
                    SelectPlacementProperty(grid, nameof(view.RenderSize));
                    sizeRow = grid.SelectedGridItem!;
                    sizeRow.Expanded = true;
                    grid.SelectedGridItem = sizeRow.GridItems.Cast<GridItem>()
                        .Single(item => item.PropertyDescriptor?.Name == "Width");
                    resetMenu.Show(grid, new Point(10, 10));
                    resetMenu.Hide();
                    reset = Assert.Single(resetMenu.Items.Cast<ToolStripItem>());
                    Assert.True(reset.Enabled);
                    reset.PerformClick();
                    Assert.Equal(template.RenderSize, view.RenderSize);
                    Assert.False(view.CanInherit(nameof(view.RenderSize)));

                    SelectPlacementProperty(grid, nameof(view.Visible));
                    view.Visible = false;
                    Assert.True(view.CanInherit(nameof(view.Visible)));
                    resetMenu.Show(grid, new Point(10, 10));
                    resetMenu.Hide();
                    reset = Assert.Single(resetMenu.Items.Cast<ToolStripItem>());
                    Assert.True(reset.Enabled);
                    reset.PerformClick();
                    Assert.False(view.CanInherit(nameof(view.Visible)));
                    Assert.Equal(template.Visible, view.Visible);
                    view.Rotation = 45f;
                    grid.Refresh();
                    SelectPlacementProperty(grid, nameof(view.Rotation));
                    Application.DoEvents();
                    var adornment = Assert.IsType<SpritePlacementOverrideAdornment>(
                        SpritePlacementOverrideAdornment.For(grid));
                    Assert.True(adornment.TryGetResetButton(nameof(view.Rotation), out _));
                    Assert.Equal(template.RenderSize, view.RenderSize);
                    Assert.Equal(45f, view.Rotation);
                    view.Nickname = "sentry";
                    view.Position = new PointF(2.5f, 3);
                    view.Layer = destination.ID;
                    Descendants(dialog).OfType<Button>().Single(button => button.Text == (apply ? "Apply" : "Cancel")).PerformClick();
                });

                Application.DoEvents();

                if (!apply)
                {
                    Assert.Same(placement, Assert.Single(layer.Sprites));
                    Assert.Empty(destination.Sprites);
                    Assert.Null(placement.Nickname);
                    Assert.Equal(PointF.Empty, placement.Position);
                    Assert.Null(placement.Overrides);
                    Assert.False(document.IsDirty);
                    Assert.False(document.History.CanUndo);
                }
            }

            Assert.Empty(layer.Sprites);
            Assert.Same(placement, Assert.Single(destination.Sprites));
            Assert.Equal("guard", placement.TemplateKey);
            Assert.Equal("sentry", placement.Nickname);
            Assert.Equal(new PointF(2.5f, 3), placement.Position);
            Assert.Equal(45f, placement.Overrides!.Rotation);
            Assert.Equal(15f, SpriteDefinitionSerializer.Instance.Load(path).Rotation);
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(placement, Assert.Single(layer.Sprites));
            Assert.Empty(destination.Sprites);
            Assert.Null(placement.Overrides);
            Assert.Null(placement.Nickname);
            Assert.Equal(PointF.Empty, placement.Position);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
        });

    [Fact]
    public void SpritePropertyGridFollowsPlacementLayerMovesUndoRedoAndModalChanges() =>
        WithResourceDropEditor((editor, unusedPreview, root) =>
        {
            var document = editor.Document;
            var originalLayer = Assert.Single(document.Definition.Layers);
            var destination = document.AddLayer();
            var source = PreparePlacementSource(editor, root);
            var placement = document.PlaceTemplate(originalLayer, source, new PointF(2, 3));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var structure = SpriteStructureTree(editor);
            structure.SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            var grid = Descendants(editor).OfType<PropertyGrid>()
                .Single(candidate => candidate.SelectedObject is SpritePlacementProperties);
            var original = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.Equal(originalLayer.ID, original.Layer);

            original.Layer = destination.ID;
            Application.DoEvents();
            var moved = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            // An edit through this adapter updates its owning layer in place.
            Assert.Same(original, moved);
            Assert.Equal(destination.ID, moved.Layer);
            Assert.Same(placement, Assert.Single(destination.Sprites));

            moved.Rotation = 33f;
            Application.DoEvents();
            Assert.Equal(33f, placement.Overrides!.Rotation);

            document.History.Undo(); // Rotation override
            document.History.Undo(); // Layer move
            Application.DoEvents();
            Assert.Same(placement, Assert.Single(originalLayer.Sprites));
            var undone = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.NotSame(moved, undone);
            Assert.Equal(originalLayer.ID, undone.Layer);

            document.History.Redo();
            Application.DoEvents();
            Assert.Same(placement, Assert.Single(destination.Sprites));
            var redone = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.NotSame(undone, redone);
            Assert.Equal(destination.ID, redone.Layer);

            // Modal Apply must also replace a cached adapter with an outdated owning layer.
            var menu = OpenSpritePlacementMenu(editor, placement);
            var edit = menu.Items.Cast<ToolStripItem>().Single(item => item.Text == "Edit placement");
            InteractWithPlacementDialog(editor, edit, dialog =>
            {
                var modal = Assert.Single(Descendants(dialog).OfType<PropertyGrid>());
                var model = Assert.IsType<SpritePlacementProperties>(modal.SelectedObject);
                model.Layer = originalLayer.ID;
                Descendants(dialog).OfType<Button>().Single(button => button.Text == "Apply").PerformClick();
            });

            Application.DoEvents();
            Assert.Same(placement, Assert.Single(originalLayer.Sprites));
            var updated = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.Equal(originalLayer.ID, updated.Layer);
            updated.Rotation = 8f;
            Assert.Equal(8f, placement.Overrides!.Rotation);
        });

    [Fact]
    public void MissingTemplateKeepsPlacementAndReportsItsUnresolvedIdentity() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var layer = Assert.Single(document.Definition.Layers);
            var path = Path.Combine(root, "missing.gspr");
            var placement = document.PlaceTemplate(layer,
                new(new AssetLocation(AssetTypes.SpriteDefinition, path), "missing.guard"), new(2, 3));
            document.History.ResetSaved();
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            Assert.Same(placement, Assert.Single(layer.Sprites));
            Assert.Equal("missing.guard", placement.TemplateKey);
            Assert.Null(placement.Overrides);
            Assert.Contains("missing", preview.SpriteStatus, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Missing GSPR template 'missing.guard'", Descendants(editor).OfType<ValidationTextBox>().Single().Text);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
        });

    private static ContextMenuStrip OpenSpritePlacementMenu(SceneEditorControl editor, SpritePlacementDefinition placement)
    {
        var tree = SpriteStructureTree(editor);
        tree.SelectedNode = SpriteStructureNode(editor, placement);
        var menu = tree.ContextMenuStrip!;
        menu.Show(tree, new Point(10, 10));
        menu.Hide();
        return menu;
    }

    private static TreeView SpriteStructureTree(SceneEditorControl editor) => Descendants(editor).OfType<TreeView>()
        .Single(tree => tree.Nodes.Count > 0 && tree.Nodes[0].Tag is SceneDefinition);

    private static TreeNode SpriteStructureNode(SceneEditorControl editor, SpritePlacementDefinition placement) =>
        SpriteStructureTree(editor).Nodes[0].Nodes.Cast<TreeNode>().SelectMany(layer => layer.Nodes.Cast<TreeNode>())
            .Single(node => ReferenceEquals(node.Tag?.GetType().GetProperty("Placement")?.GetValue(node.Tag), placement));

    private static void InteractWithPlacementDialog(SceneEditorControl editor, ToolStripItem edit, Action<Form> interact)
    {
        Exception? failure = null;
        editor.BeginInvoke(() =>
        {
            var dialog = Application.OpenForms.Cast<Form>().Single(form => form.Text.StartsWith("Sprite placement —", StringComparison.Ordinal));

            try
            {
                interact(dialog);
            }
            catch (Exception error)
            {
                failure = error;
                dialog.Close();
            }
        });

        edit.PerformClick();
        Assert.Null(failure);
    }

    private static void SelectPlacementProperty(PropertyGrid grid, string name)
    {
        var root = grid.SelectedGridItem!;

        while (root.Parent is { } parent)
            root = parent;

        grid.SelectedGridItem = Descendants(root).Single(item => item.PropertyDescriptor?.Name == name);

        static IEnumerable<GridItem> Descendants(GridItem parent)
        {
            foreach (GridItem item in parent.GridItems)
            {
                yield return item;

                foreach (var child in Descendants(item))
                    yield return child;
            }
        }
    }
}
