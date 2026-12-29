using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Assets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void AssetGridExpandsAnimationsAndStatesWithoutTurningMembersIntoFiles() => RunSta(root =>
    {
        var path = Path.Combine(root, "actors.gaf");
        var animation = Path.Combine(root, "minotaur.gani");
        AnimationDefinitionSerializer.Instance.SaveDocument(animation, new()
        {
            Definitions = [new() { Key = "minotaur.still" }, new() { Key = "minotaur.walk" }],
            StateMachines = [new()
            {
                Key = "movement", DefaultState = "Idle",
                States = [new() { Name = "Idle" }, new() { Name = "Walk" }]
            }]
        });

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
        using (var content = File.OpenRead(animation))
        using (var bitmap = new Bitmap(2, 2))
        using (var image = new MemoryStream())
        {
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            image.Position = 0;
            archive.Add(AssetTypes.AnimationDefinition, "minotaur.gani", content);
            archive.Add(AssetTypes.Image, "minotaur.png", image);
            archive.Save();
        }

        using var studio = Host(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        var grid = Descendants(editor).OfType<DataGridView>().Single();
        Assert.True(grid.AllowUserToOrderColumns);
        grid.Columns["Name"]!.DisplayIndex = 0;
        Assert.Equal(["minotaur.gani", "minotaur.png"], AssetGridNames(grid));
        ClickAssetGrid(grid, "Icon", 1);
        Assert.Equal(["minotaur.gani", "minotaur.png"], AssetGridNames(grid));
        ClickAssetGrid(grid, "Icon", 0);
        Assert.Equal(["minotaur.gani", "minotaur.still", "minotaur.walk", "movement", "minotaur.png"], AssetGridNames(grid));
        grid.CurrentCell = grid.Rows[3].Cells["Name"];
        PressAssetGridKey(grid, Keys.Right);
        Assert.Equal(["minotaur.gani", "minotaur.still", "minotaur.walk", "movement", "Idle", "Walk", "minotaur.png"],
            AssetGridNames(grid));
        foreach (var index in new[] { 1, 3, 4 })
            Assert.IsAssignableFrom<Image>(grid.Rows[index].Cells["Icon"].FormattedValue);

        grid.CurrentCell = grid.Rows[5].Cells["Name"];
        foreach (var field in new[] { "_replaceButton", "_renameButton", "_moveButton", "_deleteButton" })
            Assert.False(Assert.IsType<ToolStripButton>(Private(editor, field)).Enabled);

        ClickAssetGrid(grid, "Name", -1);
        Assert.Equal(["minotaur.png", "minotaur.gani", "minotaur.still", "minotaur.walk", "movement", "Idle", "Walk"],
            AssetGridNames(grid));
        Assert.Equal("Walk", grid.CurrentRow!.Cells["Name"].Value);
        PressAssetGridKey(grid, Keys.Left);
        Assert.Equal("movement", grid.CurrentRow!.Cells["Name"].Value);
        PressAssetGridKey(grid, Keys.Left);
        Assert.Equal(["minotaur.png", "minotaur.gani", "minotaur.still", "minotaur.walk", "movement"], AssetGridNames(grid));
        ClickAssetGrid(grid, "Icon", 1);
        Assert.Equal(["minotaur.png", "minotaur.gani"], AssetGridNames(grid));
        Assert.Equal(0, grid.Columns["Name"]!.DisplayIndex);
        Assert.True(Assert.IsType<ToolStripButton>(Private(editor, "_deleteButton")).Enabled);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void ExpandedAssetGridShowsCurrentDraftMembersAfterReplaceAndUndo() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        var grid = Descendants(editor).OfType<DataGridView>().Single();
        grid.CurrentCell = grid.Rows[1].Cells["Name"];
        PressAssetGridKey(grid, Keys.Right);
        Assert.Equal(["readme.md", "tower.gspr", "tower"], AssetGridNames(grid));
        Assert.True(editor.ReplaceAsset(AssetTypes.SpriteDefinition, "tower.gspr", """{"Key":"fortress"}"""u8.ToArray()));
        Assert.Equal(["readme.md", "tower.gspr", "fortress"], AssetGridNames(grid));
        grid.CurrentCell = grid.Rows[2].Cells["Name"];
        editor.History.Undo();
        Assert.Equal("tower.gspr", grid.CurrentRow!.Cells["Name"].Value);
        Assert.Equal(["readme.md", "tower.gspr", "tower"], AssetGridNames(grid));
        Assert.False(editor.IsDirty);
    });

    private static IEnumerable<string> AssetGridNames(DataGridView grid) =>
        grid.Rows.Cast<DataGridViewRow>().Select(row => Assert.IsType<string>(row.Cells["Name"].Value));

    private static void ClickAssetGrid(DataGridView grid, string column, int row)
    {
        if (row >= 0)
            grid.CurrentCell = grid.Rows[row].Cells[column];

        var method = row < 0 ? "OnColumnHeaderMouseClick" : "OnCellMouseClick";
        var click = new DataGridViewCellMouseEventArgs(
            grid.Columns[column]!.Index, row, 8, 8, new MouseEventArgs(MouseButtons.Left, 1, 8, 8, 0));
        typeof(DataGridView).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(grid, [click]);
    }

    private static void PressAssetGridKey(DataGridView grid, Keys key) =>
        typeof(DataGridView).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(grid, [new KeyEventArgs(key)]);
}
