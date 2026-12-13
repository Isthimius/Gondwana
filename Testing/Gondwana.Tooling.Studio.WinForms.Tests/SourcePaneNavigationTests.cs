using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData("gani", false)]
    [InlineData("gani", true)]
    [InlineData("gscn", false)]
    [InlineData("gscn", true)]
    [InlineData("gspr", false)]
    [InlineData("gspr", true)]
    public void SourceTreesNavigateToDocumentsMembersAndRegions(string format, bool packed) => RunSta(root =>
    {
        const string archive = "sources.gaf";
        const string sheetEntry = "sheets/atlas.gts";
        const string cycleEntry = "cycles/clips.gani";
        string gts = Path.Combine(root, "atlas.gts");
        string gani = Path.Combine(root, "clips.gani");
        string gaf = Path.Combine(root, archive);
        WritePreviewImage(Path.Combine(root, "atlas.png"), Color.Blue);
        var sheet = PreviewSheet("terrain");
        sheet.Regions.Add(new() { Name = "water.edge", Area = new(0, 0, 16, 16), TileSize = new(16, 16) });
        TilesheetDefinitionSerializer.Instance.SaveAll(gts, [PreviewSheet("other"), sheet]);
        var cycle = new AnimationDefinition
        {
            Key = "swim",
            ThrottleTime = .1,
            Frames = [new() { Tilesheet = "terrain", RegionName = "water.edge" }]
        };
        AnimationDefinitionSerializer.Instance.SaveAll(gani, [new() { Key = "idle" }, cycle]);

        if (packed)
        {
            using var package = AssetsFile.LoadOrCreate(gaf, null, false, register: false);
            package.Add(AssetTypes.TilesheetDefinition, gts, sheetEntry);
            package.Add(AssetTypes.AnimationDefinition, gani, cycleEntry);
            package.Save();
            File.Delete(gts);
            File.Delete(gani);
        }

        string owner = Path.Combine(root, "owner." + format);

        switch (format)
        {
            case "gani":
                AnimationDefinitionSerializer.Instance.SaveDocument(owner, new AnimationDefinitionDocument
                {
                    Definitions =
                    [
                        new AnimationDefinition
                        {
                            Key = "owner",
                            TilesheetSources = [packed ? AnimationTilesheetSourceDefinition.Packed("terrain", archive, sheetEntry) : AnimationTilesheetSourceDefinition.Loose("terrain", gts)]
                        }
                    ],
                    AnimationSources = [packed ? AnimationCycleSourceDefinition.Packed("swim", archive, cycleEntry) : AnimationCycleSourceDefinition.Loose("swim", gani)]
                });
                break;
            case "gscn":
                SceneDefinitionSerializer.Instance.Save(owner, new SceneDefinition
                {
                    ID = "owner",
                    Layers = [new() { ID = "background", Columns = 2, Rows = 2, TileWidth = 16, TileHeight = 16 }],
                    TilesheetSources = [packed ? SceneTilesheetSourceDefinition.Packed("terrain", archive, sheetEntry) : SceneTilesheetSourceDefinition.Loose("terrain", gts)],
                    AnimationSources = [packed ? SceneAnimationSourceDefinition.Packed("swim", archive, cycleEntry) : SceneAnimationSourceDefinition.Loose("swim", gani)]
                });
                break;
            case "gspr":
                SpriteDefinitionSerializer.Instance.Save(owner, new SpriteDefinition
                {
                    Key = "owner",
                    TilesheetSources = [packed ? SpriteTilesheetSourceDefinition.Packed("terrain", archive, sheetEntry) : SpriteTilesheetSourceDefinition.Loose("terrain", gts)],
                    AnimationSources = [packed ? SpriteAnimationSourceDefinition.Packed("swim", archive, cycleEntry) : SpriteAnimationSourceDefinition.Loose("swim", gani)]
                });
                break;
        }

        using var studio = Host(root);
        var location = new AssetLocation(AssetTypes.TilesheetDefinition, packed ? gaf : gts, packed ? sheetEntry : null);
        var sheetTab = studio.OpenDocument(location);
        var sheets = Assert.IsType<TilesheetEditorControl>(sheetTab.Document.Editor);
        var first = sheets.Document.Definition;
        bool oldAlpha = first.PremultiplyAlpha;
        sheets.Document.Edit(first, "Preserve this edit", () => first.PremultiplyAlpha = !oldAlpha);
        var ownerTab = studio.OpenDocument(owner);
        var trees = Descendants(ownerTab.Document.Editor).OfType<TreeView>().ToArray();
        var sheetTree = trees.Single(tree => tree.AccessibleName == "Tilesheets and regions");
        TreeNode Terrain() => sheetTree.Nodes.Cast<TreeNode>().Single(node => node.Text.StartsWith("terrain ", StringComparison.Ordinal));
        DoubleClickSource(Terrain().Nodes.Cast<TreeNode>().Single(node => node.Text.StartsWith("water.edge", StringComparison.Ordinal)));
        Assert.Same(sheetTab, studio.ActiveDocument);
        Assert.Equal("terrain", sheets.Document.Definition.Name);
        Assert.Equal("water.edge", Assert.IsType<TilesheetRegionDefinition>(Assert.IsType<ComboBox>(Private(sheets, "_regions")).SelectedItem).Name);
        Assert.NotEqual(oldAlpha, first.PremultiplyAlpha);
        Assert.True(sheetTab.Document.Dirty());

        ownerTab.Activate();
        DoubleClickSource(Terrain());
        Assert.Same(sheetTab, studio.ActiveDocument);
        Assert.False(studio.Navigate(new ResourceAddress(location, "terrain") { Region = "missing" }).Exact);

        ownerTab.Activate();
        var cycleTree = trees.Single(tree => tree.AccessibleName == "Animation sources and keys");
        var file = Assert.Single(cycleTree.Nodes.Cast<TreeNode>(), node =>
            !node.Text.EndsWith(" (self)", StringComparison.Ordinal));
        DoubleClickSource(file);
        var cycles = Assert.IsType<AnimationEditorControl>(studio.ActiveDocument!.Document.Editor);
        Assert.Equal("idle", cycles.Document.Definition.Key);
        ownerTab.Activate();
        var cycleFile = Assert.Single(cycleTree.Nodes.Cast<TreeNode>(), node =>
            !node.Text.EndsWith(" (self)", StringComparison.Ordinal));
        DoubleClickSource(cycleFile.Nodes.Cast<TreeNode>().Single(node => node.Text == "swim"));
        Assert.Same(cycles, studio.ActiveDocument.Document.Editor);
        Assert.Equal("swim", cycles.Document.Definition.Key);
        Assert.False(ownerTab.Document.Dirty());
        Assert.Equal(3, studio.Documents.Count);
    });

    private static void DoubleClickSource(TreeNode node)
    {
        var tree = node.TreeView!;
        tree.SelectedNode = node;
        typeof(TreeView).GetMethod("OnNodeMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(tree, [new TreeNodeMouseClickEventArgs(node, MouseButtons.Left, 2, 12, 12)]);
        Application.DoEvents();
    }
}
