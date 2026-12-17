using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Audio.WinForms;

public sealed partial class AudioEditorControl
{
    private readonly AudioPreviewControl _audioPreview = new();
    private AssetPreviewSession? _audioSession;
    private CancellationTokenSource? _audioCancellation;

    private void ClearAudioPreview()
    {
        if (!_audioPreview.IsDisposed)
            _audioPreview.Configure(null);

        _audioCancellation?.Cancel();
        _audioCancellation?.Dispose();
        _audioCancellation = null;
        var previous = _audioSession;
        _audioSession = null;

        if (previous is not null)
            _ = Task.Run(previous.Dispose);
    }

    private bool PreviewSelectedResource(AudioResourceDefinition? resource)
    {
        ClearAudioPreview();

        if (resource is null)
            return true;

        _audioCancellation = new();
        var cancellation = _audioCancellation.Token;
        var packages = PackedResourcePicker.CreateCatalog(this);
        var prompt = packages.PasswordProvider;
        packages.PasswordProvider = path => InvokeAsync(() =>
            _packages.CachedPassword(path) ?? prompt?.Invoke(path), cancellation).GetAwaiter().GetResult();
        var source = Document.PackedLocation is { } packed
            ? new AuthoringResource(packed.Path, AssetTypes.AudioDefinition, packed.AssetEntryName)
            : new AuthoringResource(Document.FilePath ?? Path.Combine(Document.BaseDirectory, "untitled.gsnd"), AssetTypes.AudioDefinition);
        _audioSession = new(source, packages, cancellation);

        try
        {
            // Only source identities/settings are prepared here. Bytes and devices are deferred until Play.
            _audioPreview.Configure(_audioSession.Load(Document.Definition, resource).Audio);
            return true;
        }
        catch (Exception ex)
        {
            ClearAudioPreview();
            _audioPreview.ShowError(ex.Message);
            return false;
        }
    }
}
