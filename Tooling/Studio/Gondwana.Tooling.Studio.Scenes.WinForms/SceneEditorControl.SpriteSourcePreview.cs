using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private readonly SpritePreviewControl _spriteSourcePreview = new() { AccessibleName = "Selected sprite template preview" };
    private readonly AnimationPreviewPlayback _spriteSourcePlayback = new();
    private readonly ToolStripButton _spriteSourcePlay = new("Play") { Name = "PlaySpriteSource", Enabled = false };
    private readonly TextBox _spriteSourceDetails = new()
    {
        Name = "SpriteSourceDetails",
        Dock = DockStyle.Bottom,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Height = 78
    };

    private readonly Dictionary<ResourceAddress, SpriteTilesheetSource> _spriteSourcePreviewSheets = [];
    private string? _spriteSourcePreviewSignature;
    private string? _spriteSourcePreviewError;
    private SpriteCandidate? _spriteSourcePreviewCandidate;
    private AnimationDefinition? _spriteSourceAnimationDefinition;
    private ResourceAddress? _spriteSourceAnimationAddress;
    private SpriteTilesheetSource? _spriteSourceInitialSheet;
    private bool _spriteSourcePlaybackRequested = true;
    private bool _spriteSourcePlaybackEnded;
    private bool _spriteSourcePausingForVisibility;
    private bool _spriteSourceShowingAnimation;

    private Control BuildSpriteSourcePreview()
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        panel.Controls.Add(_spriteSourcePreview);
        panel.Controls.Add(_spriteSourceDetails);
        _spriteSourceDetails.FontChanged += (_, _) =>
            _spriteSourceDetails.Height = _spriteSourceDetails.Font.Height * 4 + ToolbarSizing.Pixels(12, _spriteSourceDetails.DeviceDpi);
        _spriteSourcePreview.EnableAuthoringOverlays();
        var bar = _spriteSourcePreview.Toolbar;
        bar.ShowItemToolTips = true;
        bar.Items.Insert(0, new ToolStripSeparator());
        bar.Items.Insert(0, _spriteSourcePlay);
        bar.SetCommandGlyph(_spriteSourcePlay, pixels => ToolbarGlyphs.CreateEditingBitmap(
            _spriteSourcePlayback.IsPlaying ? ToolbarGlyphs.EditingCommand.Pause : ToolbarGlyphs.EditingCommand.Play,
            pixels) ?? new Bitmap(pixels, pixels));
        _spriteSourcePlay.Click += (_, _) =>
        {
            if (_spriteSourceAnimationDefinition is null || _spriteSourcePreviewError is not null)
                return;

            _spriteSourcePlaybackRequested = !_spriteSourcePlayback.IsPlaying;
            _spriteSourceShowingAnimation = true;

            if (_spriteSourcePlaybackRequested)
            {
                if (_spriteSourcePlaybackEnded)
                {
                    _spriteSourcePlaybackEnded = false;
                    _spriteSourcePlayback.Restart();
                }

                _spriteSourcePlayback.Play();
            }
            else
            {
                _spriteSourcePlayback.Pause();
            }
        };
        _spriteSourcePlayback.CurrentFrameChanged += (_, _) => ShowSpriteSourceFrame();
        _spriteSourcePlayback.PlaybackChanged += (_, _) =>
        {
            if (!_spriteSourcePlayback.IsPlaying && _spriteSourcePlaybackRequested &&
                _spriteSourceAnimationDefinition is not null && _spriteSourcePreviewError is null &&
                !_spriteSourcePausingForVisibility)
                _spriteSourcePlaybackEnded = true;

            _spriteSourcePlay.Text = _spriteSourcePlayback.IsPlaying ? "Pause" : "Play";
            _spriteSourcePlay.ToolTipText = _spriteSourcePlay.Text;
            _spriteSourcePlay.AccessibleName = _spriteSourcePlay.Text;
            bar.RefreshGlyph(_spriteSourcePlay);
            ShowSpriteSourceFrame();
        };
        _spriteSourcePreview.VisibleChanged += (_, _) => UpdateSpriteSourcePreviewVisibility();
        return panel;
    }

    private void RefreshSpriteSourcePreview()
    {
        var row = SelectedSpriteSource;
        string signature = row is null ? "" : $"{row.Address}|{row.Diagnostic}|{Newtonsoft.Json.JsonConvert.SerializeObject(row.Candidate?.Member)}";

        if (_spriteSourcePreviewSignature == signature)
        {
            UpdateSpriteSourceDetails();
            return;
        }

        ClearSpriteSourcePreview();
        _spriteSourcePreviewSignature = signature;
        _spriteSourcePreviewCandidate = row?.Candidate;
        UpdateSpriteSourceDetails();

        if (row is not { Candidate: { } candidate, Diagnostic: null })
            return;

        try
        {
            var entry = candidate.Member;

            if (entry.Frame is { } initial)
                _spriteSourceInitialSheet = ResolveSpriteSourceSheet(initial, animationFrame: false);

            _spriteSourceAnimationDefinition = LoadSpriteSourceAnimation(candidate);
            _spriteSourcePlay.Enabled = _spriteSourceAnimationDefinition is { Frames.Count: > 0 };
            _spriteSourceShowingAnimation = entry.StartAnimation || entry.Frame is null;

            if (_spriteSourceAnimationDefinition is { } animation)
            {
                _spriteSourcePlayback.Configure(animation);
                _spriteSourcePlayback.Restart();
            }

            ShowSpriteSourceFrame();
            UpdateSpriteSourcePreviewVisibility();
        }
        catch (OperationCanceledException)
        {
            ReportSpriteSourcePreviewError("Preview loading canceled. Reselect the source to retry.");
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            ReportSpriteSourcePreviewError(ex.Message);
        }
    }

    private AnimationDefinition? LoadSpriteSourceAnimation(SpriteCandidate candidate)
    {
        if (candidate.Member.AnimationKey is not { Length: > 0 } key)
            return null;

        var source = candidate.Member.AnimationSources.SingleOrDefault(item => !item.IsStateMachine &&
            string.Equals(item.AnimationKey, key, StringComparison.OrdinalIgnoreCase));

        if (source is not null)
        {
            _spriteSourceAnimationAddress = SpritePreviewAddress(candidate.Address.Resource.BaseDirectory,
                AssetTypes.AnimationDefinition, key, source.Kind == SpriteAnimationSourceKind.PackedDefinitionFile,
                source.GaniPath, source.AssetsFilePath, source.AssetEntryName);
        }
        else if (FindAnimation(key) is { } sceneSource)
        {
            _spriteSourceAnimationAddress = new ResourceAddress(sceneSource.Resource, key);
            return sceneSource.Definition;
        }
        else
        {
            _spriteSourceAnimationAddress = FindNeighborArtwork(AssetTypes.AnimationDefinition, key);
        }

        if (_spriteSourceAnimationAddress is not { } address)
            throw new InvalidDataException($"Animation '{key}' could not be resolved for this template.");

        return new AuthoringResourceResolver(_packages).LoadAnimation(address.Resource, key);
    }

    private SpriteTilesheetSource? ResolveSpriteSourceSheet(SpriteFrameDefinition frame, bool animationFrame)
    {
        if (_spriteSourcePreviewCandidate is not { } candidate)
            return null;

        ResourceAddress? address = null;

        if (animationFrame && _spriteSourceAnimationDefinition?.TilesheetSources.SingleOrDefault(item =>
                string.Equals(item.Tilesheet, frame.Tilesheet, StringComparison.Ordinal)) is { } animationSource)
        {
            var resource = AuthoringResourceResolver.TilesheetSource(animationSource, _spriteSourceAnimationAddress!.Resource.BaseDirectory);
            address = new ResourceAddress(resource, frame.Tilesheet);
        }
        else if (candidate.Member.TilesheetSources.SingleOrDefault(item =>
                     string.Equals(item.Tilesheet, frame.Tilesheet, StringComparison.Ordinal)) is { } source)
        {
            address = SpritePreviewAddress(candidate.Address.Resource.BaseDirectory,
                AssetTypes.TilesheetDefinition, frame.Tilesheet, source.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile,
                source.GtsPath, source.AssetsFilePath, source.AssetEntryName);
        }
        else if (FindTilesheet(frame.Tilesheet) is { } sceneSource)
        {
            address = new ResourceAddress(sceneSource.Resource, frame.Tilesheet);
        }
        else
        {
            address = FindNeighborArtwork(AssetTypes.TilesheetDefinition, frame.Tilesheet);
        }

        if (address is null)
            throw new InvalidDataException($"Tilesheet '{frame.Tilesheet}' could not be resolved for this template.");

        if (!_spriteSourcePreviewSheets.TryGetValue(address, out var sheet))
        {
            sheet = SpriteTilesheetSource.LoadResource(address.Resource, address.Member, _packages);
            _spriteSourcePreviewSheets.Add(address, sheet);
        }

        if (sheet.Image is null || !sheet.TryResolve(frame, out _, out var bounds) ||
            !new Rectangle(Point.Empty, sheet.Image.Size).Contains(bounds))
            throw new InvalidDataException(sheet.PreviewWarning ?? $"Frame '{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})' could not be previewed.");

        return sheet;
    }

    private static ResourceAddress SpritePreviewAddress(
        string directory,
        AssetTypes type,
        string member,
        bool packed,
        string? loosePath,
        string? archivePath,
        string? entry)
    {
        string? path = packed ? archivePath : loosePath;

        if (string.IsNullOrWhiteSpace(path) || packed && string.IsNullOrWhiteSpace(entry))
            throw new InvalidDataException($"'{member}' has an incomplete source.");

        return new ResourceAddress(new AssetLocation(type, AuthoringResourceResolver.ResolvePath(path, directory), packed ? entry : null), member);
    }

    private void ShowSpriteSourceFrame()
    {
        if (IsDisposed || Disposing || _spriteSourcePreviewCandidate is not { } candidate)
            return;

        if (_spriteSourcePreviewError is not null)
            return;

        try
        {
            var entry = candidate.Member;
            SpriteFrameDefinition? frame = entry.Frame;
            bool animate = _spriteSourceShowingAnimation && _spriteSourceAnimationDefinition is { Frames.Count: > 0 };

            if (animate)
            {
                var sourceFrame = _spriteSourceAnimationDefinition!.Frames[
                    Math.Clamp(_spriteSourcePlayback.CurrentFrameIndex, 0, _spriteSourceAnimationDefinition.Frames.Count - 1)];
                frame = new SpriteFrameDefinition
                {
                    Tilesheet = sourceFrame.Tilesheet,
                    RegionName = sourceFrame.RegionName,
                    XTile = sourceFrame.XTile,
                    YTile = sourceFrame.YTile
                };
            }

            var sheet = frame is null ? null : ResolveSpriteSourceSheet(frame, animate);
            _spriteSourcePreview.SetSelection(
                animate && _spriteSourcePlayback.IsHiddenAtEnd ? null : entry,
                sheet,
                null,
                frame,
                _spriteSourceInitialSheet);
            UpdateSpriteSourceDetails();
        }
        catch (OperationCanceledException)
        {
            ReportSpriteSourcePreviewError("Preview loading canceled. Reselect the source to retry.");
        }
        catch (Exception ex) when (IsAuthoringException(ex))
        {
            ReportSpriteSourcePreviewError(ex.Message);
        }
    }

    private void ReportSpriteSourcePreviewError(string message)
    {
        _spriteSourcePreviewError = message;
        _spriteSourcePlay.Enabled = false;
        _spriteSourcePlayback.Pause();
        _spriteSourcePreview.SetSelection(null, null, null);
        UpdateSpriteSourceDetails();
    }

    private void UpdateSpriteSourceDetails()
    {
        if (SelectedSpriteSource is not { } row)
        {
            _spriteSourceDetails.Text = "Select a sprite template. Add GSPR sources to make templates available for placement.";
            return;
        }

        var lines = new List<string>
        {
            row.Address?.ToString() ?? row.Key,
            $"Used by {row.Uses} sprite placement{(row.Uses == 1 ? "" : "s")}."
        };

        if (row.Diagnostic is not null)
            lines.Add(row.Diagnostic);

        if (_spriteSourcePreviewError is not null)
            lines.Add(_spriteSourcePreviewError);
        else if (_spriteSourceShowingAnimation && _spriteSourcePlayback.IsHiddenAtEnd)
            lines.Add("Hidden at end of Simple cycle.");
        else if (row.Candidate?.Member is { Frame: null, AnimationKey: null })
            lines.Add("No frame or animation is assigned to this template.");

        _spriteSourceDetails.Text = string.Join(Environment.NewLine, lines);
    }

    private void UpdateSpriteSourcePreviewVisibility()
    {
        bool visible = Visible && _spriteSourcePreview.Visible;

        for (Control? parent = _spriteSourcePreview.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is DockContent content && (content.IsHidden || content.DockState == DockState.Hidden))
                visible = false;
        }

        if (!visible || !_spriteSourcePlaybackRequested || !_spriteSourceShowingAnimation ||
            _spriteSourceAnimationDefinition is not { Frames.Count: > 0 } ||
            _spriteSourcePreviewError is not null || _spriteSourcePlaybackEnded)
        {
            _spriteSourcePausingForVisibility = true;

            try
            {
                _spriteSourcePlayback.Pause();
            }
            finally
            {
                _spriteSourcePausingForVisibility = false;
            }
        }
        else if (!_spriteSourcePlayback.IsPlaying)
        {
            _spriteSourcePlayback.Play();
        }
    }

    private void ClearSpriteSourcePreview()
    {
        _spriteSourcePreviewCandidate = null;
        _spriteSourceAnimationDefinition = null;
        _spriteSourceAnimationAddress = null;
        _spriteSourcePlaybackEnded = false;
        _spriteSourceInitialSheet = null;
        _spriteSourcePlayback.Pause();
        _spriteSourcePreview.SetSelection(null, null, null);
        _spriteSourcePlay.Enabled = false;

        foreach (var sheet in _spriteSourcePreviewSheets.Values)
            sheet.Dispose();

        _spriteSourcePreviewSheets.Clear();
        _spriteSourcePreviewSignature = null;
        _spriteSourcePreviewError = null;
        _spriteSourceShowingAnimation = false;
    }
}
