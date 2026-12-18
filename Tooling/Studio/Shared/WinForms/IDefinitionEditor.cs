using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Operations shared by the standalone definition hosts and Studio's built-in registrations.</summary>
internal interface IDefinitionEditor<T> where T : class
{
    static abstract IReadOnlyList<string> PaneNames { get; }
    AssetPackageCatalog Packages { get; }
    bool HasPendingEdits => false;
    long DraftRevision => 0;
    bool CommitEdits();
    (bool Committed, Exception? Error, string? Pane) CommitForSave(string caption) => (CommitEdits(), null, null);
    void Save(string destination, bool allowInvalid, DocumentSourceVersion? expectedDestination);
    IReadOnlyList<string> UpdateValidation();
    void SelectDefinition(T definition);
    bool ReloadPreviews();
    string GetPaneTitle(string paneName) => paneName;
    bool ShowPane(string paneName);
    bool IsPaneVisible(string paneName);
    void ShowAllPanes();
    void ResetLayout();
}
