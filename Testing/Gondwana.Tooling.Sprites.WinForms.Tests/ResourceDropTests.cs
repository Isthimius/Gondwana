using System.Reflection;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(true, "secret", false)]
    [InlineData(false, null, true)]
    [InlineData(true, null, true)]
    [InlineData(true, "secret", true)]
    public void ExactResourcesTargetTheSelectedTemplatePreviewAndUndoAsIndependentEdits(bool packed, string? password, bool external) =>
        Sta(root =>
        {
            var (frame, animation, layer) = MakeSpriteDragResources(root, packed, password);
            using var document = SpriteDocument.Create(root);
            var first = document.Definition;
            var second = document.AddDefinition();
            var member = second;
            second.Rotation = 30;
            second.CollisionType = TileCollisionType.Blocking;
            second.EnableFog = true;
            second.StartAnimation = true;
            document.History.ResetSaved();
            using var packages = new AssetPackageCatalog { PasswordProvider = _ => password };
            using var editor = new SpriteEditorControl(document, packages);
            using var host = ShowSpriteDropHost(editor);
            var target = Descendants(editor).OfType<SpritePreviewControl>().Single().DropSurface;
            Assert.Same(second, editor.SelectedTemplate);

            void Drop(ResourceDragData data)
            {
                string format = data is ResourceDragData<AnimationDrag>
                    ? ResourceDragData.AnimationTransferFormat
                    : ResourceDragData.ResourceTransferFormat;
                string? transfer = null;

                if (external)
                {
                    Assert.True(data.TryGetData<string>(format, out var json));
                    transfer = json;
                }

                var args = AtTemplatePreview(target, transfer is not null ? new DataObject(format, transfer) : data);
                RaiseSpriteDrag(target, "Enter", args);
                Assert.Equal(DragDropEffects.Copy, args.Effect);
                RaiseSpriteDrag(target, "Over", args);

                if (transfer is not null)
                    args = AtTemplatePreview(target, new DataObject(format, transfer));

                RaiseSpriteDrag(target, "Drop", args);
                Assert.Equal(DragDropEffects.Copy, args.Effect);
                Application.DoEvents();
            }

            Drop(new ResourceDragData<TilesheetFrameDrag>(frame));
            Assert.Same(second, editor.SelectedTemplate);

            Assert.Equal(
                ("terrain", "ground", 1, 1),
                (second.Frame!.Tilesheet, second.Frame.RegionName, second.Frame.XTile, second.Frame.YTile));

            Assert.True(second.StartAnimation);
            Assert.Null(second.AnimationKey);
            Drop(new ResourceDragData<AnimationDrag>(animation));

            Assert.Equal("torch.burn", second.AnimationKey);
            Assert.True(second.StartAnimation);
            Assert.Equal(30f, second.Rotation);
            Assert.Equal(TileCollisionType.Blocking, second.CollisionType);
            Assert.True(second.EnableFog);
            Assert.Null(first.Frame);
            Assert.Null(first.AnimationKey);

            Assert.Equal(frame.Address, SpriteTilesheetAddress(document));
            Assert.Equal(animation.Address, SpriteAnimationAddress(document));

            var shortcut = typeof(SpriteEditorControl).GetMethod(
                "ProcessCmdKey",
                BindingFlags.Instance | BindingFlags.NonPublic)!;

            Assert.True(target.Focused || target.Focus());
            Assert.True((bool)shortcut.Invoke(editor, [new Message(), Keys.Control | Keys.Z])!);
            Assert.Empty(member.AnimationSources);
            Assert.Null(second.AnimationKey);
            Assert.NotNull(second.Frame);
            document.History.Undo();
            Assert.Empty(member.TilesheetSources);
            Assert.Null(second.Frame);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
            Assert.True(second.StartAnimation);

            var saveAs = Path.Combine(root, "exports", "sprites.gspr");
            document.Save(saveAs, allowInvalid: true);
            Assert.True((bool)shortcut.Invoke(editor, [new Message(), Keys.Control | Keys.Y])!);
            document.History.Redo();
            Assert.Equal(frame.Address, SpriteTilesheetAddress(document));
            Assert.Equal(animation.Address, SpriteAnimationAddress(document));
            Assert.True(document.IsDirty);
            document.Save(saveAs, allowInvalid: true);
            Application.DoEvents();

            var noOp = AtTemplatePreview(target, new ResourceDragData<SceneLayerDrag>(layer));
            RaiseSpriteDrag(target, "Enter", noOp);
            RaiseSpriteDrag(target, "Drop", noOp);
            Assert.Equal(DragDropEffects.None, noOp.Effect);
            Assert.False(document.IsDirty);
            using var reloaded = SpriteDocument.Open(saveAs);
            reloaded.SelectDefinition(reloaded.Definitions[1]);
            Assert.Equal(frame.Address, SpriteTilesheetAddress(reloaded));
            Assert.Equal(animation.Address, SpriteAnimationAddress(reloaded));
            Assert.Equal(1, reloaded.Definition.Frame!.YTile);
            Assert.Equal("torch.burn", reloaded.Definition.AnimationKey);
        });

    [Fact]
    public void CanceledStaleAndConflictingDragsLeaveSpritesAndHistoryAlone() => Sta(root =>
    {
        var (frame, animation, layer) = MakeSpriteDragResources(root, packed: false);
        var (conflicting, _, _) = MakeSpriteDragResources(Path.Combine(root, "different"), packed: false);
        using var document = SpriteDocument.Create(root);
        var second = document.AddDefinition();
        var first = document.Definitions[0];
        document.SelectDefinition(first);
        document.SetLooseTilesheetSource("terrain", frame.Address.Location.Path);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var target = Descendants(editor).OfType<SpritePreviewControl>().Single().DropSurface;
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single().DropSurface;

        void Reject(Control target, DragEventArgs args)
        {
            RaiseSpriteDrag(target, "Enter", args);
            RaiseSpriteDrag(target, "Drop", args);
            Assert.Equal(DragDropEffects.None, args.Effect);
        }

        Reject(target, AtTemplatePreview(target, new ResourceDragData<TilesheetFrameDrag>(conflicting)));
        Reject(target, AtTemplatePreview(target, new ResourceDragData<TilesheetFrameDrag>(frame with { X = 200 })));
        var sourceOnly = ResourceDragData.CreateTilesheetSource(frame.Address);
        Reject(target, AtTemplatePreview(target, sourceOnly));
        Assert.True(sourceOnly.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var sourceJson));
        Reject(target, AtTemplatePreview(target, new DataObject(ResourceDragData.ResourceTransferFormat, sourceJson)));

        Reject(
            target,
            AtTemplatePreview(target, new ResourceDragData<SceneLayerDrag>(layer with { LayerId = "other-scene-layer" })));

        Reject(
            target,
            AtTemplatePreview(target, new ResourceDragData<AnimationDrag>(animation with { Address = frame.Address })));

        Reject(target, AtTemplatePreview(target, new DataObject(DataFormats.FileDrop, new[] { frame.Address.Location.Path })));

        Reject(
            target,
            SpriteDragAt(
                target,
                new ResourceDragData<AnimationDrag>(animation),
                new Point(-4, -4)));

        var stale = new ResourceDragData<AnimationDrag>(animation);
        File.AppendAllText(animation.Address.Location.Path, Environment.NewLine);
        Reject(target, AtTemplatePreview(target, stale));

        var left = AtTemplatePreview(target, new ResourceDragData<AnimationDrag>(animation));
        RaiseSpriteDrag(target, "Enter", left);
        RaiseSpriteDrag(target, "Leave", EventArgs.Empty);
        RaiseSpriteDrag(target, "Drop", left);
        Assert.Equal(DragDropEffects.None, left.Effect);

        Assert.Null(first.Frame);
        Assert.Null(second.Frame);

        Assert.Empty(document.Definition.AnimationSources);

        Assert.Single(document.Definition.TilesheetSources);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    [Fact]
    public void HoveredMemberAndDisposedTargetsCannotReceiveADrop() => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, packed: false);
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;
        var firstMember = document.Definition;
        var otherMember = document.AddDefinition();
        var second = otherMember;
        document.SelectDefinition(firstMember);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var target = Descendants(editor).OfType<SpritePreviewControl>().Single().DropSurface;
        var args = AtTemplatePreview(target, new ResourceDragData<TilesheetFrameDrag>(frame));
        RaiseSpriteDrag(target, "Enter", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        editor.SelectDefinition(otherMember);
        RaiseSpriteDrag(target, "Drop", args);
        Assert.Equal(DragDropEffects.None, args.Effect);
        editor.SelectDefinition(firstMember);
        RaiseSpriteDrag(target, "Enter", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        editor.Dispose();
        RaiseSpriteDrag(target, "Drop", args);
        Assert.Null(first.Frame);
        Assert.Null(second.Frame);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(true, "secret", false)]
    [InlineData(false, null, true)]
    [InlineData(true, null, true)]
    [InlineData(true, "secret", true)]
    public void FrameSourceDropImportsExactMemberWithoutAssigningAFrame(bool packed, string? password, bool frameSurface) =>
        Sta(root =>
        {
            var (frame, animation, _) = MakeSpriteDragResources(root, packed, password);
            using var document = SpriteDocument.Create(root);
            var template = document.Definition;
            document.History.ResetSaved();
            using var packages = new AssetPackageCatalog { PasswordProvider = _ => password };
            using var editor = new SpriteEditorControl(document, packages);
            using var host = ShowSpriteDropHost(editor);
            Assert.True(editor.ShowPane("Tilesheets"));
            Application.DoEvents();
            var browser = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
            var tree = browser.SourceTree;
            Control target = frameSurface ? browser.Frames : tree;
            int memberSelections = 0;
            int frameSelections = 0;

            DragDropEffects Drop(IDataObject data)
            {
                var args = SpriteDragAt(target, data, new Point(10, 10));
                RaiseSpriteDrag(target, "Enter", args);
                RaiseSpriteDrag(target, "Over", args);
                RaiseSpriteDrag(target, "Drop", args);
                Application.DoEvents();
                return args.Effect;
            }

            Assert.True(tree.AllowDrop);
            Assert.True(browser.Frames.AllowDrop);
            Assert.Equal(DragDropEffects.None, Drop(new ResourceDragData<AnimationDrag>(animation)));
            var deferred = new ResourceDragData<TilesheetFrameDrag>(
                frame.Address with { Member = null },
                (_, _) =>
                {
                    frameSelections++;
                    return frame;
                },
                (_, resolver) =>
                {
                    memberSelections++;
                    Assert.Contains(frame.Address.Member!, resolver.GetMembers(frame.Address.Resource));
                    return frame.Address;
                });

            Assert.Equal(DragDropEffects.Copy, Drop(deferred));
            Assert.Equal(1, memberSelections);
            Assert.Equal(0, frameSelections);
            Assert.Same(template, editor.SelectedTemplate);
            Assert.Null(template.Frame);
            Assert.Null(template.AnimationKey);
            Assert.Equal(frame.Address, SpriteTilesheetAddress(document));
            var node = Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.StartsWith("terrain  [", node.Text);
            var region = Assert.Single(node.Nodes.Cast<TreeNode>());
            Assert.Empty(region.Nodes.Cast<TreeNode>());
            tree.SelectedNode = region;
            Assert.Equal(4, browser.Frames.VirtualListSize);
            Assert.True(document.IsDirty);

            Assert.Equal(DragDropEffects.None, Drop(new ResourceDragData<TilesheetFrameDrag>(frame)));
            Assert.Single(template.TilesheetSources);
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(template.TilesheetSources);
            Assert.Empty(tree.Nodes);
            Assert.Null(template.Frame);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal(frame.Address, SpriteTilesheetAddress(document));
            Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.Null(template.Frame);

            document.History.Undo();
            Application.DoEvents();
            var transfer = new ResourceDragData<TilesheetFrameDrag>(frame);
            Assert.True(transfer.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));
            Assert.Equal(DragDropEffects.Copy, Drop(new DataObject(ResourceDragData.ResourceTransferFormat, json)));
            Assert.Equal(frame.Address, SpriteTilesheetAddress(document));
            Assert.Null(template.Frame);
            Assert.Null(template.AnimationKey);
            Assert.Single(template.TilesheetSources);
        });

    private static Form ShowSpriteDropHost(SpriteEditorControl editor)
    {
        var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1200, 800) };
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        return host;
    }

    private static void RaiseSpriteDrag(Control target, string phase, EventArgs args) =>
        typeof(Control).GetMethod("OnDrag" + phase, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(
            target,
            [args]);

    private static DragEventArgs AtTemplatePreview(Control preview, IDataObject data) =>
        SpriteDragAt(preview, data, new Point(10, 10));

    private static DragEventArgs SpriteDragAt(Control target, IDataObject data, Point client)
    {
        var screen = target.PointToScreen(client);

        return new(
            data,
            0,
            screen.X,
            screen.Y,
            DragDropEffects.Copy,
            DragDropEffects.None);
    }

    private static ResourceAddress SpriteTilesheetAddress(SpriteDocument document)
    {
        var source = Assert.Single(document.Definition.TilesheetSources);

        return new(
            new AssetLocation(
                AssetTypes.TilesheetDefinition,
                document.ResolveReferencePath(source.GtsPath ?? source.AssetsFilePath!),
                source.AssetEntryName),
            source.Tilesheet);
    }

    private static ResourceAddress SpriteAnimationAddress(SpriteDocument document)
    {
        var source = Assert.Single(document.Definition.AnimationSources);

        return new(
            new AssetLocation(
                AssetTypes.AnimationDefinition,
                document.ResolveReferencePath(source.GaniPath ?? source.AssetsFilePath!),
                source.AssetEntryName),
            source.AnimationKey);
    }

    private static (TilesheetFrameDrag Frame, AnimationDrag Animation, SceneLayerDrag Layer) MakeSpriteDragResources(
        string root,
        bool packed,
        string? password = null,
        Action<Bitmap>? paint = null,
        Action<AnimationDefinition>? configureAnimation = null)
    {
        Directory.CreateDirectory(root);
        const string pack = "assets.gaf";
        const string sheetEntry = "tiles/nested/atlas.gts";
        const string animationEntry = "animations/nested/torch.gani";
        const string sceneEntry = "scenes/nested/level.gscn";
        const string imageEntry = "images/nested/atlas.png";
        string package = Path.Combine(root, pack);
        string gts = Path.Combine(root, "atlas.gts");
        string gani = Path.Combine(root, "torch.gani");
        string gscn = Path.Combine(root, "level.gscn");

        var sheet = new TilesheetDefinition
        {
            Name = "terrain",
            Image = packed ? new() { AssetEntryName = imageEntry } : new() { FilePath = "atlas.png" },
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
        };

        var animation = new AnimationDefinition
        {
            Key = "torch.burn",
            ThrottleTime = .2,
            Frames = [new() { Tilesheet = "terrain", RegionName = "ground", XTile = 1, YTile = 1 }],
            TilesheetSources =
            [
                packed
                    ? AnimationTilesheetSourceDefinition.Packed("terrain", pack, sheetEntry)
                    : AnimationTilesheetSourceDefinition.Loose("terrain", "atlas.gts")
            ]
        };

        configureAnimation?.Invoke(animation);

        var scene = new SceneDefinition
        {
            ID = "level",
            Layers =
            [
                new() { ID = "background", Columns = 2, Rows = 2, TileWidth = 16, TileHeight = 16 },
                new() { ID = "actors", Columns = 2, Rows = 2, TileWidth = 16, TileHeight = 16 }
            ]
        };

        using var image = new Bitmap(32, 32);
        paint?.Invoke(image);

        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(
                package,
                password,
                encrypt: password is not null,
                register: false);

            using var png = new MemoryStream();
            image.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            png.Position = 0;
            archive.Add(AssetTypes.Image, imageEntry, png);

            Add(
                AssetTypes.TilesheetDefinition,
                sheetEntry,
                TilesheetDefinitionSerializer.Instance.ToDocumentJson(
                    new() { Definitions = [new() { Name = "other" }, sheet] }));

            Add(
                AssetTypes.AnimationDefinition,
                animationEntry,
                AnimationDefinitionSerializer.Instance.ToDocumentJson(
                    new() { Definitions = [new() { Key = "other" }, animation] }));

            Add(
                AssetTypes.SceneDefinition,
                sceneEntry,
                SceneDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [new() { ID = "other" }, scene] }));

            archive.Save();

            void Add(AssetTypes type, string entry, string json)
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
                archive.Add(type, entry, stream);
            }
        }
        else
        {
            image.Save(Path.Combine(root, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);
            TilesheetDefinitionSerializer.Instance.SaveAll(gts, [new() { Name = "other" }, sheet]);
            AnimationDefinitionSerializer.Instance.SaveAll(gani, [new() { Key = "other" }, animation]);
            SceneDefinitionSerializer.Instance.SaveAll(gscn, [new() { ID = "other" }, scene]);
        }

        ResourceAddress Address(
            AssetTypes type,
            string loose,
            string entry,
            string member) =>
            new(new AssetLocation(type, packed ? package : loose, packed ? entry : null), member);

        return (new(
                Address(
                    AssetTypes.TilesheetDefinition,
                    gts,
                    sheetEntry,
                    "terrain"),
                "ground",
                1,
                1),
            new(
                Address(
                    AssetTypes.AnimationDefinition,
                    gani,
                    animationEntry,
                    "torch.burn")),
            new(
                Address(
                    AssetTypes.SceneDefinition,
                    gscn,
                    sceneEntry,
                    "level"),
                "actors"));
    }
}
