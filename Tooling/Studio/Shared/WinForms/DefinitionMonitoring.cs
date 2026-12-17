using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal static class DefinitionMonitoring
{
    internal static EditorSourceMonitorController.Document Monitor<T, TModel, TTab>(
        this EditorSourceMonitorController controller, TTab tab, IDefinitionDocument<T> model,
        IDefinitionEditor<T> editor, AssetTypes type, string extension, Func<T, string> key,
        Action saveAs, Func<string, TModel> open, Func<TModel, DockContent> show, Action<string> report)
        where TTab : DockContent, IStandaloneDocument
        where T : class
        where TModel : IDefinitionDocument<T>
    {
        AssetLocation Owner() => new(type, model.FilePath ?? Path.Combine(model.BaseDirectory, "Untitled." + extension));

        var registration = controller.Register(tab, new()
        {
            Location = () => model.FilePath is null ? null : Owner(),
            ReferenceOwner = Owner,
            SourceReferenceSignature = model.SourceReferenceSignature,
            Accepted = () => model.SourceVersion,
            Dirty = () => model.IsDirty || editor.HasPendingEdits,
            Commit = editor.CommitEdits,
            Password = editor.Packages.CachedPassword,
            Invalidate = editor.Packages.Invalidate,
            Roots = () => [(Owner(), model.SerializePacked())],
            SaveAs = saveAs,
            RefreshPreviews = editor.ReloadPreviews,
            Reload = Reload
        });

        model.Changed += registration.Changed;
        tab.Disposed += (_, _) => model.Changed -= registration.Changed;
        return registration;

        void Reload()
        {
            if (model.FilePath is not { } path)
                return;

            var selected = key(model.Definition);
            var loaded = open(path);

            try
            {
                var member = loaded.Definitions.FirstOrDefault(d =>
                    DefinitionReferenceQuery.MembersEqual(type, key(d), selected));

                if (member is not null)
                    loaded.SelectDefinition(member);

                EditorSourceMonitorController.Replace(tab, () => show(loaded),
                    () => tab.CloseApproved = true);
            }
            catch
            {
                loaded.Dispose();
                throw;
            }

            report("Reloaded from disk.");
        }
    }
}
