using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

public sealed partial class TilesheetEditorControl
{
    private SKBitmap? _maskPickImage;
    private Bitmap? _maskPickPreviewImage;
    private TilesheetDefinition? _maskPickDefinition;
    private TilesheetMaskDefinition? _maskPickMask;

    private void InitializeMaskColorPicking()
    {
        _definitionProperties.PickMaskColorRequested += (_, _) =>
        {
            if (_maskPickImage is not null)
                CancelMaskColorPicking();
            else
                BeginMaskColorPicking();
        };

        _viewport.SourcePixelPicked += PickMaskColor;
        _framePreview.SourcePixelPicked += PickMaskColor;
        _viewport.ColorPickingCancelled += CancelMaskColorPicking;
        _framePreview.ColorPickingCancelled += CancelMaskColorPicking;
    }

    internal bool BeginMaskColorPicking()
    {
        if (Document.Definition.Mask is null || _viewport.Image is null)
            return false;

        var target = GetMaskColorPickingTarget();
        target.Focus();

        if (!CommitEdits())
            return false;

        // Committing a pending property edit can replace the mask or image source.
        // Bring the displayed image up to date before decoding its original pixels.
        RefreshView();

        if (Document.Definition.Mask is not { } mask || _viewport.Image is null)
            return false;

        target = GetMaskColorPickingTarget();

        if (!target.Visible)
            return false;

        CancelMaskColorPicking();

        try
        {
            _maskPickImage = new AuthoringResourceResolver(_assetPackages).DecodeImage(
                Document.Definition,
                Document.BaseDirectory,
                Document.PackedLocation?.Path,
                alphaType: SKAlphaType.Unpremul);

            if (_maskPickImage.Width != _viewport.Image.Width ||
                _maskPickImage.Height != _viewport.Image.Height)
            {
                throw new InvalidDataException("The image has changed. Reload it before picking a mask color.");
            }

            // Preview temporarily shows the original artwork so the existing mask
            // cannot hide a pixel the user wants to sample. Source alpha is retained.
            _maskPickPreviewImage = AuthoringPreviewImage.FromDecoded(_maskPickImage);
            _framePreview.Image = _maskPickPreviewImage;
            _framePreview.Invalidate();
            _maskPickDefinition = Document.Definition;
            _maskPickMask = mask;
            _viewport.IsPickingColor = true;
            _framePreview.IsPickingColor = true;
            _definitionProperties.IsPickingMaskColor = true;
            target.Focus();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                                       or InvalidOperationException or NotSupportedException
                                       or UnauthorizedAccessException
                                       or System.Runtime.InteropServices.ExternalException)
        {
            CancelMaskColorPicking();

            ThemedMessageBox.Show(
                this,
                "The image cannot be sampled: " + ex.Message,
                "Pick mask color",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return false;
        }
    }

    private ImageViewport GetMaskColorPickingTarget()
    {
        if (_framePreview.SelectedFrameBounds is not null)
        {
            if (!_framePreview.Visible && !_viewport.Visible)
                ShowPane("Preview");

            return _framePreview.Visible ? _framePreview : _viewport;
        }

        // A new or incomplete definition may have an image but no valid frame.
        // Make the whole-image canvas available instead of arming a hidden one.
        if (!_viewport.Visible)
            ShowPane("Image");

        return _viewport;
    }

    private void PickMaskColor(Point pixel)
    {
        if (_maskPickImage is not { } source ||
            !ReferenceEquals(Document.Definition, _maskPickDefinition) ||
            !ReferenceEquals(Document.Definition.Mask, _maskPickMask))
        {
            CancelMaskColorPicking();
            return;
        }

        if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= source.Width || pixel.Y >= source.Height)
            return;

        var sampled = source.GetPixel(pixel.X, pixel.Y);
        CancelMaskColorPicking();

        var fields = PropertyFields.Definition(Document, Document.MarkChanged, ImageSize);

        fields.GetProperties()["Color"]!.SetValue(
            fields,
            new PropertyFields.MaskRgba(sampled.Red, sampled.Green, sampled.Blue, sampled.Alpha));
    }

    private void CancelMaskColorPicking()
    {
        // Detach the borrowed preview reference before releasing its temporary bitmap.
        _framePreview.Image = _viewport.Image;
        _framePreview.Invalidate();
        _maskPickPreviewImage?.Dispose();
        _maskPickPreviewImage = null;
        _maskPickImage?.Dispose();
        _maskPickImage = null;
        _maskPickDefinition = null;
        _maskPickMask = null;
        _viewport.IsPickingColor = false;
        _framePreview.IsPickingColor = false;
        _definitionProperties.IsPickingMaskColor = false;
    }

    /// <inheritdoc/>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (!Visible && _maskPickImage is not null)
            CancelMaskColorPicking();
    }
}
