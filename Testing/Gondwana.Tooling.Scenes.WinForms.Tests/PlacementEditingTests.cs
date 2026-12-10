using System.ComponentModel;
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
        WithResourceDropEditor((editor, _, root) =>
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
                    var tabs = Descendants(dialog).OfType<TabControl>().Single();
                    Assert.Equal(["Placement", "Overrides", "Effective configuration"], tabs.TabPages.Cast<TabPage>().Select(page => page.Text));
                    tabs.SelectedIndex = 1;
                    var settings = tabs.TabPages[1].Controls.OfType<PropertyGrid>().Single();
                    var overrides = Assert.IsType<SpriteOverrideDefinition>(settings.SelectedObject);
                    overrides.Visible = false;
                    settings.Refresh();
                    SelectPlacementProperty(settings, nameof(overrides.Visible));
                    Descendants(dialog).OfType<Button>().Single(button => button.Text == "Inherit selected property").PerformClick();
                    Assert.Null(overrides.Visible);
                    overrides.Rotation = 45f;
                    tabs.SelectedIndex = 2;
                    var effective = tabs.TabPages[2].Controls.OfType<PropertyGrid>().Single();
                    Assert.False(effective.Enabled);
                    var values = Assert.IsType<SpriteConfigurationDefinition>(effective.SelectedObject);
                    Assert.Equal(template.Visible, values.Visible);
                    Assert.Equal(template.RenderSize, values.RenderSize);
                    Assert.Equal(45f, values.Rotation);
                    tabs.SelectedIndex = 0;
                    var location = tabs.TabPages[0].Controls.OfType<PropertyGrid>().Single().SelectedObject;
                    TypeDescriptor.GetProperties(location)["Nickname"]!.SetValue(location, "sentry");
                    TypeDescriptor.GetProperties(location)["Position"]!.SetValue(location, new PointF(2.5f, 3));
                    tabs.TabPages[0].Controls.OfType<ComboBox>().Single().SelectedItem = destination;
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

        grid.SelectedGridItem = root.GridItems.Cast<GridItem>().Single(item => item.PropertyDescriptor?.Name == name);
    }
}
