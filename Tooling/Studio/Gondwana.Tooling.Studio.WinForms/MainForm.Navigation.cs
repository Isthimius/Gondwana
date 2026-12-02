using Gondwana.Assets;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private const int NavigationLimit = 100;
    private readonly List<DocumentVisit> _documentVisits = [];
    private int _navigationIndex = -1;
    private bool _navigatingDocuments;

    private sealed class DocumentVisit(StudioDockDocument document)
    {
        internal StudioDockDocument? Tab { get; set; } = document;
        internal AssetLocation? Location { get; set; } = document.Document.Location;
    }

    private void RecordDocumentVisit()
    {
        if (_disposed || _navigatingDocuments || ActiveDocument is not { IsDisposed: false } document)
            return;

        if (_navigationIndex >= 0 && Matches(_documentVisits[_navigationIndex], document))
        {
            _documentVisits[_navigationIndex].Tab = document;
            _documentVisits[_navigationIndex].Location = document.Document.Location;
            return;
        }

        if (_navigationIndex + 1 < _documentVisits.Count)
            _documentVisits.RemoveRange(_navigationIndex + 1, _documentVisits.Count - _navigationIndex - 1);

        _documentVisits.Add(new(document));

        if (_documentVisits.Count > NavigationLimit)
            _documentVisits.RemoveAt(0);

        _navigationIndex = _documentVisits.Count - 1;
    }

    private static bool Matches(DocumentVisit visit, StudioDockDocument document) =>
        ReferenceEquals(visit.Tab, document) ||
        visit.Location is { } location && document.Document.Location is { } current &&
        DocumentLocationComparer.Instance.Equals(location, current);

    private void ResetDocumentNavigation()
    {
        _documentVisits.Clear();
        _navigationIndex = -1;
        RecordDocumentVisit();
        UpdateNavigationButtons();
    }

    private void UpdateNavigationLocation(StudioDockDocument document)
    {
        foreach (var visit in _documentVisits.Where(visit => ReferenceEquals(visit.Tab, document)))
            visit.Location = document.Document.Location;
    }

    private void ReplaceNavigationDocument(StudioDockDocument previous, StudioDockDocument replacement)
    {
        foreach (var visit in _documentVisits.Where(visit => ReferenceEquals(visit.Tab, previous)))
        {
            visit.Tab = replacement;
            visit.Location = replacement.Document.Location;
        }
    }

    private void ReleaseNavigationDocument(StudioDockDocument document)
    {
        foreach (var visit in _documentVisits.Where(visit => ReferenceEquals(visit.Tab, document)))
            visit.Tab = null;
    }

    private StudioDockDocument? LiveNavigationTab(DocumentVisit visit)
    {
        if (visit.Tab is { IsDisposed: false } tab && _documents.Contains(tab))
            return tab;

        return visit.Location is { } location &&
               _paths.TryGetValue(location, out var open) && !open.IsDisposed
            ? open
            : null;
    }

    private int FindNavigationDestination(int direction)
    {
        int start = _navigationIndex + direction;

        if (direction < 0 && ActiveDocument is null)
            start = _navigationIndex;

        for (int index = start; index >= 0 && index < _documentVisits.Count; index += direction)
        {
            var visit = _documentVisits[index];

            if (ActiveDocument is { IsDisposed: false } active && Matches(visit, active))
                continue;

            if (LiveNavigationTab(visit) is not null || visit.Location is { } location && File.Exists(location.Path))
                return index;
        }

        return -1;
    }

    private void UpdateNavigationButtons()
    {
        if (_disposed || _backButton is null || _forwardButton is null)
            return;

        bool available = !_cliMutation && !_navigatingDocuments;
        _backButton.Enabled = available && FindNavigationDestination(-1) >= 0;
        _forwardButton.Enabled = available && FindNavigationDestination(1) >= 0;
    }

    private void ForgetMissingNavigationLocation(AssetLocation location)
    {
        foreach (var visit in _documentVisits.Where(visit => DocumentLocationComparer.Instance.Equals(visit.Location, location)))
        {
            if (LiveNavigationTab(visit) is null)
                visit.Location = null;
        }
    }

    private void NavigateDocumentHistory(int direction)
    {
        if (_disposed || _cliMutation || _navigatingDocuments)
            return;

        _navigatingDocuments = true;

        try
        {
            int destination;

            while ((destination = FindNavigationDestination(direction)) >= 0)
            {
                var visit = _documentVisits[destination];
                var tab = LiveNavigationTab(visit);

                if (tab is null && visit.Location is { } location)
                {
                    try
                    {
                        tab = OpenDocument(location);
                    }
                    catch (FileNotFoundException)
                    {
                        ForgetMissingNavigationLocation(location);
                        continue;
                    }
                    catch (DirectoryNotFoundException)
                    {
                        ForgetMissingNavigationLocation(location);
                        continue;
                    }
                }

                if (tab is null)
                    return;

                tab.Activate();
                visit.Tab = tab;
                visit.Location = tab.Document.Location;
                _navigationIndex = destination;
                return;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            _navigatingDocuments = false;
            UpdateToolbarState();
        }
    }
}
