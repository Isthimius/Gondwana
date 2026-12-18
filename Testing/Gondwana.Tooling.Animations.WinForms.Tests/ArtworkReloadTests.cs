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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArtworkReloadCancellationRetiresTheMachineClipEvenWithASameNamedBrowserSheet(bool separateBrowser) =>
        WithAnimationSources(true, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var idle = document.Definitions.Single(cycle => cycle.Key == "actor.idle");
            walk.ThrottleTime = 10;
            idle.ThrottleTime = 10;

            if (separateBrowser)
            {
                File.Copy(Path.Combine(document.BaseDirectory, "resources.gaf"), Path.Combine(document.BaseDirectory, "browser.gaf"));
                walk.TilesheetSources[0].AssetsFilePath = "browser.gaf";
            }

            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "walk",
                States = [new() { Name = "walk", AnimationKey = walk.Key }, new() { Name = "idle", AnimationKey = idle.Key }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes["movement"]!.Nodes["States"]!.Nodes["walk"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var rows = Field<ListView>(editor, "_frames");
            session.SelectState("idle");
            Assert.Same(walk, document.Definition);
            Assert.Same(idle, canvas.DisplayedAnimation);
            var frame = Assert.Single(idle.Frames);
            var playing = Assert.IsType<TilesheetSource>(session.FindFrameSource(frame.Tilesheet));
            Assert.Equal(Color.Blue.ToArgb(), playing.Image!.GetPixel(0, 0).ToArgb());
            ReplaceArtwork(document.BaseDirectory, corrupt: false);
            int prompts = 0;
            editor.SourcePackages.PasswordProvider = _ =>
            {
                prompts++;
                Assert.NotNull(playing.Image);
                Assert.Same(playing.Image, canvas.ResolveAnimationFrame(frame)!.Value.Image);
                using var thumbnail = Assert.IsType<Bitmap>(rows.SmallImageList!.Images[rows.Items[0].ImageIndex]);
                Assert.Equal(Color.Blue.ToArgb(), thumbnail.GetPixel(thumbnail.Width / 2, thumbnail.Height / 2).ToArgb());
                return null;
            };

            editor.ReloadSources();
            Assert.Equal(1, prompts);
            Assert.False(editor.SourcesLoadedSuccessfully);
            Assert.True(session.SourceLoadFailed);
            Assert.Null(session.DisplayedCycle);
            Assert.Null(playing.Image);
            Assert.Null(session.FindFrameSource(frame.Tilesheet));
            Assert.Null(canvas.ResolveAnimationFrame(frame));
            Assert.Empty(rows.Items);
            Assert.Empty(rows.SmallImageList!.Images);
            editor.SourcePackages.PasswordProvider = _ => "secret";
            editor.ReloadSources();
            session.SelectState("idle");
            Assert.True(editor.SourcesLoadedSuccessfully);
            Assert.Same(idle, canvas.DisplayedAnimation);
            Assert.Equal(Color.Blue.ToArgb(), canvas.ResolveAnimationFrame(frame)!.Value.Image.GetPixel(0, 0).ToArgb());
            Assert.False(document.IsDirty);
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
