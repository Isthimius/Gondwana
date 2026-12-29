using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void UnpackReviewsOneArchiveOrAllAndPreservesTheOriginals() => RunSta(root =>
    {
        var path = Path.Combine(root, "game.gaf");
        var child = Directory.CreateDirectory(Path.Combine(root, "art")).FullName;
        var nested = Path.Combine(child, "art.gaf");
        WriteBrowserArchiveWithNote(path);
        WriteBrowserArchiveWithNote(nested);
        var original = File.ReadAllBytes(path);
        var originalNested = File.ReadAllBytes(nested);
        var note = Path.Combine(root, "note");
        var nestedNote = Path.Combine(child, "note");
        File.WriteAllBytes(note, [8]);
        using var studio = PackAllHost(root);
        studio.ReviewUnpack = preview =>
        {
            Assert.Same(preview.CancelButton, preview.AcceptButton);
            Assert.Equal("Unpack and replace files", PackAllButton(preview).Text);
            var text = Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text;
            Assert.Contains(note, text);
            Assert.Contains(nestedNote, text);
            Assert.False(studio.Enabled);
            return DialogResult.Cancel;
        };
        Assert.False(AwaitUi(studio.UnpackAsync()));
        Assert.True(studio.Enabled);
        Assert.Equal(new byte[] { 8 }, File.ReadAllBytes(note));
        Assert.False(File.Exists(nestedNote));

        studio.ReviewUnpack = preview =>
        {
            Assert.Equal("Unpack", PackAllButton(preview).Text);
            Assert.DoesNotContain(path, Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text);
            return DialogResult.OK;
        };
        Assert.True(AwaitUi(studio.UnpackAsync(nested)));
        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(nestedNote));
        Assert.Equal(new byte[] { 8 }, File.ReadAllBytes(note));
        studio.ReviewUnpack = _ => DialogResult.OK;
        Assert.True(AwaitUi(studio.UnpackAsync()));
        Assert.True(studio.Enabled);
        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(note));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(originalNested, File.ReadAllBytes(nested));
    });

    [Fact]
    public void UnpackCannotReplaceAnOpenDocument() => RunSta(root =>
    {
        var source = Path.Combine(root, "tower.gspr");
        var archive = Path.Combine(root, "game.gaf");
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "tower" });
        using var studio = PackAllHost(root);
        studio.PackAllDestination = _ => archive;
        studio.NewArchiveProtection = () => (false, null);
        studio.ReviewPackAll = _ => DialogResult.OK;
        Assert.True(AwaitUi(studio.PackAllAsync()));
        SpriteDefinitionSerializer.Instance.Save(source, new SpriteDefinition { Key = "local" });
        var loose = File.ReadAllBytes(source);
        var tab = studio.OpenDocument(source);
        bool reviewed = false;
        studio.ReviewUnpack = preview =>
        {
            reviewed = true;
            Assert.False(PackAllButton(preview).Enabled);
            Assert.Contains("Save and close tower.gspr", Assert.Single(preview.Controls.OfType<ValidationTextBox>()).Text);
            return DialogResult.OK;
        };

        Assert.False(AwaitUi(studio.UnpackAsync(archive)));
        Assert.True(reviewed);
        Assert.True(tab.Enabled);
        Assert.Equal(loose, File.ReadAllBytes(source));
    });
}
