using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovingATilesCollectionEntryPreservesUniqueCellIds(bool customId) => RunSta(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gscn");

        try
        {
            using var document = SceneDocument.Create(Path.GetDirectoryName(path)!);
            var layer = document.AddLayer();
            var tile = document.GetOrCreateTile(layer, 0, 0);

            if (customId)
                tile.Id = Guid.NewGuid();

            Guid before = tile.Id;
            var field = new ScenePropertyView(document, layer).GetProperties()[nameof(layer.Tiles)]!;
            var editor = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
            var dialogService = new CollectionDialogService(dialog =>
            {
                dialog.Show();
                Application.DoEvents();
                var member = Assert.Single(Descendants(dialog).OfType<PropertyGrid>()).SelectedObject!;
                TypeDescriptor.GetProperties(member)[nameof(tile.X)]!.SetValue(member, 1);
                dialog.Hide();
                return DialogResult.OK;
            });
            editor.EditValue(new TilePropertyContext(layer, field), dialogService, layer.Tiles);
            Guid moved = customId ? before : layer.GetDefaultTileId(1, 0);
            Assert.Equal((1, moved), (tile.X, tile.Id));
            document.History.Undo();
            Assert.Equal((0, before), (tile.X, tile.Id));
            document.History.Redo();
            document.Save(path);
            using var reopened = SceneDocument.Open(path);
            using var scene = SceneDefinitionSerializer.Instance.ToScene(reopened.Definition);
            var restored = Assert.Single(scene.SceneLayers);
            Assert.Equal(layer.GetDefaultTileId(0, 0), restored[0, 0]!.Id);
            Assert.Equal(moved, restored[1, 0]!.Id);
            Assert.Equal(layer.Columns * layer.Rows, restored.Select(cell => cell.Id).Distinct().Count());
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Theory]
    [InlineData(nameof(SceneDefinition.SpriteSources), "Sprite sources", "rooster")]
    [InlineData(nameof(SceneDefinition.TilesheetSources), "Tilesheet sources", "beach")]
    [InlineData(nameof(SceneDefinition.AnimationSources), "Animation sources", "water.flow")]
    [InlineData(nameof(SceneDefinition.Layers), "Scene layers", "island.layer.0")]
    public void SceneCollectionsShowMemberIdentityCategoriesAndHelp(string fieldName, string title, string identifier) => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var scene = document.Definition;
        scene.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("rooster", "actors.gspr"));
        scene.TilesheetSources.Add(SceneTilesheetSourceDefinition.Packed("beach", "island.gaf", "terrain.gts"));
        scene.AnimationSources.Add(SceneAnimationSourceDefinition.Loose("water.flow", "waves.gani"));
        scene.Layers.Add(new() { ID = "island.layer.0" });

        var field = new ScenePropertyView(document, scene).GetProperties()[fieldName]!;
        var editor = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
        var service = new CollectionDialogService(dialog =>
        {
            dialog.Show();
            Application.DoEvents();
            Assert.Equal(title, dialog.Text);
            var list = Assert.Single(Descendants(dialog).OfType<ListBox>());
            Assert.Equal(identifier, list.SelectedItem!.ToString());
            var heading = Assert.Single(Descendants(dialog).OfType<Label>(), label => label.Name == "propertiesLabel");
            Assert.Contains(identifier, heading.Text);

            var grid = Assert.Single(Descendants(dialog).OfType<PropertyGrid>());
            Assert.True(grid.HelpVisible);
            Assert.Equal(PropertySort.Categorized, grid.PropertySort);
            var fields = TypeDescriptor.GetProperties(grid.SelectedObject!, [BrowsableAttribute.Yes]);
            Assert.Contains(fields.Cast<PropertyDescriptor>(), property => property.Category == "Identity");

            foreach (PropertyDescriptor property in fields)
            {
                Assert.NotEqual("Misc", property.Category);
                Assert.False(string.IsNullOrWhiteSpace(property.Description), property.Name);
            }

            if (fieldName.EndsWith("Sources", StringComparison.Ordinal))
            {
                Assert.True(field.IsReadOnly);
                Assert.All(fields.Cast<PropertyDescriptor>(), property => Assert.True(property.IsReadOnly));
                Assert.False(document.History.InTransaction);
                SelectPlacementProperty(grid, fields.Cast<PropertyDescriptor>().Single(p => p.Category == "Identity").Name);
                var copy = Descendants(dialog).OfType<TextBox>().Single(box => box.AccessibleName == "Selected property value");
                Assert.True(copy.ReadOnly);
                Assert.Equal(identifier, copy.Text);
            }

            dialog.Hide();
            return DialogResult.Cancel;
        });
        editor.EditValue(new TilePropertyContext(scene, field), service, field.GetValue(scene));
    });

    [Theory]
    [InlineData("Tiles", DialogResult.OK)]
    [InlineData("Tiles", DialogResult.Cancel)]
    [InlineData("Sprites", DialogResult.OK)]
    [InlineData("Sprites", DialogResult.Cancel)]
    public void NestedLayerCollectionsUseThePlacementEditorAndOuterHistory(string name, DialogResult result) => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var id = Guid.NewGuid();
        layer.Tiles.Add(new() { Id = id, Nickname = "north" });
        layer.Sprites.Add(new() { Id = id, Nickname = "north", TemplateKey = "guard" });
        document.History.ResetSaved();
        var field = new ScenePropertyView(document, document.Definition).GetProperties()[nameof(SceneDefinition.Layers)]!;
        var editor = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
        var outer = new CollectionDialogService(dialog =>
        {
            dialog.Show();
            Application.DoEvents();
            var member = Assert.Single(Descendants(dialog).OfType<PropertyGrid>()).SelectedObject!;
            var nested = TypeDescriptor.GetProperties(member)[name]!;
            var child = Assert.IsAssignableFrom<UITypeEditor>(nested.GetEditor(typeof(UITypeEditor)));
            var inner = new CollectionDialogService(details =>
            {
                details.Show();
                Application.DoEvents();
                var grid = Assert.Single(Descendants(details).OfType<PropertyGrid>());
                Assert.True(grid.HelpVisible);
                var label = Assert.Single(Descendants(details).OfType<ListBox>()).SelectedItem!.ToString();
                Assert.Contains("north", label);
                Assert.Contains(id.ToString(), label);
                Assert.Contains(Descendants(details).OfType<Label>(), heading => heading.Text.Contains(id.ToString()));
                var nickname = TypeDescriptor.GetProperties(grid.SelectedObject!)["Nickname"]!;
                Assert.False(string.IsNullOrWhiteSpace(nickname.Description));
                nickname.SetValue(grid.SelectedObject, "south");
                details.Hide();
                return DialogResult.OK;
            });
            var value = nested.GetValue(member);
            var updated = child.EditValue(new TilePropertyContext(layer, nested), inner, value);
            Assert.NotSame(value, updated);
            nested.SetValue(member, updated);
            dialog.Hide();
            return result;
        });
        editor.EditValue(new TilePropertyContext(document.Definition, field), outer, document.Definition.Layers);
        Assert.Same(layer, Assert.Single(document.Definition.Layers));

        if (result == DialogResult.OK)
        {
            Assert.Equal("south", name == "Tiles" ? layer.Tiles[0].Nickname : layer.Sprites[0].Nickname);
            document.History.Undo();
        }

        Assert.Equal("north", layer.Tiles[0].Nickname);
        Assert.Equal("north", layer.Sprites[0].Nickname);
        Assert.False(document.IsDirty);
    });

    [Theory]
    [InlineData(DialogResult.OK)]
    [InlineData(DialogResult.Cancel)]
    public void CollisionGroupEditorProtectsDefaultsAndTracksTheWholeEdit(DialogResult result) => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var scene = document.Definition;
        scene.CollisionGroups.Add("Actors");
        document.History.ResetSaved();
        var field = new ScenePropertyView(document, scene).GetProperties()[nameof(scene.CollisionGroups)]!;
        var editor = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
        var service = new CollectionDialogService(dialog =>
        {
            dialog.Show();
            Application.DoEvents();
            var list = Descendants(dialog).OfType<ListBox>().Single(box => box.AccessibleName == "Members");
            var name = Descendants(dialog).OfType<TextBox>().Single(box => box.AccessibleName == "Name");
            var add = Descendants(dialog).OfType<Button>().Single(button => button.Text == "Add");
            Assert.Equal(4, list.Items.Count);
            Assert.True(name.ReadOnly);
            add.PerformClick();
            name.Text = " actors ";
            add.PerformClick();
            Assert.Contains(Descendants(dialog).OfType<Label>(), label => label.Text.Contains("already in use"));
            name.Text = " Players ";
            add.PerformClick();
            name.Text = "Rivals";
            list.SelectedIndex = 4;
            Assert.Equal("Players · Custom", list.SelectedItem!.ToString());
            Assert.Contains(Descendants(dialog).OfType<Label>(), label => label.Text.Contains("Players"));
            var button = result == DialogResult.OK ? dialog.AcceptButton : dialog.CancelButton;
            button!.PerformClick();
            dialog.Hide();
            return result;
        });
        editor.EditValue(new TilePropertyContext(scene, field), service, scene.CollisionGroups);

        if (result == DialogResult.OK)
        {
            Assert.Equal(["Actors", "Players", "Rivals"], scene.CollisionGroups);
            document.History.Undo();
        }

        Assert.Equal("Actors", Assert.Single(scene.CollisionGroups));
        Assert.False(document.IsDirty);
    });

    [Fact]
    public void AssignmentsOfferOnlySceneProfilesAndPreserveDefaultAndInheritance() => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        document.Definition.CollisionProfiles.Add(new() { Name = "Rival", CollisionGroup = "Actors" });
        var view = new ScenePropertyView(document, layer);
        var layerField = view.GetProperties()["DefaultTileCollisionProfile"]!;
        Assert.True(layerField.Converter.GetStandardValuesExclusive());
        Assert.Contains("Rival", layerField.Converter.GetStandardValues()!.Cast<string>());

        var tile = new TilePropertyAdapter(document, layer, 0, 0, () => { });
        var field = TypeDescriptor.GetProperties(tile)["CollisionProfileName"]!;
        var context = new TilePropertyContext(tile, field);
        Assert.True(field.Converter.GetStandardValuesExclusive(context));
        Assert.Equal("Use layer default (World)", field.Converter.ConvertToString(context, tile.CollisionProfileName));
        tile.CollisionProfileName = "Rival";
        field.SetValue(tile, field.Converter.GetStandardValues(context)![0]);
        Assert.Null(tile.CollisionProfileName);
        layer.DefaultTileCollisionProfile = "Sensor";
        Assert.Equal("Use layer default (Sensor)", field.Converter.ConvertToString(context, tile.CollisionProfileName));

        var placement = new SpritePlacementDefinition { TemplateKey = "guard" };
        layer.Sprites.Add(placement);
        var sprite = new SpritePlacementProperties(document, layer, placement, new() { Key = "guard", CollisionProfileName = "Missing" });
        field = TypeDescriptor.GetProperties(sprite)["CollisionProfileName"]!;
        context = new TilePropertyContext(sprite, field);
        Assert.Equal("Missing", field.GetValue(sprite));
        Assert.True(field.Converter.GetStandardValuesExclusive(context));
        var names = field.Converter.GetStandardValues(context)!.Cast<string>().ToArray();
        Assert.Contains("Rival", names);
        Assert.DoesNotContain("Missing", names);
        field.SetValue(sprite, names[0]);
        Assert.True(placement.Overrides!.CollisionProfileNameSpecified);
        Assert.Null(placement.Overrides.CollisionProfileName);
        Assert.True(field.CanResetValue(sprite));
        field.ResetValue(sprite);
        Assert.Null(placement.Overrides);
        Assert.Equal("Missing", field.GetValue(sprite));
    });
}
