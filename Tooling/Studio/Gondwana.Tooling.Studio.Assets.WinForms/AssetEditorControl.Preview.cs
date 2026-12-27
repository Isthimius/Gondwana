using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private readonly AssetPreviewControl _assetPreview = new();
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 150 };
    private bool _previewActive = true;
    private AssetRecord? _previewRow;

    private void TrackPreviewActivity()
    {
        _ = new PreviewDocumentActivity(this, active =>
        {
            _previewActive = active;
            QueuePreview();
        });
    }

    private void QueuePreview()
    {
        if (_bindingAssets || IsDisposed || Disposing)
            return;

        _previewRow = SelectedRow;
        _assetPreview.Clear();
        _previewTimer.Stop();
        _previewTimer.Tick -= PreviewTimerTick;
        _previewTimer.Tick += PreviewTimerTick;

        if (_previewActive && _assetPreview.Visible)
            _previewTimer.Start();
    }

    private async void PreviewTimerTick(object? sender, EventArgs e)
    {
        _previewTimer.Stop();

        if (_previewActive && SelectedRow is { } record && _assetPreview.Visible)
        {
            // The preview selectors can move independently of the grid. Keep the header file-specific.
            var file = record;

            while (file.Parent is { } parent)
                file = parent;

            await _assetPreview.ShowAssetAsync(
                _assetsFile,
                record.AssetType,
                record.AssetName,
                $"{file.AssetName}\r\n{file.DisplayType} · {file.DisplaySize}",
                definitionIndex: record.DefinitionIndex,
                resourceIndex: record.ResourceIndex);
        }
    }
}
