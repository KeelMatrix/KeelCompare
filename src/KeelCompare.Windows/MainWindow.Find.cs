using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private bool _updatingFind;
    private bool _applyingReplacement;
    private bool _replacing;
    private string _lastFindStatus = string.Empty;
    private string _lastFindCount = string.Empty;
    private CancellationTokenSource? _findWork;
    private SearchSession? _findSession;
    private ComparisonEditor? _findSessionEditor;
    private (ComparisonEditor Editor, TextRange Range)? _lastFindMatch;

    private ComparisonEditor FindEditor => FindSideCombo.SelectedIndex == 1 ? RightEditor : LeftEditor;
    private bool IsFindOpen => FindBar.Visibility == Visibility.Visible;
    private SearchQuery FindQuery => new(FindTextBox.Text, FindCaseCheck.IsChecked == true, FindRegexCheck.IsChecked == true);
    internal Task PendingFindSearch { get; private set; } = Task.CompletedTask;

    private void OnFind(object sender, RoutedEventArgs e) => OpenFind(_activeSide);
    private void OnFindLeft(object sender, RoutedEventArgs e) => OpenFind(ComparisonSide.Left);
    private void OnFindRight(object sender, RoutedEventArgs e) => OpenFind(ComparisonSide.Right);
    private void OnReplace(object sender, RoutedEventArgs e) => OpenFind(_activeSide, replace: true);
    private void OnFindNext(object sender, RoutedEventArgs e) => ContinueFind(true);
    private void OnFindPrevious(object sender, RoutedEventArgs e) => ContinueFind(false);
    private void OnCloseFind(object sender, RoutedEventArgs e) => CloseFind(true);
    private async void OnReplaceCurrent(object sender, RoutedEventArgs e) => await ReplaceMatchesAsync(false);
    private async void OnReplaceAll(object sender, RoutedEventArgs e) => await ReplaceMatchesAsync(true);

    private void OpenFind(ComparisonSide side, bool selectQuery = true, bool replace = false)
    {
        bool wasOpen = IsFindOpen;
        bool changedSide = FindSideCombo.SelectedIndex != (side == ComparisonSide.Left ? 0 : 1);
        if (changedSide)
            ClearFindSelection();
        if (_reviewMode)
            SetAlignedView(false);

        _updatingFind = true;
        try
        {
            FindSideCombo.SelectedIndex = side == ComparisonSide.Left ? 0 : 1;
            _activeSide = side;
            var editor = FindEditor;
            if (selectQuery && !wasOpen && editor.SelectionLength is > 0 and <= 1024 &&
                editor.SelectedText.IndexOfAny(['\r', '\n', '\u0085', '\u2028', '\u2029']) < 0)
            {
                FindTextBox.Text = FindRegexCheck.IsChecked == true ? Regex.Escape(editor.SelectedText) : editor.SelectedText;
            }
            FindBar.Visibility = Visibility.Visible;
            FindReplaceToggle.IsChecked = replace;
        }
        finally { _updatingFind = false; }

        if (selectQuery)
        {
            if (!wasOpen || changedSide)
                RequestFind(navigate: true);
            if (replace && wasOpen)
                ReplacementTextBox.Focus();
            else
            {
                FindTextBox.Focus();
                FindTextBox.SelectAll();
            }
        }
    }

    private void CloseFind(bool restoreFocus)
    {
        if (!IsFindOpen)
            return;
        CancelFindWork();
        FindBar.Visibility = Visibility.Collapsed;
        if (restoreFocus)
            FindEditor.TextArea.Focus();
    }

    private void OnFindSideChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_viewsInitialized || _updatingFind || !IsFindOpen)
            return;
        ClearFindSelection();
        _activeSide = FindSideCombo.SelectedIndex == 1 ? ComparisonSide.Right : ComparisonSide.Left;
        RequestFind(navigate: true);
    }

    private void OnFindQueryChanged(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized && !_updatingFind && IsFindOpen)
            RequestFind(navigate: true);
    }

    private void OnFindDocumentChanged(object? sender, EventArgs e)
    {
        if (_lastFindMatch is { } match && ReferenceEquals(sender, match.Editor))
            _lastFindMatch = null;
        if (ReferenceEquals(sender, _findSessionEditor))
        {
            _findSession = null;
            _findSessionEditor = null;
        }
        if (IsFindOpen && ReferenceEquals(sender, FindEditor) && !_applyingReplacement)
            RequestFind(navigate: false);
    }

    private void ContinueFind(bool forward)
    {
        if (!IsFindOpen)
        {
            OpenFind(_activeSide, selectQuery: false);
            if (FindTextBox.Text.Length == 0)
                FindTextBox.Focus();
        }
        RequestFind(navigate: true, forward, advance: true);
    }

    private void RequestFind(bool navigate, bool forward = true, bool advance = false, int? boundary = null,
        string? completionMessage = null)
    {
        CancelFindWork();
        var editor = FindEditor;
        var query = FindQuery;
        if (query.Pattern.Length == 0)
        {
            _findSession = null;
            _findSessionEditor = null;
            ClearFindSelection();
            SetFindCount(string.Empty);
            SetFindStatus("Enter search text");
            UpdateFindButtons();
            PendingFindSearch = Task.CompletedTask;
            return;
        }

        if (_findSession is { } existing && _findSessionEditor == editor && existing.Query == query)
        {
            FinishFind(existing, editor, navigate, forward, advance, boundary, completionMessage);
            PendingFindSearch = Task.CompletedTask;
            return;
        }

        _findSession = null;
        _findSessionEditor = null;
        SetFindCount(string.Empty);
        SetFindStatus("Searching…");
        UpdateFindButtons();
        PendingFindSearch = LoadSearchAsync(editor, query, navigate, forward, advance, boundary, completionMessage);
    }

    private async Task LoadSearchAsync(ComparisonEditor editor, SearchQuery query, bool navigate, bool forward, bool advance,
        int? boundary, string? completionMessage)
    {
        using var cancellation = new CancellationTokenSource();
        _findWork = cancellation;
        string text = editor.Text;
        try
        {
            var session = await Task.Run(() => SearchSession.Create(text, query, cancellation.Token), cancellation.Token);
            if (!IsCurrentFindWork(cancellation))
                return;
            _findSession = session;
            _findSessionEditor = editor;
            FinishFind(session, editor, navigate, forward, advance, boundary, completionMessage);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsCurrentFindWork(cancellation))
            {
                ClearFindSelection();
                SetFindCount(string.Empty);
                ReportFindError(ex);
            }
        }
        finally
        {
            if (ReferenceEquals(_findWork, cancellation))
            {
                _findWork = null;
                UpdateFindButtons();
            }
        }
    }

    private void FinishFind(SearchSession session, ComparisonEditor editor, bool navigate, bool forward, bool advance,
        int? boundary, string? completionMessage)
    {
        if (session.Matches.IsEmpty)
        {
            ClearFindSelection();
            SetFindCount("0 matches");
            SetFindStatus(completionMessage ?? "No matches");
        }
        else if (navigate)
        {
            int start = boundary ?? editor.SelectionStart;
            if (advance && forward && CurrentMatchIndex(session, editor) >= 0)
                start++;
            var match = session.Find(start, forward)!.Value;
            var range = session.Matches[match.Index];
            _pendingReveal = null;
            WithoutScrollLink(() => editor.SelectMatch(range));
            _lastFindMatch = (editor, range);
            SetFindCount($"{match.Index + 1:N0} of {session.Matches.Length:N0} matches");
            SetFindStatus(completionMessage ?? (match.Wrapped ? "Match (wrapped)" : "Match found"));
        }
        else
        {
            SetFindCount(session.Matches.Length == 1 ? "1 match" : $"{session.Matches.Length:N0} matches");
            SetFindStatus(completionMessage ?? "Press F3 to find");
        }
        UpdateFindButtons();
    }

    private int CurrentMatchIndex(SearchSession session, ComparisonEditor editor)
    {
        var range = new TextRange(editor.SelectionStart, editor.SelectionLength);
        if (range.Length == 0 && (_lastFindMatch is not { } last || last.Editor != editor || last.Range != range))
            return -1;
        return session.IndexOf(range);
    }

    internal async Task<bool> ReplaceMatchesAsync(bool all)
    {
        if (_findSession is not { Matches.Length: > 0 } session || _findSessionEditor != FindEditor ||
            _replacing || _files.IsBusy || !IsFindOpen)
            return false;

        CancelFindWork();
        using var cancellation = new CancellationTokenSource();
        _findWork = cancellation;
        _replacing = true;
        UpdateFindButtons();
        SetFindStatus(all ? "Replacing all matches…" : "Replacing match…");

        var editor = FindEditor;
        string replacement = ReplacementTextBox.Text;
        int index = CurrentMatchIndex(session, editor);
        if (index < 0)
            index = session.Find(editor.SelectionStart, true)!.Value.Index;
        try
        {
            var result = await Task.Run(() => all ? session.ReplaceAll(replacement, cancellation.Token)
                : session.ReplaceOne(index, replacement, cancellation.Token), cancellation.Token);
            if (!IsCurrentFindWork(cancellation) || _files.IsBusy || !ReferenceEquals(_findSession, session))
                return false;

            var original = session.Matches[index];
            _applyingReplacement = true;
            try
            {
                _pendingReveal = null;
                if (result.Edit is { } edit)
                {
                    if (all)
                        editor.ReplaceContents(edit.Replacement);
                    else
                        editor.ApplyEdit(edit);
                }
            }
            finally { _applyingReplacement = false; }

            int? next = all ? null
                : original.Start + (result.Edit?.Replacement.Length ?? original.Length) + (original.Length == 0 ? 1 : 0);
            _findSession = null;
            _findSessionEditor = null;
            _lastFindMatch = null;
            _findWork = null;
            _replacing = false;
            RequestFind(navigate: !all, boundary: next,
                completionMessage: $"Replaced {result.Count:N0} {(result.Count == 1 ? "match" : "matches")}");
            await PendingFindSearch;
            return true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            if (IsCurrentFindWork(cancellation))
                ReportFindError(ex);
            return false;
        }
        finally
        {
            if (ReferenceEquals(_findWork, cancellation))
            {
                _findWork = null;
                _replacing = false;
                UpdateFindButtons();
            }
        }
    }

    private bool IsCurrentFindWork(CancellationTokenSource source) =>
        !_closed && IsFindOpen && !source.IsCancellationRequested && ReferenceEquals(_findWork, source);

    private void CancelFindWork()
    {
        _findWork?.Cancel();
        _findWork = null;
        _replacing = false;
    }

    private void UpdateFindButtons()
    {
        bool hasMatches = _findSession is { Matches.Length: > 0 };
        FindPreviousButton.IsEnabled = FindNextButton.IsEnabled = hasMatches && !_replacing;
        ReplaceCurrentButton.IsEnabled = ReplaceAllButton.IsEnabled = hasMatches && !_replacing;
        ReplacementTextBox.IsEnabled = !_replacing;
    }

    private void ReportFindError(Exception error)
    {
        string message = error switch
        {
            RegexMatchTimeoutException => "Regular expression timed out",
            RegexParseException => "Invalid regular expression",
            TimeoutException or InvalidOperationException => error.Message,
            ArgumentException => "Invalid replacement text",
            _ => "Find or replace failed"
        };
        SetFindStatus(message, error.Message);
    }

    private void ClearFindSelection()
    {
        if (_lastFindMatch is { } match && match.Editor.SelectionStart == match.Range.Start &&
            match.Editor.SelectionLength == match.Range.Length)
            match.Editor.TextArea.ClearSelection();
        _lastFindMatch = null;
    }

    private void SetFindCount(string text)
    {
        FindCountText.Text = text;
        AnnounceChange(FindCountText, text, ref _lastFindCount);
    }

    private void SetFindStatus(string text, string? detail = null)
    {
        FindStatus.Text = text;
        FindStatus.ToolTip = detail ?? text;
        AutomationProperties.SetHelpText(FindStatus, detail ?? text);
        AnnounceChange(FindStatus, text, ref _lastFindStatus);
    }

    private bool HandleFindShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
            OpenFind(_activeSide);
        else if (key == Key.H && modifiers == ModifierKeys.Control)
            OpenFind(_activeSide, replace: true);
        else if (key == Key.F3 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
            ContinueFind(modifiers == ModifierKeys.None);
        else if (IsFindOpen && key == Key.Escape && modifiers == ModifierKeys.None)
            CloseFind(true);
        else if (IsFindOpen && FindTextBox.IsKeyboardFocusWithin && key == Key.Enter && modifiers is ModifierKeys.None or ModifierKeys.Shift)
            ContinueFind(modifiers == ModifierKeys.None);
        else if (IsFindOpen && ReplacementTextBox.IsKeyboardFocusWithin && key == Key.Enter && modifiers == ModifierKeys.None)
            _ = ReplaceMatchesAsync(false);
        else
            return false;
        return true;
    }
}
