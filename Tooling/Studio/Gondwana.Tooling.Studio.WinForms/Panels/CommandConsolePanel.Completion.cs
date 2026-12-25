using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class CommandConsolePanel
{
    private readonly System.Windows.Forms.Timer _completionTimer = new() { Interval = 180 };
    private readonly ListBox _suggestions = new()
    {
        Name = "CommandSuggestions",
        Dock = DockStyle.Bottom,
        Visible = false,
        IntegralHeight = true,
        HorizontalScrollbar = true,
        TabStop = false
    };
    private readonly Label _assistance = new()
    {
        Name = "CommandAssistance",
        Dock = DockStyle.Bottom,
        AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft,
        Visible = false
    };
    private readonly ToolTip _assistanceTip = new();
    private readonly List<string> _history = [];
    private CancellationTokenSource? _completionCancellation;
    private bool _completionBusy;
    internal bool CompletionRequested { get; private set; }
    private bool _suppressCompletion;
    private bool _searchHistory;
    private int _historyIndex = -1;
    private string _historyDraft = "";
    private ConsoleCompletionResult? _completion;
    private string _completedInput = "";
    private int _completedCaret;

    private void InitializeCompletion(Panel transcriptHost, ToolStrip toolbar)
    {
        transcriptHost.Controls.Add(_suggestions);
        transcriptHost.Controls.Add(_assistance);
        _assistance.BringToFront();
        _suggestions.BringToFront();
        _suggestions.Font = _consoleFont;
        _suggestions.AccessibleName = "Command suggestions";
        _assistance.AccessibleName = "Command parameter assistance";
        _suggestions.DisplayMember = nameof(ConsoleSuggestion.DisplayText);
        var history = new ToolStripButton("History", null, (_, _) => BeginHistorySearch())
        {
            ToolTipText = "Search session command history (Ctrl+R)"
        };
        ToolbarGlyphs.SetEditingGlyph(history, ToolbarGlyphs.EditingCommand.Analyze, toolbar.ImageScalingSize.Width);
        toolbar.Items.Insert(2, history);
        _completionTimer.Tick += async (_, _) => await RefreshCompletionAsync();
        _input.TextChanged += (_, _) =>
        {
            if (_suppressCompletion)
                return;

            _historyIndex = -1;
            RequestCompletion();
        };
        _input.GotFocus += (_, _) => RequestCompletion();
        _input.LostFocus += (_, _) =>
        {
            // Defer until WinForms has finished transferring focus to the list.
            if (IsHandleCreated && !IsDisposed && !Disposing)
                BeginInvoke(() =>
                {
                    if (!IsDisposed && !Disposing && !_input.Focused && !_suggestions.Focused)
                        DismissCompletion();
                });
        };
        _input.MouseUp += (_, _) => RequestCompletion();
        _suggestions.SelectedIndexChanged += (_, _) => ShowSelectedDescription();
        _suggestions.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _suggestions.IndexFromPoint(e.Location) >= 0)
                AcceptSuggestion();
        };
        _suggestions.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Tab)
            {
                e.SuppressKeyPress = true;
                AcceptSuggestion();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                DismissCompletion();
                _input.Focus();
            }
        };
    }

    private void RequestCompletion()
    {
        if (IsDisposed || Disposing || _suppressCompletion || _cancellation is not null)
            return;

        _completionCancellation?.Cancel();
        _completion = null;
        _suggestions.Visible = false;
        CompletionRequested = true;
        _completionTimer.Stop();
        _completionTimer.Start();
    }

    private async Task RefreshCompletionAsync()
    {
        _completionTimer.Stop();

        if (!CompletionRequested || _completionBusy || _cancellation is not null || IsDisposed || Disposing)
            return;

        CompletionRequested = false;

        if (!_input.Focused && !_suggestions.Focused)
            return;

        if (_searchHistory)
        {
            ShowHistoryMatches();
            return;
        }

        string input = _input.Text;
        int caret = _input.SelectionStart;
        string directory = _workingDirectory;
        _completionBusy = true;
        using var cancellation = new CancellationTokenSource();
        _completionCancellation = cancellation;

        try
        {
            if (!await Task.Run(() => Directory.Exists(directory), cancellation.Token))
                return;

            cancellation.Token.ThrowIfCancellationRequested();
            var catalog = Catalog;

            if (catalog is null)
            {
                var installation = await Task.Run(() =>
                {
                    bool found = CliInstallation.TryLocate(AppContext.BaseDirectory, out string executable, out string? error);
                    return (Found: found, Executable: executable, Error: error);
                }, cancellation.Token);

                cancellation.Token.ThrowIfCancellationRequested();

                if (!installation.Found)
                {
                    if (!IsDisposed && !Disposing && _cancellation is null && _input.Focused)
                    {
                        SetStatus("CLI unavailable", MessageSeverity.Error);
                        ShowAssistance(installation.Error!);
                    }

                    return;
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                catalog = await Task.Run(() =>
                {
                    var runner = new CliProcessRunner(installation.Executable);
                    return new CliCatalogClient(runner).ReadAsync(directory, _expectedVersion, timeout.Token);
                }, timeout.Token);
            }

            var result = await Task.Run(() => ConsoleCompletion.Complete(catalog, input, caret,
                (context, token) => ConsoleValueCompletion.Complete(context, directory, token),
                cancellation.Token), cancellation.Token);

            if (IsDisposed || Disposing || cancellation.IsCancellationRequested || _cancellation is not null ||
                _searchHistory || directory != _workingDirectory || input != _input.Text ||
                caret != _input.SelectionStart || (!_input.Focused && !_suggestions.Focused))
                return;

            Catalog = catalog;

            if (_status.Text is "CLI not checked" or "CLI unavailable")
                SetStatus("CLI " + catalog.CliVersion, MessageSeverity.Normal);

            _completedInput = input;
            _completedCaret = caret;
            _completion = result;
            PresentSuggestions(result.Suggestions, result.Assistance);
        }
        catch (OperationCanceledException)
        {
            // A newer input snapshot, shutdown, or discovery timeout invalidates this request.
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing && !cancellation.IsCancellationRequested)
                ShowAssistance("CLI assistance unavailable. Run a command to retry discovery.");
        }
        finally
        {
            _completionCancellation = null;
            _completionBusy = false;

            if (CompletionRequested && !IsDisposed && !Disposing && _cancellation is null)
                _completionTimer.Start();
        }
    }

    private void PresentSuggestions(IReadOnlyList<ConsoleSuggestion> items, string assistance)
    {
        _suggestions.BeginUpdate();

        try
        {
            _suggestions.Items.Clear();

            foreach (var item in items)
                _suggestions.Items.Add(item);

            _suggestions.Visible = items.Count > 0;

            if (items.Count > 0)
            {
                int itemHeight = Math.Max(1, _suggestions.ItemHeight);
                int maximumHeight = ToolbarSizing.Pixels(100, _suggestions.DeviceDpi);
                int rows = Math.Clamp(Height / 3 / itemHeight, 2, Math.Max(2, maximumHeight / itemHeight));
                int chrome = 2 * SystemInformation.Border3DSize.Height;
                _suggestions.Height = Math.Min(rows, items.Count) * itemHeight + chrome + SystemInformation.HorizontalScrollBarHeight;
                _suggestions.SelectedIndex = 0;
            }
        }
        finally
        {
            _suggestions.EndUpdate();
        }

        ShowAssistance(assistance);
    }

    private void ShowAssistance(string message)
    {
        _assistance.Text = message;
        _assistance.Height = TextRenderer.MeasureText("Mg", _assistance.Font).Height +
                             ToolbarSizing.Pixels(4, _assistance.DeviceDpi);
        _assistance.Visible = message.Length > 0;
        _assistanceTip.SetToolTip(_assistance, message);
    }

    private void ShowSelectedDescription()
    {
        if (_suggestions.SelectedItem is ConsoleSuggestion suggestion)
            _assistanceTip.SetToolTip(_suggestions, suggestion.Description);
    }

    private void HideSuggestions()
    {
        _suggestions.Visible = false;
        _assistance.Visible = false;
        _completion = null;
    }

    private void CancelCompletionRequest()
    {
        CompletionRequested = false;
        _completionTimer.Stop();
        _completionCancellation?.Cancel();
    }

    internal void DismissCompletion()
    {
        CancelCompletionRequest();

        if (_searchHistory)
        {
            _searchHistory = false;
            SetInput(_historyDraft);
            _historyDraft = "";
        }

        HideSuggestions();
    }

    private void SetInput(string text)
    {
        _suppressCompletion = true;

        try
        {
            _input.Text = text;
            _input.SelectionStart = text.Length;
        }
        finally
        {
            _suppressCompletion = false;
        }
    }

    private void AcceptSuggestion()
    {
        if (!_suggestions.Visible || _suggestions.SelectedItem is not ConsoleSuggestion suggestion || _cancellation is not null)
            return;

        if (_searchHistory)
        {
            _searchHistory = false;
            SetInput(suggestion.Insertion);
            _historyDraft = "";
        }
        else if (_completion is { } result && _completedInput == _input.Text &&
                 _completedCaret == _input.SelectionStart)
        {
            string suffix = suggestion.AppendSpace &&
                            (result.Start + result.Length == _input.TextLength ||
                             !char.IsWhiteSpace(_input.Text[result.Start + result.Length])) ? " " : "";
            string text = _input.Text.Remove(result.Start, result.Length)
                .Insert(result.Start, suggestion.Insertion + suffix);
            SetInput(text);
            _input.SelectionStart = result.Start + suggestion.Insertion.Length + suffix.Length;
        }
        else
            return;

        HideSuggestions();
        _input.Focus();
        RequestCompletion();
    }

    internal void RecordHistory(IReadOnlyList<string> arguments)
    {
        // Only successful commands that passed the independent read-only/sensitive-option gate
        // are recorded. Never persist command history to disk.
        string command = string.Join(' ', arguments.Select(ConsoleCompletion.Quote));
        _history.Remove(command);
        _history.Insert(0, command);

        if (_history.Count > 100)
            _history.RemoveAt(_history.Count - 1);

        _historyIndex = -1;
        _historyDraft = "";
    }

    internal void BrowseHistory(int direction)
    {
        if (_searchHistory || _history.Count == 0)
            return;

        CancelCompletionRequest();

        if (_historyIndex == -1)
            _historyDraft = _input.Text;

        _historyIndex = Math.Clamp(_historyIndex + direction, -1, _history.Count - 1);
        SetInput(_historyIndex < 0 ? _historyDraft : _history[_historyIndex]);
        HideSuggestions();

        if (_historyIndex < 0)
            _historyDraft = "";
    }

    internal void BeginHistorySearch()
    {
        if (_cancellation is not null)
            return;

        DismissCompletion();
        _historyDraft = _input.Text;
        _searchHistory = true;
        SetInput("");
        _input.Focus();
        ShowHistoryMatches();
    }

    private void ShowHistoryMatches()
    {
        var matches = _history.Where(h => h.Contains(_input.Text, StringComparison.OrdinalIgnoreCase))
            .Select(h => new ConsoleSuggestion(h, "Session history", h)).ToArray();
        PresentSuggestions(matches, "Search history: type to filter, Enter or Tab to recall, Esc to restore draft.");
    }

    private bool HandleCompletionKey(Keys keyData)
    {
        if (_cancellation is not null || (!_input.Focused && !_suggestions.Focused))
            return false;

        switch (keyData)
        {
            case Keys.Control | Keys.Space:
                RequestCompletion();
                return true;
            case Keys.Control | Keys.R:
                BeginHistorySearch();
                return true;
            case Keys.F1:
                string help = Catalog is { } catalog ? ConsoleCompletion.HelpCommand(catalog, _input.Text) : "help";
                DismissCompletion();
                Start(ConsoleCommandInput.Parse(help), preserveInput: true);
                return true;
            case Keys.Escape:
                DismissCompletion();
                return true;
            case Keys.Tab when _suggestions.Visible && _suggestions.Items.Count > 0:
                AcceptSuggestion();
                return true;
            case Keys.Enter when _searchHistory:
                AcceptSuggestion();
                return true;
            case Keys.Up:
            case Keys.Down:
                int direction = keyData == Keys.Up ? -1 : 1;

                if (_suggestions.Visible && _suggestions.Items.Count > 0)
                    _suggestions.SelectedIndex = Math.Clamp(_suggestions.SelectedIndex + direction, 0, _suggestions.Items.Count - 1);
                else if (!_searchHistory)
                    BrowseHistory(-direction);

                return true;
            case Keys.Left:
            case Keys.Right:
            case Keys.Home:
            case Keys.End:
                RequestCompletion();
                return false;
            default:
                return false;
        }
    }

    private void DisposeCompletion()
    {
        CompletionRequested = false;
        _completionCancellation?.Cancel();
        _completionTimer.Dispose();
        _assistanceTip.Dispose();
        _history.Clear();
        _historyDraft = "";
    }
}
