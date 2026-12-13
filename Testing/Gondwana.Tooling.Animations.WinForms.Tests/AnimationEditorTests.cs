using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

/// <summary>
/// Contains regression tests for animation editor.
/// </summary>
public sealed partial class AnimationEditorTests
{
    private const BindingFlags PrivateInstance =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    /// <summary>
    /// Verifies animation document save round trips complete definition.
    /// </summary>
    [Fact]
    public void AnimationDocument_SaveRoundTripsCompleteDefinition()
    {
        string directory = CreateTempDirectory();

        try
        {
            var document = AnimationDocument.Create(directory);
            document.Definition.Key = "actor.walk";
            document.Definition.ThrottleTime = 0.125;
            document.Definition.CycleType = CycleType.PingPong;
            document.Definition.HideTileOnCycleEnd = true;
            document.Definition.NextCycleKey = "actor.idle";

            document.Definition.Frames.Add(
                new AnimationFrameDefinition
                {
                    Tilesheet = "actors",
                    RegionName = "walk",
                    DurationSeconds = 0.375,
                    XTile = 2,
                    YTile = 1
                });

            document.MarkChanged();

            string path = Path.Combine(directory, "actor.walk.gani");
            document.Save(path);

            Assert.False(document.IsDirty);
            Assert.Equal(Path.GetFullPath(path), document.FilePath);

            var loaded = AnimationDocument.Open(path);

            Assert.Equal("actor.walk", loaded.Definition.Key);
            Assert.Equal(0.125, loaded.Definition.ThrottleTime);
            Assert.Equal(CycleType.PingPong, loaded.Definition.CycleType);
            Assert.True(loaded.Definition.HideTileOnCycleEnd);
            Assert.Equal("actor.idle", loaded.Definition.NextCycleKey);

            var frame = Assert.Single(loaded.Definition.Frames);
            Assert.Equal("actors", frame.Tilesheet);
            Assert.Equal("walk", frame.RegionName);
            Assert.Equal(2, frame.XTile);
            Assert.Equal(1, frame.YTile);
            Assert.Equal(0.375, frame.DurationSeconds);
            Assert.False(loaded.IsDirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies editor loads gts source and appends selected frame.
    /// </summary>
    [Fact]
    public void Editor_LoadsGtsSourceAndAppendsSelectedFrame() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string gtsPath = CreateGts(directory);
                var document = AnimationDocument.Create(directory);

                using var form = new Form
                {
                    Opacity = 0,
                    ShowInTaskbar = false,
                    Size = new Size(1200, 800)
                };

                using var editor = new AnimationEditorControl(document)
                {
                    Dock = DockStyle.Fill
                };

                form.Controls.Add(editor);
                form.Show();
                Application.DoEvents();

                editor.AddTilesheetSource(gtsPath);

                var sourceReference = Assert.Single(
                    document.Definition.TilesheetSources);

                Assert.Equal("test-sheet", sourceReference.Tilesheet);

                Assert.Equal(
                    AnimationTilesheetSourceKind.LooseDefinitionFile,
                    sourceReference.Kind);

                Assert.Equal("sheet.gts", sourceReference.GtsPath);

                var tree = Field<TreeView>(editor, "_sourceTree");
                Assert.Single(tree.Nodes);

                var regionNode = Assert.Single(tree.Nodes[0].Nodes.Cast<TreeNode>());

                tree.SelectedNode = regionNode;
                Application.DoEvents();
                Assert.Empty(regionNode.Nodes.Cast<TreeNode>());
                Assert.Equal("tilesheet", tree.Nodes[0].ImageKey);
                Assert.Equal("region", regionNode.ImageKey);
                Assert.NotNull(tree.ImageList);

                var sourceFrames = Field<ListView>(editor, "_sourceFrames");
                Assert.Equal(View.LargeIcon, sourceFrames.View);
                Assert.Equal(2, sourceFrames.VirtualListSize);
                Assert.NotNull(sourceFrames.LargeImageList);
                Assert.True(sourceFrames.Items[1].ImageIndex >= 0);

                var preview = Field<AnimationPreviewControl>(
                    editor,
                    "_preview");

                var frames = Field<ListView>(
                    editor,
                    "_frames");

                sourceFrames.SelectedIndices.Clear();
                sourceFrames.Items[1].Selected = true;
                Application.DoEvents();

                Assert.True(preview.IsShowingSourceFrame);

                typeof(ListView)
                    .GetMethod("OnItemActivate", PrivateInstance)!
                    .Invoke(sourceFrames, [EventArgs.Empty]);

                Application.DoEvents();

                var firstFrame = Assert.Single(document.Definition.Frames);
                Assert.Equal("test-sheet", firstFrame.Tilesheet);
                Assert.Equal("walk", firstFrame.RegionName);
                Assert.Equal(1, firstFrame.XTile);
                Assert.Equal(0, firstFrame.YTile);

                Assert.Equal(
                    0,
                    Assert.Single(frames.SelectedIndices.Cast<int>()));

                Assert.Same(regionNode, tree.SelectedNode);
                Assert.Equal(1, Assert.Single(sourceFrames.SelectedIndices.Cast<int>()));
                Assert.True(preview.IsShowingSourceFrame);

                sourceFrames.SelectedIndices.Clear();
                sourceFrames.Items[0].Selected = true;
                Application.DoEvents();

                Assert.Empty(frames.SelectedIndices.Cast<int>());
                Assert.True(preview.IsShowingSourceFrame);

                typeof(Control)
                    .GetMethod(
                        "OnDoubleClick",
                        PrivateInstance)!
                    .Invoke(preview, [EventArgs.Empty]);

                Application.DoEvents();

                Assert.Equal(2, document.Definition.Frames.Count);
                var secondFrame = document.Definition.Frames[1];
                Assert.Equal("test-sheet", secondFrame.Tilesheet);
                Assert.Equal("walk", secondFrame.RegionName);
                Assert.Equal(0, secondFrame.XTile);
                Assert.Equal(0, secondFrame.YTile);
                Assert.True(document.IsDirty);

                Assert.Equal(
                    1,
                    Assert.Single(frames.SelectedIndices.Cast<int>()));

                Assert.Same(regionNode, tree.SelectedNode);
                Assert.Equal(0, Assert.Single(sourceFrames.SelectedIndices.Cast<int>()));
                Assert.True(preview.IsShowingSourceFrame);

                // A single click/selection in Animation frames should drive the
                // corresponding GTS source thumbnail and source-frame preview.
                frames.Items[1].Selected = false;
                frames.Items[0].Selected = true;
                Application.DoEvents();

                Assert.Equal(
                    0,
                    Assert.Single(frames.SelectedIndices.Cast<int>()));

                Assert.Same(regionNode, tree.SelectedNode);
                Assert.Equal(1, Assert.Single(sourceFrames.SelectedIndices.Cast<int>()));
                Assert.True(preview.IsShowingSourceFrame);

                var animationAdapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
                Assert.Null(TypeDescriptor.GetProperties(animationAdapter)[nameof(AnimationFramePropertyAdapter.DurationSeconds)]);
                var frameProperties = Field<PropertyGrid>(editor, "_sourceProperties");
                var frameAdapter = Assert.IsType<AnimationFramePropertyAdapter>(frameProperties.SelectedObject);
                var durationProperty = TypeDescriptor.GetProperties(frameAdapter)[nameof(AnimationFramePropertyAdapter.DurationSeconds)]!;
                Assert.Equal(0.375d, durationProperty.Converter.ConvertFromInvariantString("0.375"));
                Assert.Null(durationProperty.Converter.ConvertFromInvariantString(""));
                Assert.ThrowsAny<Exception>(() => durationProperty.Converter.ConvertFromInvariantString("abc"));
                Assert.ThrowsAny<Exception>(() => durationProperty.Converter.ConvertFromInvariantString("0"));
                Assert.ThrowsAny<Exception>(() => durationProperty.Converter.ConvertFromInvariantString("-1.2"));
                Assert.ThrowsAny<Exception>(() => durationProperty.Converter.ConvertFromInvariantString("NaN"));
                durationProperty.SetValue(frameAdapter, durationProperty.Converter.ConvertFromInvariantString("0.375"));
                Assert.Equal(0.375, firstFrame.DurationSeconds);
                Assert.Null(secondFrame.DurationSeconds);
                string timingPath = Path.Combine(directory, "timed.gani");
                document.Save(timingPath);
                Assert.Equal(0.375, AnimationDefinitionSerializer.Instance.Load(timingPath).Frames[0].DurationSeconds);
                durationProperty.SetValue(frameAdapter, durationProperty.Converter.ConvertFromInvariantString(""));
                Assert.Null(firstFrame.DurationSeconds);
                Assert.True(document.IsDirty);

                var throttleProperty = TypeDescriptor.GetProperties(animationAdapter)[nameof(AnimationPropertyAdapter.ThrottleTime)]!;
                Assert.Equal(1.25d, throttleProperty.Converter.ConvertFromInvariantString("1.25"));
                Assert.Equal(0d, throttleProperty.Converter.ConvertFromInvariantString(""));
                Assert.ThrowsAny<Exception>(() => throttleProperty.Converter.ConvertFromInvariantString("text"));
                Assert.ThrowsAny<Exception>(() => throttleProperty.Converter.ConvertFromInvariantString("-0.1"));
                Assert.ThrowsAny<Exception>(() => throttleProperty.Converter.ConvertFromInvariantString("Infinity"));
                throttleProperty.SetValue(animationAdapter, throttleProperty.Converter.ConvertFromInvariantString("0.75"));
                Assert.Equal(0.75d, document.Definition.ThrottleTime);
                throttleProperty.SetValue(animationAdapter, throttleProperty.Converter.ConvertFromInvariantString(""));
                Assert.Equal(0d, document.Definition.ThrottleTime);

                // Clicking the already-selected source thumbnail is still a source-side
                // selection gesture and must clear the animation-row selection.
                Rectangle selectedBounds = sourceFrames.GetItemRect(1);

                typeof(Control)
                    .GetMethod("OnMouseClick", PrivateInstance)!
                    .Invoke(sourceFrames,
                    [
                        new MouseEventArgs(MouseButtons.Left, 1, selectedBounds.Left + 5, selectedBounds.Top + 5, 0)
                    ]);

                Application.DoEvents();

                Assert.Empty(frames.SelectedIndices.Cast<int>());
                Assert.Same(regionNode, tree.SelectedNode);
                Assert.Equal(1, Assert.Single(sourceFrames.SelectedIndices.Cast<int>()));
                Assert.True(preview.IsShowingSourceFrame);

                // Re-select the animation row, then activating (double-clicking) it
                // must reassert the matching source thumbnail and preview.
                frames.Items[0].Selected = true;
                Application.DoEvents();

                preview.ClearSourceFrame();
                Assert.False(preview.IsShowingSourceFrame);

                typeof(ListView)
                    .GetMethod(
                        "OnItemActivate",
                        PrivateInstance)!
                    .Invoke(frames, [EventArgs.Empty]);

                Application.DoEvents();

                Assert.Same(regionNode, tree.SelectedNode);
                Assert.Equal(1, Assert.Single(sourceFrames.SelectedIndices.Cast<int>()));
                Assert.True(preview.IsShowingSourceFrame);

                var sourceToolbar = Descendants<ToolStrip>(editor)
                    .Single(bar => bar.Items
                        .Cast<ToolStripItem>()
                        .Any(item => item.Text == "Add GTS…"));

                Assert.Equal(
                    ["Add GTS…", "Add from GAF…", "Remove"],
                    sourceToolbar.Items
                        .Cast<ToolStripItem>()
                        .Select(item => item.Text)
                        .ToArray());

                var sequenceToolbar = Descendants<ToolStrip>(editor)
                    .Single(bar => bar.Items
                        .Cast<ToolStripItem>()
                        .Any(item => item.Text == "Up"));

                Assert.Equal(
                    ["Add", "Remove", "Up", "Down"],
                    sequenceToolbar.Items
                        .Cast<ToolStripItem>()
                        .Select(item => item.Text)
                        .ToArray());

                var errors = editor.UpdateValidation();
                Assert.Empty(errors);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies persisted loose gts source auto loads when gani is reopened.
    /// </summary>
    [Fact]
    public void PersistedLooseGtsSource_AutoLoadsWhenGaniIsReopened() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string gtsPath = CreateGts(directory);
                string ganiPath = Path.Combine(directory, "walk.gani");

                var document = AnimationDocument.Create(directory);
                document.Definition.Key = "actor.walk";

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 0,
                        YTile = 0
                    });

                using (var editor = new AnimationEditorControl(document))
                    editor.AddTilesheetSource(gtsPath);

                document.Save(ganiPath);

                var saved = AnimationDefinitionSerializer.Instance.Load(ganiPath);
                var savedSource = Assert.Single(saved.TilesheetSources);
                Assert.Equal("sheet.gts", savedSource.GtsPath);

                var reopened = AnimationDocument.Open(ganiPath);

                using var reopenedEditor =
                    new AnimationEditorControl(reopened);

                var tree = Field<TreeView>(
                    reopenedEditor,
                    "_sourceTree");

                var root = Assert.Single(tree.Nodes.Cast<TreeNode>());

                Assert.Contains(
                    "test-sheet",
                    root.Text,
                    StringComparison.Ordinal);

                Assert.False(reopened.IsDirty);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies legacy gani recovers matching sibling gts and marks document for migration.
    /// </summary>
    [Fact]
    public void LegacyGani_RecoversMatchingSiblingGtsAndMarksDocumentForMigration() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                _ = CreateGts(directory);
                string ganiPath = Path.Combine(directory, "legacy.gani");

                AnimationDefinitionSerializer.Instance.Save(
                    ganiPath,
                    new AnimationDefinition
                    {
                        Key = "legacy.walk",
                        ThrottleTime = 0.1,
                        CycleType = CycleType.Repeating,
                        Frames =
                        [
                            new AnimationFrameDefinition
                            {
                                Tilesheet = "test-sheet",
                                RegionName = "walk",
                                XTile = 0,
                                YTile = 0
                            }
                        ]
                    });

                var document = AnimationDocument.Open(ganiPath);
                Assert.Empty(document.Definition.TilesheetSources);
                Assert.False(document.IsDirty);

                using var editor =
                    new AnimationEditorControl(document);

                var tree = Field<TreeView>(editor, "_sourceTree");
                Assert.Single(tree.Nodes);

                var recovered = Assert.Single(
                    document.Definition.TilesheetSources);

                Assert.Equal("test-sheet", recovered.Tilesheet);
                Assert.Equal("sheet.gts", recovered.GtsPath);
                Assert.True(document.IsDirty);

                var validation = Field<RichTextBox>(
                    editor,
                    "_validation");

                Assert.Contains(
                    "Recovered legacy tilesheet source",
                    validation.Text,
                    StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies animation document save as rebases loose gts reference.
    /// </summary>
    [Fact]
    public void AnimationDocument_SaveAsRebasesLooseGtsReference()
    {
        string root = CreateTempDirectory();

        try
        {
            string originalDirectory =
                Path.Combine(root, "animations");

            string targetDirectory =
                Path.Combine(root, "moved", "animations");

            string tilesheetDirectory =
                Path.Combine(root, "tiles");

            Directory.CreateDirectory(originalDirectory);
            Directory.CreateDirectory(targetDirectory);

            string gtsPath = CreateGts(
                tilesheetDirectory);

            var document =
                AnimationDocument.Create(originalDirectory);

            document.Definition.Key = "actor.walk";

            document.Definition.Frames.Add(
                new AnimationFrameDefinition
                {
                    Tilesheet = "test-sheet",
                    RegionName = "walk",
                    XTile = 0,
                    YTile = 0
                });

            document.SetLooseTilesheetSource(
                "test-sheet",
                gtsPath);

            string ganiPath =
                Path.Combine(targetDirectory, "walk.gani");

            document.Save(ganiPath);

            string expected = Path.GetRelativePath(
                targetDirectory,
                gtsPath);

            var saved =
                AnimationDefinitionSerializer.Instance.Load(ganiPath);

            var source = Assert.Single(
                saved.TilesheetSources);

            Assert.Equal(expected, source.GtsPath);

            Assert.Equal(
                expected,
                Assert.Single(
                        document.Definition.TilesheetSources)
                    .GtsPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Verifies GANI sequence thumbnails match GTS thumbnails and track source availability.
    /// </summary>
    [Fact]
    public void AnimationFrameThumbnails_MatchGtsSizeAndRefreshWhenSourcesChange() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string gtsPath = CreateGts(Path.Combine(directory, "sources"));
                var document = AnimationDocument.Create(directory);

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 1,
                        YTile = 0
                    });

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 99,
                        YTile = 0
                    });

                using var editor = new AnimationEditorControl(document);
                var frames = Field<ListView>(editor, "_frames");
                var sourceTree = Field<TreeView>(editor, "_sourceTree");

                Assert.Equal("Frame", frames.Columns[0].Text);
                Assert.Equal("#", frames.Columns[1].Text);
                Assert.NotNull(frames.SmallImageList);

                Assert.Equal(new Size(32, 32), frames.SmallImageList.ImageSize);

                Assert.All(
                    frames.Items.Cast<ListViewItem>(),
                    item => Assert.Equal(-1, item.ImageIndex));

                editor.AddTilesheetSource(gtsPath);

                Assert.Equal(2, frames.Items.Count);
                Assert.Equal("1", frames.Items[0].SubItems[1].Text);
                Assert.Equal("2", frames.Items[1].SubItems[1].Text);
                Assert.True(frames.Items[0].ImageIndex >= 0);

                Assert.Equal(
                    new Size(32, 32),
                    frames.SmallImageList.Images[frames.Items[0].ImageIndex].Size);

                Assert.Equal(-1, frames.Items[1].ImageIndex);
                Assert.Single(frames.SmallImageList.Images.Cast<Image>());

                sourceTree.SelectedNode = sourceTree.Nodes[0];

                editor.GetType()
                    .GetMethod("RemoveSelectedSource", PrivateInstance)!
                    .Invoke(editor, null);

                Assert.Equal(2, frames.Items.Count);
                Assert.Equal(-1, frames.Items[0].ImageIndex);
                Assert.Equal(-1, frames.Items[1].ImageIndex);
                Assert.Empty(frames.SmallImageList.Images.Cast<Image>());
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies removing gts source removes dependency but preserves animation frames.
    /// </summary>
    [Fact]
    public void RemovingGtsSource_RemovesDependencyButPreservesAnimationFrames() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string gtsPath = CreateGts(directory);
                var document = AnimationDocument.Create(directory);

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 0,
                        YTile = 0
                    });

                using var editor =
                    new AnimationEditorControl(document);

                editor.AddTilesheetSource(gtsPath);

                var tree = Field<TreeView>(
                    editor,
                    "_sourceTree");

                tree.SelectedNode = tree.Nodes[0];

                editor.GetType()
                    .GetMethod(
                        "RemoveSelectedSource",
                        PrivateInstance)!
                    .Invoke(editor, null);

                Assert.Empty(document.Definition.TilesheetSources);
                Assert.Empty(tree.Nodes);
                Assert.Single(document.Definition.Frames);

                Assert.Equal(
                    "test-sheet",
                    document.Definition.Frames[0].Tilesheet);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies reloading sources does not recover a removed legacy reference.
    /// </summary>
    [Fact]
    public void ReloadSources_DoesNotRecoverRemovedLegacyReference() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string gtsPath = CreateGts(directory);
                var document = AnimationDocument.Create(directory);

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 0,
                        YTile = 0
                    });

                using var editor =
                    new AnimationEditorControl(document);

                editor.AddTilesheetSource(gtsPath);

                var tree = Field<TreeView>(
                    editor,
                    "_sourceTree");

                tree.SelectedNode = tree.Nodes[0];

                editor.GetType()
                    .GetMethod(
                        "RemoveSelectedSource",
                        PrivateInstance)!
                    .Invoke(editor, null);

                string ganiPath =
                    Path.Combine(directory, "legacy.gani");

                document.Save(ganiPath, allowInvalid: true);

                Assert.Empty(document.Definition.TilesheetSources);
                Assert.False(document.IsDirty);

                editor.ReloadSources();

                Assert.Empty(document.Definition.TilesheetSources);
                Assert.False(document.IsDirty);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies duplicate logical tilesheet names are rejected.
    /// </summary>
    [Fact]
    public void DuplicateLogicalTilesheetNamesAreRejected() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                string first = CreateGts(
                    Path.Combine(directory, "one"),
                    "test-sheet");

                string second = CreateGts(
                    Path.Combine(directory, "two"),
                    "test-sheet");

                using var editor = new AnimationEditorControl(
                    AnimationDocument.Create(directory));

                editor.AddTilesheetSource(first);

                var exception = Assert.Throws<InvalidOperationException>(() => editor.AddTilesheetSource(second));

                Assert.Contains(
                    "same name",
                    exception.Message,
                    StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    /// <summary>
    /// Verifies preview advance does not pause playback when selecting advanced frame.
    /// </summary>
    [Fact]
    public void PreviewAdvanceDoesNotPausePlaybackWhenSelectingAdvancedFrame() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                var document = AnimationDocument.Create(directory);
                document.Definition.ThrottleTime = 0.125;

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 0,
                        YTile = 0
                    });

                document.Definition.Frames.Add(
                    new AnimationFrameDefinition
                    {
                        Tilesheet = "test-sheet",
                        RegionName = "walk",
                        XTile = 1,
                        YTile = 0
                    });

                using var form = new Form
                {
                    Opacity = 0,
                    ShowInTaskbar = false,
                    Size = new Size(1200, 800)
                };

                using var editor = new AnimationEditorControl(document)
                {
                    Dock = DockStyle.Fill
                };

                form.Controls.Add(editor);
                form.Show();
                Application.DoEvents();

                var preview = Field<AnimationPreviewControl>(editor, "_preview");
                var frames = Field<ListView>(editor, "_frames");

                preview.Play();

                bool advanced = (bool)preview.GetType()
                    .GetMethod("Advance", PrivateInstance)!
                    .Invoke(preview, null)!;

                Application.DoEvents();

                Assert.True(advanced);
                Assert.True(preview.IsPlaying);
                Assert.Equal(1, preview.CurrentFrameIndex);

                int selectedIndex = Assert.Single(
                    frames.SelectedIndices.Cast<int>());

                Assert.Equal(1, selectedIndex);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });

    private static string CreateGts(
        string directory,
        string name = "test-sheet")
    {
        Directory.CreateDirectory(directory);

        string imagePath = Path.Combine(directory, "sheet.png");

        using (var bitmap = new SKBitmap(32, 16))
        {
            bitmap.Erase(SKColors.White);
            using var image = SKImage.FromBitmap(bitmap);

            using var data = image.Encode(
                SKEncodedImageFormat.Png,
                100);

            File.WriteAllBytes(imagePath, data.ToArray());
        }

        string gtsPath = Path.Combine(directory, "sheet.gts");

        TilesheetDefinitionSerializer.Instance.Save(
            gtsPath,
            new TilesheetDefinition
            {
                Name = name,
                Image = new TilesheetImageDefinition
                {
                    FilePath = "sheet.png"
                },
                Regions =
                [
                    new TilesheetRegionDefinition
                    {
                        Name = "walk",
                        Area = new Rectangle(
                            0,
                            0,
                            32,
                            16),
                        TileSize = new Size(16, 16)
                    }
                ]
            });

        return gtsPath;
    }

    private static string CreateTempDirectory()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            $"GaniEditorTests_{Guid.NewGuid():N}");

        Directory.CreateDirectory(path);
        return path;
    }

    private static IEnumerable<T> Descendants<T>(
        Control root)
        where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match)
                yield return match;

            foreach (var descendant in Descendants<T>(child))
                yield return descendant;
        }
    }

    private static T Field<T>(
        object instance,
        string name) =>
        (T)instance.GetType()
            .GetField(name, PrivateInstance)!
            .GetValue(instance)!;

    private static void RunSta(Action test)
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(
                    UnhandledExceptionMode.ThrowException,
                    threadScope: true);

                test();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(30)),
            "Windows interaction test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
