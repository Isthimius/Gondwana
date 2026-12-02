using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private readonly AssetPreviewControl _assetPreview = new();
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 150 };

    private void QueuePreview()
    {
        if (_bindingAssets || IsDisposed || Disposing)
            return;

        _assetPreview.Clear();
        _previewTimer.Stop();
        _previewTimer.Tick -= PreviewTimerTick;
        _previewTimer.Tick += PreviewTimerTick;

        if (_assetPreview.Visible)
            _previewTimer.Start();
    }

    private void PreviewTimerTick(object? sender, EventArgs e)
    {
        _previewTimer.Stop();

        if (GetSelectedRecord() is { } record && _assetPreview.Visible)
            _assetPreview.ShowAsset(_assetsFile, record);
    }
}
