using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void AssetImportSeparatesProposalsFromUnsavedChangesAndValidation() => RunSta(root =>
    {
        string existing = Path.Combine(root, "existing.txt");
        string incoming = Path.Combine(root, "new.txt");
        File.WriteAllText(existing, "old");
        File.WriteAllText(incoming, "new");
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "test.gaf"), null, false, register: false);
        archive.Add(AssetTypes.Misc, existing, "existing.txt");
        var plan = AssetImportPlan.Create(archive,
            [new(existing, AssetTypes.Misc, "existing.txt"), new(incoming, AssetTypes.Misc, "errors/warning.txt")], true);
        using var dialog = new AssetImportPreviewForm(plan);
        var box = Assert.Single(dialog.Controls.OfType<ValidationTextBox>());
        AssertAssetColor(box, "Changes remain unsaved", MessageSeverity.Warning);
        AssertAssetColor(box, "Reuse identical bytes:", MessageSeverity.Info);
        AssertAssetColor(box, "errors/warning.txt", MessageSeverity.Info);
        AssertAssetColor(box, "Conflicts: none.", MessageSeverity.Success);
        Assert.Single(archive.GetAllEntries());
    });

    [Theory]
    [InlineData("Move")]
    [InlineData("Rename")]
    public void AssetRelocationHighlightsWritesAndRetirementBeforeCommit(string action) => RunSta(root =>
    {
        string source = Path.Combine(root, "source.gaf");
        string destination = Path.Combine(root, "target.gaf");

        using (var archive = AssetsFile.LoadOrCreate(source, null, false, register: false))
        {
            using var stream = new MemoryStream([1]);
            archive.Add(AssetTypes.Misc, "data", stream);
            archive.Save();
        }

        var plan = AssetRelocationPlan.MoveArchive(source, destination, root);
        using var dialog = AssetOperationDialog.CreateReview("Review", plan.Preview, action, 144);
        var box = Assert.Single(dialog.Controls.OfType<ValidationTextBox>());
        AssertAssetColor(box, "Move ", MessageSeverity.Info);
        AssertAssetColor(box, "Affected file:", MessageSeverity.Warning);
        AssertAssetColor(box, "Retire whole archive:", MessageSeverity.Warning);
        AssertAssetColor(box, "Conflicts: none.", MessageSeverity.Success);
        Assert.False(File.Exists(destination));
    });

    [Theory]
    [InlineData("External: Image: atlas.png", MessageSeverity.Warning)]
    [InlineData("External URI (unchanged): https://example.com/intro", MessageSeverity.Warning)]
    [InlineData("Inbound scene → source (selector 'warning')", MessageSeverity.Info)]
    [InlineData("Inspected: C:\\art\\WILL BREAK.png", MessageSeverity.Info)]
    [InlineData("Move art.gaf", MessageSeverity.Normal)]
    [InlineData("file containing Blocked: or Conflicts: none.", MessageSeverity.Normal)]
    public void AssetPlansOnlyRecognizeLeadingLabels(string line, MessageSeverity expected) =>
        Assert.Equal(expected, AssetPlanMessages.SeverityFor(line));

    [Fact]
    public void AssetPreviewDistinguishesAuthoredTextUnsupportedFormatsAndFailures() => RunSta(root =>
    {
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "test.gaf"), null, false, register: false);
        archive.Add(AssetTypes.Misc, "data.bin", () => new MemoryStream([1]));
        archive.Add(AssetTypes.TilesheetDefinition, "bad", () => new MemoryStream([1, 2, 3]));
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var preview = new AssetPreviewControl();
        host.Controls.Add(preview);
        host.Show();
        var details = Assert.Single(preview.Controls.OfType<ValidationTextBox>());
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.TilesheetDefinition, "bad", "ERROR: user text"));
        AssertAssetColor(details, "ERROR: user text", MessageSeverity.Normal);
        AssertAssetColor(details, "Preview unavailable:", MessageSeverity.Error);
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.Misc, "data.bin", "WARNING: user text"));
        AssertAssetColor(details, "WARNING: user text", MessageSeverity.Normal);
        var surface = Assert.IsType<Panel>(Private(preview, "_surface"));
        var body = Assert.Single(surface.Controls.OfType<ValidationTextBox>());
        AssertAssetColor(body, "No inline preview", MessageSeverity.Warning);
        preview.Clear();
        AssertAssetColor(details, "No asset selected", MessageSeverity.Normal);
    });

    [Fact]
    public void AssetAudioPreviewResetsFailureColorOnReselection() => RunSta(_ =>
    {
        using var player = new AudioPreviewControl(new PreviewAudioBackend());
        var status = Assert.IsType<Label>(Private(player, "_status"));
        player.ShowError("Missing audio.");
        Assert.Equal(MessageColors.For(MessageSeverity.Error), status.ForeColor);
        player.Configure(null);
        Assert.Equal(MessageColors.For(MessageSeverity.Info), status.ForeColor);
    });

    private static void AssertAssetColor(ValidationTextBox box, string text, MessageSeverity expected)
    {
        Assert.Contains(text, box.Text);
        box.Select(box.Text.IndexOf(text, StringComparison.Ordinal), text.Length);
        Assert.Equal(MessageColors.For(expected).ToArgb(), box.SelectionColor.ToArgb());
    }
}
