using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void NavigationProfilesPaneDisplaysSparseRulesAndTracksHistory() =>
        WithPaintingEditor((editor, _, tree, root) =>
        {
            var document = editor.Document;
            var rules = new SceneNavigationRules(document);
            var infantry = rules.Add("Infantry");
            var boat = rules.Add("Boat");
            rules.SetRule(infantry, "Water", blocked: true);
            rules.SetRule(boat, "water", blocked: false, cost: 2);
            rules.SetRule(boat, "Grass", blocked: true);
            SaveGestureBaseline(editor, root);
            Assert.True(editor.ShowPane("Navigation Profiles"));
            Application.DoEvents();

            var source = Assert.IsType<SceneTilesheetSource>(tree.Nodes[0].Tag);
            var region = Assert.Single(source.Definition.Regions);
            region.Navigation = new() { Terrain = "Water" };
            region.Frames.Add(new() { Navigation = new() { Terrain = "Bridge" } });

            var toolbar = Descendants(editor).OfType<ToolStrip>().Single(strip => strip.Name == "GscnNavigationProfilesToolbar");
            Assert.True(toolbar.ShowItemToolTips);
            var matrix = Descendants(editor).OfType<DataGridView>().Single(grid => grid.Name == "NavigationProfileMatrix");
            Assert.Equal(3, matrix.ColumnCount);
            Assert.Equal(2, matrix.RowCount);
            Assert.Equal("Infantry", matrix.Columns[1].HeaderText);
            Assert.Equal("Boat", matrix.Columns[2].HeaderText);
            Assert.Equal("Blocked", matrix[1, 0].Value);
            Assert.Equal("2", matrix[2, 0].Value);
            Assert.Null(matrix[1, 1].Value);
            Assert.Contains("Bridge", editor.TerrainNames());
            Assert.False(document.IsDirty);

            matrix.CurrentCell = matrix[1, 0];
            Tool(editor, "Clear rule", "GscnNavigationProfilesToolbar").PerformClick();
            Application.DoEvents();
            Assert.Empty(infantry.Rules);
            Assert.Null(matrix[1, 0].Value);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal("Blocked", matrix[1, 0].Value);
            Assert.False(document.IsDirty);

            rules.Rename(boat, "Ship");
            Application.DoEvents();
            Assert.Equal("Ship", matrix.Columns[2].HeaderText);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal("Boat", matrix.Columns[2].HeaderText);
        });

    [Fact]
    public void NavigationRuleDialogAppliesOnlyConfirmedEdits() => RunSta(() =>
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var rules = new SceneNavigationRules(document);
        var profile = rules.Add("Guard");
        document.History.ResetSaved();
        using var dialog = new NavigationRuleDialog(rules, profile, ["Water", " Water "], null);
        dialog.Show();
        Application.DoEvents();

        var terrain = Descendants(dialog).OfType<ComboBox>().Single();
        var blocked = Descendants(dialog).OfType<CheckBox>().Single();
        var cost = Descendants(dialog).OfType<TextBox>().Single();
        terrain.Text = " Sand ";
        Assert.Equal("Sand", dialog.Terrain);
        terrain.SelectedItem = " Water ";
        blocked.Checked = true;
        Assert.False(cost.Enabled);
        Assert.False(document.IsDirty);
        Assert.IsType<Button>(dialog.AcceptButton).PerformClick();
        var rule = Assert.Single(profile.Rules);
        Assert.True(rule.Blocked);
        Assert.Equal(" Water ", rule.Terrain);
        document.History.Undo();
        Assert.Empty(profile.Rules);
        Assert.False(document.IsDirty);
    });
}
