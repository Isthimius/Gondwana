using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    /// <summary>ZIP packages use the same format detection for opening and whole-archive relocation.</summary>
    [Fact]
    public void AssetRelocationRecognizesStudioZipPackages() => RunSta(directory =>
    {
        var source = Path.Combine(directory, "package.ZIP");
        var target = Path.Combine(directory, "renamed.zip");

        using (var archive = AssetsFile.LoadOrCreate(
                   source,
                   null,
                   false,
                   register: false))
        {
            using var bytes = new MemoryStream([1, 2]);
            archive.Add(AssetTypes.Misc, "data", bytes);
            archive.Save();
        }

        Assert.Equal("gaf", Documents.StudioDocument.FormatFor(source));
        Assert.True(AssetArchiveFormat.IsArchive(source));
        AssetRelocationPlan.MoveArchive(source, target, directory).Commit();
        using var studio = Host(directory);
        Assert.IsType<AssetEditorControl>(studio.OpenDocument(target).Document.Editor);
        Assert.False(File.Exists(source));
    });

    /// <summary>Both hosts protect dirty state and refresh the same borrowed instance after a semantic rename.</summary>
    /// <param name="hosted">Whether Studio hosts the shared editor.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssetRelocationProtectsDirtyEditorsAndRefreshes(bool hosted) => RunSta(directory =>
    {
        var path = Path.Combine(directory, "game.gaf");

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   null,
                   false,
                   register: false))
        {
            using var bytes = new MemoryStream([1, 2, 3]);
            archive.Add(AssetTypes.Misc, "old", bytes);
            archive.Save();
        }

        using var studio = Host(directory);

        using var borrowed = AssetsFile.LoadOrCreate(
            path,
            null,
            false,
            register: false);

        var document = hosted ? studio.OpenDocument(path) : null;
        using var standalone = hosted ? null : new AssetEditorControl(borrowed);
        var editor = hosted ? Assert.IsType<AssetEditorControl>(document!.Document.Editor) : standalone!;
        var instance = editor.AssetsFile;
        editor.ReplaceAsset(AssetTypes.Misc, "old", [8, 9]);

        if (hosted)
            Assert.True(AwaitUi(studio.SaveDocument(document!)));
        else
            editor.SaveTo(path);

        Assert.True(editor.History.CanUndo);

        var plan = AssetRelocationPlan.Create(
            path,
            [new(new(AssetTypes.Misc, path, "old"), new(AssetTypes.Misc, path, "folder/new"))]);

        var original = File.ReadAllBytes(path);
        editor.MarkChanged();
        Assert.Throws<InvalidOperationException>(() => editor.ApplyRelocation(plan));
        Assert.Equal(original, File.ReadAllBytes(path));

        if (hosted)
            Assert.True(AwaitUi(studio.SaveDocument(document!)));
        else
            editor.SaveTo(path);

        editor.ReplaceAsset(AssetTypes.Misc, "old", [1, 2, 3]);

        if (hosted)
            Assert.True(AwaitUi(studio.SaveDocument(document!)));
        else
            editor.SaveTo(path);

        Assert.True(editor.History.CanUndo);

        plan = AssetRelocationPlan.Create(
            path,
            [new(new(AssetTypes.Misc, path, "old"), new(AssetTypes.Misc, path, "folder/new"))]);

        int changes = 0;
        editor.Changed += (_, _) => changes++;
        editor.ApplyRelocation(plan);
        Assert.Same(instance, editor.AssetsFile);
        Assert.False(editor.IsDirty);
        Assert.False(editor.History.CanUndo);
        Assert.False(editor.History.CanRedo);
        Assert.Equal(0, editor.History.RetainedBytes);
        Assert.Equal(1, changes);
        Assert.Null(instance.Get(AssetTypes.Misc, "old"));
        using var moved = instance.Get(AssetTypes.Misc, "folder/new");
        Assert.Equal(1, moved!.ReadByte());
        document?.Close();
    });

    /// <summary>Studio prevents moves while another authoring model is open, even when its disk file is clean.</summary>
    [Fact]
    public void AssetRelocationStudioRequiresOtherModelsClosed() => RunSta(directory =>
    {
        var path = Path.Combine(directory, "source.bin");
        File.WriteAllBytes(path, [1]);

        var plan = AssetRelocationPlan.Create(
            directory,
            [new(new(AssetTypes.Misc, path), new(AssetTypes.Misc, Path.Combine(directory, "moved.bin")))]);

        using var studio = Host(directory);
        var other = studio.NewDocument("gts");
        Assert.Throws<InvalidOperationException>(() => studio.ValidateRelocation(plan, null));
        studio.AskSave = _ => DialogResult.No;
        other.Close();
        studio.ValidateRelocation(plan, null);
        plan.Commit();
        Assert.False(File.Exists(path));
    });

    [Fact]
    public void StandaloneEntryRenameReviewsAndUpdatesPackedAndLooseReferences() => RunSta(directory =>
    {
        const string original = "actors/tower.gspr";
        const string renamed = "actors/castle.gspr";
        string path = Path.Combine(directory, "game.gaf");
        string loose = Path.Combine(directory, "other.gscn");
        var scene = new SceneDefinition
        {
            ID = "level",
            SpriteSources = [SceneSpriteSourceDefinition.Packed("tower", "game.gaf", original)]
        };

        SceneDefinitionSerializer.Instance.Save(loose, scene);

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            archive.Add(AssetTypes.SpriteDefinition, original, () => new MemoryStream("""{"Key":"tower"}"""u8.ToArray()));
            archive.Add(AssetTypes.Misc, "actors/notes.txt", () => new MemoryStream([1]));
            archive.Add(AssetTypes.SceneDefinition, "level.gscn", () =>
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(SceneDefinitionSerializer.Instance.ToJson(scene))));
            archive.Save();
        }

        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        var grid = Assert.IsType<DataGridView>(Private(editor, "_grid"));
        var toolbar = Assert.IsType<ToolStripButton>(Private(editor, "_renameButton"));
        var menu = grid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "Rename…");
        Assert.Equal("Rename…", toolbar.Text);
        Assert.Equal("F2", menu.ShortcutKeyDisplayString);
        grid.CurrentCell = grid.Rows[1].Cells["Name"];
        Assert.Equal(original, grid.CurrentCell.Value);
        string? initial = null;
        int reviews = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().LastOrDefault(form => form.Modal);

            if (dialog is null)
                return;

            if (dialog.Text is "Rename entry" or "Search scope")
            {
                var input = Descendants(dialog).OfType<TextBox>().Single(box => box.Name == "InputValue");
                initial ??= input.Text;
                input.Text = dialog.Text == "Rename entry" ? "castle.gspr" : directory;
                dialog.AcceptButton!.PerformClick();
            }
            else if (Descendants(dialog).OfType<Button>().FirstOrDefault(button => button.Text == "Rename") is { } commit)
            {
                reviews++;

                if (reviews == 1)
                    dialog.CancelButton!.PerformClick();
                else
                    commit.PerformClick();
            }
            else
                dialog.DialogResult = DialogResult.Cancel;
        };

        var before = File.ReadAllBytes(path);
        timer.Start();
        toolbar.PerformClick();
        Assert.Equal("tower.gspr", initial);
        Assert.Equal(1, reviews);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(original, Assert.Single(SceneDefinitionSerializer.Instance.Load(loose).SpriteSources).AssetEntryName);
        menu.PerformClick();
        timer.Stop();
        Assert.Equal(2, reviews);
        Assert.Equal(renamed, grid.CurrentRow!.Cells["Name"].Value);
        Assert.False(editor.IsDirty);
        using var reopened = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Assert.Null(reopened.Get(AssetTypes.SpriteDefinition, original));
        Assert.Equal("tower", SpriteDefinitionSerializer.Instance.Load(reopened, renamed).Key);
        var packed = SceneDefinitionSerializer.Instance.Load(reopened, "level.gscn");

        foreach (var document in new[] { packed, SceneDefinitionSerializer.Instance.Load(loose) })
        {
            var reference = Assert.Single(document.SpriteSources);
            Assert.Equal(renamed, reference.AssetEntryName);
            Assert.Equal("tower", reference.TemplateKey);
        }
    });

    [Fact]
    public void FileRenameKeepsLogicalKeysUpdatesSceneReferencesAndRefreshesDirectory() => RunSta(directory =>
    {
        string path = Path.Combine(directory, "untitled.gspr");
        string target = AssetMoveDialog.RenameDestination(path, "rooster.gspr");
        string scene = Path.Combine(directory, "level.gscn");
        SpriteDefinitionSerializer.Instance.Save(path, new SpriteDefinition { Key = "rooster" });
        SceneDefinitionSerializer.Instance.Save(scene, new SceneDefinition
        {
            ID = "level",
            SpriteSources = [SceneSpriteSourceDefinition.Loose("rooster", "untitled.gspr")]
        });

        using var studio = Host(directory);
        var plan = AssetRelocationPlan.Create(
            directory,
            [new(new(AssetTypes.SpriteDefinition, path), new(AssetTypes.SpriteDefinition, target))]);
        Assert.Single(plan.InboundReferences);

        var open = studio.OpenDocument(path);
        Assert.Throws<InvalidOperationException>(() => studio.CommitContentRelocation(plan));
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(target));
        open.Close();
        studio.CommitContentRelocation(plan);

        Assert.False(File.Exists(path));
        Assert.Equal("rooster", SpriteDefinitionSerializer.Instance.Load(target).Key);
        var reference = Assert.Single(SceneDefinitionSerializer.Instance.Load(scene).SpriteSources);
        Assert.Equal("rooster", reference.TemplateKey);
        Assert.Equal(target, Path.GetFullPath(reference.GsprPath!, directory));

        var category = studio.Browser.Tree.Nodes[0].Nodes.Cast<TreeNode>().Single(node => node.Name == "gspr");
        Assert.Contains(category.Nodes.Cast<TreeNode>(), node => Equals(node.Tag, target));
        Assert.DoesNotContain(category.Nodes.Cast<TreeNode>(), node => Equals(node.Tag, path));
    });

    [Theory]
    [InlineData("../rooster.gspr")]
    [InlineData("nested/rooster.gspr")]
    [InlineData("rooster.gts")]
    [InlineData("UNTITLED.gspr")]
    [InlineData("untitled.gspr")]
    [InlineData("")]
    public void FileRenameRejectsDirectoryChangesExtensionChangesAndCaseOnlyMoves(string name)
    {
        Assert.ThrowsAny<ArgumentException>(() => AssetMoveDialog.RenameDestination(
            Path.Combine(Path.GetTempPath(), "untitled.gspr"), name));
        Assert.ThrowsAny<ArgumentException>(() => AssetMoveDialog.RenameDestination(
            "sprites/untitled.gspr", name, packed: true));
    }

    /// <summary>Save As adopts the copied GAF while keeping its loose dependencies portable and preserving the original.</summary>
    [Fact]
    public void AssetRelocationSaveAsRebasesBeforePathAdoption() => RunSta(directory =>
    {
        var source = Path.Combine(directory, "source.gaf");
        var subdirectory = Path.Combine(directory, "copies");
        Directory.CreateDirectory(subdirectory);
        var image = Path.Combine(directory, "art.png");

        using (var bitmap = new Bitmap(1, 1))
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);

        using var archive = AssetsFile.LoadOrCreate(
            source,
            null,
            false,
            register: false);

        var sheet = new TilesheetDefinition
        {
            Name = "terrain",
            Image = new() { FilePath = "art.png" },
            Regions =
            [
                new()
                {
                    Name = "default", Area = new Rectangle(
                        0,
                        0,
                        1,
                        1),
                    TileSize = new Size(1, 1)
                }
            ]
        };

        using (var bytes =
               new MemoryStream(System.Text.Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheet))))
            archive.Add(AssetTypes.TilesheetDefinition, "tiles.gts", bytes);

        archive.Save();
        var original = File.ReadAllBytes(source);
        using var editor = new AssetEditorControl(archive);
        var target = Path.Combine(subdirectory, "copy.gaf");
        editor.SaveTo(target);
        Assert.Equal(target, editor.FilePath);
        Assert.Equal(original, File.ReadAllBytes(source));
        var copied = TilesheetDefinitionSerializer.Instance.Load(editor.AssetsFile, "tiles.gts");
        Assert.Equal(image, Path.GetFullPath(copied.Image.FilePath!, subdirectory));
        Assert.DoesNotContain(".gondwana-", copied.Image.FilePath);
    });
}
