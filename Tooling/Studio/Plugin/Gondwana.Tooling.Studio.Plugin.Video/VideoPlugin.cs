using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using Gondwana.Video;
using Gondwana.Video.GVID;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Plugin.Video;

/// <summary>Contributes the GVID editor to Studio and the standalone video host.</summary>
public sealed class VideoPlugin : IStudioDocumentPlugin
{
    /// <inheritdoc/>
    public string Name => "Video Editor";

    /// <inheritdoc/>
    public void OnProjectOpened(string projectPath)
    {
        // Each document receives its own reference directory at open.
    }

    /// <inheritdoc/>
    public void OnProjectClosed()
    {
        // The document tab owns the player and edit history.
    }

    /// <summary>Registers loose GVID files.</summary>
    public IEnumerable<StudioEditorRegistration> GetEditors()
    {
        yield return new("gvid", "Video / GVID…", Open)
        {
            DirectoryCategory = new("Videos (.gvid)", "Video", AssetTypes.VideoDefinition)
        };
    }

    private sealed class DefinitionProperties(VideoDefinitionDocument model, VideoDefinition definition, EditHistory history)
    {
        public string Key
        {
            get => definition.Key;
            set
            {
                if (string.IsNullOrWhiteSpace(value) ||
                    model.Definitions.Any(item => item != definition && item.Key == value))
                    throw new ArgumentException("Choose a unique, nonempty definition key.");

                history.Set("Rename definition", () => definition.Key, key => definition.Key = key, value);
            }
        }
    }

    private static StudioDocument Open(string directory, string? path)
    {
        var location = path is null ? null : new AssetLocation(AssetTypes.VideoDefinition, path);
        var accepted = location is null ? null : DocumentSourceVersion.Read(location);
        var serializer = VideoDefinitionSerializer.Instance;
        var model = path is null
            ? new VideoDefinitionDocument { Definitions = [new() { Key = "video" }] }
            : serializer.LoadDocument(path);

        if (location is not null)
            DocumentSourceSave.Verify(location, accepted!);

        model.BaseDirectory ??= Path.GetFullPath(directory);
        var workspace = new EditorDockWorkspace("video.gvid");
        var history = new EditHistory(initiallySaved: path is not null);

        try
        {
            var clips = new ClipBrowser(model, history);
            var browser = workspace.AddPane("clips", "Videos", clips);
            var preview = new VideoPreviewControl();
            var player = workspace.AddPane("preview", "Preview", preview);
            var properties = new PropertyGrid { Dock = DockStyle.Fill, ToolbarVisible = false };
            var inspector = workspace.AddPane("properties", "Properties", properties);
            workspace.Place(player, () => player.Show(workspace.DockPanel, DockState.Document));
            workspace.Place(browser, () => browser.Show(player.Pane, DockAlignment.Left, 0.25));
            workspace.Place(inspector, () => inspector.Show(player.Pane, DockAlignment.Right, 0.33));
            workspace.InitializeLayout();

            var document = new StudioDocument
            {
                Editor = workspace,
                Path = () => path,
                History = history,
                Release = history.Dispose,
                Dirty = () => history.IsDirty,
                CommitEdits = () => !properties.ContainsFocus || clips.Focus() && !properties.ContainsFocus,
                SourceVersion = () => accepted,
                CurrentMember = () => clips.Definition?.Key,
                ActivateMember = clips.SelectDefinition,
                Validate = () => serializer.ValidateDocument(model),
                Save = (destination, allowInvalid) =>
                {
                    if (!allowInvalid && serializer.ValidateDocument(model).FirstOrDefault() is { } error)
                        throw new InvalidDataException(error);

                    var target = new AssetLocation(AssetTypes.VideoDefinition, destination);
                    var expected = string.Equals(destination, path, StringComparison.OrdinalIgnoreCase)
                        ? accepted!
                        : DocumentSourceVersion.Read(target);
                    accepted = DocumentSourceSave.Save(target, expected,
                        check => serializer.SaveDocument(destination, model, check));
                    path = destination;
                    history.MarkSaved();
                },
                PaneNames = workspace.PaneTitles,
                ShowPane = workspace.ShowPane,
                IsPaneVisible = workspace.IsPaneVisible,
                ShowAllPanes = workspace.ShowAllPanes,
                ResetLayout = workspace.ResetLayout
            };

            bool RefreshPreview()
            {
                preview.Configure(null);

                if (clips.Selection is not VideoResourceDefinition clip || clip.Validate().Any())
                    return true;

                try
                {
                    var media = VideoSource.FromResource(clip, model.BaseDirectory!);
                    preview.Configure(new(clip.Key, null, media, clip.Volume));
                    return true;
                }
                catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
                {
                    return false;
                }
            }

            void UpdateSources()
            {
                var sources = new List<AssetLocation>();

                foreach (var clip in model.Definitions.SelectMany(item => item.Resources))
                {
                    try
                    {
                        if (!clip.Validate().Any() && clip.ResolveLocation(model.BaseDirectory!) is { } input &&
                            !string.Equals(input.Path, path, StringComparison.OrdinalIgnoreCase))
                            sources.Add(input);
                    }
                    catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
                    {
                        // An incomplete path can be corrected in Properties.
                    }
                }

                document.SetPreviewSources(sources, RefreshPreview);
            }

            void SelectionChanged()
            {
                properties.SelectedObject = clips.Selection is VideoDefinition definition
                    ? new DefinitionProperties(model, definition, history)
                    : clips.Selection;
                RefreshPreview();
                document.NotifyChanged();
            }

            var shortcuts = UndoRedoMenu.Route(workspace, () => document.History, document.CommitEdits);
            workspace.Disposed += (_, _) => shortcuts.Dispose();
            clips.SelectionChanged += SelectionChanged;
            properties.PropertyValueChanged += (_, change) =>
            {
                if (properties.SelectedObject is VideoResourceDefinition clip &&
                    change.ChangedItem?.PropertyDescriptor is { } field)
                {
                    var next = field.GetValue(clip);
                    history.Execute($"Change {field.DisplayName}", () => field.SetValue(clip, next),
                        () => field.SetValue(clip, change.OldValue));
                }
            };
            history.Changed += (_, _) =>
            {
                clips.RefreshLabels();
                properties.Refresh();
                UpdateSources();
                RefreshPreview();
                document.NotifyChanged();
            };
            UpdateSources();
            SelectionChanged();
            return document;
        }
        catch
        {
            workspace.Dispose();
            history.Dispose();
            throw;
        }
    }
}
