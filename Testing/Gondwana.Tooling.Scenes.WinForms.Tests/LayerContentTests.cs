using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(true, DialogResult.OK)]
    [InlineData(true, DialogResult.Cancel)]
    [InlineData(false, DialogResult.OK)]
    [InlineData(false, DialogResult.Cancel)]
    public void LayerCollectionsShowPlacementIdentityAndTrackMemberChanges(bool sprites, DialogResult result) => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var id = Guid.NewGuid();
        var tile = new SceneLayerTileDefinition { Id = id, Nickname = "lookout" };
        var sprite = new SpritePlacementDefinition { Id = id, Nickname = "lookout", TemplateKey = "guard" };
        layer.Tiles.Add(tile);
        layer.Sprites.Add(sprite);
        document.Definition.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("guard", "actors.gspr"));
        document.Definition.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("scout", "actors.gspr"));
        var view = new ScenePropertyView(document, layer);
        var field = view.GetProperties()[sprites ? "Sprites" : "Tiles"]!;
        var editor = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
        var service = new CollectionDialogService(dialog =>
        {
            dialog.Show();
            Application.DoEvents();
            var grid = Assert.Single(Descendants(dialog).OfType<PropertyGrid>());
            Assert.True(grid.HelpVisible);
            Assert.Equal(PropertySort.Categorized, grid.PropertySort);
            var list = Assert.Single(Descendants(dialog).OfType<ListBox>());
            Assert.Contains("lookout", list.Items[0]!.ToString());
            Assert.Contains(id.ToString(), list.Items[0]!.ToString());
            var member = grid.SelectedObject!;
            var properties = TypeDescriptor.GetProperties(member);
            foreach (PropertyDescriptor property in properties)
            {
                if (property.IsBrowsable)
                {
                    Assert.NotEqual("Misc", property.Category);
                    Assert.False(string.IsNullOrWhiteSpace(property.Description), property.Name);
                }
            }

            if (sprites)
            {
                Assert.Null(properties["Overrides"]);
                Assert.Equal("Overrides", properties["ZOrder"]!.Category);
                properties["ZOrder"]!.SetValue(member, 42);
                properties["RenderSize"]!.SetValue(member, new Size(32, 48));
                grid.Refresh();
                SelectPlacementProperty(grid, "RenderSize");
                var size = grid.SelectedGridItem!;
                size.Expanded = true;
                grid.SelectedGridItem = size.GridItems.Cast<GridItem>().Single(item => item.PropertyDescriptor?.Name == "Width");
                var menu = Assert.IsType<ContextMenuStrip>(grid.ContextMenuStrip);
                menu.Show(grid, new Point(10, 10));
                menu.Hide();
                var reset = Assert.Single(menu.Items.Cast<ToolStripItem>());
                Assert.True(reset.Enabled);
                reset.PerformClick();
                Assert.Null(sprite.Overrides!.RenderSize);
                Assert.Equal(42, sprite.Overrides.ZOrder);

                var template = properties["TemplateKey"]!;
                Assert.False(template.IsReadOnly);
                var context = new TilePropertyContext(member, template);
                Assert.Equal(new[] { "guard", "scout" }, template.Converter.GetStandardValues(context)!.Cast<string>());
                template.SetValue(member, "scout");
            }
            else
            {
                Assert.Equal("Animation", properties["StartAnimation"]!.Category);
                Assert.Equal("Collision", properties["CollisionType"]!.Category);
            }

            properties["Nickname"]!.SetValue(member, "north");
            Assert.Contains("north", list.Items[0]!.ToString());
            dialog.Hide();
            return result;
        });
        editor.EditValue(new TilePropertyContext(layer, field), service, field.GetValue(layer));

        if (result == DialogResult.OK)
        {
            Assert.Equal("north", sprites ? sprite.Nickname : tile.Nickname);
            if (sprites)
            {
                Assert.Equal("scout", sprite.TemplateKey);
                Assert.Equal(42, sprite.Overrides!.ZOrder);
            }

            document.History.Undo();
        }

        Assert.Equal("lookout", tile.Nickname);
        Assert.Equal("lookout", sprite.Nickname);
        Assert.Equal("guard", sprite.TemplateKey);
        Assert.Null(sprite.Overrides);
    });

    [Fact]
    public void LayerAnimationsIncludeEffectiveAssignmentsOnlyOnTheSelectedLayer() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            var document = editor.Document;
            var address = PreparePlacementSource(editor, root);
            SpriteDefinitionSerializer.Instance.Save(address.Location.Path,
                new() { Key = "guard", AnimationKey = "idle" });
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            var layer = document.Definition.Layers[0];
            layer.Tiles.Add(new() { AnimationKey = "water", Nickname = "shore", X = 2, Y = 3 });
            layer.Sprites.Add(new() { TemplateKey = "guard", Nickname = "patrol" });
            layer.Sprites.Add(new() { TemplateKey = "guard", Overrides = new() { AnimationKey = "run" } });
            layer.Sprites.Add(new() { TemplateKey = "guard", Overrides = new() { AnimationKey = null } });
            document.AddLayer().Tiles.Add(new() { AnimationKey = "other" });

            var view = new ScenePropertyView(document, layer, editor);
            var properties = view.GetProperties([BrowsableAttribute.Yes]);
            Assert.Equal(new[] { "Tiles", "Animations", "Sprites" }, properties.Cast<PropertyDescriptor>()
                .Where(property => property.Category == "Content").Select(property => property.Name));
            var field = properties["Animations"]!;
            var animations = Assert.IsType<LayerAnimations>(field.GetValue(view.GetPropertyOwner(field)));
            var rows = animations.Assignments().ToArray();
            Assert.Equal(new[] { "water", "idle", "run" }, rows.Select(row => row.Animation));
            Assert.Equal(new PointF(2, 3), rows[0].Position);
            Assert.Equal("patrol", rows[1].Nickname);
            Assert.Null(new ScenePropertyView(document, document.Definition).GetProperties()["Animations"]);
        });

    private sealed class CollectionDialogService(Func<Form, DialogResult> show) : IServiceProvider, IWindowsFormsEditorService
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public DialogResult ShowDialog(Form dialog) => show(dialog);
        public void CloseDropDown() { }
        public void DropDownControl(Control? control) { }
    }
}
