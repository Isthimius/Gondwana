using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(96, "Delete")]
    [InlineData(144, "Delete")]
    [InlineData(192, "Delete anyway…")]
    [InlineData(144, "Move")]
    [InlineData(144, "Add and replace")]
    [InlineData(192, "Move and replace")]
    [InlineData(192, "Rename")]
    public void AssetReviewFitsBothButtonsAndDefaultsToCancel(int dpi, string action) => RunSta(_ =>
    {
        using var dialog = AssetOperationDialog.CreateReview("Review", ["Inspected: art.gaf"], action, dpi);
        dialog.Size = dialog.MinimumSize;
        dialog.PerformLayout();
        var bar = Assert.Single(dialog.Controls.OfType<FlowLayoutPanel>());
        bar.PerformLayout();
        var cancel = Assert.IsType<Button>(dialog.CancelButton);
        var commit = Assert.Single(bar.Controls.OfType<Button>(), button => button.DialogResult == DialogResult.OK);
        Assert.Same(cancel, dialog.AcceptButton);
        Assert.Equal(DialogResult.Cancel, cancel.DialogResult);
        Assert.Equal(action, commit.Text);
        Assert.True(commit.Enabled);
        Assert.True(commit.Right < cancel.Left);
        Assert.True(bar.Top >= Assert.Single(dialog.Controls.OfType<TextBoxBase>()).Bottom);

        foreach (var button in new[] { commit, cancel })
        {
            Assert.True(button.AutoSize);
            Assert.True(button.Width >= 108 * dpi / 96);
            Assert.True(button.Height >= 36 * dpi / 96);
            Assert.True(button.Height >= button.GetPreferredSize(Size.Empty).Height);
            Assert.True(bar.DisplayRectangle.Contains(button.Bounds));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeleteReviewColorsTheActualPlanAndDisablesBlockedConfirmation(bool referenced) => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        var entry = referenced ? "images/atlas.png" : "images/unused.png";
        var plan = AssetDeletionPlan.Create(root, [new(AssetTypes.Image, path, entry)]);
        string? blocker = referenced ? "Close the dependent editor." : null;
        using var dialog = AssetOperationDialog.CreateReview("Delete preview", plan.Preview,
            plan.ForceRequired ? "Delete anyway…" : "Delete", 144, blocker);
        var box = Assert.Single(dialog.Controls.OfType<ValidationTextBox>());
        var bar = Assert.Single(dialog.Controls.OfType<FlowLayoutPanel>());
        var commit = Assert.Single(bar.Controls.OfType<Button>(), button => button.DialogResult == DialogResult.OK);
        Assert.Equal(!referenced, commit.Enabled);
        Assert.True(box.ReadOnly);
        Assert.True(box.WordWrap);
        Assert.False(box.DetectUrls);
        CheckColor("Search scope:", "INFO:");
        CheckColor("Inspected:", "INFO:");
        CheckColor("Delete:", "WARNING:");
        CheckColor("Deletion commits to disk.", "WARNING:");

        if (referenced)
        {
            CheckColor("WILL BREAK:", "ERROR:");
            CheckColor("Blocked: Close the dependent editor.", "ERROR:");
        }
        else
            CheckColor("No surviving inbound references", "VALID:");

        void CheckColor(string prefix, string severity)
        {
            string line = box.Lines.First(item => item.StartsWith(prefix, StringComparison.Ordinal));
            box.Select(box.Text.IndexOf(line, StringComparison.Ordinal), line.Length);
            Assert.Equal(ValidationTextBox.ColorFor(severity, ToolingAppearance.Current), box.SelectionColor);
        }
    });

    [Fact]
    public void AssetDeletionKeepsUnrelatedTabsOpenAndLaterPackedSaveKeepsTheDeletion() => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        var loosePath = Path.Combine(root, "other.gscn");
        WriteMonitored(loosePath, "gscn", "other");
        using var studio = Host(root);
        var parent = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(parent.Document.Editor);
        var location = NativeLocation(path, "gts");
        var sibling = studio.OpenDocument(location);
        var loose = studio.OpenDocument(loosePath);
        WaitForArchives(studio.Browser);
        Assert.False(sibling.Document.Dirty());
        Assert.False(loose.Document.Dirty());
        var plan = AssetDeletionPlan.Create(root, [new(AssetTypes.Image, path, "images/unused.png")]);
        Assert.False(plan.ForceRequired);

        studio.ValidateDeletion(plan, path);
        editor.ApplyDeletion(plan);
        VerifySources(studio);
        Assert.Contains(sibling, studio.Documents);
        Assert.Contains(loose, studio.Documents);
        Assert.False(sibling.Document.ContentStale);
        Assert.False(editor.IsDirty);
        Assert.DoesNotContain(editor.AssetsFile.GetAllEntries(), entry => entry.AssetName == "images/unused.png");

        // Saving the still-open child must merge its edit into the archive after deletion.
        RenameFirst(sibling.Document, "edited");
        Assert.True(AwaitUi(studio.SaveDocument(sibling)));
        using var saved = StudioArchiveSnapshot.Open(path, null);
        var sheet = TilesheetDefinitionSerializer.Instance.LoadDocument(saved.Archive, location.AssetEntryName!);
        Assert.Equal("edited", Assert.Single(sheet.Definitions).Name);
        Assert.Contains(saved.Archive.GetAllEntries(), entry => entry.AssetName == "images/atlas.png");
        Assert.DoesNotContain(saved.Archive.GetAllEntries(), entry => entry.AssetName == "images/unused.png");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssetDeletionNamesOpenTargetOrDependentEvenWhenForced(bool deleteReferencedImage) => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        using var studio = Host(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        var location = NativeLocation(path, "gts");
        var child = studio.OpenDocument(location);
        Assert.False(child.Document.Dirty());
        var target = deleteReferencedImage ? new AssetLocation(AssetTypes.Image, path, "images/atlas.png") : location;
        var plan = AssetDeletionPlan.Create(root, [target]);
        Assert.Equal(deleteReferencedImage, plan.ForceRequired);
        var original = File.ReadAllBytes(path);

        var error = Assert.Throws<InvalidOperationException>(() => editor.ApplyDeletion(plan, force: true));
        Assert.Contains(child.Document.Caption, error.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Contains(child, studio.Documents);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void AssetDeletionBlocksAnUntitledDocumentWithUnknownReferences() => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        using var studio = Host(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        var draft = studio.NewDocument("gscn");
        var plan = AssetDeletionPlan.Create(root, [new(AssetTypes.Image, path, "images/unused.png")]);
        Assert.False(plan.ForceRequired);
        var original = File.ReadAllBytes(path);

        var error = Assert.Throws<InvalidOperationException>(() => editor.ApplyDeletion(plan));
        Assert.Contains(draft.Document.Caption, error.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
    });

    [Fact]
    public void AssetDeletionChecksOutOfScopeEditsBeforeWatcherDelivery() => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        var other = Path.Combine(root, "other.gts");
        var sheet = PreviewSheet("other");
        File.WriteAllText(other, TilesheetDefinitionSerializer.Instance.ToJson(sheet));
        using var studio = Host(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        var tab = studio.OpenDocument(other);
        var plan = AssetDeletionPlan.Create(path, [new(AssetTypes.Image, path, "images/unused.png")]);
        editor.ValidateDeletionPlan(plan);
        var original = File.ReadAllBytes(path);

        // Change a saved definition outside the GAF between preview and commit, without pumping UI events.
        sheet.Image = new() { AssetsFilePath = "assets.gaf", AssetEntryName = "images/unused.png" };
        File.WriteAllText(other, TilesheetDefinitionSerializer.Instance.ToJson(sheet));
        Assert.False(tab.Document.ContentStale);
        var error = Assert.Throws<InvalidOperationException>(() => editor.ApplyDeletion(plan));
        Assert.Contains(tab.Document.Caption, error.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
    });

    [Fact]
    public void AssetDeletionRejectsAnUnverifiedPluginDocument() => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        var pluginPath = Path.Combine(root, "sample.gvid");
        File.WriteAllText(pluginPath, "original");
        using var studio = OpenPluginStudio(root, CopyDocumentPlugin());
        var tab = studio.OpenDocument(pluginPath);
        var plan = AssetDeletionPlan.Create(path, [new(AssetTypes.Image, path, "images/unused.png")]);
        Assert.False(tab.Document.Dirty());
        var error = Assert.Throws<InvalidOperationException>(() => studio.ValidateDeletion(plan, path));
        Assert.Contains(tab.Document.Caption, error.Message);
        Assert.Contains("plugin", error.Message);
    });

    [Fact]
    public void AssetDeletionPreviewChecksTheWholeOpenArchiveButOnlyTheEditedEntryForPackedTabs() => RunSta(root =>
    {
        var path = CreateDeletionGuardArchive(root);
        using var studio = Host(root);
        var editor = Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor);
        studio.OpenDocument(NativeLocation(path, "gts"));
        WaitForArchives(studio.Browser);

        using (var external = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            using var stream = new MemoryStream([1, 2, 3]);
            external.Add(AssetTypes.Misc, "extra.bin", stream);
            external.Save();
        }

        var plan = AssetDeletionPlan.Create(path, [new(AssetTypes.Image, path, "images/unused.png")]);
        studio.ValidateDeletion(plan, path);
        var error = Assert.Throws<InvalidOperationException>(() => editor.ValidateDeletionPlan(plan));
        Assert.Contains("differs from disk", error.Message);
        Assert.Throws<InvalidOperationException>(() => editor.ApplyDeletion(plan));
    });

    private static string CreateDeletionGuardArchive(string root)
    {
        var path = Path.Combine(root, "assets.gaf");
        var image = Path.Combine(root, "atlas.png");
        WritePreviewImage(image, Color.Blue);
        var sheet = PreviewSheet("terrain");
        sheet.Image = new() { AssetEntryName = "images/atlas.png" };
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.Image, image, "images/atlas.png");
        archive.Add(AssetTypes.Image, image, "images/unused.png");
        using var document = new MemoryStream(Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheet)));
        archive.Add(AssetTypes.TilesheetDefinition, NativeLocation(path, "gts").AssetEntryName!, document);
        archive.Save();
        return path;
    }
}
