using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>Regression coverage for the Studio-level toolbar and its document commands.</summary>
public sealed partial class CompositionTests
{
    [Fact]
    public void WorkingDirectoryPathFollowsTheBrowserAndToolbarCommandsKeepTheirLabels() => RunSta(root =>
    {
        using var studio = Host(root);
        var browser = studio.Browser;
        var toolbar = Assert.Single(browser.Controls.OfType<ToolStrip>());
        var header = Assert.Single(browser.Controls.OfType<Label>());
        var status = Assert.Single(studio.Controls.OfType<StatusStrip>());
        var directory = Assert.IsType<ToolStripStatusLabel>(status.Items["WorkingDirectoryStatus"]);
        Assert.Equal(root, header.Text);
        Assert.Equal(root, directory.ToolTipText);
        Assert.True(toolbar.Bottom <= header.Top && header.Bottom <= browser.Tree.Top);

        foreach (var text in new[] { "Open directory", "Refresh", "CLI Project diagnostics" })
        {
            var button = Assert.Single(toolbar.Items.OfType<ToolStripButton>(), item => item.Text == text);
            Assert.NotNull(button.Image);
            Assert.Equal(ToolStripItemDisplayStyle.ImageAndText, button.DisplayStyle);
            Assert.Equal(TextImageRelation.ImageBeforeText, button.TextImageRelation);
        }

        string selected = Directory.CreateDirectory(Path.Combine(root, "Art & Sound")).FullName;
        studio.SetWorkingDirectory(selected);
        string? opened = null;
        browser.OpenDirectory = path => opened = path;
        toolbar.Items.OfType<ToolStripButton>().Single(item => item.Text == "Open directory").PerformClick();
        Assert.Equal(selected, opened);
        Assert.Equal(selected, header.Text);
        Assert.False(header.UseMnemonic);
        Assert.Equal($"Working directory: {selected.Replace("&", "&&", StringComparison.Ordinal)}", directory.Text);
        Assert.Equal(selected, directory.ToolTipText);
    });

    [Fact]
    public void GlobalToolbarContainsShellCommandsAndTracksActiveDocument() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var bar = studio.StudioToolbar;
        Assert.Equal(DockStyle.Top, bar.Dock);
        int imagePixels = ToolbarSizing.Pixels(32, bar.DeviceDpi);
        int buttonPixels = ToolbarSizing.Pixels(48, bar.DeviceDpi);
        Assert.Equal(new Size(imagePixels, imagePixels), bar.ImageScalingSize);
        // Theme application must not replace Studio's native hover tooltips.
        Assert.True(bar.ShowItemToolTips);

        Assert.All(
            bar.Items.OfType<ToolStripButton>(),
            item =>
            {
                Assert.False(item.AutoSize);
                Assert.Equal(buttonPixels, item.Height);

                if (item.Name is "Preview" or "Validate")
                {
                    Assert.Equal(ToolStripItemDisplayStyle.ImageAndText, item.DisplayStyle);
                    Assert.Equal(item.Name, item.Text);
                    Assert.Equal(TextImageRelation.ImageBeforeText, item.TextImageRelation);
                    Assert.True(item.Width > buttonPixels);
                    Assert.Equal(Math.Max(buttonPixels, item.GetPreferredSize(Size.Empty).Width), item.Width);
                }
                else
                {
                    Assert.Equal(ToolStripItemDisplayStyle.Image, item.DisplayStyle);
                    Assert.Equal(buttonPixels, item.Width);
                }

                Assert.Equal(bar.ImageScalingSize, item.Image!.Size);
                Assert.False(item.AutoToolTip);
                Assert.False(string.IsNullOrWhiteSpace(item.ToolTipText));
            });

        Assert.Equal(4, bar.Items.OfType<ToolStripSeparator>().Count());
        Assert.IsType<ToolStripSeparator>(bar.Items[bar.Items.Count - 3]);

        Assert.Equal(
            new[] { "WorkingDirectory", "Refresh", "Open", "Save", "SaveAll", "SaveAs", "Preview", "Validate", "Back", "Forward" },
            bar.Items.OfType<ToolStripButton>().Select(item => item.Name));

        // Directory selection/refresh belong ahead of the first document command.
        Assert.Equal(
            new[] { "WorkingDirectory", "Refresh", "|", "New", "Open", "|", "Save", "SaveAll", "SaveAs",
                "|", "Preview", "Validate", "|", "Back", "Forward" },
            bar.Items.Cast<ToolStripItem>().Select(item => item is ToolStripSeparator ? "|" : item.Name));

        var create = Assert.Single(bar.Items.OfType<ToolStripDropDownButton>());
        Assert.Equal("New", create.Name);
        Assert.False(create.AutoToolTip);
        Assert.Equal("New document (choose a Gondwana format)", create.ToolTipText);
        Assert.False(create.AutoSize);
        Assert.Equal(new Size(buttonPixels, buttonPixels), create.Size);
        using var expected = Gondwana.Tooling.Studio.Shared.WinForms.Theming.ToolingIconResources.TryCreateOxygenBitmap("document-new.png", imagePixels);
        Assert.NotNull(expected);
        var actual = Assert.IsType<Bitmap>(create.Image);
        Assert.Equal(expected.Size, actual.Size);

        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
        }

        Assert.Equal(
            MainForm.NewFileFormats.Select(format => format.Label),
            create.DropDownItems.OfType<ToolStripMenuItem>().Select(item => item.Text));

        ToolStripButton Get(string name) => bar.Items.OfType<ToolStripButton>().Single(item => item.Name == name);
        Assert.Equal("Open documents (Ctrl+O)", Get("Open").ToolTipText);
        Assert.Equal("Save active document (Ctrl+S)", Get("Save").ToolTipText);
        Assert.Equal("Save active document as a new file (Ctrl+Shift+S)", Get("SaveAs").ToolTipText);
        Assert.Equal("Save all modified documents (Ctrl+Alt+S)", Get("SaveAll").ToolTipText);
        Assert.Equal("Choose working directory", Get("WorkingDirectory").ToolTipText);
        Assert.Equal("Refresh working directory", Get("Refresh").ToolTipText);
        Assert.Equal("View active scene in Scene Viewer", Get("Preview").ToolTipText);
        Assert.Equal("Validate active document", Get("Validate").ToolTipText);

        foreach (var (name, fileName) in new[]
        {
            ("Open", "document-open.png"),
            ("Save", "document-save.png"),
            ("SaveAs", "document-save-as.png"),
            ("SaveAll", "document-save-all.png"),
            ("WorkingDirectory", "folder-activities.png")
        })
        {
            using var artwork = Gondwana.Tooling.Studio.Shared.WinForms.Theming.ToolingIconResources.TryCreateOxygenBitmap(fileName, imagePixels);
            Assert.NotNull(artwork);
            var actualArtwork = Assert.IsType<Bitmap>(Get(name).Image);
            Assert.Equal(artwork.Size, actualArtwork.Size);

            for (int y = 0; y < artwork.Height; y++)
            {
                for (int x = 0; x < artwork.Width; x++)
                    Assert.Equal(artwork.GetPixel(x, y), actualArtwork.GetPixel(x, y));
            }
        }
        Assert.False(Get("Save").Enabled);
        Assert.False(Get("SaveAs").Enabled);
        Assert.False(Get("SaveAll").Enabled);
        Assert.False(Get("Preview").Enabled);
        Assert.False(Get("Validate").Enabled);

        var animation = studio.NewDocument("gani");
        Assert.True(Get("Save").Enabled);
        Assert.True(Get("SaveAs").Enabled);
        Assert.True(Get("SaveAll").Enabled);
        Assert.False(Get("Preview").Enabled);
        Assert.True(Get("Validate").Enabled);

        var scene = studio.NewDocument("gscn");
        Assert.True(Get("Preview").Enabled);
        animation.Activate();
        Application.DoEvents();
        Assert.False(Get("Preview").Enabled);
        scene.Activate();
        Application.DoEvents();
        Assert.True(Get("Preview").Enabled);
    });

    [Fact]
    public void ToolbarSaveAsChoosesANewPathForAnAlreadySavedDocument() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var tab = studio.NewDocument("gani");
        var original = Path.Combine(directory, "original.gani");
        var copy = Path.Combine(directory, "copy.gani");
        Assert.True(AwaitUi(studio.SaveDocument(tab, destination: original)));
        var originalBytes = File.ReadAllBytes(original);
        studio.SavePath = _ => copy;

        studio.StudioToolbar.Items["SaveAs"]!.PerformClick();

        Assert.Equal(copy, tab.Document.Path());
        Assert.True(File.Exists(copy));
        Assert.Equal(originalBytes, File.ReadAllBytes(original));
    });

    [Fact]
    public void DocumentNavigationFollowsVisitsAndDiscardsForwardBranch() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var back = studio.StudioToolbar.Items["Back"]!;
        var forward = studio.StudioToolbar.Items["Forward"]!;
        Assert.False(back.Enabled);
        Assert.False(forward.Enabled);
        var first = studio.NewDocument("gani");
        Assert.False(back.Enabled);
        var second = studio.NewDocument("gsnd");
        var third = studio.NewDocument("gscn");
        Assert.True(back.Enabled);
        Assert.False(forward.Enabled);
        back.PerformClick();
        Assert.Same(second, studio.ActiveDocument);
        back.PerformClick();
        Assert.Same(first, studio.ActiveDocument);
        Assert.False(back.Enabled);
        Assert.True(forward.Enabled);
        forward.PerformClick();
        Assert.Same(second, studio.ActiveDocument);
        first.Activate();
        Assert.False(forward.Enabled);
        back.PerformClick();
        Assert.Same(second, studio.ActiveDocument);
        second.CloseApproved = true;
        second.Close();
        Application.DoEvents();
        Assert.DoesNotContain(second, studio.Documents);
        Assert.NotSame(second, studio.ActiveDocument);
    });

    [Fact]
    public void DocumentNavigationReopensClosedPackedEntries() => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var parent = studio.OpenDocument(path);
        var location = NativeLocation(path, "gani");
        var child = studio.OpenDocument(location);
        parent.Activate();
        child.CloseApproved = true;
        child.Close();
        Application.DoEvents();
        studio.StudioToolbar.Items["Back"]!.PerformClick();
        Assert.NotSame(child, studio.ActiveDocument);
        Assert.True(DocumentLocationComparer.Instance.Equals(location, studio.ActiveDocument!.Document.Location));
        studio.StudioToolbar.Items["Forward"]!.PerformClick();
        Assert.Same(parent, studio.ActiveDocument);
    });

    [Fact]
    public void DocumentNavigationSkipsDeletedPackedEntry() => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var first = studio.NewDocument("gsnd");
        var location = NativeLocation(path, "gani");
        var child = studio.OpenDocument(location);
        var last = studio.NewDocument("gscn");
        child.CloseApproved = true;
        child.Close();
        Application.DoEvents();

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            archive.Remove(location.AssetType, location.AssetEntryName!);
            archive.Save();
        }

        studio.StudioToolbar.Items["Back"]!.PerformClick();
        Assert.Same(first, studio.ActiveDocument);
        studio.StudioToolbar.Items["Forward"]!.PerformClick();
        Assert.Same(last, studio.ActiveDocument);
    });

    [Fact]
    public void SaveAllPersistsDirtyDocumentsAndRemainsAvailableForPendingEdits() => RunSta(directory =>
    {
        NativeArchive(directory);
        using var studio = Host(directory);
        WaitForArchives(studio.Browser);
        var animation = studio.NewDocument("gani");
        var sound = studio.NewDocument("gsnd");
        var originalRoot = studio.Browser.Tree.Nodes[0];
        var refreshes = CountDirectoryRefreshes(studio);
        studio.SavePath = document =>
        {
            Assert.Same(originalRoot, studio.Browser.Tree.Nodes[0]);
            return Path.Combine(directory, "all." + document.Extension);
        };

        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        WaitForArchives(studio.Browser);
        Assert.Equal(1, refreshes());
        Assert.NotSame(originalRoot, studio.Browser.Tree.Nodes[0]);
        Assert.True(File.Exists(Path.Combine(directory, "all.gani")));
        Assert.True(File.Exists(Path.Combine(directory, "all.gsnd")));
        Assert.False(animation.Document.Dirty());
        Assert.False(sound.Document.Dirty());

        var saveAll = studio.StudioToolbar.Items.OfType<ToolStripButton>()
            .Single(button => button.Name == "SaveAll");

        // Remains enabled with clean documents so pending PropertyGrid edits can be committed.
        Assert.True(saveAll.Enabled);
        var cleanRoot = studio.Browser.Tree.Nodes[0];
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        Assert.Same(cleanRoot, studio.Browser.Tree.Nodes[0]);
        Assert.Equal(1, refreshes());

        var editor = Assert.IsType<AudioEditorControl>(sound.Document.Editor);
        editor.Document.MarkChanged();
        Assert.True(saveAll.Enabled);
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        WaitForArchives(studio.Browser);
        Assert.Equal(2, refreshes());
        Assert.True(saveAll.Enabled);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAllStopsOnCancelledSaveAndRefreshesOnlyAfterPartialSuccess(bool saveFirst) => RunSta(directory =>
    {
        NativeArchive(directory);
        using var studio = Host(directory);
        WaitForArchives(studio.Browser);
        var animation = studio.NewDocument("gani");
        var sound = studio.NewDocument("gsnd");
        var originalRoot = studio.Browser.Tree.Nodes[0];
        var refreshes = CountDirectoryRefreshes(studio);
        string animationPath = Path.Combine(directory, "partial.gani");
        studio.SavePath = document =>
        {
            Assert.Same(originalRoot, studio.Browser.Tree.Nodes[0]);
            return saveFirst && document.Extension == "gani" ? animationPath : null;
        };

        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        WaitForArchives(studio.Browser);
        Assert.Equal(saveFirst ? 1 : 0, refreshes());
        Assert.Equal(!saveFirst, animation.Document.Dirty());
        Assert.True(sound.Document.Dirty());
        Assert.Equal(saveFirst, File.Exists(animationPath));
        Assert.Empty(Directory.GetFiles(directory, "*.gsnd"));

        if (saveFirst)
        {
            Assert.NotSame(originalRoot, studio.Browser.Tree.Nodes[0]);
            var category = studio.Browser.Tree.Nodes[0].Nodes.Cast<TreeNode>().Single(node => node.Name == "gani");
            Assert.Contains(category.Nodes.Cast<TreeNode>(), node => Equals(node.Tag, animationPath));
        }
        else
            Assert.Same(originalRoot, studio.Browser.Tree.Nodes[0]);

        Assert.True(
            studio.StudioToolbar.Items.OfType<ToolStripButton>()
                .Single(button => button.Name == "SaveAll").Enabled);

        // A later individual save must refresh immediately, even after a cancelled batch.
        Assert.True(AwaitUi(studio.SaveDocument(sound, destination: Path.Combine(directory, "later.gsnd"))));
        Assert.Equal(saveFirst ? 2 : 1, refreshes());
        WaitForArchives(studio.Browser);
    });

    // This fixture has exactly one GAF in the root. The password lookup runs once
    // per directory rebuild, even if the resulting asynchronous scan is cancelled.
    private static Func<int> CountDirectoryRefreshes(MainForm studio)
    {
        int count = 0;
        int ownerThread = Environment.CurrentManagedThreadId;
        var previous = studio.Browser.KnownArchivePassword;
        studio.Browser.KnownArchivePassword = path =>
        {
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
            count++;
            return previous(path);
        };
        return () => count;
    }

    [Fact]
    public void ValidationUsesCurrentDocumentAndIsUnavailableWithNoDocument() => RunSta(directory =>
    {
        using var studio = Host(directory);
        Assert.Null(studio.ValidateActiveDocument());
        var document = studio.NewDocument("gscn");
        var errors = studio.ValidateActiveDocument();
        Assert.NotNull(errors);
        Assert.Equal(document.Document.Validate(), errors);

        if (errors.Count > 0)
            Assert.True(document.Document.IsPaneVisible("Validation"));
    });

    [Fact]
    public void ArchiveDocumentsDoNotClaimDefinitionValidation() => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        studio.OpenDocument(path);

        var validate = studio.StudioToolbar.Items.OfType<ToolStripButton>()
            .Single(button => button.Name == "Validate");

        Assert.False(validate.Enabled);
        Assert.Null(studio.ValidateActiveDocument());
        var child = studio.OpenDocument(NativeLocation(path, "gts"));
        Assert.True(validate.Enabled);
        child.Activate();
        Assert.NotNull(studio.ValidateActiveDocument());
    });

    // Native hosts and manually pumped STA tests may lack an ambient context.
    // Force that case at entry, then pump the original owning UI thread.
    private static bool SaveAllWithoutAmbientContext(MainForm studio)
    {
        var original = SynchronizationContext.Current;
        Task<bool> save;

        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            save = studio.SaveAllDocuments();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        return AwaitUi(save);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAllWritesGafBeforePackedChildrenRegardlessOfOpenOrder(bool withoutContext) => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        // Deliberately open the child first to catch accidental document-list ordering.
        var child = studio.OpenDocument(NativeLocation(path, "gani"));
        RenameFirst(child.Document, "child-edited");
        var parent = studio.OpenDocument(path);
        var asset = (AssetEditorControl)parent.Document.Editor;

        using (var payload = new MemoryStream([4, 5, 6]))
            asset.AssetsFile.Add(AssetTypes.Misc, "unrelated.bin", payload);

        asset.MarkChanged();

        WaitForArchives(studio.Browser);
        var originalRoot = studio.Browser.Tree.Nodes[0];
        var refreshes = CountDirectoryRefreshes(studio);
        var loose = studio.NewDocument("gsnd");
        string loosePath = Path.Combine(root, "loose.gsnd");
        int ownerThread = Environment.CurrentManagedThreadId;
        studio.SavePath = _ =>
        {
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
            // Both archive writes must finish without starting another browser scan.
            Assert.Same(originalRoot, studio.Browser.Tree.Nodes[0]);
            Assert.Equal(0, refreshes());
            return loosePath;
        };

        Assert.True(withoutContext ? SaveAllWithoutAmbientContext(studio) : AwaitUi(studio.SaveAllDocuments()));
        WaitForArchives(studio.Browser);
        Assert.Equal(1, refreshes());
        Assert.NotSame(originalRoot, studio.Browser.Tree.Nodes[0]);
        Assert.True(File.Exists(loosePath));
        Assert.False(loose.Document.Dirty());
        Assert.False(parent.Document.Dirty());
        Assert.False(child.Document.Dirty());
        Assert.Equal(loosePath, studio.Browser.Tree.SelectedNode?.Tag);
        using var saved = StudioArchiveSnapshot.Open(path, null);

        Assert.Equal(
            new byte[] { 4, 5, 6 },
            StudioArchiveSnapshot.Entry(saved.Archive, new(AssetTypes.Misc, path, "unrelated.bin")));

        Assert.Contains(
            "child-edited",
            Encoding.UTF8.GetString(
                StudioArchiveSnapshot.Entry(saved.Archive, NativeLocation(path, "gani"))));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAllDoesNotOverwriteConflictingPackedEntryFromGaf(bool withoutContext) => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var child = studio.OpenDocument(NativeLocation(path, "gsnd"));
        RenameFirst(child.Document, "child-edited");
        var parent = studio.OpenDocument(path);
        var asset = (AssetEditorControl)parent.Document.Editor;

        using (var bytes = new MemoryStream(Encoding.UTF8.GetBytes(NativeJson("gsnd", "parent-edited"))))
            asset.AssetsFile.Add(AssetTypes.AudioDefinition, "nested/same.gsnd", bytes);

        asset.MarkChanged();

        WaitForArchives(studio.Browser);
        var refreshes = CountDirectoryRefreshes(studio);
        Exception? failure = null;
        int ownerThread = Environment.CurrentManagedThreadId;
        studio.ReportError = error =>
        {
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
            failure = error;
        };
        Assert.False(withoutContext ? SaveAllWithoutAmbientContext(studio) : AwaitUi(studio.SaveAllDocuments()));
        WaitForArchives(studio.Browser);
        Assert.Equal(1, refreshes());
        Assert.Null(failure); // Source conflicts now use the explicit resolution workflow.
        Assert.True(child.Document.ContentStale);
        Assert.Contains("[conflict]", child.Text);
        Assert.True(child.Document.Dirty());
        Assert.False(parent.Document.Dirty());
        using var persisted = StudioArchiveSnapshot.Open(path, null);

        Assert.Equal(
            NativeJson("gsnd", "parent-edited"),
            Encoding.UTF8.GetString(StudioArchiveSnapshot.Entry(persisted.Archive, NativeLocation(path, "gsnd"))));
    });
}
