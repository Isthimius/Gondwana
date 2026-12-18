using Gondwana.Assets;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("cancel")]
    [InlineData("corrupt")]
    [InlineData("select")]
    [InlineData("dispose")]
    public void ArtworkReloadKeepsTheOldFramePaintableUntilTheWinningRequestFinishes(string action) =>
        WithAnimationSources(true, (editor, document) =>
        {
            editor.ShowPane("Preview");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var rows = Field<ListView>(editor, "_frames");
            var sources = Field<List<TilesheetSource>>(editor, "_sources");
            var previous = Assert.Single(sources);
            rows.Items[0].Selected = true;
            canvas.Step();
            Application.DoEvents();
            AssertPixels(Color.Red);
            ReplaceArtwork(document.BaseDirectory, action == "corrupt");
            int prompts = 0;
            editor.SourcePackages.PasswordProvider = _ =>
            {
                prompts++;
                Assert.Same(previous, Assert.Single(sources));
                Assert.NotNull(previous.Image);
                AssertPixels(Color.Red);

                if (prompts == 1 && action == "select")
                    editor.SelectDefinition(document.Definitions.Single(cycle => cycle.Key == "actor.idle"));
                else if (action == "dispose")
                    editor.Dispose();

                return action == "cancel" ? null : "secret";
            };

            editor.ReloadSources();
            Application.DoEvents();
            Assert.Equal(action == "select" ? 2 : 1, prompts);
            Assert.Null(previous.Image);
            Assert.False(document.IsDirty);

            if (action == "dispose")
            {
                Assert.True(editor.IsDisposed);
                Assert.Empty(sources);
                return;
            }

            if (action is "cancel" or "corrupt")
            {
                Assert.False(editor.SourcesLoadedSuccessfully);
                Assert.Null(canvas.ResolveAnimationFrame(document.Definition.Frames[0]));
                Assert.Equal(-1, rows.Items[0].ImageIndex);
                Assert.Empty(rows.SmallImageList!.Images);

                if (action == "corrupt")
                    Assert.True(Assert.Single(sources).ImageLoadFailed);

                return;
            }

            Assert.True(editor.SourcesLoadedSuccessfully);
            Assert.Equal(action == "select" ? "actor.idle" : "actor.walk", document.Definition.Key);
            AssertPixels(Color.Blue);

            void AssertPixels(Color expected)
            {
                using var rendered = new Bitmap(canvas.Width, canvas.Height);
                canvas.DrawToBitmap(rendered, canvas.ClientRectangle);
                Assert.Equal(expected.ToArgb(), rendered.GetPixel(rendered.Width / 2, rendered.Height / 2).ToArgb());
                using var thumbnail = Assert.IsType<Bitmap>(rows.SmallImageList!.Images[rows.Items[0].ImageIndex]);
                Assert.Equal(expected.ToArgb(), thumbnail.GetPixel(thumbnail.Width / 2, thumbnail.Height / 2).ToArgb());
            }
        });

    private static void ReplaceArtwork(string directory, bool corrupt)
    {
        string path = Path.Combine(directory, "resources.gaf");
        string next = Path.Combine(directory, "next.gaf");

        using (var original = AssetsFile.LoadOrCreate(path, password: null, encrypt: false, register: false))
        using (var replacement = AssetsFile.LoadOrCreate(next, "secret", encrypt: true, register: false))
        {
            foreach (var entry in original.GetAllEntries())
            {
                using var bytes = entry.AssetType == AssetTypes.Image
                    ? corrupt ? new MemoryStream([1, 2, 3]) : original.Get(AssetTypes.Image, "images/second.png")!
                    : original.Get(entry.AssetType, entry.AssetName)!;
                replacement.Add(entry.AssetType, entry.AssetName, bytes);
            }

            replacement.Save();
        }

        File.Replace(next, path, null);
    }
}
