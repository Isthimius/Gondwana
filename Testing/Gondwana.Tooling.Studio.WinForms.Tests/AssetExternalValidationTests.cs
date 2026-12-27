using Gondwana.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidationCanCopyAnExternalImageIntoTheDraftAndUndoIt(bool packed) => RunSta(root =>
    {
        var imagePath = Path.Combine(root, "tower.png");

        using (var image = new Bitmap(1, 1))
            image.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);

        string source = imagePath;

        if (packed)
        {
            source = Path.Combine(root, "art.gaf");
            using var art = AssetsFile.LoadOrCreate(source, null, false, register: false);
            art.Add(AssetTypes.Image, imagePath, "tower.png");
            art.Save();
            File.Delete(imagePath);
        }

        var path = Path.Combine(root, "game.gaf");

        using (var game = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            string location = packed
                ? """{"AssetsFilePath":"art.gaf","AssetEntryName":"tower.png"}"""
                : """{"FilePath":"tower.png"}""";
            AddCopyFixture(game, "tower.gts", $$"""
                {"Name":"tower","Image":{{location}},
                 "Regions":[{"Name":"row","Area":"0, 0, 1, 1","TileSize":"1, 1"}]}
                """);
            game.Save();
        }

        var original = File.ReadAllBytes(source);
        var savedGame = File.ReadAllBytes(path);
        using var shell = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        Assert.True(editor.ShowPane("Validation"));
        Application.DoEvents();
        var pane = editor.ValidationPane;
        var (draft, saved) = ArchiveValidationButtons(pane);
        var strict = Assert.IsType<CheckBox>(Private(pane, "_selfContained"));
        Assert.False(strict.Checked);
        saved.PerformClick();
        var result = Assert.Single(pane.Controls.OfType<ValidationTextBox>());
        Assert.Contains("Valid with warnings", result.Text);
        AssertAssetColor(result, "pack.external", MessageSeverity.Warning);
        Assert.False(editor.IsDirty);
        strict.Checked = true;
        Assert.Empty(result.Text);
        saved.PerformClick();
        Assert.Contains("Validation failed", result.Text);
        strict.Checked = false;
        saved.PerformClick();

        int reviews = 0;
        editor.ReviewImportPreview = dialog =>
        {
            var preview = Assert.IsType<AssetCopyPreviewForm>(dialog);
            var options = Descendants(preview).OfType<CheckBox>().ToArray();
            Assert.Equal(2, options.Length);
            Assert.All(options, option => Assert.True(option.Checked));
            Assert.Equal(1, preview.Plan?.AdditionCount);
            Assert.Equal(1, preview.Plan?.ReplacementCount);
            var update = options.Single(option => option.Text.StartsWith("Update", StringComparison.Ordinal));
            update.Checked = false;
            Assert.Equal(0, preview.Plan?.ReplacementCount);
            update.Checked = true;
            Assert.Equal(1, preview.Plan?.ReplacementCount);
            return ++reviews == 1 ? DialogResult.Cancel : DialogResult.OK;
        };

        void CopyExternal()
        {
            result.Select(result.Text.IndexOf("pack.external", StringComparison.Ordinal), 0);
            var menu = result.ContextMenuStrip!;
            menu.Show(result, Point.Empty);
            var action = menu.Items.Cast<ToolStripItem>().Single(item => item.Text?.Contains("tower.png", StringComparison.Ordinal) == true);
            action.PerformClick();
            menu.Close();
        }

        CopyExternal();
        Assert.Equal(1, reviews);
        Assert.False(editor.IsDirty);
        Assert.False(editor.History.CanUndo);
        CopyExternal();
        Assert.Equal(2, reviews);
        Assert.True(editor.IsDirty);
        Assert.Empty(result.Text);
        Assert.True(draft.Enabled);
        strict.Checked = true;
        draft.PerformClick();
        Assert.Equal("Draft in memory · Valid", result.Text);
        saved.PerformClick();
        Assert.Contains("Validation failed", result.Text);
        editor.History.Undo();
        Assert.False(editor.IsDirty);
        Assert.Single(editor.AssetsFile.GetAllEntries());
        editor.History.Redo();
        Assert.Equal(2, editor.AssetsFile.GetAllEntries().Count());
        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.Equal(savedGame, File.ReadAllBytes(path));
    });
}
