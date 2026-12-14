using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private readonly AnimationPreviewPlayback _previewPlayback = new();
    private readonly ToolStripButton _previewPlay = new("Play") { Name = "PlayTemplatePreview", Enabled = false };
    private PreviewDocumentActivity? _previewActivity;
    private DockContent? _previewPane;
    private SpriteDefinition? _previewPlaybackTemplate;
    private AnimationDefinition? _previewAnimation;
    private SpriteTilesheetSource? _previewInitialSource;
    private bool _previewPlaybackRequested = true;
    private bool _previewPlaybackEnded;
    private bool _previewPausingForVisibility;
    private bool _previewShowingAnimation;
    private bool _previewDocumentActive;
    private bool _previewInsetsRefreshPending;

    private void ConfigureTemplatePreviewPlayback(DockContent pane)
    {
        _previewPane = pane;
        var bar = _preview.Toolbar;
        bar.Items.Insert(0, new ToolStripSeparator());
        bar.Items.Insert(0, _previewPlay);
        bar.SetCommandGlyph(_previewPlay, pixels => ToolbarGlyphs.CreateEditingBitmap(
            _previewPlayback.IsPlaying ? ToolbarGlyphs.EditingCommand.Pause : ToolbarGlyphs.EditingCommand.Play,
            pixels) ?? new Bitmap(pixels, pixels));
        _previewPlay.Click += (_, _) =>
        {
            if (!_previewPlay.Enabled)
                return;

            _previewPlaybackRequested = !_previewPlayback.IsPlaying;

            if (_previewPlaybackRequested)
            {
                if (_previewPlaybackEnded)
                {
                    _previewPlaybackEnded = false;
                    _previewPlayback.Restart();
                }

                PreviewAnimationAssignment(SelectedTemplate);
            }
            else
            {
                _previewPlayback.Pause();
            }
        };
        _previewPlayback.CurrentFrameChanged += (_, _) => ShowTemplatePreviewFrame();
        _previewPlayback.PlaybackChanged += (_, _) =>
        {
            if (!_previewPlayback.IsPlaying && _previewPlaybackRequested &&
                _previewPlaybackTemplate is not null && !_previewPausingForVisibility)
                _previewPlaybackEnded = true;

            _previewPlay.Text = _previewPlayback.IsPlaying ? "Pause" : "Play";
            _previewPlay.ToolTipText = _previewPlay.Text;
            _previewPlay.AccessibleName = _previewPlay.Text;
            bar.RefreshGlyph(_previewPlay);
            ShowTemplatePreviewFrame();
        };
        _preview.VisibleChanged += (_, _) => UpdateTemplatePreviewVisibility();
        pane.DockStateChanged += (_, _) => UpdateTemplatePreviewVisibility();
        _properties.Leave += (_, _) =>
        {
            if (!_previewInsetsRefreshPending || !IsHandleCreated || IsDisposed || Disposing)
                return;

            BeginInvoke(() =>
            {
                if (!IsDisposed && !Disposing && !_properties.ContainsFocus && _previewInsetsRefreshPending)
                {
                    _previewInsetsRefreshPending = false;
                    _properties.Refresh();
                }
            });
        };
        _previewActivity = new PreviewDocumentActivity(this, active =>
        {
            _previewDocumentActive = active;
            UpdateTemplatePreviewVisibility();
        });
    }

    private void RefreshTemplatePreviewPlayback()
    {
        var entry = SelectedTemplate;
        var animation = entry.AnimationKey is { } key ? PropertyAnimation(key) : null;
        string? state = entry.CurrentState ?? entry.ValidStates?.FirstOrDefault();
        string? machine = entry.AnimationStateMachineKey;
        if (machine is not null && _machines.TryGetValue(machine, out var preview))
        {
            state ??= preview.Machine.DefaultState;
            var selected = preview.Machine.States.FirstOrDefault(s => StringComparer.OrdinalIgnoreCase.Equals(s.Name, state));
            animation = selected?.AnimationKey is { } clip ? preview.Cycles.GetValueOrDefault(clip) : null;
        }
        _stateCaption.Visible = machine is not null || state is not null;
        _stateCaption.Text = string.Join(" · ", new[] { machine, state, animation?.Key }.OfType<string>());
        bool showAnimation = PreviewUsesAnimation(entry) ||
                             _templatePreviewKind == TemplatePreviewKind.Startup && entry.Frame is null;
        bool reset = !ReferenceEquals(_previewPlaybackTemplate, entry) ||
                     !ReferenceEquals(_previewAnimation, animation) || _previewShowingAnimation != showAnimation;

        if (reset)
        {
            // Stop before replacing borrowed sources or raising a frame event for the new template.
            _previewPlaybackTemplate = null;
            _previewPlayback.Pause();
            _previewPlaybackEnded = false;
        }

        _previewInitialSource = entry.Frame is { } initial ? PropertyTilesheet(initial.Tilesheet) : null;
        _previewAnimation = animation;
        _previewShowingAnimation = showAnimation;
        _previewPlaybackTemplate = entry;
        _previewPlay.Enabled = animation is { Frames.Count: > 0 } &&
                               animation.Frames.All(frame => ResolveAnimationBrowserFrame(animation, frame) is not null);

        if (reset && animation is not null)
        {
            _previewPlayback.Configure(animation);
            _previewPlayback.Restart();
        }

        ShowTemplatePreviewFrame();
        UpdateTemplatePreviewVisibility();
    }

    private void ShowTemplatePreviewFrame()
    {
        if (IsDisposed || Disposing || _previewPlaybackTemplate is not { } entry ||
            !ReferenceEquals(entry, SelectedTemplate))
            return;

        var frame = entry.Frame;
        var source = _previewInitialSource;
        bool animate = _previewShowingAnimation && _previewAnimation is { Frames.Count: > 0 };

        if (animate)
        {
            var animation = _previewAnimation!;
            var current = animation.Frames[Math.Clamp(_previewPlayback.CurrentFrameIndex, 0, animation.Frames.Count - 1)];
            frame = new SpriteFrameDefinition
            {
                Tilesheet = current.Tilesheet,
                RegionName = current.RegionName,
                XTile = current.XTile,
                YTile = current.YTile
            };
            source = AnimationFrameSource(animation, current);
        }

        var initial = SpritePreviewControl.FrameDefaults(entry.Frame, _previewInitialSource);
        var displayed = SpritePreviewControl.FrameDefaults(frame, source);

        if (_properties.SelectedObject is SpriteProperties properties && properties.IsFor(entry))
        {
            var previousInsets = properties.AdjustCollisionArea;
            properties.SetFrameInsets(initial.Adjustment, displayed.Size.IsEmpty ? null : displayed.Adjustment);

            if (previousInsets != properties.AdjustCollisionArea)
            {
                _previewInsetsRefreshPending = _properties.ContainsFocus;

                if (!_previewInsetsRefreshPending)
                    _properties.Refresh();
            }
        }

        _preview.SetSelection(
            animate && _previewPlayback.IsHiddenAtEnd ? null : entry,
            source,
            null,
            frame,
            _previewInitialSource);
    }

    private void UpdateTemplatePreviewVisibility()
    {
        if (IsDisposed || Disposing)
            return;

        bool visible = _previewDocumentActive && _preview.Visible && _previewPane is
        { IsHidden: false, DockState: not DockState.Hidden };

        if (!visible || !_previewPlaybackRequested || !_previewShowingAnimation || !_previewPlay.Enabled ||
            _previewPlaybackEnded)
        {
            _previewPausingForVisibility = true;

            try
            {
                _previewPlayback.Pause();
            }
            finally
            {
                _previewPausingForVisibility = false;
            }
        }
        else if (!_previewPlayback.IsPlaying)
        {
            _previewPlayback.Play();
        }
    }

    private void ClearTemplatePreviewPlayback()
    {
        _previewPlaybackTemplate = null;
        _previewAnimation = null;
        _previewInitialSource = null;
        _previewPlaybackEnded = false;
        _previewShowingAnimation = false;
        _previewPlay.Enabled = false;
        _previewInsetsRefreshPending = false;
        _previewPlayback.Pause();
        _preview.SetSelection(null, null, null);
    }
}
