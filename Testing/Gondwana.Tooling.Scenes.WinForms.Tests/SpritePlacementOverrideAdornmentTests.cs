using System.Reflection;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(22)]
    [InlineData(32)]
    [InlineData(48)]
    public void SpriteOverrideResetArtworkIsAvailableAtSupportedSizes(int pixels)
    {
        using var image = ToolingIconResources.TryCreateBitmap(IconProvider.Oxygen, "edit-undo.png", pixels);

        Assert.NotNull(image);
        Assert.Equal(pixels, image.Width);
        Assert.Equal(pixels, image.Height);
    }

    [Fact]
    public void SpriteOverrideAdornmentMarksEditedRowsAndInlineResetUsesSceneUndo() =>
        WithResourceDropEditor((editor, unusedPreview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            var address = PreparePlacementSource(editor, root);
            var placement = document.PlaceTemplate(layer, address, new PointF(2, 2));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var structure = SpriteStructureTree(editor);
            structure.SelectedNode = SpriteStructureNode(editor, placement);
            Application.DoEvents();

            var grid = Descendants(editor).OfType<PropertyGrid>()
                .Single(candidate => candidate.SelectedObject is SpritePlacementProperties);
            var adorner = Assert.IsType<SpritePlacementOverrideAdornment>(SpritePlacementOverrideAdornment.For(grid));
            var model = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.False(model.CanInherit(nameof(model.Rotation)));
            Assert.False(adorner.TryGetResetButton(nameof(model.Rotation), out _));

            model.Rotation = 19f;
            Application.DoEvents();
            grid.Refresh();
            SelectPlacementProperty(grid, nameof(model.Rotation));
            Application.DoEvents();

            model = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            Assert.True(model.CanInherit(nameof(model.Rotation)));
            Assert.True(adorner.TryGetResetButton(nameof(model.Rotation), out var button));
            var view = Descendants(grid)
                .Single(control => control.GetType().Name == "PropertyGridView");
            var center = new Point(button.Left + button.Width / 2, button.Top + button.Height / 2);
            Assert.True(view.ClientRectangle.Contains(center));

            // Exercise the same native mouse messages as the visible inline arrow.
            nint position = (nint)((center.Y << 16) | (center.X & 0xffff));
            var hoverDelay = Assert.IsType<System.Windows.Forms.Timer>(
                typeof(SpritePlacementOverrideAdornment).GetField("_hoverDelay", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(adorner));
            SendResetGlyphMouseMessage(view.Handle, 0x0200, 0, position);
            Assert.True(hoverDelay.Enabled);
            nint besideArrow = (nint)((center.Y << 16) | ((button.Left - 1) & 0xffff));
            SendResetGlyphMouseMessage(view.Handle, 0x0200, 0, besideArrow);
            Assert.False(hoverDelay.Enabled);
            SendResetGlyphMouseMessage(view.Handle, 0x0200, 0, position);
            Assert.True(hoverDelay.Enabled);
            SendResetGlyphMouseMessage(view.Handle, 0x02A3, 0, 0);
            Assert.False(hoverDelay.Enabled);
            SendResetGlyphMouseMessage(view.Handle, 0x0200, 0, position);
            SendResetGlyphMouseMessage(view.Handle, 0x0201, 0, position);
            SendResetGlyphMouseMessage(view.Handle, 0x0202, 0, position);
            Application.DoEvents();

            Assert.False(hoverDelay.Enabled);
            Assert.Null(placement.Overrides);
            Assert.False(adorner.TryGetResetButton(nameof(model.Rotation), out _));
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(19f, placement.Overrides!.Rotation);
            grid.Refresh();
            SelectPlacementProperty(grid, nameof(model.Rotation));
            Application.DoEvents();
            Assert.True(adorner.TryGetResetButton(nameof(model.Rotation), out _));

            // Reset indicators disappear completely when the scene selection is not a sprite.
            structure.SelectedNode = structure.Nodes[0];
            Application.DoEvents();
            Assert.Null(grid.SelectedObject as SpritePlacementProperties);
            Assert.False(adorner.TryGetResetButton(nameof(model.Rotation), out _));
        });

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendResetGlyphMouseMessage(nint handle, int message, nint wParam, nint lParam);
}
