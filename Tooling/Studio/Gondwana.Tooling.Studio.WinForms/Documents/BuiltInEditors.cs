using Gondwana.Assets;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Audio.Editing;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

internal sealed record EditorOpenRequest(
    string Directory, string? Path, AssetPackageCatalog? Packages, string? Password, bool Encrypt,
    AssetsFile? Archive, string? EntryName);

/// <summary>All first-party model, view and lifetime decisions are made when binding the open document.</summary>
internal static class BuiltInEditors
{
    internal static bool Select<T>(AssetTypes type, string identity, IReadOnlyList<T> members,
        Func<T, string> key, Action<T> select, Func<T> current) where T : class
    {
        var matches = members.Where(x => DefinitionReferenceQuery.MembersEqual(type, key(x), identity)).Take(2).ToArray();

        if (matches.Length != 1)
            return false;

        select(matches[0]);

        // Focused property validation can veto the switch without throwing.
        return ReferenceEquals(current(), matches[0]);
    }

    private static StudioDocument Bind<T, TEditor>(IDefinitionDocument<T> model, TEditor editor,
        AssetTypes type, Func<T, string> key)
        where T : class
        where TEditor : UserControl, IDefinitionEditor<T>
    {
        var result = new StudioDocument
        {
            Editor = editor,
            History = model.History,
            Release = model.Dispose,
            SourceVersion = () => model.SourceVersion,
            SourceSignature = model.SourceReferenceSignature,
            BaseDirectory = () => model.BaseDirectory,
            CurrentMember = () => key(model.Definition),
            ActivateMember = identity => Select(type, identity, model.Definitions, key, editor.SelectDefinition, () => model.Definition),
            ReloadPreviews = editor.ReloadPreviews,
            Path = () => model.FilePath,
            PackedLocation = () => model.PackedLocation,
            SerializePacked = model.SerializePacked,
            AcceptPackedSave = model.AcceptPackedSave,
            Dirty = () => DefinitionSave.IsDirty(model, editor),
            CommitEdits = editor.CommitEdits,
            Validate = editor.UpdateValidation,
            CommitForSave = editor.CommitForSave,
            DraftRevision = () => editor.DraftRevision,
            Save = editor.Save,
            PaneNames = TEditor.PaneNames,
            GetPaneTitle = editor.GetPaneTitle,
            ShowPane = editor.ShowPane,
            IsPaneVisible = editor.IsPaneVisible,
            ShowAllPanes = editor.ShowAllPanes,
            ResetLayout = editor.ResetLayout
        };

        model.Changed += result.OnChanged;
        result.Detach = () => model.Changed -= result.OnChanged;
        return result;
    }

    internal static StudioDocument Animation(EditorOpenRequest request)
    {
        var (directory, path, packages, _, _, archive, entryName) = request;
        var model = archive is not null ? AnimationDocument.Open(archive, entryName!) :
            path is null ? AnimationDocument.Create(directory) : AnimationDocument.Open(path);

        var editor = new AnimationEditorControl(model, packages);

        var result = Bind(model, editor, AssetTypes.AnimationDefinition, member => member.Key);
        editor.PendingEditsChanged += result.PendingChanged;
        result.Detach += () => editor.PendingEditsChanged -= result.PendingChanged;
        return result;
    }

    internal static StudioDocument Audio(EditorOpenRequest request)
    {
        var (directory, path, packages, _, _, archive, entryName) = request;
        var model = archive is not null ? AudioDocument.Open(archive, entryName!) :
            path is null ? AudioDocument.Create(directory) : AudioDocument.Open(path);

        var editor = new AudioEditorControl(model, packages);

        return Bind(model, editor, AssetTypes.AudioDefinition, member => member.Key);
    }

    internal static StudioDocument Tilesheet(EditorOpenRequest request)
    {
        var (directory, path, packages, _, _, archive, entryName) = request;
        var model = archive is not null ? TilesheetDocument.Open(archive, entryName!) :
            path is null ? TilesheetDocument.Create(directory) : TilesheetDocument.Open(path);

        var editor = packages is null
            ? new TilesheetEditorControl(model)
            : new TilesheetEditorControl(model, packages);

        if (packages is not null)
            editor.PackedImagePicker = owner => PackedImagePicker.Pick(owner, packages, directory);

        var result = Bind(model, editor, AssetTypes.TilesheetDefinition, member => member.Name);
        result.ReadZoom = () => editor.PreviewZoom;
        result.RestoreZoom = zoom => editor.PreviewZoom = zoom;
        return result;
    }

    internal static StudioDocument Scene(EditorOpenRequest request)
    {
        var (directory, path, packages, _, _, archive, entryName) = request;
        var model = archive is not null ? SceneDocument.Open(archive, entryName!) :
            path is null ? SceneDocument.Create(directory) : SceneDocument.Open(path);

        var editor = new SceneEditorControl(model, packages);

        var result = Bind(model, editor, AssetTypes.SceneDefinition, member => member.ID);
        result.ReadZoom = () => editor.PreviewZoom;
        result.RestoreZoom = zoom => editor.PreviewZoom = zoom;
        return result;
    }

    internal static StudioDocument Sprite(EditorOpenRequest request)
    {
        var (directory, path, packages, _, _, archive, entryName) = request;
        var model = archive is not null ? SpriteDocument.Open(archive, entryName!) :
            path is null ? SpriteDocument.Create(directory) : SpriteDocument.Open(path);

        var editor = new SpriteEditorControl(model, packages);

        return Bind(model, editor, AssetTypes.SpriteDefinition, member => member.Key);
    }

    internal static StudioDocument Archive(EditorOpenRequest request)
    {
        var (_, path, _, password, encrypt, archive, _) = request;

        if (path is null)
            throw new ArgumentException("Choose an asset file path first.");

        var assets = archive ?? AssetsFile.LoadOrCreate(
            path,
            password,
            encrypt || !string.IsNullOrEmpty(password),
            register: false);

        try
        {
            var editor = new AssetEditorControl(assets);

            var result = new StudioDocument
            {
                Editor = editor,
                History = editor.History,
                Path = () => editor.FilePath,
                Dirty = () => editor.IsDirty || !File.Exists(editor.FilePath),
                CommitEdits = editor.CommitEdits,
                CanSave = () => editor.CanSave,
                Validate = () => [],
                Save = (destination, _) => editor.SaveTo(destination),
                PaneNames = AssetEditorControl.PaneNames,
                ShowPane = editor.ShowPane,
                IsPaneVisible = editor.IsPaneVisible,
                ShowAllPanes = editor.ShowAllPanes,
                ResetLayout = editor.ResetLayout,
                Release = assets.Dispose
            };

            editor.Changed += result.OnChanged;
            result.Detach = () => editor.Changed -= result.OnChanged;

            return result;
        }
        catch
        {
            assets.Dispose();
            throw;
        }
    }
}
