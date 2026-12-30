using System.ComponentModel;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void PreviewAppliesOneProfileToThePathReachabilityAndCellCostsWithoutEditingTheMap() =>
        WithPaintingEditor((editor, preview, _, root) =>
        {
            var document = editor.Document;
            var layer = editor.Definition.Layers[0];
            var water = new Point(3, 3);
            document.EditTile(layer, water.X, water.Y, "Add water", tile =>
            {
                tile.Navigation = new() { Terrain = "Water" };
            });

            var rules = new SceneNavigationRules(document);
            var infantry = rules.Add("Infantry");
            var swimmer = rules.Add("Swimmer");
            rules.SetRule(infantry, "Water", blocked: true);
            rules.SetRule(swimmer, "Water", blocked: false, cost: 1.5);
            SaveGestureBaseline(editor, root);
            Assert.True(editor.ShowPane("Navigation"));
            Application.DoEvents();

            var choice = Descendants(editor).OfType<ComboBox>()
                .Single(control => control.AccessibleName == "Navigation preview profile");
            Assert.Equal("(No profile)", choice.Text);
            ClickCell(preview, layer, 1, 3);
            Descendants(editor).OfType<Button>().Single(button => button.Text == "Set start").PerformClick();
            ClickCell(preview, layer, 5, 3);
            Descendants(editor).OfType<Button>().Single(button => button.Text == "Set goal").PerformClick();
            Assert.Equal(4d, preview.Navigation!.Path!.TotalCost);

            choice.SelectedIndex = choice.FindStringExact("Infantry");
            Assert.False(preview.Navigation!.IsWalkable(water));
            Assert.DoesNotContain(water, preview.Navigation.Reachable!.Keys);
            Assert.Equal(6d, preview.Navigation.Path!.TotalCost);

            choice.SelectedIndex = choice.FindStringExact("Swimmer");
            Assert.Equal(1.5, preview.Navigation!.Cost(water));
            Assert.Equal(2.5, preview.Navigation.Reachable![water]);
            Assert.Equal(4.5, preview.Navigation.Path!.TotalCost);
            Assert.False(document.IsDirty);

            rules.Rename(swimmer, "Diver");
            Application.DoEvents();
            Assert.Equal("Diver", choice.Text);
            rules.SetRule(swimmer, "Water", blocked: true);
            Application.DoEvents();
            Assert.Equal(6d, preview.Navigation!.Path!.TotalCost);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(4.5, preview.Navigation!.Path!.TotalCost);

            rules.Remove(swimmer);
            Application.DoEvents();
            Assert.Equal("(No profile)", choice.Text);
            Assert.Equal(4d, preview.Navigation!.Path!.TotalCost);
        });

    [Fact]
    public void PlacementDropdownCanOverrideClearAndRestoreTheInheritedProfile() => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        document.Definition.NavigationProfiles.Add(new() { Name = "Guard" });
        document.Definition.NavigationProfiles.Add(new() { Name = "Scout" });
        document.Definition.NavigationProfiles.Add(new() { Name = "(No profile)" });
        var placement = new SpritePlacementDefinition { TemplateKey = "soldier" };
        layer.Sprites.Add(placement);
        var sprite = new SpritePlacementProperties(
            document, layer, placement, new() { Key = "soldier", NavigationProfileName = "Guard" });
        var field = TypeDescriptor.GetProperties(sprite)[nameof(sprite.NavigationProfileName)]!;
        var context = new TilePropertyContext(sprite, field);
        var converter = field.Converter;
        Assert.True(converter.GetStandardValuesExclusive(context));
        var choices = converter.GetStandardValues(context)!.Cast<string>().ToArray();
        Assert.Equal(["", "Guard", "Scout", "(No profile)"], choices);
        Assert.Equal("(No profile)", converter.ConvertToString(context, choices[0]));
        var quoted = converter.ConvertToString(context, choices[3]);
        Assert.NotEqual("(No profile)", quoted);
        Assert.Equal(choices[3], converter.ConvertFromString(context, quoted!));

        Assert.Equal("Guard", sprite.NavigationProfileName);
        Assert.False(field.CanResetValue(sprite));
        field.SetValue(sprite, "Scout");
        Assert.Equal("Scout", sprite.NavigationProfileName);

        // Keep the property grid on the same placement while its profile is renamed.
        var rules = new SceneNavigationRules(document);
        rules.Rename(document.Definition.NavigationProfiles[1], "Ranger");
        Assert.Equal("Ranger", sprite.NavigationProfileName);
        document.History.Undo();
        Assert.Equal("Scout", sprite.NavigationProfileName);

        field.SetValue(sprite, choices[0]);
        Assert.True(placement.Overrides!.NavigationProfileNameSpecified);
        Assert.Null(sprite.NavigationProfileName);
        document.History.Undo();
        Assert.Equal("Scout", sprite.NavigationProfileName);
        document.History.Redo();
        Assert.Null(sprite.NavigationProfileName);
        Assert.True(field.CanResetValue(sprite));
        field.ResetValue(sprite);
        Assert.Null(placement.Overrides);
        Assert.Equal("Guard", sprite.NavigationProfileName);
    });
}
