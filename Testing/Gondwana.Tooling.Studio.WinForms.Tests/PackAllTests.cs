using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Video.GVID;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    private static MainForm PackAllHost(string root, bool video = false)
    {
        var studio = video ? OpenPluginStudio(root, CopyDocumentPlugin()) : Host(root);

        // An unattended STA cannot dismiss a modal recovery or password dialog. Surface
        // the underlying error instead, including when reopening a committed destination.
        studio.ConfirmPackAllRecovery = (message, error) => throw new InvalidOperationException(message, error);
        studio.AssetPassword = path => throw new InvalidOperationException($"Unexpected password prompt for {path}.");
        studio.NewArchiveProtection = () => throw new InvalidOperationException("Unexpected archive protection prompt.");
        studio.PackAllDestination = _ => throw new InvalidOperationException("Unexpected destination prompt.");
        studio.ReviewPackAll = _ => throw new InvalidOperationException("Unexpected Pack All review.");
        return studio;
    }

    [Fact]
    public void PackAllMenuAndBothCancellationsLeaveFilesAlone() => RunSta(root =>
    {
        var source = Path.Combine(root, "unused.gspr");
        var destination = Path.Combine(root, "new.gaf");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "unused" });
        var original = File.ReadAllBytes(source);
        using var studio = PackAllHost(root);
        var file = Assert.IsType<ToolStripMenuItem>(studio.MainMenuStrip!.Items[0]);
        var item = file.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Pack All");
        int index = file.DropDownItems.IndexOf(item);
        Assert.Equal("Save &As…", file.DropDownItems[index - 2].Text);
        Assert.IsType<ToolStripSeparator>(file.DropDownItems[index - 1]);
        Assert.Equal("Unpack All", file.DropDownItems[index + 1].Text);
        Assert.IsType<ToolStripSeparator>(file.DropDownItems[index + 2]);
        Assert.Equal("Reload document from disk", file.DropDownItems[index + 3].Text);
        string? selected = null;
        studio.PackAllDestination = options =>
        {
            selected = options.WorkingDirectory;
            Assert.Equal("Include subdirectories", options.IncludeSubdirectories.Text);
            Assert.False(options.IncludeSubdirectories.Checked);
            return null;
        };

        item.PerformClick();
        Assert.Equal(root, selected);
        Assert.Empty(studio.Documents);
        studio.PackAllDestination = _ => destination;
        studio.NewArchiveProtection = () => (false, null);
        bool reviewed = false;
        studio.ReviewPackAll = preview =>
        {
            reviewed = true;
            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>());
            AssertAssetColor(text, "Pack All will move these files.", MessageSeverity.Warning);
            Assert.Contains(destination, text.Text);
            Assert.Contains(source, text.Text);
            Assert.Contains("Add / Import → Add", text.Text);
            Assert.Same(preview.CancelButton, preview.AcceptButton);
            Assert.Equal("Move files to GAF", PackAllButton(preview).Text);
            return DialogResult.Cancel;
        };

        Assert.False(AwaitUi(studio.PackAllAsync()));
        Assert.True(reviewed);
        Assert.True(studio.Enabled);
        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.False(File.Exists(destination));
        Assert.Empty(studio.Documents);
    });

    [Fact]
    public void PackAllLeavesNestedDefinitionsAloneByDefault() => RunSta(root =>
    {
        var destination = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "tower.gspr");
        var nested = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "actors")).FullName, "guard.gspr");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "tower" });
        SpriteDefinitionSerializer.Instance.Save(nested, new SpriteDefinition { Key = "guard" });
        var original = File.ReadAllBytes(nested);
        using var studio = PackAllHost(root);
        studio.PackAllDestination = _ => destination;
        studio.NewArchiveProtection = () => (false, null);
        studio.ReviewPackAll = preview =>
        {
            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text;
            Assert.Contains("working directory only", text);
            Assert.Contains(source, text);
            Assert.DoesNotContain(nested, text);
            return DialogResult.OK;
        };

        Assert.True(AwaitUi(studio.PackAllAsync()));
        Assert.False(File.Exists(source));
        Assert.Equal(original, File.ReadAllBytes(nested));
        using var saved = StudioArchiveSnapshot.Open(destination, null);
        Assert.Equal("tower.gspr", Assert.Single(saved.Archive.GetAllEntries()).AssetName);
    });

    [Fact]
    public void PackAllCannotRetireAnOpenSourceEvenIfThePreviewIsAccepted() => RunSta(root =>
    {
        var source = Path.Combine(root, "saved.gspr");
        var destination = Path.Combine(root, "game.gaf");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "template" });
        using var studio = PackAllHost(root);
        var document = studio.OpenDocument(source);
        document.DockState = DockState.Float;
        Assert.True(document.Enabled);
        studio.PackAllDestination = _ => destination;
        studio.NewArchiveProtection = () => (false, null);
        bool reviewed = false;
        studio.ReviewPackAll = preview =>
        {
            reviewed = true;
            Assert.False(document.Enabled);
            Assert.False(PackAllButton(preview).Enabled);
            Assert.Contains("Save and close", Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text);
            return DialogResult.OK;
        };

        Assert.False(AwaitUi(studio.PackAllAsync()));
        Assert.True(reviewed);
        Assert.True(document.Enabled);
        Assert.Same(document, Assert.Single(studio.Documents));
        Assert.True(File.Exists(source));
        Assert.False(File.Exists(destination));
    });

    [Fact]
    public void PackAllRetriesAChangedArchivePasswordBeforeReview() => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var loose = Path.Combine(root, "tower.gspr");
        SpriteDefinitionSerializer.Instance.Save(loose, new SpriteDefinition { Key = "tower" });
        WriteBrowserArchiveWithNote(path);

        using (var archive = AssetsFile.LoadOrCreate(path, "new", true, register: false))
            archive.Save();

        using var studio = PackAllHost(root);
        var cache = Assert.IsType<Dictionary<string, string?>>(Private(studio, "_archivePasswords"));
        cache[path] = "old";
        studio.PackAllDestination = _ => path;
        int prompts = 0;
        studio.AssetPassword = file =>
        {
            Assert.Equal(path, file);
            prompts++;
            return "new";
        };

        bool reviewed = false;
        studio.ReviewPackAll = _ =>
        {
            reviewed = true;
            return DialogResult.Cancel;
        };

        Assert.False(AwaitUi(studio.PackAllAsync()));
        Assert.True(reviewed);
        Assert.Equal(1, prompts);
        Assert.False(cache.ContainsKey(path));
        Assert.True(File.Exists(loose));
    });

    [Fact]
    public void PackAllRebuildsChangedInputsAndRequiresANewConfirmation() => RunSta(root =>
    {
        var source = Path.Combine(root, "tower.gspr");
        var destination = Path.Combine(root, "game.gaf");
        var added = Path.Combine(root, "harbor.gscn");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "tower" });
        using var studio = PackAllHost(root);
        studio.PackAllDestination = _ => destination;
        studio.NewArchiveProtection = () => (false, null);
        int reviews = 0;
        studio.ReviewPackAll = preview =>
        {
            reviews++;

            if (reviews == 1)
            {
                SceneDefinitionSerializer.Instance.Save(added, new SceneDefinition { ID = "harbor" });
                return DialogResult.OK;
            }

            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text;
            Assert.Contains("Inputs changed", text);
            Assert.Contains(added, text);
            return DialogResult.Cancel;
        };

        Assert.False(AwaitUi(studio.PackAllAsync()));
        Assert.Equal(2, reviews);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(added));
        Assert.False(File.Exists(destination));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackAllProtectsEditsBeforeAndDuringTheReview(bool duringReview) => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "unused.gspr");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "unused" });
        WriteBrowserArchiveWithNote(path);
        var original = File.ReadAllBytes(path);
        using var studio = PackAllHost(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        studio.PackAllDestination = _ => path;
        Exception? error = null;
        studio.ReportError = exception => error = exception;

        if (!duringReview)
            editor.MarkChanged();

        bool reviewed = false;
        studio.ReviewPackAll = preview =>
        {
            reviewed = true;
            Assert.Equal(duringReview, PackAllButton(preview).Enabled);

            if (duringReview)
                editor.MarkChanged();

            return DialogResult.OK;
        };

        Assert.False(AwaitUi(studio.PackAllAsync()));
        Assert.True(reviewed);
        Assert.Equal(duringReview, error is InvalidOperationException);
        Assert.True(editor.IsDirty);
        Assert.True(File.Exists(source));
        Assert.Equal(original, File.ReadAllBytes(path));
    });

    [Fact]
    public void PackAllReplacesOnlyReviewedEntriesAndReloadsAnOpenDestination() => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "actors.gspr");
        WriteBrowserArchiveWithNote(path);
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "old" });

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            archive.Add(AssetTypes.SpriteDefinition, source, "actors.gspr");
            archive.Save();
        }

        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "tower" });
        using var studio = PackAllHost(root);
        var before = studio.OpenDocument(path);
        studio.PackAllDestination = _ => path;
        studio.ReviewPackAll = preview =>
        {
            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>());
            Assert.True((int)Private(studio.Browser, "_refreshDeferrals") > 0);
            studio.Browser.RefreshDirectory();
            AssertAssetColor(text, "Replace:", MessageSeverity.Warning);
            Assert.Contains("actors.gspr", text.Text);
            Assert.Contains("replace", PackAllButton(preview).Text);
            return DialogResult.OK;
        };

        Assert.True(AwaitUi(studio.PackAllAsync()));
        Assert.True(before.IsDisposed);
        Assert.False(File.Exists(source));
        var tab = Assert.Single(studio.Documents);
        Assert.False(tab.Document.Dirty());
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Assert.Equal("tower", SpriteDefinitionSerializer.Instance.Load(editor.AssetsFile, "actors.gspr").Key);
        Assert.Equal(new byte[] { 7 }, StudioArchiveSnapshot.Entry(editor.AssetsFile, new(AssetTypes.Misc, path, "note")));
        Assert.False(AwaitUi(studio.PackAllAsync()));
    });

    [Fact]
    public void PackAllReviewsRootAndNestedOutputsTogetherAndChoosesProtectionOnce() => RunSta(root =>
    {
        var child = Directory.CreateDirectory(Path.Combine(root, "actors")).FullName;
        var destination = Path.Combine(root, "game.gaf");
        var nested = Path.Combine(child, "actors.gaf");
        var serializer = SpriteDefinitionSerializer.Instance;
        serializer.Save(Path.Combine(root, "tower.gspr"), new SpriteDefinition { Key = "tower" });
        serializer.Save(Path.Combine(child, "guard.gspr"), new SpriteDefinition { Key = "guard" });
        using var studio = PackAllHost(root);
        studio.PackAllDestination = options =>
        {
            options.IncludeSubdirectories.Checked = true;
            return destination;
        };

        int prompts = 0;
        studio.NewArchiveProtection = () =>
        {
            prompts++;
            return (true, "secret");
        };

        int reviews = 0;
        studio.ReviewPackAll = preview =>
        {
            reviews++;
            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text;
            Assert.Contains(destination, text);
            Assert.Contains(nested, text);
            Assert.Equal("Move files to GAFs", PackAllButton(preview).Text);
            return DialogResult.OK;
        };

        Assert.True(AwaitUi(studio.PackAllAsync()));
        Assert.Equal(1, prompts);
        Assert.Equal(1, reviews);
        Assert.Equal(destination, Assert.Single(studio.Documents).Document.Path());
        using var game = StudioArchiveSnapshot.Open(destination, "secret");
        using var actors = StudioArchiveSnapshot.Open(nested, "secret");
        Assert.Equal("tower.gspr", Assert.Single(game.Archive.GetAllEntries()).AssetName);
        Assert.Equal("guard.gspr", Assert.Single(actors.Archive.GetAllEntries()).AssetName);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackAllReopensAndLoadsTheMovedGameWithoutItsLooseInputs(bool video) => RunSta(root =>
    {
        var content = Directory.CreateDirectory(Path.Combine(root, "input")).FullName;
        var rootPath = Path.Combine(root, "game.gaf");
        var destination = Path.Combine(content, "input.gaf");
        var clip = Path.Combine(content, "intro.mp4");
        var videoDocument = Path.Combine(content, "intro.gvid");
        var unrelated = Path.Combine(root, "unused.png");
        WritePreviewImage(unrelated, Color.Gray);
        WritePreviewImage(Path.Combine(content, "atlas.png"), Color.Cyan);
        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(content, "art.gts"), PreviewSheet("pack.stone"));
        SpriteDefinitionSerializer.Instance.SaveAll(Path.Combine(content, "actors.gspr"), new[]
        {
            new SpriteDefinition
            {
                Key = "pack.tower",
                TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("pack.stone", "art.gts")],
                Frame = new() { Tilesheet = "pack.stone", RegionName = "default" }
            },
            new SpriteDefinition { Key = "pack.unplaced" }
        });

        foreach (string id in new[] { "pack.main", "pack.harbor" })
        {
            SceneDefinitionSerializer.Instance.Save(Path.Combine(content, id + ".gscn"), new SceneDefinition
            {
                ID = id,
                SpriteSources = [SceneSpriteSourceDefinition.Loose("pack.tower", "actors.gspr")],
                Layers =
                [
                    new()
                    {
                        ID = "actors", Columns = 2, Rows = 1,
                        Sprites = [new() { TemplateKey = "pack.tower", Position = new(id == "pack.main" ? 0 : 1, 0) }]
                    }
                ]
            });
        }

        File.WriteAllBytes(Path.Combine(content, "click.wav"), [1, 2]);
        AudioDefinitionSerializer.Instance.Save(Path.Combine(content, "sound.gsnd"), new AudioDefinition
        {
            Key = "pack.sounds",
            Resources = [new() { Key = "pack.click", FilePath = "click.wav" }]
        });
        File.WriteAllBytes(clip, [3, 4]);
        VideoDefinitionSerializer.Instance.SaveDocument(videoDocument, new()
        {
            Definitions = [new() { Key = "pack.cutscene", Resources = [new() { Key = "intro", FilePath = "intro.mp4" }] }]
        });

        using (var studio = PackAllHost(root, video))
        {
            studio.PackAllDestination = options =>
            {
                options.IncludeSubdirectories.Checked = true;
                return rootPath;
            };

            var ownerThread = Environment.CurrentManagedThreadId;
            studio.NewArchiveProtection = () =>
            {
                Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
                return (false, null);
            };
            int reviews = 0;
            studio.ReviewPackAll = preview =>
            {
                Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
                Assert.Equal(1, ++reviews);
                var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text;
                Assert.Contains(destination, text);
                Assert.Equal(!video, text.Contains("Keep loose:"));
                Assert.True(PackAllButton(preview).Enabled);
                return DialogResult.OK;
            };

            var context = SynchronizationContext.Current;
            Task<bool> move;

            try
            {
                if (!video)
                    SynchronizationContext.SetSynchronizationContext(null);

                move = studio.PackAllAsync();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }

            Assert.True(AwaitUi(move));
            Assert.Equal(1, reviews);
            Assert.False(File.Exists(rootPath));
            Assert.Equal(destination, Assert.Single(studio.Documents).Document.Path());
            Assert.True(File.Exists(unrelated));
            Assert.Equal(!video, File.Exists(videoDocument));
            Assert.Equal(!video, File.Exists(clip));
            Assert.Equal(video ? 1 : 3, Directory.GetFiles(content).Length);
            var input = studio.Browser.Tree.Nodes[0].Nodes.Cast<TreeNode>()
                .Single(node => node.Tag is DirectoryInfo info && info.FullName == content);
            input.Expand();
            var group = input.Nodes["gaf"]!;
            Assert.Contains(group.Nodes.Cast<TreeNode>(), node => Equals(node.Tag, destination));
        }

        var portable = Path.Combine(root, "input.gaf");
        File.Move(destination, portable);
        Directory.Move(content, content + "-retired");
        using var saved = StudioArchiveSnapshot.Open(portable, null);
        var entries = saved.Archive.GetAllEntries().ToArray();
        Assert.Single(entries, entry => entry.AssetType == AssetTypes.Image);
        Assert.Single(entries, entry => entry.AssetType == AssetTypes.Audio);
        Assert.Equal(video, entries.Any(entry => entry.AssetType == AssetTypes.VideoDefinition));
        var serializers = Engine.Instance.Serializers;
        var loaded = serializers.LoadAll(saved.Archive);

        try
        {
            Assert.NotNull(SpriteManager.Instance.GetTemplate("pack.unplaced"));
            var tower = SpriteManager.Instance.GetTemplate("pack.tower");
            Assert.NotNull(tower);
            Assert.Same(Assert.Single(loaded.Tilesheets), tower.Frame.Tilesheet);
            Assert.Equal("click.wav", Assert.Single(Assert.Single(loaded.AudioDefinitions).Resources).AssetEntryName);

            foreach (string id in new[] { "pack.main", "pack.harbor" })
            {
                var scene = loaded.Scenes[id];
                Assert.Same(tower, Assert.Single(SpriteManager.Instance.AllSprites, sprite => sprite.SceneLayer.Scene == scene).Template);
                var source = Assert.Single(serializers.Scenes.FromScene(scene).SpriteSources);
                Assert.Equal("pack.tower", source.TemplateKey);
                Assert.Equal(portable, source.AssetsFilePath);
                Assert.Equal("actors.gspr", source.AssetEntryName);
            }
        }
        finally
        {
            foreach (var scene in loaded.Scenes.Values)
                scene.Dispose();

            foreach (var template in loaded.SpriteTemplates)
                SpriteManager.Instance.RemoveTemplate(template);

            foreach (var sheet in loaded.Tilesheets)
                TilesheetRegistry.Instance.Remove(sheet.Name, dispose: true);

            foreach (var sound in loaded.AudioResources)
                AudioResourceManager.Instance.Unload(sound.Key);
        }
    });

    private static Button PackAllButton(Form preview) =>
        Descendants(preview).OfType<Button>().Single(button => button.DialogResult == DialogResult.OK);

    private static void WriteBrowserArchiveWithNote(string path)
    {
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var note = new MemoryStream([7]);
        archive.Add(AssetTypes.Misc, "note", note);
        archive.Save();
    }
}
