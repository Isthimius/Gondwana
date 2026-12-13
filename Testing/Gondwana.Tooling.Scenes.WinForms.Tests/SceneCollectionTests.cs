using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(nameof(SceneDefinition.SpriteSources), "Sprite sources", "rooster")]
    [InlineData(nameof(SceneDefinition.TilesheetSources), "Tilesheet sources", "beach")]
    [InlineData(nameof(SceneDefinition.AnimationSources), "Animation sources", "water.flow")]
    [InlineData(nameof(SceneDefinition.Layers), "Scene layers", "island.layer.0")]
    [InlineData(nameof(SceneDefinition.CollisionProfiles), "Collision profiles", "Hero")]
    [InlineData(nameof(SceneDefinition.CollisionGroups), "Collision groups", "Actors")]
    public void SceneCollectionsShowMemberIdentityCategoriesAndHelp(string fieldName, string title, string identifier) => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var scene = document.Definition;
        scene.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("rooster", "actors.gspr"));
        scene.TilesheetSources.Add(SceneTilesheetSourceDefinition.Packed("beach", "island.gaf", "terrain.gts"));
        scene.AnimationSources.Add(SceneAnimationSourceDefinition.Loose("water.flow", "waves.gani"));
        scene.Layers.Add(new() { ID = "island.layer.0" });
        scene.CollisionProfiles.Add(new() { Name = "Hero", CollisionGroup = "Actors" });
        scene.CollisionGroups.Add("Actors");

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

            dialog.Hide();
            return DialogResult.Cancel;
        });
        editor.EditValue(new TilePropertyContext(scene, field), service, field.GetValue(scene));
    });

    [Theory]
    [InlineData(DialogResult.OK)]
    [InlineData(DialogResult.Cancel)]
    public void CollisionGroupEditorKeepsNamesAsStringsAndTracksTheWholeEdit(DialogResult result) => RunSta(() =>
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
            var grid = Assert.Single(Descendants(dialog).OfType<PropertyGrid>());
            var list = Assert.Single(Descendants(dialog).OfType<ListBox>());
            var name = TypeDescriptor.GetProperties(grid.SelectedObject!)["Name"]!;
            name.SetValue(grid.SelectedObject, "Players");
            Descendants(dialog).OfType<Button>().Single(button => button.Name == "addButton").PerformClick();
            Assert.Equal("(unnamed group)", list.SelectedItem!.ToString());
            name.SetValue(grid.SelectedObject, "Rivals");
            list.ClearSelected();
            list.SelectedIndex = 0;
            Assert.Equal("Players", list.SelectedItem!.ToString());
            Assert.Contains(Descendants(dialog).OfType<Label>(), label => label.Text.Contains("Players"));
            var button = result == DialogResult.OK ? dialog.AcceptButton : dialog.CancelButton;
            button!.PerformClick();
            dialog.Hide();
            return result;
        });
        editor.EditValue(new TilePropertyContext(scene, field), service, scene.CollisionGroups);

        if (result == DialogResult.OK)
        {
            Assert.Equal(["Players", "Rivals"], scene.CollisionGroups);
            document.History.Undo();
        }

        Assert.Equal("Actors", Assert.Single(scene.CollisionGroups));
        Assert.False(document.IsDirty);
    });
}
