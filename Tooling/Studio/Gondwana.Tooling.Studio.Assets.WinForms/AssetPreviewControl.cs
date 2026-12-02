using System.Media;
using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Read-only preview of one selected, in-memory archive entry.</summary>
internal sealed class AssetPreviewControl : UserControl
{
    private const int PreviewByteLimit = 16 * 1024 * 1024;
    private const int TextByteLimit = 64 * 1024;
    private readonly TextBox _details = new() { Dock = DockStyle.Top, Multiline = true, ReadOnly = true, Height = 95, ScrollBars = ScrollBars.Vertical };
    private readonly PictureBox _image = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly TextBox _text = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
    private readonly Button _play = new() { Text = "Play WAV", AutoSize = true };
    private readonly Button _stop = new() { Text = "Stop", AutoSize = true };
    private readonly FlowLayoutPanel _audio = new() { Dock = DockStyle.Bottom, AutoSize = true };
    private MemoryStream? _audioStream;
    private SoundPlayer? _player;

    public AssetPreviewControl()
    {
        Dock = DockStyle.Fill;
        _audio.Controls.AddRange([_play, _stop]);
        Controls.AddRange([_image, _text, _details, _audio]);
        _play.Click += (_, _) =>
        {
            try
            {
                _player?.Play();
            }
            catch (Exception ex)
            {
                _text.Text = ex.Message;
            }
        };
        _stop.Click += (_, _) => _player?.Stop();
        Clear();
    }

    public void Clear()
    {
        _player?.Stop();
        _player?.Dispose();
        _player = null;
        _audioStream?.Dispose();
        _audioStream = null;
        var previous = _image.Image;
        _image.Image = null;
        previous?.Dispose();
        _image.Visible = false;
        _audio.Visible = false;
        _text.Visible = true;
        _details.Text = "No asset selected";
        _text.Clear();
    }

    public void ShowAsset(AssetsFile archive, AssetRecord record)
    {
        Clear();
        _details.Text = $"{record.AssetName}\r\nType: {record.DisplayType}\r\nSize: {record.DisplaySize}";

        if (record.SizeBytes > PreviewByteLimit)
        {
            _text.Text = "Preview unavailable: entry exceeds 16 MiB.";
            return;
        }

        try
        {
            using var stream = archive[record.AssetType, record.AssetName];

            if (stream is null)
            {
                _text.Text = "Entry unavailable.";
                return;
            }

            string extension = Path.GetExtension(record.AssetName).ToLowerInvariant();

            if (extension is ".ico" or ".cur" && record.AssetType is AssetTypes.Image or AssetTypes.Cursor)
            {
                using var icon = new Icon(stream);
                _image.Image = icon.ToBitmap();
                _details.AppendText($"\r\nDimensions: {icon.Width} × {icon.Height}");
                _text.Visible = false;
                _image.Visible = true;
            }
            else if (record.AssetType == AssetTypes.Image || record.AssetType == AssetTypes.Cursor)
            {
                // Inspect the encoded dimensions before allocating any decoded pixels.
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                using var encoded = SKData.CreateCopy(buffer.ToArray());
                using var codec = SKCodec.Create(encoded);

                if (codec is null)
                {
                    _text.Text = "Preview unavailable: unsupported or invalid image.";
                    return;
                }

                if ((long)codec.Info.Width * codec.Info.Height > 16_000_000)
                {
                    _text.Text = "Preview unavailable: image exceeds 16 million pixels.";
                    return;
                }

                buffer.Position = 0;
                using var image = Image.FromStream(buffer, useEmbeddedColorManagement: false, validateImageData: true);
                _image.Image = new Bitmap(image);
                _details.AppendText($"\r\nDimensions: {image.Width} × {image.Height}");
                _text.Visible = false;
                _image.Visible = true;
            }
            else if (PackDefinitionDocument.IsNative(record.AssetType))
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var members = PackDefinitionDocument.Read(record.AssetType, buffer.ToArray(), record.AssetName)!.Members().ToArray();
                _text.Text = $"{members.Length} definition(s)\r\n\r\n" +
                    string.Join("\r\n", members.Select(member => member.Identity));
            }
            else if (record.AssetType == AssetTypes.Audio && extension == ".wav")
            {
                _audioStream = new MemoryStream();
                stream.CopyTo(_audioStream);
                _audioStream.Position = 0;
                _player = new SoundPlayer(_audioStream);
                _player.Load();
                _audio.Visible = true;
                _text.Text = "WAV audio preview";
            }
            else if (extension is ".txt" or ".json" or ".xml" or ".svg" or ".csv" or ".md" or ".ini" or ".yaml" or ".yml" or ".log" or ".cs")
            {
                var bytes = new byte[TextByteLimit];
                int count = stream.ReadAtLeast(bytes, bytes.Length, false);
                _text.Text = Encoding.UTF8.GetString(bytes, 0, count).TrimStart('\uFEFF');

                if (record.SizeBytes > count)
                    _text.AppendText("\r\n[Preview truncated]");
            }
            else
                _text.Text = "No inline preview for this format.";
        }
        catch (Exception ex)
        {
            _text.Text = $"Preview unavailable: {ex.Message}";
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Clear();

        base.Dispose(disposing);
    }
}
