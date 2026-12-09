using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

public sealed partial class EditorInteractionTests
{
    /// <summary>Whole-tilesheet drags retain the selected logical member and frame with exact loose or packed provenance.</summary>
    /// <param name="packed">Whether the definitions and image are stored in a GAF.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilesheetDragRetainsSelectedDefinitionRegionAndFrame(bool packed) => RunSta(() =>
        WithTilesheetDragEditor(packed, host =>
        {
            host.Editor.SelectDefinition(host.Document.Definitions[1]);
            Field<ComboBox>(host.Editor, "_regions").SelectedIndex = 1;
            Field<NumericUpDown>(host.Editor, "_column").Value = 2;
            Field<NumericUpDown>(host.Editor, "_row").Value = 1;
            Application.DoEvents();
            var before = host.Document.SerializePacked();
            var drag = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(host.Editor.CreateTilesheetDrag());
            var frame = Assert.IsType<TilesheetFrameDrag>(drag.Payload);

            Assert.Equal(AssetTypes.TilesheetDefinition, drag.Address.Location.AssetType);
            Assert.Equal(
                packed ? host.Document.PackedLocation!.Path : host.Document.FilePath,
                drag.Address.Location.Path);

            Assert.Equal(packed ? "definitions/terrain.gts" : null, drag.Address.Location.AssetEntryName);
            Assert.Equal("ChosenTerrain", drag.Address.Member);
            Assert.Equal(drag.Address, frame.Address);
            Assert.Equal(("Details", 2, 1), (frame.RegionName, frame.X, frame.Y));
            using var packages = new AssetPackageCatalog();
            var resolver = new AuthoringResourceResolver(packages);
            drag.BeginRead();
            Assert.Equal(drag.Address, drag.ResolveMember(host.Editor, resolver));
            Assert.Same(frame, drag.Resolve(host.Editor, resolver));
            var region = resolver.ResolveTilesheetFrame(frame, out var definition);
            Assert.Equal("ChosenTerrain", definition.Name);
            Assert.Equal("Details", region.Name);
            Assert.Equal(before, host.Document.SerializePacked());
            Assert.False(host.Document.IsDirty);
        }));

    /// <summary>A saved tilesheet without a frame remains importable as a source and cannot invent an assignment.</summary>
    /// <param name="packed">Whether the definitions and image are stored in a GAF.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilesheetDragWithoutFrameRemainsSourceOnly(bool packed) => RunSta(() =>
        WithTilesheetDragEditor(packed, host =>
        {
            host.Editor.SelectDefinition(host.Document.Definitions[2]);
            Application.DoEvents();
            var drag = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(host.Editor.CreateTilesheetDrag());
            Assert.Equal("EmptyTerrain", drag.Address.Member);
            Assert.Null(drag.Payload);
            using var packages = new AssetPackageCatalog();
            var resolver = new AuthoringResourceResolver(packages);
            Assert.Equal(drag.Address, drag.ResolveMember(host.Editor, resolver));
            Assert.Null(drag.Resolve(host.Editor, resolver));
            Assert.Empty(resolver.LoadValidatedTilesheet(drag.Address).Regions);
            Assert.False(host.Document.IsDirty);
            Assert.False(host.Document.History.CanUndo);
        }));

    /// <summary>Unsaved edits cannot send a payload that describes different on-disk content.</summary>
    [Fact]
    public void TilesheetDragRequiresSavedCleanDefinition() => RunSta(() =>
    {
        using var unsaved = Show(TilesheetDocument.Create(Path.GetTempPath()));
        Assert.Null(unsaved.Editor.CreateTilesheetDrag());

        WithTilesheetDragEditor(false, host =>
        {
            Assert.NotNull(host.Editor.CreateTilesheetDrag());
            var definition = host.Document.Definition;
            host.Document.Edit(definition, "Rename definition", () => definition.Name = "UnsavedName");
            Assert.Null(host.Editor.CreateTilesheetDrag());
            host.Document.History.Undo();
            Application.DoEvents();
            Assert.NotNull(host.Editor.CreateTilesheetDrag());
            Assert.False(host.Document.IsDirty);
        });
    });

    private static void WithTilesheetDragEditor(bool packed, Action<EditorDocument> action)
    {
        string root = Path.Combine(Path.GetTempPath(), "gts-definition-drag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            string imagePath = Path.Combine(root, "terrain.png");

            using (var image = new Bitmap(64, 32))
            {
                using var graphics = Graphics.FromImage(image);
                graphics.Clear(Color.ForestGreen);
                image.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);
            }

            TilesheetDefinition Definition(string name, bool empty = false) => new()
            {
                Name = name,
                Image = packed
                    ? new() { AssetEntryName = "images/terrain.png" }
                    : new() { FilePath = "terrain.png" },
                Regions = empty
                    ? []
                    :
                    [
                        new() { Name = "Ground", Area = new Rectangle(0, 0, 32, 16), TileSize = new Size(8, 8) },
                        new() { Name = "Details", Area = new Rectangle(32, 16, 24, 16), TileSize = new Size(8, 8) }
                    ]
            };

            string path = Path.Combine(root, "terrain.gts");

            TilesheetDefinitionSerializer.Instance.SaveAll(
                path,
                [Definition("FirstTerrain"), Definition("ChosenTerrain"), Definition("EmptyTerrain", empty: true)]);

            TilesheetDocument document;

            if (packed)
            {
                using var archive = AssetsFile.LoadOrCreate(
                    Path.Combine(root, "terrain.gaf"),
                    null,
                    false,
                    register: false);

                archive.Add(AssetTypes.Image, imagePath, "images/terrain.png");
                archive.Add(AssetTypes.TilesheetDefinition, path, "definitions/terrain.gts");
                archive.Save();
                document = TilesheetDocument.Open(archive, "definitions/terrain.gts");
                File.Delete(imagePath);
                File.Delete(path);
            }
            else
                document = TilesheetDocument.Open(path);

            using var host = Show(document);
            action(host);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
