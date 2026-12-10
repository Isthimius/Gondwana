using System.ComponentModel;
using System.Reflection;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    /// <summary>Both property pickers must retain their row-height image until native handle creation and disposal.</summary>
    [Theory]
    [InlineData(nameof(TilePropertyAdapter.Frame))]
    [InlineData(nameof(TilePropertyAdapter.AnimationKey))]
    public void TileThumbnailDropdownsCreateRecreateAndReopenNativeHandles(string propertyName) =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var (frame, cycle) = CreateDropResources(root, packed: false);
            editor.AddTilesheetSources([frame.Address.Location.Path]);
            editor.AddAnimationSources([cycle.Address.Location.Path]);
            var layer = editor.Definition.Layers[0];
            editor.Document.EditTile(layer, 1, 1, "Seed frame", tile =>
            {
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail" };
            });
            Application.DoEvents();
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, preview, layer, new(1, 1, 1, 1));
            editor.Document.History.ResetSaved();
            Application.DoEvents();
            var adapter = CurrentVisualTile(editor);
            var property = TypeDescriptor.GetProperties(adapter)[propertyName]!;
            var source = (IThumbnailPropertySource)adapter;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                var choices = source.GetThumbnailChoices(propertyName, property.GetValue(adapter));
                int index = propertyName == nameof(TilePropertyAdapter.Frame) ? 2 : 1;
                var borrowedImage = choices[index].Preview!.Value.Image;
                bool closed = false;
                using var list = new ThumbnailChoiceList(choices, index, () => closed = true);
                var rowHeight = Assert.IsType<ImageList>(list.SmallImageList);
                Assert.False(list.IsHandleCreated);
                Assert.False(rowHeight.HandleCreated);
                using var host = new Form { ClientSize = list.Size, Opacity = 0, ShowInTaskbar = false };
                host.Controls.Add(list);
                host.Show();
                Application.DoEvents();
                Assert.True(list.IsHandleCreated);
                Assert.True(rowHeight.HandleCreated);
                Assert.Equal(index, Assert.Single(list.SelectedIndices.Cast<int>()));
                Assert.True(list.GetItemRect(index).Height >= rowHeight.ImageSize.Height);
                int recreated = 0;
                list.HandleCreated += (_, _) => recreated++;
                typeof(Control).GetMethod("RecreateHandle", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(list, null);
                Application.DoEvents();
                Assert.Equal(1, recreated);
                Assert.Equal(index, Assert.Single(list.SelectedIndices.Cast<int>()));

                using (var painted = new Bitmap(list.Width, list.Height))
                    list.DrawToBitmap(painted, list.ClientRectangle);

                RaiseThumbnailKey(list, Keys.Enter);
                Assert.True(closed);
                Assert.Equal(index, list.AcceptedIndex);
                host.Controls.Remove(list);
                list.Dispose();
                Assert.False(rowHeight.HandleCreated);
                Assert.True(borrowedImage.Width > 0);
                Assert.False(editor.Document.IsDirty);
                Assert.False(editor.Document.History.CanUndo);
            }
        });
}
