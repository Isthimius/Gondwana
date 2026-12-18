using Gondwana.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArchiveReceiptReopensWithoutRewritingOrAdvancingFailedCheckpoints(bool replaceAgain) => RunSta(root =>
    {
        var path = NativeArchive(root);
        var location = NativeLocation(path, "gts");
        using var source = StudioArchiveSnapshot.Open(path, null);
        using var parent = StudioDocument.Create("gaf", root, path, archive: source.Archive);
        source.Detach();
        parent.ArchiveHash = source.Hash;
        using var child = StudioDocument.Create("gts", root, path, archive: source.Archive, entryName: location.AssetEntryName);
        child.ArchiveHash = source.Hash;
        child.OriginalEntry = StudioArchiveSnapshot.Entry(source.Archive, location);
        var original = child.AcceptedSource!;
        var editor = Assert.IsType<TilesheetEditorControl>(child.Editor);
        editor.Document.RenameDefinition("persisted");
        var bytes = child.SerializePacked!();
        using var dependent = StudioDocument.Create("gsnd", root);
        dependent.Subscriptions.Dependencies.Add(location, original);
        using var unrelated = StudioDocument.Create("gsnd", root);
        var saves = new StudioSaveCoordinator(child);
        int installs = 0;
        AssetLocation? adopted = null;

        StudioSaveResult Save()
        {
            var request = saves.Prepare(false, null, false, _ => null, _ => true, _ => { },
                target => adopted = target, (_, _) => { }, out _);
            Assert.NotNull(request);
            return saves.Archives.Save(request, () => [child, parent, dependent, unrelated], action => action(), () => installs++);
        }

        saves.Archives.Reopen = (_, _) => throw new IOException("Injected reopen failure");
        var error = Assert.Throws<InvalidOperationException>(() => Save());
        Assert.Contains("Retry Save", error.Message);
        Assert.Contains("Injected reopen failure", error.Message);
        Assert.Null(adopted);
        Assert.True(child.Dirty());
        Assert.Equal(original, child.AcceptedSource);
        Assert.Equal(source.Hash, parent.ArchiveHash);
        Assert.False(dependent.PreviewStale);
        Assert.NotEqual(bytes, StudioArchiveSnapshot.Entry(source.Archive, location));

        using (var actual = StudioArchiveSnapshot.Open(path, null))
            Assert.Equal(bytes, StudioArchiveSnapshot.Entry(actual.Archive, location));

        editor.Document.RenameDefinition("newer");
        saves.Archives.Reopen = StudioArchiveSnapshot.Open;

        if (replaceAgain)
        {
            using (var changed = AssetsFile.LoadOrCreate(path, null, false, register: false))
            {
                AddNative(changed, "gts", location.AssetEntryName!, "external");
                changed.Save();
            }

            var external = File.ReadAllBytes(path);
            Assert.Contains("changed again", Assert.Throws<InvalidOperationException>(() => Save()).Message);
            Assert.Equal(external, File.ReadAllBytes(path));
            Assert.Equal(original, child.AcceptedSource);
            Assert.Equal(source.Hash, parent.ArchiveHash);
            Assert.True(child.Dirty());
            Assert.Equal(1, installs);
            return;
        }

        var archiveEditor = Assert.IsType<AssetEditorControl>(parent.Editor);
        archiveEditor.ApplyImport(HistoryImport(archiveEditor, root));
        Assert.Contains("unsaved changes", Assert.Throws<InvalidOperationException>(() => Save()).Message);
        Assert.Null(adopted);
        Assert.Equal(1, installs);
        Assert.Equal(original, child.AcceptedSource);
        Assert.Equal(source.Hash, parent.ArchiveHash);
        Assert.False(dependent.PreviewStale);
        archiveEditor.History.Undo();
        var result = Save();
        Assert.True(DocumentLocationComparer.Instance.Equals(location, adopted));
        Assert.True(result.RecoveredOlderCheckpoint);
        Assert.Equal([child, parent, dependent], result.Refresh);
        Assert.True(dependent.PreviewStale);
        Assert.Equal(1, installs);
        Assert.Equal(bytes, StudioArchiveSnapshot.Entry(source.Archive, location));
        Assert.Equal(child.ArchiveHash, parent.ArchiveHash);
        Assert.True(child.Dirty());
        Assert.Equal("newer", child.SelectedMember);
        editor.Document.History.Undo();
        Assert.False(child.Dirty());
        editor.Document.History.Redo();
        Assert.True(child.Dirty());
        Assert.False(Save().RecoveredOlderCheckpoint);
        Assert.Equal(2, installs);
        Assert.False(child.Dirty());
        using var saved = StudioArchiveSnapshot.Open(path, null);
        Assert.Equal(child.SerializePacked!(), StudioArchiveSnapshot.Entry(saved.Archive, location));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedArchiveReopenBlocksShutdownAndRetryVerifiesSameDestination(bool saveAs) => RunSta(root =>
    {
        var path = Path.Combine(root, "original.gaf");

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
            archive.Save();

        var destination = saveAs ? Path.Combine(root, "copy.gaf") : path;
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        editor.ApplyImport(HistoryImport(editor, root));
        var before = tab.Document.ArchiveHash;
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        var ui = Environment.CurrentManagedThreadId;
        int installs = 0;
        studio.BeforeArchiveInstall = () =>
        {
            Assert.Equal(ui, Environment.CurrentManagedThreadId);
            installs++;
        };
        tab.Saves.Archives.Reopen = (_, _) =>
        {
            Assert.NotEqual(ui, Environment.CurrentManagedThreadId);
            throw new IOException("injected re-open failure");
        };

        Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs, destination)));
        Assert.Contains("injected re-open failure", Assert.Single(errors).Message);
        Assert.True(tab.Document.Dirty());
        Assert.Equal(before, tab.Document.ArchiveHash);
        Assert.Equal(path, editor.FilePath);
        Assert.Same(tab, studio.OpenDocument(path));
        var installed = File.ReadAllBytes(destination);

        if (saveAs)
        {
            // This failed copy has not changed the original. Returning to its saved state is clean.
            editor.History.Undo();
            Assert.False(tab.Document.Dirty());
            editor.History.Redo();
        }
        else
        {
            studio.AskSave = _ => DialogResult.Yes;
            Assert.False(AwaitUi(studio.ApproveShutdown()));
            Assert.False(tab.CloseApproved);
        }

        tab.Saves.Archives.Reopen = StudioArchiveSnapshot.Open;
        Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs, destination)));
        Assert.Equal(1, installs);
        Assert.Equal(installed, File.ReadAllBytes(destination));
        Assert.Equal(destination, editor.FilePath);
        Assert.Same(tab, studio.OpenDocument(destination));
        Assert.False(tab.Document.Dirty());
        using var saved = StudioArchiveSnapshot.Open(destination, null);
        Assert.Equal(saved.Hash, tab.Document.ArchiveHash);
        Assert.Contains(saved.Archive.GetAllEntries(), entry => entry.AssetName == "nested/new.bin");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoAfterFailedArchiveReopenStillRequiresVerificationAndSave(bool packed) => RunSta(root =>
    {
        var path = packed ? NativeArchive(root) : Path.Combine(root, "empty.gaf");

        if (!packed)
        {
            using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
            archive.Save();
        }

        using var studio = Host(root);
        var location = NativeLocation(path, "gts");
        var tab = packed ? studio.OpenDocument(location) : studio.OpenDocument(path);
        var history = tab.Document.History!;

        if (packed)
            Assert.IsType<TilesheetEditorControl>(tab.Document.Editor).Document.RenameDefinition("installed");
        else
        {
            var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
            editor.ApplyImport(HistoryImport(editor, root));
        }

        int installs = 0;
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        studio.BeforeArchiveInstall = () => installs++;
        tab.Saves.Archives.Reopen = (_, _) => throw new IOException("injected reopen failure");
        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        Assert.Contains("injected reopen failure", Assert.Single(errors).Message);
        var installed = File.ReadAllBytes(path);
        history.Undo();
        Assert.False(history.IsDirty);
        Assert.True(tab.Document.Dirty());
        Assert.Contains("*", tab.Text);

        if (!packed)
        {
            // A second failure at another destination must not supersede the original receipt.
            var copy = Path.Combine(root, "copy.gaf");
            Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: copy)));
            Assert.True(File.Exists(copy));
            Assert.Equal(path, tab.Document.Path());
            Assert.True(tab.Document.Dirty());
        }

        studio.AskSave = _ => DialogResult.Cancel;
        Assert.False(AwaitUi(studio.ApproveShutdown()));
        Assert.False(tab.CloseApproved);
        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        Assert.Equal(installed, File.ReadAllBytes(path));

        tab.Saves.Archives.Reopen = StudioArchiveSnapshot.Open;
        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        Assert.Contains("previous save was verified", errors[^1].Message);
        Assert.True(history.IsDirty);
        Assert.Equal(packed ? 1 : 2, installs);
        Assert.Equal(installed, File.ReadAllBytes(path));
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        Assert.False(tab.Document.Dirty());
        Assert.Equal(packed ? 2 : 3, installs);
        using var saved = StudioArchiveSnapshot.Open(path, null);

        if (packed)
            Assert.Equal(tab.Document.SerializePacked!(), StudioArchiveSnapshot.Entry(saved.Archive, location));
        else
            Assert.Empty(saved.Archive.GetAllEntries());
    });

    [Fact]
    public void WorkspaceNotificationCannotAdoptUnseenArchiveBytes() => RunSta(root =>
    {
        string path = NativeArchive(root);
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        var accepted = tab.Document.ArchiveHash;
        Assert.NotNull(accepted);

        using (var replacement = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            using var bytes = new MemoryStream([1, 2, 3]);
            replacement.Add(AssetTypes.Misc, "external.bin", bytes);
            replacement.Save();
        }

        var external = File.ReadAllBytes(path);
        editor.WorkspaceChanged();
        Assert.Equal(accepted, tab.Document.ArchiveHash);
        editor.ApplyImport(HistoryImport(editor, root));
        int prompts = 0;
        studio.AskSourceConflict = _ =>
        {
            prompts++;
            return MainForm.SourceConflictChoice.KeepEdits;
        };

        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        Application.DoEvents();
        Assert.Equal(1, prompts);
        Assert.True(tab.Document.ContentStale);
        Assert.True(tab.Document.Dirty());
        Assert.Equal(external, File.ReadAllBytes(path));
    });

    [Fact]
    public void LooseSaveAsSupersedesAnUnverifiedPackedSave() => RunSta(root =>
    {
        var path = NativeArchive(root);
        var copy = Path.Combine(root, "copy.gts");
        using var studio = Host(root);
        var tab = studio.OpenDocument(NativeLocation(path, "gts"));
        var sheet = Assert.IsType<TilesheetEditorControl>(tab.Document.Editor).Document;
        sheet.RenameDefinition("installed");
        studio.ReportError = error => Assert.Contains("injected reopen failure", error.Message);
        tab.Saves.Archives.Reopen = (_, _) => throw new IOException("injected reopen failure");
        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        var installed = File.ReadAllBytes(path);
        sheet.History.Undo();
        Assert.True(tab.Document.Dirty());
        Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: copy)));
        Assert.False(tab.Document.Dirty());
        Assert.Same(tab, studio.OpenDocument(copy));
        Assert.Equal(NativeJson("gts"), File.ReadAllText(copy));
        Assert.Equal(installed, File.ReadAllBytes(path));
    });

    [Fact]
    public void FailedSaveAsNotificationRetainsTheAdoptedArchiveAndRetryReceipt() => RunSta(root =>
    {
        string original = Path.Combine(root, "original.gaf");
        string destination = Path.Combine(root, "copy.gaf");

        using (var archive = AssetsFile.LoadOrCreate(original, null, false, register: false))
            archive.Save();

        using var studio = Host(root);
        var tab = studio.OpenDocument(original);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        editor.ApplyImport(HistoryImport(editor, root));
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        int installs = 0;
        studio.BeforeArchiveInstall = () => installs++;
        editor.Changed += FailNotification;
        Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: destination)));
        Assert.Contains("injected notification failure", Assert.Single(errors).Message);
        Assert.Equal(destination, editor.FilePath);
        Assert.True(tab.Document.Dirty());
        Assert.Same(tab, studio.OpenDocument(destination));
        var entry = new AssetLocation(AssetTypes.Misc, destination, "nested/new.bin");
        Assert.Equal(new byte[] { 1, 2, 3 }, StudioArchiveSnapshot.Entry(editor.AssetsFile, entry));
        var installed = File.ReadAllBytes(destination);
        Assert.True(AwaitUi(studio.SaveDocument(tab)));
        Assert.False(tab.Document.Dirty());
        Assert.Equal(1, installs);
        Assert.Equal(installed, File.ReadAllBytes(destination));
        using var reopened = StudioArchiveSnapshot.Open(destination, null);
        Assert.Equal(reopened.Hash, tab.Document.ArchiveHash);
        Assert.Equal(new byte[] { 1, 2, 3 }, StudioArchiveSnapshot.Entry(reopened.Archive, entry));
        editor.History.Undo();
        Assert.True(editor.IsDirty);
        Assert.Empty(editor.AssetsFile.GetAllEntries());

        void FailNotification(object? sender, EventArgs e)
        {
            editor.Changed -= FailNotification;
            throw new InvalidOperationException("injected notification failure");
        }
    });

    [Fact]
    public void InvalidDefinitionDuringArchiveCopyExplainsWhichContentNeedsRepair() => RunSta(root =>
    {
        // This fixture intentionally includes draft tilesheets without source images.
        var path = NativeArchive(root);
        var destination = Path.Combine(root, "copy.gaf");
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        editor.ApplyImport(HistoryImport(editor, root));
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: destination)));
        var error = Assert.IsType<InvalidDataException>(Assert.Single(errors));
        Assert.Contains("assets.gaf", error.Message);
        Assert.Contains("Tilesheet", error.Message);
        Assert.Contains("correct", error.Message);
        Assert.Same(tab, studio.ActiveDocument);
        Assert.True(tab.Document.Dirty());
        Assert.False(File.Exists(destination));
    });

    [Fact]
    public void PackedInstallRechecksParentEditsBeforeReplacingTheArchive() => RunSta(root =>
    {
        var path = NativeArchive(root);
        var original = File.ReadAllBytes(path);
        using var studio = Host(root);
        var parent = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(parent.Document.Editor);
        var child = studio.OpenDocument(NativeLocation(path, "gts"));
        RenameFirst(child.Document, "edited");
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        studio.BeforeArchiveInstall = () =>
        {
            using var bytes = new MemoryStream([9]);
            editor.AssetsFile.Add(AssetTypes.Misc, "new.bin", bytes);
            editor.MarkChanged();
        };

        Assert.False(AwaitUi(studio.SaveDocument(child)));
        Assert.Contains("unsaved", Assert.Single(errors).Message);
        Assert.True(parent.Document.Dirty());
        Assert.True(child.Document.Dirty());
        Assert.Equal(original, File.ReadAllBytes(path));
        studio.BeforeArchiveInstall = null;
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        using var saved = StudioArchiveSnapshot.Open(path, null);
        Assert.Equal(new byte[] { 9 }, StudioArchiveSnapshot.Entry(saved.Archive, new(AssetTypes.Misc, path, "new.bin")));
        Assert.Equal(child.Document.SerializePacked!(), StudioArchiveSnapshot.Entry(saved.Archive, child.Document.Location!));
    });
}
