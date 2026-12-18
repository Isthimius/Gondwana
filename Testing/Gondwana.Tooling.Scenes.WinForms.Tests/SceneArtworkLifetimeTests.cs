using System.Drawing.Imaging;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameAddressDropRebindsBorrowedSpriteAndSecondaryArtworkThroughReplay(bool animation) =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (frame, cycle) = CreateDropResources(root, packed: false);
            WriteSceneArtwork(root, "atlas.png", Color.Red);
            var document = editor.Document;
            var layer = Assert.Single(document.Definition.Layers);
            string sheetPath = frame.Address.Location.Path;
            string cyclePath = cycle.Address.Location.Path;

            if (animation)
                document.SetLooseAnimationSource("water.flow", cyclePath);
            else
                document.SetLooseTilesheetSource("terrain", sheetPath);

            PlaceSceneDependentSprite(editor, root, animation);
            SelectDropLayer(editor, layer);
            AssertSceneArtwork(editor, preview, Color.Red);
            var original = SceneArtworkSource(preview, animation);
            var revision = document.PreviewRevision;
            WriteSceneArtwork(root, "replacement.png", Color.Lime);
            var sheet = TilesheetDefinitionSerializer.Instance.Load(sheetPath, "terrain");
            sheet.Image!.FilePath = "replacement.png";
            ResourceDragData data;

            if (animation)
            {
                TilesheetDefinitionSerializer.Instance.Save(Path.Combine(root, "replacement.gts"), sheet);
                var clip = AnimationDefinitionSerializer.Instance.Load(cyclePath, "water.flow");
                clip.TilesheetSources[0].GtsPath = "replacement.gts";
                AnimationDefinitionSerializer.Instance.Save(cyclePath, clip);
                data = new ResourceDragData<AnimationDrag>(cycle);
            }
            else
            {
                TilesheetDefinitionSerializer.Instance.Save(sheetPath, sheet);
                data = new ResourceDragData<TilesheetFrameDrag>(frame);
            }

            // The sprite is hidden during the drop. It must have a valid binding on its first paint.
            preview.ShowSprites(false);
            var args = SceneDragAt(preview, data, PreviewCellPoint(preview, layer, 1, 2));
            RaiseSceneDrag(preview, "Enter", args);
            RaiseSceneDrag(preview, "Drop", args);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Application.DoEvents();
            preview.ShowSprites(true);
            Assert.Equal(revision, document.PreviewRevision);
            Assert.Null(original.Image);
            Assert.Single(layer.Tiles);
            AssertSceneArtwork(editor, preview, Color.Lime);
            AssertPreviewColor(SelectionPreview(editor), Color.Lime);

            // Undo changes tile membership, not the physical resource at the same address.
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(layer.Tiles);
            Assert.False(document.IsDirty);
            AssertSceneArtwork(editor, preview, Color.Lime);
            document.History.Redo();
            Application.DoEvents();
            Assert.Single(layer.Tiles);
            AssertSceneArtwork(editor, preview, Color.Lime);
            AssertPreviewColor(SelectionPreview(editor), Color.Lime);
        });

    [Fact]
    public void SpriteSourcePreviewTracksSceneFallbackChangesAndReplay() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (first, _) = CreateDropResources(root, packed: false);
            string other = Path.Combine(root, "other");
            var (second, _) = CreateDropResources(other, packed: false);
            WriteSceneArtwork(root, "atlas.png", Color.Red);
            WriteSceneArtwork(other, "atlas.png", Color.Blue);
            var document = editor.Document;
            document.SetLooseTilesheetSource("terrain", first.Address.Location.Path);
            PlaceSceneDependentSprite(editor, root, animation: false);
            AssertSceneArtwork(editor, preview, Color.Red);

            document.SetLooseTilesheetSource("terrain", second.Address.Location.Path);
            Application.DoEvents();
            AssertSceneArtwork(editor, preview, Color.Blue);
            document.History.Undo();
            Application.DoEvents();
            AssertSceneArtwork(editor, preview, Color.Red);
            document.History.Redo();
            Application.DoEvents();
            AssertSceneArtwork(editor, preview, Color.Blue);
        });

    [Fact]
    public void RemovingALayerPreservesAPendingSourceReplacementForTheRemainingScene() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (first, _) = CreateDropResources(root, packed: false);
            string other = Path.Combine(root, "other");
            var (second, _) = CreateDropResources(other, packed: false);
            WriteSceneArtwork(root, "atlas.png", Color.Red);
            WriteSceneArtwork(other, "atlas.png", Color.Blue);
            var document = editor.Document;
            var remaining = Assert.Single(document.Definition.Layers);
            document.SetLooseTilesheetSource("terrain", first.Address.Location.Path);
            document.EditTile(remaining, 2, 2, "Paint tile", tile =>
            {
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail" };
            });
            var removed = document.AddLayer();
            document.History.ResetSaved();
            Application.DoEvents();
            SelectDropLayer(editor, removed);
            var previous = SceneArtworkSource(preview, animation: false);
            var remove = Tool(editor, "− Layer", "GscnStructureToolbar");

            // The toolbar refreshes synchronously before the posted source change can run.
            Assert.True(document.SetLooseTilesheetSource("terrain", second.Address.Location.Path));
            remove.PerformClick();
            Assert.Same(remaining, Assert.Single(document.Definition.Layers));
            Application.DoEvents();
            Assert.True(editor.SourcesLoadedSuccessfully);
            Assert.Null(previous.Image);
            Assert.Equal(second.Address.Location.Path, SceneArtworkSource(preview, animation: false).FilePath);
            AssertScenePixel(preview, remaining, Color.Blue);

            document.History.Undo();
            document.History.Undo();
            Application.DoEvents();
            Assert.Contains(removed, document.Definition.Layers);
            Assert.False(document.IsDirty);
            Assert.Equal(first.Address.Location.Path, SceneArtworkSource(preview, animation: false).FilePath);
        });

    [Fact]
    public void PasswordPromptCanPaintThePreviousSceneAndQueueAnotherEditDuringReplacement() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (loose, _) = CreateDropResources(root, packed: false);
            var (packed, _) = CreateDropResources(Path.Combine(root, "locked"), packed: true, password: "test");
            WriteSceneArtwork(root, "atlas.png", Color.Red);
            var document = editor.Document;
            var layer = Assert.Single(document.Definition.Layers);
            document.SetLooseTilesheetSource("terrain", loose.Address.Location.Path);
            PlaceSceneDependentSprite(editor, root, animation: false);
            var previous = SceneArtworkSource(preview, animation: false);
            int prompts = 0;
            Exception? paintError = null;

            editor.SourcePackages.PasswordProvider = _ =>
            {
                prompts++;
                paintError = Record.Exception(() =>
                {
                    AssertSceneArtwork(editor, preview, Color.Red);
                    document.EditTile(layer, 0, 0, "Change during prompt", tile => tile.Nickname = "nested");
                    Application.DoEvents();
                    AssertSceneArtwork(editor, preview, Color.Red);
                });

                return "test";
            };

            using (var group = document.History.BeginTransaction("Replace scene sheet"))
            {
                document.RemoveTilesheetSource("terrain");
                document.AddPackedTilesheetSource("terrain", packed.Address.Location.Path, packed.Address.Location.AssetEntryName!);
                group.Commit();
            }

            Application.DoEvents();
            Assert.Equal(1, prompts);
            Assert.Null(paintError);
            Assert.Null(previous.Image);
            Assert.Equal("nested", Assert.Single(layer.Tiles).Nickname);
            Assert.Equal(packed.Address.Location.Path, SceneArtworkSource(preview, animation: false).FilePath);
        });

    [Fact]
    public void SpriteDependencyPromptDefersSceneReplacementUntilAllBorrowersAreBound() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (first, _) = CreateDropResources(root, packed: false);
            string other = Path.Combine(root, "other");
            var (second, _) = CreateDropResources(other, packed: false);
            var (packed, _) = CreateDropResources(Path.Combine(root, "locked"), packed: true, password: "test");
            WriteSceneArtwork(root, "atlas.png", Color.Red);
            WriteSceneArtwork(other, "atlas.png", Color.Blue);
            var document = editor.Document;
            var layer = Assert.Single(document.Definition.Layers);
            document.SetLooseTilesheetSource("terrain", first.Address.Location.Path);
            PlaceSceneDependentSprite(editor, root, animation: false);

            var location = packed.Address.Location;
            var template = new SpriteDefinition
            {
                Key = "second",
                Visible = true,
                Frame = new() { Tilesheet = "terrain", RegionName = "detail" },
                TilesheetSources = [SpriteTilesheetSourceDefinition.Packed("terrain", location.Path, location.AssetEntryName!)]
            };
            string path = Path.Combine(root, "second.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, template);
            var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), template.Key);
            int prompts = 0;
            Exception? paintError = null;

            editor.SourcePackages.PasswordProvider = _ =>
            {
                prompts++;

                if (prompts == 1)
                {
                    paintError = Record.Exception(() =>
                    {
                        document.SetLooseTilesheetSource("terrain", second.Address.Location.Path);
                        Application.DoEvents();
                        AssertScenePixel(preview, layer, Color.Red);
                    });
                }

                return "test";
            };

            document.PlaceTemplate(layer, address, new(0, 0));
            Application.DoEvents();
            Assert.Equal(1, prompts);
            Assert.Null(paintError);
            AssertSceneArtwork(editor, preview, Color.Blue);
        });

    [Fact]
    public void FirstHandleBindsEditsMadeBeforeHostingAndDisposalDiscardsQueuedWork() => RunSta(() =>
    {
        string root = Directory.CreateTempSubdirectory("GscnHosting-").FullName;

        try
        {
            var (frame, _) = CreateDropResources(root, packed: false);
            WriteSceneArtwork(root, "atlas.png", Color.Blue);
            using var document = SceneDocument.Create(root);
            using var editor = new SceneEditorControl(document);
            var layer = document.AddLayer();
            document.SetLooseTilesheetSource("terrain", frame.Address.Location.Path);
            document.EditTile(layer, 2, 2, "Before hosting", tile =>
            {
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail" };
            });

            using var host = new Form { Size = new(1500, 950), Opacity = 0, ShowInTaskbar = false };
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            var tree = SpriteStructureTree(editor);
            Assert.Same(layer, Assert.Single(tree.Nodes[0].Nodes.Cast<TreeNode>()).Tag);
            var preview = Descendants(editor).OfType<ScenePreviewControl>().Single();
            AssertScenePixel(preview, layer, Color.Blue);

            document.RemoveTilesheetSource("terrain");
            editor.Dispose();
            Application.DoEvents();
            Assert.True(editor.IsDisposed);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    private static void WriteSceneArtwork(string root, string file, Color color)
    {
        using var bitmap = new Bitmap(32, 32);

        using (var graphics = Graphics.FromImage(bitmap))
            graphics.Clear(color);

        bitmap.Save(Path.Combine(root, file), ImageFormat.Png);
    }

    private static void PlaceSceneDependentSprite(SceneEditorControl editor, string root, bool animation)
    {
        var template = new SpriteDefinition { Key = "guard", Visible = true, RenderSize = new(32, 32) };

        if (animation)
        {
            template.AnimationKey = "water.flow";
            template.StartAnimation = true;
        }
        else
        {
            template.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 };
        }

        string path = Path.Combine(root, "guard.gspr");
        SpriteDefinitionSerializer.Instance.Save(path, template);
        var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), template.Key);
        var document = editor.Document;
        document.PlaceTemplate(Assert.Single(document.Definition.Layers), address, new(2, 2));
        document.History.ResetSaved();
        Application.DoEvents();
        SelectSpriteSourceForPlacement(editor, "guard");
    }

    private static SceneTilesheetSource SceneArtworkSource(ScenePreviewControl preview, bool animation) =>
        Assert.IsType<SceneTilesheetSource>(preview.Renderer.ResolveTilesheetSource(
            new SceneFrameDefinition { Tilesheet = "terrain", RegionName = "detail" }, animation ? "water.flow" : null));

    private static void AssertScenePixel(ScenePreviewControl preview, SceneLayerDefinition layer, Color expected)
    {
        var center = PreviewCellPoint(preview, layer, 2, 2);
        using var bitmap = new Bitmap(preview.Width, preview.Height);
        preview.DrawToBitmap(bitmap, preview.ClientRectangle);
        Assert.Equal(expected.ToArgb(), bitmap.GetPixel(center.X, center.Y).ToArgb());
    }

    private static void AssertSceneArtwork(SceneEditorControl editor, ScenePreviewControl preview, Color expected)
    {
        var layer = Assert.Single(editor.Definition.Layers);
        AssertScenePixel(preview, layer, expected);
        var sheet = Assert.Single(SpritePreviewSheets(editor));
        Assert.Equal(expected.ToArgb(), sheet.Image!.GetPixel(20, 20).ToArgb());
        var canvas = SpriteSourceField<SpritePreviewControl>(editor, "_spriteSourcePreview").DropSurface;
        canvas.Dock = DockStyle.None;
        canvas.Size = new Size(240, 200);
        using var image = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(image, canvas.ClientRectangle);
        Assert.True(Enumerable.Range(0, image.Width).Any(x =>
            Enumerable.Range(0, image.Height).Any(y => image.GetPixel(x, y).ToArgb() == expected.ToArgb())),
            $"Sprite source preview did not render {expected}.");
    }
}
