using Gondwana.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ReviewedArchiveReplacementRequiresExplicitConsent(bool hosted, bool move) => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "data.bin");
        File.WriteAllBytes(source, [42]);

        using (var initial = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            using var bytes = new MemoryStream([7]);
            initial.Add(AssetTypes.Misc, "data.bin", bytes);
            initial.Save();
        }

        using var studio = hosted ? Host(root) : null;
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var standalone = hosted ? null : new AssetEditorControl(archive);
        var editor = hosted ? Assert.IsType<AssetEditorControl>(studio!.OpenDocument(path).Document.Editor) : standalone!;
        using var picker = new AssetTypePickerForm([source], editor.AssetsFile.GetAllEntries());
        var notice = Assert.Single(picker.Controls.OfType<Label>(), label => label.Text.StartsWith("Replace"));
        Assert.Equal(MessageColors.For(MessageSeverity.Warning).ToArgb(), notice.ForeColor.ToArgb());
        picker.Complete(move);
        var disk = File.ReadAllBytes(path);
        bool confirm = false;
        int reviews = 0;
        editor.ReviewImportPreview = dialog =>
        {
            reviews++;
            Assert.Same(dialog.CancelButton, dialog.AcceptButton);
            var box = Assert.Single(dialog.Controls.OfType<ValidationTextBox>());
            AssertAssetColor(box, "Replace:", MessageSeverity.Warning);
            var bar = Assert.Single(dialog.Controls.OfType<FlowLayoutPanel>());
            var action = Assert.Single(bar.Controls.OfType<Button>(), button => button.DialogResult == DialogResult.OK);
            Assert.Equal(move ? "Move and replace" : "Add and replace", action.Text);
            Assert.True(action.Enabled);
            Assert.True(File.Exists(source));
            Assert.Equal(disk, File.ReadAllBytes(path));
            return confirm ? DialogResult.OK : DialogResult.Cancel;
        };

        editor.ReviewTransfer(picker);
        Assert.Equal(1, reviews);
        Assert.True(File.Exists(source));
        Assert.Equal(disk, File.ReadAllBytes(path));
        Assert.False(editor.IsDirty);
        CheckByte(editor.AssetsFile, 7);
        confirm = true;
        editor.ReviewTransfer(picker);
        Assert.Equal(2, reviews);
        Assert.Equal(!move, File.Exists(source));
        Assert.Equal(!move, editor.IsDirty);
        Assert.Equal(!move, editor.History.CanUndo);
        CheckByte(editor.AssetsFile, 42);
        using var saved = AssetsFile.LoadOrCreate(path, null, false, register: false);
        CheckByte(saved, move ? 42 : 7);

        if (!move)
        {
            editor.History.Undo();
            CheckByte(editor.AssetsFile, 7);
            Assert.False(editor.IsDirty);
        }

        static void CheckByte(AssetsFile assets, int expected)
        {
            using var stream = assets.Get(AssetTypes.Misc, "data.bin");
            Assert.Equal(expected, stream!.ReadByte());
        }
    });

    [Fact]
    public void MoveReviewBlocksOpenDocumentsAndRechecksAtConfirmation() => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "new.bin");
        File.WriteAllBytes(source, [42]);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Save();
        var original = File.ReadAllBytes(path);
        using var editor = new AssetEditorControl(archive);
        using var picker = new AssetTypePickerForm([source]);
        picker.Complete(true);
        bool blocked = true;
        editor.ValidateRelocation = _ =>
        {
            if (blocked)
                throw new InvalidOperationException("Close the dependent editor.");
        };

        editor.ReviewImportPreview = dialog =>
        {
            var bar = Assert.Single(dialog.Controls.OfType<FlowLayoutPanel>());
            var action = Assert.Single(bar.Controls.OfType<Button>(), button => button.DialogResult == DialogResult.OK);
            Assert.Equal(!blocked, action.Enabled);

            if (blocked)
                AssertAssetColor(Assert.Single(dialog.Controls.OfType<ValidationTextBox>()), "Blocked:", MessageSeverity.Error);

            blocked = true;
            return DialogResult.OK;
        };

        editor.ReviewTransfer(picker);
        blocked = false;
        Assert.Throws<InvalidOperationException>(() => editor.ReviewTransfer(picker));
        Assert.True(File.Exists(source));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void ReplaceToolbarLocksDestinationAndRetainsRawAddBehavior() => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var source = Path.Combine(root, "incoming.bin");
        File.WriteAllBytes(source, [42]);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var bytes = new MemoryStream([7]);
        archive.Add(AssetTypes.Misc, "original", bytes);
        archive.Save();
        using var editor = new AssetEditorControl(archive);
        var target = Assert.Single(archive.GetAllEntries());
        using var picker = new AssetTypePickerForm([source], archive.GetAllEntries(), target);
        var grid = Assert.Single(picker.Controls.OfType<DataGridView>());
        Assert.True(grid.Rows[0].Cells[1].ReadOnly);
        Assert.True(grid.Rows[0].Cells[2].ReadOnly);
        Assert.Equal("original", Assert.Single(picker.Sources).EntryName);
        picker.Complete(false);
        editor.ReviewImportPreview = _ => DialogResult.OK;
        editor.ReviewTransfer(picker, target);
        Assert.True(File.Exists(source));
        Assert.True(editor.IsDirty);
        using var replaced = archive.Get(AssetTypes.Misc, "original");
        Assert.Equal(42, replaced!.ReadByte());
    });
}
