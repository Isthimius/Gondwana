using System.Collections.Concurrent;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Read-only native and raw asset browser shared by GAF hosts.</summary>
internal sealed class AssetPreviewControl : UserControl
{
    private readonly ValidationTextBox _details = new() { Dock = DockStyle.Top, Height = 88, AccessibleName = "Asset details" };
    private readonly Panel _surface = new() { Dock = DockStyle.Fill };
    private readonly PaneToolStrip _selectors = new("AssetPreviewSelectors") { ShowItemToolTips = true };
    private readonly ToolStripComboBox _definitions = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Definition" };
    private readonly ToolStripComboBox _resources = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Resource" };
    private readonly ToolStripButton _retry;
    private readonly ConcurrentDictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cancellation;
    private AssetPreviewSession? _session;
    private bool _binding;
    private int _generation;
    private Func<Task>? _reload;
    private string _header = "";

    internal AssetPreviewControl()
    {
        Dock = DockStyle.Fill;
        _selectors.Items.AddRange([_definitions, _resources]);
        _selectors.SetLogicalWidth(_definitions, 160);
        _selectors.SetLogicalWidth(_resources, 160);
        _retry = _selectors.AddCommand("Retry / unlock dependencies", ToolbarGlyphs.EditingCommand.Reload, async (_, _) =>
        {
            if (_reload is { } reload)
                await reload();
        });
        _definitions.SelectedIndexChanged += async (_, _) =>
        {
            if (!_binding)
                await SelectDefinitionAsync();
        };
        _resources.SelectedIndexChanged += async (_, _) =>
        {
            if (!_binding)
                await LoadContentAsync();
        };
        Controls.AddRange([_surface, _details, _selectors]);
        _details.TextChanged += (_, _) => ResizeDetails();
        _details.FontChanged += (_, _) => ResizeDetails();
        Resize += (_, _) => ResizeDetails();
        ToolingAppearance.Apply(this);
        _selectors.ShowItemToolTips = true;
        Clear();
    }

    private void ResizeDetails()
    {
        int lineHeight = _details.Font.Height;
        int width = Math.Max(1, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        int textHeight = TextRenderer.MeasureText(
            _details.Text,
            _details.Font,
            new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
        _details.Height = Math.Min(Math.Max(lineHeight + 8, ClientSize.Height * 2 / 5),
            Math.Min(lineHeight * 6 + 8, textHeight + 8));
    }

    internal void Clear()
    {
        if (IsDisposed)
            return;

        _generation++;
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        ClearSurface();
        var previous = _session;
        _session = null;

        if (previous is not null)
            _ = Task.Run(previous.Dispose);

        _binding = true;
        _definitions.Items.Clear();
        _resources.Items.Clear();
        _definitions.Available = false;
        _resources.Available = false;
        _binding = false;
        _retry.Enabled = false;
        _reload = null;
        _details.SetDiagnostics([("No asset selected", MessageSeverity.Normal)]);
    }

    internal async Task ShowAssetAsync(
        AssetsFile archive,
        AssetTypes type,
        string name,
        string metadata,
        bool requestCredentials = false,
        int definitionIndex = 0,
        int resourceIndex = 0)
    {
        Clear();
        _header = metadata;
        ShowStatus("Loading preview…", MessageSeverity.Info);
        _reload = () => ShowAssetAsync(
            archive,
            type,
            name,
            metadata,
            requestCredentials: true,
            definitionIndex: definitionIndex,
            resourceIndex: resourceIndex);
        _retry.Enabled = true;
        _cancellation = new();
        var cancellation = _cancellation.Token;
        int generation = _generation;
        var path = Path.GetFullPath(archive.SourcePath!);
        var packages = PackedResourcePicker.CreateCatalog(this);
        var prompt = packages.PasswordProvider;
        packages.PasswordProvider = dependency => !requestCredentials && _passwords.TryGetValue(dependency, out var password)
            ? password
            : requestCredentials
                ? InvokeAsync(() => prompt?.Invoke(dependency), cancellation).GetAwaiter().GetResult()
                : null;
        packages.PasswordAccepted += (dependency, password) => _passwords[dependency] = password;
        packages.OpenAssetOverride = (dependency, expected, entry) =>
        {
            cancellation.ThrowIfCancellationRequested();

            if (!string.Equals(dependency, path, StringComparison.OrdinalIgnoreCase))
                return null;

            return InvokeAsync(() => AssetPackageCatalog.OpenExactAsset(archive, expected, entry), cancellation)
                .GetAwaiter().GetResult();
        };
        var session = new AssetPreviewSession(new(path, type, name), packages, cancellation);
        _session = session;

        try
        {
            if (PackDefinitionDocument.IsNative(type))
            {
                var members = await Task.Run(session.LoadDefinitions, cancellation);

                if (!Current(generation))
                    return;

                _binding = true;

                foreach (var member in members)
                    _definitions.Items.Add(new Choice(member.Identity, member.Member));

                _definitions.Available = members.Length > 1;
                _definitions.SelectedIndex = members.Length > 0 ? Math.Clamp(definitionIndex, 0, members.Length - 1) : -1;
                _binding = false;
                await SelectDefinitionAsync(resourceIndex);
            }
            else
                await LoadContentAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (Current(generation))
                ShowError(ex);
        }
    }

    private async Task SelectDefinitionAsync(int resourceIndex = 0)
    {
        _binding = true;
        _resources.Items.Clear();
        object? member = (_definitions.SelectedItem as Choice)?.Value;

        if (member is AudioDefinition audio)
        {
            foreach (var resource in audio.Resources)
                _resources.Items.Add(new Choice(resource.Key, resource));
        }

        if (member is VideoDefinition video)
        {
            foreach (var clip in video.Resources)
                _resources.Items.Add(new Choice(clip.Key, clip));
        }

        _resources.Available = _resources.Items.Count > 1;
        _resources.SelectedIndex = _resources.Items.Count > 0 ? Math.Clamp(resourceIndex, 0, _resources.Items.Count - 1) : -1;
        _binding = false;
        await LoadContentAsync();
    }

    internal async Task LoadContentAsync()
    {
        int generation = ++_generation;
        ClearSurface();
        var session = _session;

        if (session is null)
            return;

        var member = (_definitions.SelectedItem as Choice)?.Value ?? session.Resource;
        var resource = (_resources.SelectedItem as Choice)?.Value;
        ShowStatus("Loading preview…", MessageSeverity.Info);

        try
        {
            var content = await Task.Run(() => session.Load(member, resource));

            if (!Current(generation))
                return;

            Display(content);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (Current(generation))
                ShowError(ex);
        }
    }

    private bool Current(int generation) => !IsDisposed && generation == _generation;

    private void ShowStatus(string text, MessageSeverity severity) =>
        _details.SetDiagnostics([(_header, MessageSeverity.Normal), (text, severity)]);

    private void ShowError(Exception ex)
    {
        ShowStatus("Preview unavailable: " + ex.Message, MessageSeverity.Error);
        var message = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, Text = "Check the authored source and use Retry / unlock dependencies to try again." };
        MessageColors.SetSeverity(message, MessageSeverity.Info);
        _surface.Controls.Add(message);
        ToolingAppearance.Apply(message);
    }

    private void Display(AssetPreviewContent content)
    {
        Control? view = null;

        if (content.Image is { } image)
            view = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = image };
        else if (content.Audio is { } source)
        {
            var audio = new AudioPreviewControl();
            audio.Configure(source);
            view = audio;
        }
        else if (content.Video is { } videoSource)
        {
            var video = new VideoPreviewControl();
            video.Configure(videoSource);
            view = video;
        }
        else if (content.Animation is { } definition)
        {
            var animation = new AnimationPreviewControl();
            animation.Configure(definition, frame => content.Frames.GetValueOrDefault(frame));
            var panel = new Panel { Dock = DockStyle.Fill };
            var bar = new PaneToolStrip("AssetAnimationToolbar") { ShowItemToolTips = true };
            bar.AddCommand("Play", ToolbarGlyphs.EditingCommand.Play, (_, _) => animation.Play());
            bar.AddCommand("Pause", ToolbarGlyphs.EditingCommand.Pause, (_, _) => animation.Pause());
            bar.AddCommand("Stop", ToolbarGlyphs.EditingCommand.Stop, (_, _) =>
            {
                animation.Pause();
                animation.Restart();
            });
            panel.Controls.AddRange([animation, bar]);
            ToolingAppearance.Apply(bar);
            bar.ShowItemToolTips = true;
            view = panel;
        }
        else if (content.Scene is { } scene)
            view = new SceneAssetPreviewControl(scene, content.SceneRenderer!, content.SceneBounds);
        else if (content.Sprite is { } sprite)
        {
            var preview = new SpritePreviewControl();
            preview.SetAssetSelection(sprite, content.SpriteSource!, content.SpriteLayer!, content.SpriteFrame!);
            view = preview;
        }

        if (view is null)
        {
            var text = new ValidationTextBox
            {
                AccessibleName = "Asset preview",
                ScrollBars = RichTextBoxScrollBars.Both,
                WordWrap = false
            };
            text.SetDiagnostics(content.Messages);
            view = text;
            _details.SetDiagnostics([(_header, MessageSeverity.Normal)]);
        }
        else
            _details.SetDiagnostics(content.Messages.Prepend((_header, MessageSeverity.Normal)));

        _surface.Controls.Add(view);
        ToolingAppearance.Apply(view);
    }

    private void ClearSurface()
    {
        foreach (Control control in _surface.Controls.Cast<Control>().ToArray())
        {
            _surface.Controls.Remove(control);
            control.Dispose();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (!Visible)
            Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Clear();

        base.Dispose(disposing);
    }

    private sealed record Choice(string Name, object Value)
    {
        public override string ToString() => Name;
    }
}
