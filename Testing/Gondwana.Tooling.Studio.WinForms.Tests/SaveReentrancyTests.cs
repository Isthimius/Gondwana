using System.Reflection;
using System.Security.Cryptography;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ArchiveReceiptSurvivesDelayedWorkspaceRefresh(bool packed, bool restoreOriginal) => RunSta(root =>
    {
        var path = NativeArchive(root);
        var original = File.ReadAllBytes(path);
        using var studio = Host(root);
        var parent = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(parent.Document.Editor);
        var writing = packed ? studio.OpenDocument(NativeLocation(path, "gts")) : parent;

        if (packed)
            RenameFirst(writing.Document, "published");
        else
            editor.ApplyImport(HistoryImport(editor, root));

        string? notifiedVersion = null;
        editor.Changed += (_, _) => notifiedVersion = editor.SourceVersion.PhysicalHash;
        Assert.True(AwaitUi(studio.SaveDocument(writing)));
        var installed = SHA256.HashData(File.ReadAllBytes(path));
        Assert.Equal(Convert.ToHexString(installed), notifiedVersion);
        Assert.Equal(installed, parent.Document.ArchiveHash);
        editor.WorkspaceChanged();
        Assert.Equal(installed, parent.Document.ArchiveHash);

        if (restoreOriginal)
        {
            var temporary = path + ".original";
            File.WriteAllBytes(temporary, original);
            File.Replace(temporary, path, null);
        }

        studio.VerifyDocumentSources();
        Application.DoEvents();
        Assert.Equal(restoreOriginal, parent.Document.ContentStale);
        editor.ApplyImport(HistoryImport(editor, root, "latest.bin"));
        Assert.Equal(!restoreOriginal, AwaitUi(studio.SaveDocument(parent)));
        Assert.Equal(restoreOriginal, parent.Document.Dirty());

        if (restoreOriginal)
            Assert.Equal(original, File.ReadAllBytes(path));
        else
        {
            using var snapshot = StudioArchiveSnapshot.Open(path, null);
            Assert.Contains(snapshot.Archive.GetAllEntries(), entry => entry.AssetName == "latest.bin");
            Assert.Equal(snapshot.Hash, parent.Document.ArchiveHash);
        }
    });

    [Theory]
    [InlineData("loose")]
    [InlineData("packed")]
    [InlineData("archive")]
    public void SaveAsCallbackOpensTheAdoptingOwnerAndTheOriginalBytes(string source) => RunSta(root =>
    {
        var path = Path.Combine(root, source == "loose" ? "original.gts" : "original.gaf");
        var target = Path.Combine(root, source == "archive" ? "copy.gaf" : "copy.gts");

        if (source == "loose")
            File.WriteAllText(path, NativeJson("gts"));
        else if (source == "packed")
            NativeArchive(root, Path.GetFileName(path));
        else
        {
            using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
            archive.Save();
        }

        var original = File.ReadAllBytes(path);
        using var studio = Host(root);
        var location = source == "packed" ? NativeLocation(path, "gts") : new AssetLocation(AssetTypes.Misc, path);
        var tab = studio.OpenDocument(location);
        StudioDockDocument? reopened = null;

        if (tab.Document.Editor is AssetEditorControl assets)
            assets.ApplyImport(HistoryImport(assets, root));
        else
            Assert.IsType<TilesheetEditorControl>(tab.Document.Editor).Document.RenameDefinition("copy");

        tab.Document.Changed += Reenter;
        Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: target)));
        Assert.NotNull(reopened);
        Assert.NotSame(tab, reopened);
        Assert.Same(reopened, studio.OpenDocument(location));
        Assert.Same(tab, studio.OpenDocument(target));
        Assert.Equal(2, studio.Documents.Count);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.False(tab.Document.Dirty());

        if (source == "archive")
            Assert.Empty(Assert.IsType<AssetEditorControl>(reopened.Document.Editor).AssetsFile.GetAllEntries());
        else
        {
            Assert.Equal("first", reopened.Document.SelectedMember);
            Assert.Equal("copy", TilesheetDefinitionSerializer.Instance.LoadAll(target)[0].Name);
        }

        Assert.True(AwaitUi(studio.SaveDocument(tab)));

        void Reenter(object? sender, EventArgs args)
        {
            if (tab.Document.Path() != target)
                return;

            tab.Document.Changed -= Reenter;
            ((IStudioPluginHostServices)studio).OpenDocument(target);
            Assert.Single(studio.Documents);
            reopened = studio.OpenDocument(location);
        }
    });

    [Fact]
    public void OpeningAPluginFileBlocksACompetingSaveAsUntilTheFactoryReturns() => RunSta(root =>
    {
        var path = Path.Combine(root, "source.gvid");
        var target = Path.Combine(root, "target.gvid");
        File.WriteAllText(path, "mine");
        File.WriteAllText(target, "theirs");
        using var studio = Host(root);
        var registry = (StudioEditorRegistry)typeof(MainForm).GetField("_editors",
            BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(studio)!;
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        StudioDockDocument? saving = null;
        bool? nestedSave = null;
        registry.Register(new("gvid", "Video", (_, file) =>
        {
            if (file == target)
                nestedSave = AwaitUi(studio.SaveDocument(saving!, saveAs: true, destination: target));

            return ContractFixturePlugin.CreateVideo(file);
        }), () => true);

        saving = studio.OpenDocument(path);
        var opening = studio.OpenDocument(target);
        Assert.False(nestedSave);
        Assert.Single(errors);
        Assert.Equal("theirs", File.ReadAllText(target));
        Assert.Same(saving, studio.OpenDocument(path));
        Assert.Same(opening, studio.OpenDocument(target));
        Assert.Equal(2, studio.Documents.Count);
        opening.Close();
        Assert.True(AwaitUi(studio.SaveDocument(saving, saveAs: true, destination: target)));
        Assert.Equal("mine", File.ReadAllText(target));
    });

    [Fact]
    public void PackedExtractionNotificationFailureKeepsTheInstalledLooseVersion() => RunSta(root =>
    {
        var path = NativeArchive(root, password: "test");
        var original = File.ReadAllBytes(path);
        var target = Path.Combine(root, "copy.gts");
        using var studio = Host(root);
        var location = NativeLocation(path, "gts");
        var tab = studio.OpenDocument(location, "test");
        var model = tab.Document;
        RenameFirst(model, "installed");
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        model.Changed += FailOnce;
        Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: target)));
        Assert.Contains("after extraction", Assert.Single(errors).Message);
        Assert.Equal("installed", TilesheetDefinitionSerializer.Instance.LoadAll(target)[0].Name);
        Assert.Null(model.ArchiveHash);
        Assert.Null(model.ArchivePassword);
        Assert.Null(model.OriginalEntry);
        Assert.Equal(DocumentSourceVersion.Read(model.Location!), model.AcceptedSource);
        Assert.True(model.Sources.TryGetValue(model.Location!, out var registration));
        Assert.Equal(model.AcceptedSource, registration.Accepted);
        Assert.False(model.Sources.ContainsKey(location));
        Assert.Same(tab, studio.OpenDocument(target));
        Assert.Equal("first", studio.OpenDocument(location, "test").Document.SelectedMember);
        Assert.True(AwaitUi(studio.SaveDocument(tab)));
        Assert.Equal(original, File.ReadAllBytes(path));

        void FailOnce(object? sender, EventArgs args)
        {
            if (model.Path() != target)
                return;

            model.Changed -= FailOnce;
            throw new InvalidOperationException("after extraction");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LastPluginDirtyCheckCannotInvalidateTheBatch(bool addDocument)
    {
        int revision = 0;
        int checks = 0;
        var first = new DocumentClose(() => false, () => false, () => true, () => DialogResult.Cancel,
            () => throw new InvalidOperationException(), notifications: () => revision);
        var tabs = new List<DocumentClose> { first };
        var second = new DocumentClose(() => false, () =>
        {
            if (++checks == 4)
            {
                if (addDocument)
                    tabs.Add(first);
                else
                    revision++;
            }

            return false;
        }, () => true, () => DialogResult.Cancel, () => throw new InvalidOperationException());
        tabs.Add(second);
        Assert.False(DocumentClose.IsBatchClean(tabs.ToArray(), tabs.ToArray));
        Assert.Equal(4, checks);
    }

    [Fact]
    public void CancelledStandaloneShutdownCannotDiscardALaterTabEdit() => RunSta(root =>
    {
        var path = NativeArchive(root);
        var original = File.ReadAllBytes(path);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        var tab = StandaloneTab(editor);
        int prompts = 0;
        var prompt = tab.GetType().GetProperty("AskSave", BindingFlags.Instance | BindingFlags.NonPublic)!;
        prompt.SetValue(tab, (Func<DialogResult>)(() =>
        {
            prompts++;
            return DialogResult.Cancel;
        }));

        host.FormClosing += (_, args) => args.Cancel = true;
        host.Close();
        Assert.False(host.IsDisposed);
        Assert.False(Assert.IsAssignableFrom<IStandaloneDocument>(tab).CloseApproved);
        editor.ApplyImport(HistoryImport(editor, root));
        tab.Close();
        Assert.Equal(1, prompts);
        Assert.False(tab.IsDisposed);
        Assert.True(editor.IsDirty);
        Assert.Contains(editor.AssetsFile.GetAllEntries(), entry => entry.AssetName == "nested/new.bin");
        Assert.Equal(original, File.ReadAllBytes(path));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SaveAsUsesTheDestinationChosenBeforeValidation(bool existed, bool changed) => RunSta(root =>
    {
        var path = Path.Combine(root, "source.gts");
        var target = Path.Combine(root, "target.gts");
        File.WriteAllText(path, NativeJson("gts"));

        if (existed)
            File.WriteAllText(target, NativeJson("gts", "approved"));

        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        RenameFirst(tab.Document, "mine");
        studio.SavePath = _ => target;
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        int prompts = 0;
        studio.AllowInvalidSave = _ =>
        {
            prompts++;

            if (changed && existed)
                ReplaceMonitoredFile(target, NativeJson("gts", "external"));
            else if (changed)
                File.WriteAllText(target, NativeJson("gts", "external"));

            return true;
        };

        Assert.Equal(!changed, AwaitUi(studio.SaveDocument(tab, saveAs: true)));
        Assert.Equal(1, prompts);
        Assert.Equal(NativeJson("gts"), File.ReadAllText(path));
        Assert.Equal(changed ? "external" : "mine", TilesheetDefinitionSerializer.Instance.LoadAll(target)[0].Name);
        Assert.Equal(changed ? path : target, tab.Document.Path());
        Assert.Equal(changed, tab.Document.Dirty());

        if (changed)
        {
            Assert.IsType<DocumentSourceConflictException>(Assert.Single(errors));
            Assert.Same(tab, studio.OpenDocument(path));
            studio.AllowInvalidSave = _ => true;
            Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs: true)));
            Assert.Equal("mine", TilesheetDefinitionSerializer.Instance.LoadAll(target)[0].Name);
        }
        else
            Assert.Empty(errors);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAllRechecksEditsWhenTheToolbarIsRestored(bool openTab) => RunSta(root =>
    {
        var path = Path.Combine(root, "first.gts");
        File.WriteAllText(path, NativeJson("gts"));
        using var studio = Host(root);
        var first = studio.OpenDocument(path);
        var button = studio.StudioToolbar.Items["SaveAll"]!;
        Assert.True(button.Enabled);
        button.EnabledChanged += EditOnRestore;
        var saved = AwaitUi(studio.SaveAllDocuments());
        Assert.True(button.Enabled);
        Assert.Equal(openTab ? 2 : 1, studio.Documents.Count);
        Assert.Equal(!openTab, first.Document.Dirty());
        Assert.Equal(openTab ? "first" : "late", first.Document.SelectedMember);
        Assert.Equal("first", TilesheetDefinitionSerializer.Instance.LoadAll(path)[0].Name);
        Assert.False(saved);

        void EditOnRestore(object? sender, EventArgs args)
        {
            if (!button.Enabled)
                return;

            button.EnabledChanged -= EditOnRestore;

            if (openTab)
                studio.NewDocument("gts");
            else
                Assert.IsType<TilesheetEditorControl>(first.Document.Editor).Document.RenameDefinition("late");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAllRechecksTheEntireBatchAfterTheLastPluginCommit(bool openTab) => RunSta(root =>
    {
        var path = Path.Combine(root, "first.gts");
        File.WriteAllText(path, NativeJson("gts"));
        using var studio = Host(root);
        var first = studio.OpenDocument(path);
        int commits = 0;
        RegisterReviewPlugin(studio, () => false, () =>
        {
            if (++commits == 3)
            {
                if (openTab)
                    studio.NewDocument("gts");
                else
                    Assert.IsType<TilesheetEditorControl>(first.Document.Editor).Document.RenameDefinition("late");
            }

            return true;
        });

        studio.NewDocument("review");
        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        Assert.Equal(3, commits);
        Assert.Equal(openTab ? 3 : 2, studio.Documents.Count);
        Assert.Equal(!openTab, first.Document.Dirty());
        Assert.Equal("first", TilesheetDefinitionSerializer.Instance.LoadAll(path)[0].Name);
        Assert.False(first.CloseApproved);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResumedShutdownRechecksAllTabsAfterTheLastPluginDirtyCallback(bool openTab) => RunSta(root =>
    {
        var path = Path.Combine(root, "first.gts");
        File.WriteAllText(path, NativeJson("gts"));
        using var studio = Host(root);
        var first = studio.OpenDocument(path);
        bool armed = false;
        RegisterReviewPlugin(studio, Dirty, () => true);
        studio.NewDocument("review");
        Assert.True(AwaitUi(studio.ApproveShutdown()));
        Assert.True(studio.ShutdownStillApproved());

        armed = true;
        Assert.False(studio.ShutdownStillApproved());
        Assert.False(armed);
        Assert.Equal(openTab ? 3 : 2, studio.Documents.Count);
        Assert.Equal(!openTab, first.Document.Dirty());

        bool Dirty()
        {
            if (!armed)
                return false;

            armed = false;

            if (openTab)
                studio.NewDocument("gts");
            else
                Assert.IsType<TilesheetEditorControl>(first.Document.Editor).Document.RenameDefinition("late");

            return false;
        }
    });

    private static void RegisterReviewPlugin(MainForm studio, Func<bool> dirty, Func<bool> commit)
    {
        var registry = (StudioEditorRegistry)typeof(MainForm).GetField("_editors",
            BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(studio)!;
        registry.Register(new("review", "Review", (_, _) => new StudioDocument
        {
            Editor = new UserControl(),
            Path = () => null,
            Dirty = dirty,
            CommitEdits = commit,
            Save = (_, _) => throw new InvalidOperationException(),
            Validate = () => [],
            PaneNames = [],
            ShowPane = _ => false,
            IsPaneVisible = _ => false,
            ShowAllPanes = () => { },
            ResetLayout = () => { }
        }), () => true);
    }
}
