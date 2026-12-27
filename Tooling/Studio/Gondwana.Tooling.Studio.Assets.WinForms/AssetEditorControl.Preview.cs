using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private readonly AssetPreviewControl _assetPreview = new();
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 150 };
    private bool _previewActive = true;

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
            string details = record.Parent is null
                ? $"{record.DisplayType} · {record.DisplaySize}"
                : $"{record.DisplayType} · {record.DisplayName}";
            await _assetPreview.ShowAssetAsync(
                _assetsFile,
                record.AssetType,
                record.AssetName,
                $"{record.AssetName}\r\n{details}",
                definitionIndex: record.DefinitionIndex,
                resourceIndex: record.ResourceIndex);
        }
    }
}
