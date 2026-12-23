using System.Reflection;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.WinForms.Panels;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void StudioNodesCompleteExactSelectionsOnReleaseIntoASprite() => RunSta(root =>
    {
        const string sceneEntry = "scenes/nested/level.gscn";
        string gts = Path.Combine(root, "atlas.gts");
        string gani = Path.Combine(root, "torch.gani");
        string gaf = Path.Combine(root, "scenes.gaf");
        string gspr = Path.Combine(root, "sprites.gspr");

        using (var bitmap = new Bitmap(32, 32))
            bitmap.Save(Path.Combine(root, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);

        TilesheetDefinitionSerializer.Instance.SaveAll(
            gts,
            [
                new() { Name = "other" },
                new()
                {
                    Name = "terrain",
                    Image = new() { FilePath = "atlas.png" },
                    Regions =
                    [
                        new()
                        {
                            Name = "ground", Area = new(
                                0,
                                0,
                                32,
                                32),
                            TileSize = new(16, 16)
                        }
                    ]
                }
            ]);

        AnimationDefinitionSerializer.Instance.SaveAll(
            gani,
            [
                new() { Key = "other" },
                new()
                {
                    Key = "torch.burn",
                    ThrottleTime = .1,
                    TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("terrain", "atlas.gts")],
                    Frames = [new() { Tilesheet = "terrain", RegionName = "ground", XTile = 1, YTile = 1 }]
                }
            ]);

        using (var archive = AssetsFile.LoadOrCreate(
                   gaf,
                   password: null,
                   encrypt: false,
                   register: false))
        {
            var scene = new SceneDefinition
            {
                ID = "level",
                Layers =
                [
                    new() { ID = "background", Columns = 2, Rows = 2, TileWidth = 16, TileHeight = 16 },
                    new() { ID = "actors", Columns = 2, Rows = 2, TileWidth = 16, TileHeight = 16 }
                ]
            };

            using var contents = new MemoryStream(
                Encoding.UTF8.GetBytes(
                    SceneDefinitionSerializer.Instance.ToDocumentJson(
                        new() { Definitions = [new() { ID = "other" }, scene] })));

            archive.Add(AssetTypes.SceneDefinition, sceneEntry, contents);
            archive.Save();
        }

        using (var model = SpriteDocument.Create(root))
        {
            model.Save(gspr, allowInvalid: true);
        }

        using var studio = Host(root);

        var packedNode = new TreeNode("Friendly name")
        {
            Tag = new PackedAssetNodeIdentity(gaf, AssetTypes.SceneDefinition, sceneEntry)
        };

        var packedAddress = Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(packedNode));
        Assert.Equal(sceneEntry, packedAddress.Location.AssetEntryName);
        var archiveAddress = Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(new TreeNode("Archive") { Tag = gaf }));
        Assert.Equal(AssetTypes.Misc, archiveAddress.Location.AssetType);
        Assert.Null(archiveAddress.Location.AssetEntryName);
        Assert.IsType<ConsoleResourceDrag>(studio.CreateAddressDrag(archiveAddress));

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        var sourceDocument = studio.OpenDocument(packedAddress.Location);
        Assert.True(sourceDocument.Document.SelectMember("level"));
        var scenes = Assert.IsType<SceneEditorControl>(sourceDocument.Document.Editor);
        var layer = scenes.Definition.Layers[1];

        var scenePayload = Assert.IsType<SceneLayerDrag>(
            typeof(SceneEditorControl).GetMethod("CreateSceneLayerDrag", Private)!
                .Invoke(scenes, [layer]));

        Assert.Equal(packedAddress with { Member = "level" }, scenePayload.Address);
        Assert.Equal("actors", scenePayload.LayerId);

        var spriteDocument = studio.OpenDocument(gspr);
        Application.DoEvents();
        var editor = Assert.IsType<SpriteEditorControl>(spriteDocument.Document.Editor);
        var target = ((SpritePreviewControl)typeof(SpriteEditorControl).GetField("_preview", Private)!.GetValue(editor)!).DropSurface;
        var sprite = Assert.IsType<SpriteDefinition>(editor.SelectedTemplate);
        int selections = 0;

        studio.ChooseDragItem = (_, _, choices) =>
        {
            selections++;
            Assert.Equal(2, choices.Count);
            return choices[1];
        };

        studio.ChooseDragCoordinates = (_, columns, rows) =>
        {
            selections++;
            Assert.Equal((2L, 2L), (columns, rows));
            return new(1, 1);
        };

        void Drop(ResourceAddress address, int expectedSelections)
        {
            var data = Assert.IsAssignableFrom<ResourceDragData>(studio.CreateResourceDrag(address));
            var point = target.PointToScreen(new Point(10, 10));

            var args = new DragEventArgs(
                data,
                0,
                point.X,
                point.Y,
                DragDropEffects.Copy,
                DragDropEffects.None);

            int before = selections;
            typeof(Control).GetMethod("OnDragEnter", Private)!.Invoke(target, [args]);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Assert.Equal(before, selections);
            typeof(Control).GetMethod("OnDragDrop", Private)!.Invoke(target, [args]);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Assert.Equal(before + expectedSelections, selections);
            Application.DoEvents();
        }

        var frameAddress =
            Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(new TreeNode("Atlas") { Tag = gts }));

        Assert.True(editor.ShowPane("Tilesheets"));
        Application.DoEvents();
        var frames = (TreeView)typeof(SpriteEditorControl).GetField("_sourceTree", Private)!.GetValue(editor)!;
        var sourcePoint = frames.PointToScreen(new Point(10, 10));
        var sourceDrop = new DragEventArgs(
            studio.CreateResourceDrag(frameAddress),
            0,
            sourcePoint.X,
            sourcePoint.Y,
            DragDropEffects.Copy,
            DragDropEffects.None);

        int beforeSourceDrop = selections;
        typeof(Control).GetMethod("OnDragEnter", Private)!.Invoke(frames, [sourceDrop]);
        Assert.Equal(DragDropEffects.Copy, sourceDrop.Effect);
        Assert.Equal(beforeSourceDrop, selections);
        typeof(Control).GetMethod("OnDragDrop", Private)!.Invoke(frames, [sourceDrop]);
        Assert.Equal(DragDropEffects.Copy, sourceDrop.Effect);
        Assert.Equal(beforeSourceDrop + 1, selections);
        Application.DoEvents();
        Assert.Null(sprite.Frame);
        Assert.Equal("terrain", Assert.Single(sprite.TilesheetSources).Tilesheet);
        editor.Document.History.Undo();
        Application.DoEvents();
        Assert.Empty(sprite.TilesheetSources);

        Drop(frameAddress, 2);

        Assert.Equal(
            ("terrain", "ground", 1, 1),
            (sprite.Frame!.Tilesheet, sprite.Frame.RegionName, sprite.Frame.XTile, sprite.Frame.YTile));

        using var explorer = new DependencyExplorerPanel();
        var tree = explorer.Controls.OfType<TreeView>().Single();

        var animationAddress = new ResourceAddress(
            new AssetLocation(AssetTypes.AnimationDefinition, gani),
            "torch.burn");

        var animationNode = new TreeNode("Friendly animation label") { Tag = animationAddress };
        tree.Nodes.Add(animationNode);
        ResourceAddress? requested = null;
        explorer.ResourceDragRequested += (_, address) => requested = address;

        typeof(TreeView).GetMethod("OnItemDrag", Private)!.Invoke(
            tree,
            [new ItemDragEventArgs(MouseButtons.Left, animationNode)]);

        Assert.Equal(animationAddress, requested);
        Drop(requested!, 0);
        Assert.Equal("torch.burn", sprite.AnimationKey);
        Assert.False(sprite.StartAnimation);

        Assert.False(sourceDocument.Document.Dirty());
        Assert.True(spriteDocument.Document.Dirty());

        var animationDocument = studio.OpenDocument(gani);
        Assert.True(animationDocument.Document.SelectMember("torch.burn"));
        Application.DoEvents();
        var animationEditor = Assert.IsType<AnimationEditorControl>(animationDocument.Document.Editor);

        var sequence =
            (ListView)typeof(AnimationEditorControl).GetField("_frames", Private)!.GetValue(animationEditor)!;

        var row = sequence.GetItemRect(0);
        var destination = sequence.PointToScreen(new Point(10, row.Bottom + 2));

        var deferred = new DragEventArgs(
            studio.CreateResourceDrag(frameAddress),
            0,
            destination.X,
            destination.Y,
            DragDropEffects.Copy,
            DragDropEffects.None);

        typeof(Control).GetMethod("OnDragEnter", Private)!.Invoke(sequence, [deferred]);
        Assert.Equal(DragDropEffects.Copy, deferred.Effect);
        typeof(Control).GetMethod("OnDragDrop", Private)!.Invoke(sequence, [deferred]);
        Assert.Equal(DragDropEffects.Copy, deferred.Effect);
        Assert.Equal(2, animationEditor.Document.Definition.Frames.Count);
        Assert.Single(animationEditor.Document.Definition.TilesheetSources);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void DirectoryAndTransferredSourceDropsImportMembersWithoutChangingFramesOrTiles(bool packed, bool external) => RunSta(root =>
    {
        const string sheetEntry = "tiles/atlas.gts";
        const string animationEntry = "animations/torch.gani";
        const string imageEntry = "images/atlas.png";
        string gts = Path.Combine(root, "atlas.gts");
        string gani = Path.Combine(root, "torch.gani");
        string gaf = Path.Combine(root, "sources.gaf");

        var sheet = new TilesheetDefinition
        {
            Name = "terrain",
            Image = packed ? new() { AssetEntryName = imageEntry } : new() { FilePath = "atlas.png" },
            Regions =
            [
                new()
                {
                    Name = "ground",
                    Area = new Rectangle(0, 0, 32, 32),
                    TileSize = new Size(16, 16)
                }
            ]
        };

        var otherSheet = new TilesheetDefinition { Name = "other", Image = sheet.Image, Regions = sheet.Regions };
        var cycle = new AnimationDefinition
        {
            Key = "torch.burn",
            ThrottleTime = .1,
            TilesheetSources =
            [
                packed
                    ? AnimationTilesheetSourceDefinition.Packed("terrain", "sources.gaf", sheetEntry)
                    : AnimationTilesheetSourceDefinition.Loose("terrain", "atlas.gts")
            ],
            Frames = [new() { Tilesheet = "terrain", RegionName = "ground" }]
        };
        AnimationDefinition[] cycles = [new() { Key = "other" }, cycle, new() { Key = "unused" }];

        using (var bitmap = new Bitmap(32, 32))
        {
            if (packed)
            {
                using var archive = AssetsFile.LoadOrCreate(gaf, password: null, encrypt: false, register: false);
                using var png = new MemoryStream();
                bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                png.Position = 0;
                archive.Add(AssetTypes.Image, imageEntry, png);
                Add(AssetTypes.TilesheetDefinition, sheetEntry, TilesheetDefinitionSerializer.Instance.ToDocumentJson(
                    new() { Definitions = [otherSheet, sheet] }));
                Add(AssetTypes.AnimationDefinition, animationEntry, AnimationDefinitionSerializer.Instance.ToDocumentJson(
                    new() { Definitions = [.. cycles] }));
                archive.Save();

                void Add(AssetTypes type, string entry, string json)
                {
                    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
                    archive.Add(type, entry, stream);
                }
            }
            else
            {
                bitmap.Save(Path.Combine(root, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);
                TilesheetDefinitionSerializer.Instance.SaveAll(gts, [otherSheet, sheet]);
                AnimationDefinitionSerializer.Instance.SaveAll(gani, cycles);
            }
        }

        ResourceAddress Address(AssetTypes type, string path, string entry)
        {
            var node = new TreeNode(Path.GetFileName(path))
            {
                Tag = packed ? new PackedAssetNodeIdentity(gaf, type, entry) : path
            };

            return Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(node));
        }

        var gtsAddress = Address(AssetTypes.TilesheetDefinition, gts, sheetEntry);
        var ganiAddress = Address(AssetTypes.AnimationDefinition, gani, animationEntry);

        using var studio = Host(root);
        int selections = 0;
        bool cancel = false;
        studio.ChooseDragItem = (_, _, choices) =>
        {
            selections++;
            Assert.Equal(2, choices.Count);
            return cancel ? null : choices[1];
        };
        studio.ChooseDragCoordinates = (_, _, _) =>
            throw new InvalidOperationException("Source imports must not ask for frame coordinates.");

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        DragDropEffects Drop(Control target, ResourceAddress address)
        {
            var point = target.PointToScreen(new Point(10, 10));
            IDataObject data = studio.CreateResourceDrag(address)!;
            string? transfer = null;
            string format = address.Location.AssetType == AssetTypes.TilesheetDefinition
                ? ResourceDragData.ResourceTransferFormat
                : ResourceDragData.AnimationTransferFormat;

            if (external)
            {
                ResourceDragData source = address.Location.AssetType == AssetTypes.TilesheetDefinition
                    ? new ResourceDragData<TilesheetFrameDrag>(new(address with { Member = "terrain" }, "ground", 1, 1))
                    : new ResourceDragData<AnimationDrag>(new(address with { Member = "torch.burn" }));

                Assert.True(source.TryGetData<string>(format, out var json));
                transfer = json;
                data = new DataObject(format, transfer);
            }

            var args = new DragEventArgs(
                data,
                0,
                point.X,
                point.Y,
                DragDropEffects.Copy,
                DragDropEffects.None);

            int before = selections;
            typeof(Control).GetMethod("OnDragEnter", Private)!.Invoke(target, [args]);
            typeof(Control).GetMethod("OnDragOver", Private)!.Invoke(target, [args]);
            Assert.Equal(before, selections);

            if (transfer is not null)
                args = new DragEventArgs(new DataObject(format, transfer), 0, point.X, point.Y,
                    DragDropEffects.Copy, DragDropEffects.None);

            typeof(Control).GetMethod("OnDragDrop", Private)!.Invoke(target, [args]);
            Application.DoEvents();
            return args.Effect;
        }

        var animation = Assert.IsType<AnimationEditorControl>(studio.NewDocument("gani").Document.Editor);
        Assert.True(animation.ShowPane("Tilesheets"));
        Application.DoEvents();
        animation.Document.History.ResetSaved();
        var ganiTree = (TreeView)typeof(AnimationEditorControl).GetField("_sourceTree", Private)!.GetValue(animation)!;

        if (!external)
        {
            cancel = true;
            Assert.Equal(DragDropEffects.None, Drop(ganiTree, gtsAddress));
            Assert.False(animation.Document.IsDirty);
            Assert.Empty(animation.Definition.TilesheetSources);
            cancel = false;
        }

        Assert.Equal(DragDropEffects.Copy, Drop(ganiTree, gtsAddress));
        var ganiSource = Assert.Single(animation.Definition.TilesheetSources);
        Assert.Equal("terrain", ganiSource.Tilesheet);
        Assert.Equal(packed ? sheetEntry : null, ganiSource.AssetEntryName);
        Assert.Empty(animation.Definition.Frames);
        Assert.Single(ganiTree.Nodes.Cast<TreeNode>());
        Assert.True(animation.Document.History.CanUndo);
        animation.Document.History.Undo();
        Application.DoEvents();
        Assert.Empty(animation.Definition.TilesheetSources);
        Assert.False(animation.Document.IsDirty);
        animation.Document.History.Redo();
        Application.DoEvents();
        Assert.Single(animation.Definition.TilesheetSources);

        var scene = Assert.IsType<SceneEditorControl>(studio.NewDocument("gscn").Document.Editor);
        Assert.True(scene.ShowPane("Tilesheets"));
        Application.DoEvents();
        scene.Document.History.ResetSaved();
        var sceneFrames = (ListView)typeof(SceneEditorControl).GetField("_sourceFrames", Private)!.GetValue(scene)!;
        var sceneTree = (TreeView)typeof(SceneEditorControl).GetField("_sourceTree", Private)!.GetValue(scene)!;
        var sourceBrowser = Assert.IsType<TilesheetSourceBrowser>(sceneTree.Parent);
        // The lower frame list may be clipped in the Studio host's default test-window layout.
        // Use the visible source tree for the initial import.
        if (!external)
        {
            Assert.Equal(DragDropEffects.None, DropMembers(sceneTree, gtsAddress, "tilesheet"));
            Assert.Equal(DragDropEffects.Copy, DropMembers(sceneTree, gtsAddress, "tilesheet", "other", "terrain"));
            Assert.Equal(["other", "terrain"], scene.Definition.TilesheetSources.Select(source => source.Tilesheet));
            scene.Document.History.Undo();
            Assert.Empty(scene.Definition.TilesheetSources);
        }

        Assert.Equal(DragDropEffects.Copy, DropMembers(sceneTree, gtsAddress, "tilesheet", "terrain"));
        var sceneSheet = Assert.Single(scene.Definition.TilesheetSources);
        Assert.Equal("terrain", sceneSheet.Tilesheet);
        Assert.Equal(packed ? sheetEntry : null, sceneSheet.AssetEntryName);
        Assert.Equal(4, sceneFrames.VirtualListSize);

        Assert.True(scene.ShowPane("Animations"));
        Application.DoEvents();
        var animationTree = (TreeView)typeof(SceneEditorControl).GetProperty("AnimationTree", Private)!.GetValue(scene)!;

        DragDropEffects DropCycles(params string[] keys) => DropMembers(animationTree, ganiAddress, "cycle", keys);

        DragDropEffects DropMembers(Control target, ResourceAddress address, string icon, params string[] keys)
        {
            if (external)
                return Drop(target, address);

            bool pickerMatched = false;
            studio.BeginInvoke(() =>
            {
                var dialog = Application.OpenForms.Cast<Form>().LastOrDefault(form => form.Modal);

                if (dialog is null)
                    return;

                var list = dialog.Controls.OfType<ListView>().SingleOrDefault();

                if (list is not { MultiSelect: true } || list.SmallImageList?.Images.ContainsKey(icon) != true ||
                    !list.Items.Cast<ListViewItem>().All(item => item.ImageKey == icon))
                {
                    dialog.DialogResult = DialogResult.Cancel;
                    return;
                }

                pickerMatched = true;

                foreach (ListViewItem item in list.Items)
                    item.Selected = keys.Contains(item.Text);

                if (keys.Length > 0)
                    dialog.AcceptButton!.PerformClick();
                else
                    dialog.CancelButton!.PerformClick();
            });
            var effect = Drop(target, address);
            Assert.True(pickerMatched);
            return effect;
        }

        Assert.True(sourceBrowser.SelectFrame(1, 1));
        Assert.Equal(3, Assert.Single(sceneFrames.SelectedIndices.Cast<int>()));
        Assert.Equal(DragDropEffects.None, Drop(animationTree, gtsAddress));
        if (!external)
        {
            Assert.Equal(DragDropEffects.None, DropCycles());
            Assert.Empty(scene.Definition.AnimationSources);
        }

        string[] expectedKeys = external ? ["torch.burn"] : ["other", "torch.burn"];
        Assert.Equal(DragDropEffects.Copy, DropCycles(expectedKeys));
        Assert.Equal(3, Assert.Single(sceneFrames.SelectedIndices.Cast<int>()));
        var brush = Assert.IsType<TilesheetFrameDrag>(typeof(SceneEditorControl)
            .GetMethod("CreateSourceFrameDrag", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [sceneFrames.Items[3]]));
        Assert.Equal(("ground", 1, 1), (brush.RegionName, brush.X, brush.Y));
        Assert.Equal(expectedKeys, scene.Definition.AnimationSources.Select(source => source.AnimationKey));
        Assert.All(scene.Definition.AnimationSources, source => Assert.Equal(packed ? animationEntry : null, source.AssetEntryName));
        var fileNode = Assert.Single(animationTree.Nodes.Cast<TreeNode>());
        Assert.Equal(expectedKeys, fileNode.Nodes.Cast<TreeNode>().Select(node => node.Text));
        Assert.Empty(scene.Definition.Layers.SelectMany(layer => layer.Tiles));
        Assert.Equal(DragDropEffects.None, DropCycles(expectedKeys));

        if (!external)
        {
            Assert.Equal(DragDropEffects.Copy, DropCycles("torch.burn", "unused"));
            Assert.Equal(3, scene.Definition.AnimationSources.Count);
            scene.Document.History.Undo();
            Application.DoEvents();
        }

        Assert.Equal(expectedKeys, scene.Definition.AnimationSources.Select(source => source.AnimationKey));
        scene.Document.History.Undo();
        Application.DoEvents();
        Assert.Empty(scene.Definition.AnimationSources);
        Assert.Empty(animationTree.Nodes);
        Assert.Single(scene.Definition.TilesheetSources);
        Assert.Equal(3, Assert.Single(sceneFrames.SelectedIndices.Cast<int>()));
        scene.Document.History.Undo();
        Application.DoEvents();
        Assert.Empty(scene.Definition.TilesheetSources);
        Assert.False(scene.Document.IsDirty);
        scene.Document.History.Redo();
        scene.Document.History.Redo();
        Application.DoEvents();
        Assert.Single(scene.Definition.TilesheetSources);
        Assert.Equal(expectedKeys, scene.Definition.AnimationSources.Select(source => source.AnimationKey));
        Assert.Empty(scene.Definition.Layers.SelectMany(layer => layer.Tiles));

        if (!external)
        {
            var spriteAddress = new ResourceAddress(SpriteSourceHostFixture(root, packed));
            Assert.True(scene.ShowPane("Sprites"));
            Application.DoEvents();
            var spriteTree = Descendants(scene).OfType<TreeView>().Single(tree => tree.Name == "SpriteSources");
            Assert.Equal(DragDropEffects.None, DropMembers(spriteTree, spriteAddress, "sprite"));
            Assert.Equal(DragDropEffects.Copy, DropMembers(spriteTree, spriteAddress, "sprite", "first", "guard.two"));
            Assert.Equal(["first", "guard.two"], scene.Definition.SpriteSources.Select(source => source.TemplateKey));
            scene.Document.History.Undo();
            Assert.Empty(scene.Definition.SpriteSources);
            scene.Document.History.Redo();
            Assert.Equal(2, scene.Definition.SpriteSources.Count);
            Assert.Empty(scene.Definition.Layers.SelectMany(layer => layer.Sprites));
        }
    });

    [Fact]
    public void NativeWholeTilesheetDragResolvesAnExactFrameAndKeepsItsOriginalFileStamp() => RunSta(root =>
    {
        string path = Path.Combine(root, "atlas.gts");
        using (var bitmap = new Bitmap(32, 32))
            bitmap.Save(Path.Combine(root, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);

        var sheet = new TilesheetDefinition
        {
            Name = "terrain",
            Image = new() { FilePath = "atlas.png" },
            Regions =
            [
                new() { Name = "ground", Area = new(0, 0, 32, 32), TileSize = new(16, 16) },
                new() { Name = "grass", Area = new(0, 0, 32, 32), TileSize = new(16, 16) }
            ]
        };
        TilesheetDefinitionSerializer.Instance.SaveAll(path, [new() { Name = "other" }, sheet]);
        using var studio = Host(root);
        using var packages = new AssetPackageCatalog();
        var address = new ResourceAddress(new AssetLocation(AssetTypes.TilesheetDefinition, path));
        var native = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(studio.CreateResourceDrag(address));
        Assert.True(native.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));
        var wrapped = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(
            ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, json)));
        Assert.True(wrapped.CanResolvePayload);
        var reads = wrapped.BeginRead();
        using var timer = new System.Windows.Forms.Timer { Interval = 10 };
        int prompts = 0;
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().LastOrDefault(form => form.Modal);
            if (dialog is null)
                return;

            if (dialog.Controls.OfType<ListBox>().SingleOrDefault() is { } list)
                list.SelectedItem = prompts == 0 ? "terrain" : "grass";
            else if (Descendants(dialog).OfType<NumericUpDown>().FirstOrDefault(control => control.Name == "FrameColumn") is { } column)
                column.Value = 1;
            else
            {
                dialog.DialogResult = DialogResult.Cancel;
                return;
            }

            prompts++;
            dialog.AcceptButton!.PerformClick();
        };
        timer.Start();
        var frame = Assert.IsType<TilesheetFrameDrag>(wrapped.Resolve(studio, new AuthoringResourceResolver(packages, reads.Observe)));
        timer.Stop();
        Assert.Equal(3, prompts);
        Assert.Equal((address with { Member = "terrain" }, "grass", 1, 0), (frame.Address, frame.RegionName, frame.X, frame.Y));
        reads.Verify();
        File.AppendAllText(path, " ");
        Assert.Throws<InvalidDataException>(() => wrapped.BeginRead());
    });

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void FrameCoordinatePickerLayoutScalesWithoutClipping(int dpi) => RunSta(_ =>
    {
        using var dialog = ResourceDragItemPicker.CreateCoordinatePicker(dpi, 12, 8, out var column, out var row);
        dialog.PerformLayout();

        var layout = Assert.Single(dialog.Controls.OfType<TableLayoutPanel>());
        layout.PerformLayout();
        var assign = Assert.IsType<Button>(dialog.AcceptButton);
        var cancel = Assert.IsType<Button>(dialog.CancelButton);
        var columnLabel = layout.Controls.OfType<Label>().Single(label => label.Text == "Column (X)");
        var rowLabel = layout.Controls.OfType<Label>().Single(label => label.Text == "Row (Y)");

        Assert.Equal(new Size(460 * dpi / 96, 180 * dpi / 96), dialog.ClientSize);
        Assert.Equal(AutoScaleMode.None, dialog.AutoScaleMode);
        Assert.Equal(11m, column.Maximum);
        Assert.Equal(7m, row.Maximum);
        Assert.Equal(DialogResult.OK, assign.DialogResult);
        Assert.Equal(DialogResult.Cancel, cancel.DialogResult);

        foreach (Control control in layout.Controls)
            Assert.True(layout.ClientRectangle.Contains(control.Bounds));

        Assert.True(columnLabel.Right <= column.Left);
        Assert.True(rowLabel.Right <= row.Left);
        Assert.True(column.Bottom < row.Top);
        Assert.True(row.Bottom < assign.Top);
        Assert.True(assign.Right < cancel.Left);
        Assert.Equal(assign.Top, cancel.Top);
        Assert.Equal(new Size(112 * dpi / 96, 40 * dpi / 96), assign.Size);
        Assert.Equal(assign.Size, cancel.Size);
    });

    [Fact]
    public void FramePickerRejectsAnImageReplacedDuringSelection() => RunSta(root =>
    {
        string image = Path.Combine(root, "atlas.png");
        string gts = Path.Combine(root, "atlas.gts");
        string gspr = Path.Combine(root, "sprites.gspr");

        using (var bitmap = new Bitmap(16, 16))
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);

        TilesheetDefinitionSerializer.Instance.SaveAll(
            gts,
            [
                new()
                {
                    Name = "terrain",
                    Image = new() { FilePath = "atlas.png" },
                    Regions =
                    [
                        new()
                        {
                            Name = "ground", Area = new(
                                0,
                                0,
                                16,
                                16),
                            TileSize = new(16, 16)
                        }
                    ]
                }
            ]);

        using (var model = SpriteDocument.Create(root))
        {
            model.Save(gspr, allowInvalid: true);
        }

        using var studio = Host(root);
        var editor = Assert.IsType<SpriteEditorControl>(studio.OpenDocument(gspr).Document.Editor);
        Application.DoEvents();

        studio.ChooseDragCoordinates = (_, _, _) =>
        {
            var originalWriteTime = File.GetLastWriteTimeUtc(image);
            using var replacement = new Bitmap(16, 16);
            replacement.SetPixel(0, 0, Color.Red);
            replacement.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            File.SetLastWriteTimeUtc(image, originalWriteTime.AddSeconds(5));
            return Point.Empty;
        };

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        var target = ((SpritePreviewControl)typeof(SpriteEditorControl).GetField("_preview", Private)!.GetValue(editor)!).DropSurface;
        var point = target.PointToScreen(new Point(10, 10));
        var address = new ResourceAddress(new AssetLocation(AssetTypes.TilesheetDefinition, gts));

        var args = new DragEventArgs(
            studio.CreateResourceDrag(address),
            0,
            point.X,
            point.Y,
            DragDropEffects.Copy,
            DragDropEffects.None);

        typeof(Control).GetMethod("OnDragEnter", Private)!.Invoke(target, [args]);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        typeof(Control).GetMethod("OnDragDrop", Private)!.Invoke(target, [args]);

        Assert.Equal(DragDropEffects.None, args.Effect);
        var validation = (RichTextBox)typeof(SpriteEditorControl).GetField("_validation", Private)!.GetValue(editor)!;
        Assert.Contains("'atlas.png' changed during the drag", validation.Text);
        Assert.Null(editor.Document.Definition.Frame);
        Assert.Empty(editor.Document.Definition.TilesheetSources);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
    });
}
