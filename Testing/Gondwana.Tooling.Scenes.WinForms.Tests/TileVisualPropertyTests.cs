using System.ComponentModel;
using System.Drawing.Design;
using System.Reflection;
using System.Windows.Forms.Design;
using Gondwana.Assets;
using Gondwana.Drawing;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TileVisualPropertiesChooseExactAssociatedSourcesAndUndoOnlyTheActiveCell(bool packed) =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (frame, cycle) = CreateDropResources(root, packed);

            if (packed)
            {
                editor.AddPackedTilesheetSource(new(
                    new(frame.Address.Location.Path, AssetTypes.TilesheetDefinition, frame.Address.Location.AssetEntryName),
                    frame.Address.Member));
                editor.AddPackedAnimationSource(new(
                    new(cycle.Address.Location.Path, AssetTypes.AnimationDefinition, cycle.Address.Location.AssetEntryName),
                    cycle.Address.Member));
            }
            else
            {
                editor.AddTilesheetSources([frame.Address.Location.Path]);
                editor.AddAnimationSources([cycle.Address.Location.Path]);
            }

            Application.DoEvents();
            var sheet = Descendants(editor).OfType<TreeView>().SelectMany(tree => tree.Nodes.Cast<TreeNode>())
                .Select(node => node.Tag).OfType<SceneTilesheetSource>().Single(source => source.Definition.Name == "terrain");
            var animation = AnimationSourceTree(editor).Nodes.Cast<TreeNode>()
                .SelectMany(node => node.Nodes.Cast<TreeNode>()).Select(node => node.Tag)
                .OfType<SceneAnimationSource>().Single(source => source.Definition.Key == "water.flow");

            using (var graphics = Graphics.FromImage(sheet.Image!))
                graphics.Clear(Color.Red);

            using (var graphics = Graphics.FromImage(Assert.Single(animation.Tilesheets).Image!))
                graphics.Clear(Color.Blue);

            var layer = editor.Definition.Layers[0];

            for (int x = 1; x <= 2; x++)
            {
                editor.Document.EditTile(layer, x, 1, "Seed animated tile", tile =>
                {
                    tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail" };
                    tile.AnimationKey = "water.flow";
                    tile.EnableAnimator = true;
                    tile.StartAnimation = true;
                    tile.Transform = TileTransform.Rotate90;
                    tile.Nickname = "keep me";
                });
            }

            Application.DoEvents();
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, preview, layer, new(1, 1, 2, 1));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            string original = JsonConvert.SerializeObject(editor.Definition);
            var adapter = CurrentVisualTile(editor);
            var property = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.Frame)]!;
            var context = new TilePropertyContext(adapter, property);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            Assert.False(property.IsReadOnly);
            Assert.Equal(UITypeEditorEditStyle.DropDown, chooser.GetEditStyle(context));
            Assert.True(chooser.GetPaintValueSupported(context));

            var service = new ThumbnailEditorService(list =>
            {
                Assert.True(list.VirtualMode);
                Assert.Equal(5, list.VirtualListSize);
                Assert.Null(list.Choices[0].Value);
                var choice = list.Choices[2];
                Assert.Equal("terrain:detail (1,0)", TileVisualChoices.FrameText(Assert.IsType<SceneFrameDefinition>(choice.Value)));
                Assert.Same(sheet.Image, choice.Preview!.Value.Image);
                Assert.Equal(new Rectangle(16, 0, 16, 16), choice.Preview.Value.SourceBounds);
                Assert.Contains(packed ? "resources.gaf/tiles/nested/atlas.gts" : "atlas.gts", choice.Text);
                SelectThumbnailRow(list, 2);
                var bounds = list.GetItemRect(2);
                RaiseThumbnailMouse(list, new(bounds.X + 10, bounds.Y + bounds.Height / 2));
            });

            var selected = Assert.IsType<SceneFrameDefinition>(chooser.EditValue(context, service, adapter.Frame));
            Assert.True(service.Closed);
            Assert.False(editor.Document.IsDirty); // The UI editor only returns a detached choice.
            property.SetValue(adapter, selected);
            Application.DoEvents();
            var active = layer.Tiles.Single(tile => tile.X == 2);
            Assert.Equal(("terrain", "detail", 1, 0), FrameValues(active));
            Assert.NotSame(selected, active.Frame);
            Assert.Null(active.AnimationKey);
            Assert.False(active.StartAnimation);
            Assert.True(active.EnableAnimator);
            Assert.Equal(TileTransform.Rotate90, active.Transform);
            Assert.Equal("keep me", active.Nickname);
            Assert.Equal("water.flow", layer.Tiles.Single(tile => tile.X == 1).AnimationKey);
            Assert.Equal(new Rectangle(1, 1, 2, 1), editor.SelectedCells);
            AssertThumbnailColor(editor, nameof(TilePropertyAdapter.Frame), Color.Red);
            string staticState = JsonConvert.SerializeObject(editor.Definition);
            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(original, JsonConvert.SerializeObject(editor.Definition));
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
            editor.Document.History.Redo();
            Application.DoEvents();
            Assert.Equal(staticState, JsonConvert.SerializeObject(editor.Definition));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            adapter = CurrentVisualTile(editor);
            property = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.AnimationKey)]!;
            context = new TilePropertyContext(adapter, property);
            chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            service = new ThumbnailEditorService(list =>
            {
                int index = list.Choices.IndexOf("water.flow");
                Assert.True(index > 0);
                Assert.Same(Assert.Single(animation.Tilesheets).Image, list.Choices[index].Preview!.Value.Image);
                SelectThumbnailRow(list, index);
                RaiseThumbnailKey(list, Keys.Enter);
            });

            property.SetValue(adapter, chooser.EditValue(context, service, adapter.AnimationKey));
            Application.DoEvents();
            active = layer.Tiles.Single(tile => tile.X == 2);
            Assert.Equal("water.flow", active.AnimationKey);
            Assert.Equal(("terrain", "detail", 1, 1), FrameValues(active));
            Assert.True(active.EnableAnimator);
            Assert.False(active.StartAnimation);
            AssertThumbnailColor(editor, nameof(TilePropertyAdapter.AnimationKey), Color.Blue);
            AssertThumbnailColor(editor, nameof(TilePropertyAdapter.Frame), Color.Blue);
            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(staticState, JsonConvert.SerializeObject(editor.Definition));
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    [Theory]
    [InlineData("Escape")]
    [InlineData("Dismiss")]
    [InlineData("Reload")]
    [InlineData("Selection")]
    public void TileVisualDropdownCancellationAndStaleContextsLeaveSparseCellsUntouched(string action) =>
        WithPaintingEditor((editor, preview, _, _) =>
        {
            var layer = editor.Definition.Layers[0];
            SelectPreviewCells(editor, preview, layer, new(1, 1, 1, 1));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            var adapter = CurrentVisualTile(editor);
            var property = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.Frame)]!;
            var context = new TilePropertyContext(adapter, property);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var service = new ThumbnailEditorService(list =>
            {
                SelectThumbnailRow(list, 2);
                Assert.Empty(layer.Tiles);
                Assert.False(editor.Document.IsDirty);

                if (action == "Escape")
                    RaiseThumbnailKey(list, Keys.Escape);
                else if (action == "Reload")
                {
                    RaiseThumbnailKey(list, Keys.Enter);
                    editor.ReloadSources();
                    Application.DoEvents();
                    Assert.False(list.Choices[2].CanSelect);
                    Assert.Null(list.Choices[2].Preview);
                }
                else if (action == "Selection")
                {
                    RaiseThumbnailKey(list, Keys.Enter);
                    SelectPreviewCells(editor, preview, layer, new(2, 2, 1, 1));
                }
            });

            Assert.Null(chooser.EditValue(context, service, adapter.Frame));
            Assert.Empty(layer.Tiles);
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    [Fact]
    public void TileVisualChoicesRetainUnavailableAssignmentsAndKeepBulkFrameOutOfScope() =>
        WithPaintingEditor((editor, preview, _, _) =>
        {
            var layer = editor.Definition.Layers[0];
            editor.Document.EditTile(layer, 1, 1, "Unresolved assignment", tile =>
            {
                tile.Frame = new() { Tilesheet = "missing", RegionName = "unknown", XTile = 4, YTile = 2 };
                tile.AnimationKey = "missing.animation";
            });

            Application.DoEvents();
            SelectPreviewCells(editor, preview, layer, new(1, 1, 1, 1));
            var adapter = CurrentVisualTile(editor);
            var source = (IThumbnailPropertySource)adapter;
            var frames = source.GetThumbnailChoices(nameof(TilePropertyAdapter.Frame), adapter.Frame);
            int current = frames.IndexOf(adapter.Frame);
            Assert.Equal(6, frames.Count);
            Assert.Contains("missing:unknown (4,2)", frames[current].Text);
            Assert.False(frames[current].CanSelect);
            Assert.Null(frames[current].Preview);
            var animations = source.GetThumbnailChoices(nameof(TilePropertyAdapter.AnimationKey), adapter.AnimationKey);
            Assert.Equal(2, animations.Count);
            Assert.False(animations[animations.IndexOf(adapter.AnimationKey)].CanSelect);
            Assert.DoesNotContain(BulkTilePropertiesDialog.EditableProperties, property => property.Name == nameof(TilePropertyAdapter.Frame));
            var frameProperty = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.Frame)]!;
            Assert.Equal("missing:unknown (4,2)", frameProperty.Converter.ConvertToString(adapter.Frame));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            adapter = CurrentVisualTile(editor);
            frameProperty = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.Frame)]!;
            var context = new TilePropertyContext(adapter, frameProperty);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(frameProperty.GetEditor(typeof(UITypeEditor)));
            var service = new ThumbnailEditorService(list =>
            {
                SelectThumbnailRow(list, 0);
                RaiseThumbnailKey(list, Keys.Enter);
            });

            frameProperty.SetValue(adapter, chooser.EditValue(context, service, adapter.Frame));
            Assert.Null(Assert.Single(layer.Tiles).Frame);
            Assert.Null(Assert.Single(layer.Tiles).AnimationKey);
            editor.Document.History.Undo();
            Assert.Equal("missing", Assert.Single(layer.Tiles).Frame!.Tilesheet);
            Assert.Equal("missing.animation", Assert.Single(layer.Tiles).AnimationKey);
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TileVisualDropdownExplicitNoneCanClearAnimationWhenFrameIsAlreadyNull(bool accept) =>
        WithPaintingEditor((editor, preview, _, _) =>
        {
            var layer = editor.Definition.Layers[0];
            editor.Document.EditTile(layer, 1, 1, "Seed animation without a static frame", tile =>
            {
                tile.AnimationKey = "water.flow";
                tile.EnableAnimator = true;
                tile.StartAnimation = true;
                tile.Nickname = "keep me";
            });

            Application.DoEvents();
            SelectPreviewCells(editor, preview, layer, new(1, 1, 1, 1));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            string original = JsonConvert.SerializeObject(editor.Definition);
            var adapter = CurrentVisualTile(editor);
            var property = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.Frame)]!;
            var context = new TilePropertyContext(adapter, property);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var service = new ThumbnailEditorService(list =>
            {
                SelectThumbnailRow(list, 0);
                RaiseThumbnailKey(list, accept ? Keys.Enter : Keys.Escape);
            });

            Assert.Null(adapter.Frame);
            Assert.Null(chooser.EditValue(context, service, adapter.Frame));
            Application.DoEvents();

            // Native PropertyGrid does not invoke the setter when both values are null.
            // An explicit accepted choice must therefore apply within the editor once.
            if (accept)
            {
                var tile = Assert.Single(layer.Tiles);
                Assert.Null(tile.Frame);
                Assert.Null(tile.AnimationKey);
                Assert.False(tile.StartAnimation);
                Assert.True(tile.EnableAnimator);
                Assert.Equal("keep me", tile.Nickname);
                Assert.True(editor.Document.IsDirty);
                editor.Document.History.Undo();
                Application.DoEvents();
            }

            Assert.Equal(original, JsonConvert.SerializeObject(editor.Definition));
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    [Fact]
    public void ThumbnailGridIndexBoundsNativeCountsAndSaturatesInvalidGridArithmetic()
    {
        var index = new ThumbnailGridIndex<string>([("huge", long.MaxValue, long.MaxValue)]);
        Assert.Equal(ThumbnailChoices.MaximumCount - 3, index.Count);
        Assert.True(index.Truncated);
        Assert.Equal(("huge", index.Count - 1, 0), index[index.Count - 1]);
        Assert.Equal(-1, index.FindIndex(group => group == "huge", 0, 1));
        var small = new ThumbnailGridIndex<string>([("empty", 0, 5), ("first", 2, 3), ("second", 3, 1)]);
        Assert.Equal(9, small.Count);
        Assert.False(small.Truncated);
        Assert.Equal(("first", 1, 2), small[5]);
        Assert.Equal(("second", 0, 0), small[6]);
    }

    private static TilePropertyAdapter CurrentVisualTile(SceneEditorControl editor) => Descendants(editor)
        .OfType<PropertyGrid>().Select(grid => grid.SelectedObject).OfType<TilePropertyAdapter>().Single();

    private static void AssertThumbnailColor(SceneEditorControl editor, string name, Color expected)
    {
        var adapter = CurrentVisualTile(editor);
        var property = TypeDescriptor.GetProperties(adapter)[name]!;
        var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
        using var bitmap = new Bitmap(24, 24);

        using (var graphics = Graphics.FromImage(bitmap))
            chooser.PaintValue(new(new TilePropertyContext(adapter, property), property.GetValue(adapter), graphics,
                new Rectangle(Point.Empty, bitmap.Size)));

        Assert.Equal(expected.ToArgb(), bitmap.GetPixel(12, 12).ToArgb());
        Assert.False(string.IsNullOrWhiteSpace(property.Converter.ConvertToString(property.GetValue(adapter))));
    }

    private static void SelectThumbnailRow(ThumbnailChoiceList list, int index)
    {
        list.SelectedIndices.Clear();
        list.Items[index].Selected = true;
        list.Items[index].Focused = true;
        list.EnsureVisible(index);
        Application.DoEvents();
    }

    private static void RaiseThumbnailKey(ThumbnailChoiceList list, Keys key) =>
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(list, [new KeyEventArgs(key)]);

    private static void RaiseThumbnailMouse(ThumbnailChoiceList list, Point point) =>
        typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(list, [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);

    private sealed class ThumbnailEditorService(Action<ThumbnailChoiceList> action) : IServiceProvider, IWindowsFormsEditorService
    {
        internal bool Closed { get; private set; }
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() => Closed = true;
        public DialogResult ShowDialog(Form dialog) => throw new NotSupportedException();

        public void DropDownControl(Control? control)
        {
            var list = Assert.IsType<ThumbnailChoiceList>(control);
            using var host = new Form { ClientSize = list.Size, Opacity = 0, ShowInTaskbar = false };
            host.Controls.Add(list);
            host.Show();
            Application.DoEvents();

            try
            {
                action(list);
            }
            finally
            {
                host.Controls.Remove(list);
            }
        }
    }
}
