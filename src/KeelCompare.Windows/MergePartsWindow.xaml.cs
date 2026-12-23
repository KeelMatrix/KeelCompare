using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MergePartsWindow : Window
{
    private readonly LineAlignment _alignment;
    private readonly int _changeIndex;
    private CancellationTokenSource? _pending;
    private MergeParts? _plan;
    private bool _closed;

    internal MergePartsWindow(LineAlignment alignment, int changeIndex, PreviewPalette palette, ResourceDictionary? theme)
    {
        _alignment = alignment;
        _changeIndex = changeIndex;
        InitializeComponent();
        if (theme is not null)
            Resources.MergedDictionaries.Add(theme);
        palette.Apply(Resources);
        GranularityCombo.ItemsSource = Enum.GetValues<MergeGranularity>();
        GranularityCombo.SelectedItem = MergeGranularity.Lines;
    }

    internal (MergeParts Plan, int PartIndex, ComparisonSide Destination)? Selection { get; private set; }
    internal Task PendingParts { get; private set; } = Task.CompletedTask;

    private void OnGranularityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GranularityCombo.SelectedItem is MergeGranularity granularity)
            PendingParts = LoadPartsAsync(granularity);
    }

    private async Task LoadPartsAsync(MergeGranularity granularity)
    {
        _pending?.Cancel();
        using var cancellation = new CancellationTokenSource();
        _pending = cancellation;
        _plan = null;
        PartsList.ItemsSource = null;
        UpdateButtons();
        SetStatus("Finding changed parts…");
        try
        {
            var plan = await Task.Run(() => MergeParts.Create(_alignment, _changeIndex, granularity, cancellation.Token),
                cancellation.Token);
            if (_closed || cancellation.IsCancellationRequested)
                return;
            _plan = plan;
            // Virtualized list: generate a preview only when WPF requests the row.
            PartsList.ItemsSource = new PartList(plan);
            if (plan.Parts.Length > 0)
                PartsList.SelectedIndex = 0;
            SetStatus(plan.Parts.Length switch
            {
                0 => "No changed parts for this granularity.",
                1 => "1 changed part. Choose the destination.",
                _ => $"{plan.Parts.Length:N0} changed parts. Select one and choose the destination."
            });
            UpdateButtons();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_closed && !cancellation.IsCancellationRequested)
            {
                System.Diagnostics.Trace.TraceWarning("Could not prepare merge parts: {0}", ex.Message);
                SetStatus("Could not prepare the changed parts. Try another granularity.");
            }
        }
        finally
        {
            if (ReferenceEquals(_pending, cancellation))
                _pending = null;
        }
    }

    private void OnPartSelected(object sender, SelectionChangedEventArgs e) => UpdateButtons();
    private void UpdateButtons()
    {
        if (CopyLeftButton is null || CopyRightButton is null)
            return;
        bool selected = _plan is not null && PartsList.SelectedIndex >= 0;
        CopyLeftButton.IsEnabled = CopyRightButton.IsEnabled = selected;
        var ranges = selected ? _plan!.Parts[PartsList.SelectedIndex].Ranges : default;
        CopyLeftButton.Content = selected && ranges.Right.Length == 0 ? "Remove left part" : "← Copy to left";
        CopyRightButton.Content = selected && ranges.Left.Length == 0 ? "Remove right part" : "Copy to right →";
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnCopyLeft(object sender, RoutedEventArgs e) => Accept(ComparisonSide.Left);
    private void OnCopyRight(object sender, RoutedEventArgs e) => Accept(ComparisonSide.Right);

    private void Accept(ComparisonSide destination)
    {
        if (_plan is { } plan && PartsList.SelectedIndex >= 0)
        {
            Selection = (plan, PartsList.SelectedIndex, destination);
            DialogResult = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _pending?.Cancel();
        base.OnClosed(e);
    }

    private sealed class PartList(MergeParts plan) : System.Collections.IList
    {
        public int Count => plan.Parts.Length;
        public object? this[int index] { get => new PartDisplay(plan, index); set => throw new NotSupportedException(); }
        public bool IsReadOnly => true;
        public bool IsFixedSize => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public int IndexOf(object? value) => value is PartDisplay part && ReferenceEquals(part.Plan, plan) ? part.Index : -1;
        public bool Contains(object? value) => IndexOf(value) >= 0;
        public System.Collections.IEnumerator GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
                yield return this[i];
        }
        public void CopyTo(Array array, int index)
        {
            for (int i = 0; i < Count; i++)
                array.SetValue(this[i], index + i);
        }
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }

    private sealed record PartDisplay(MergeParts Plan, int Index)
    {
        private KeelCompare.Core.TextChange Ranges => Plan.Parts[Index].Ranges;
        public string LeftLocation => Location(Plan.Alignment.Left, Ranges.Left);
        public string RightLocation => Location(Plan.Alignment.Right, Ranges.Right);
        public string LeftPreview => Preview(Plan.Alignment.Left, Ranges.Left);
        public string RightPreview => Preview(Plan.Alignment.Right, Ranges.Right);
        public string AccessibleName => $"Left {LeftLocation} {LeftPreview}. Right {RightLocation} {RightPreview}";

        private static string Location(TextLineIndex index, TextRange range)
        {
            int line = index.FindLine(range.Start);
            string location = line < index.Lines.Length
                ? $"Line {line + 1:N0}, column {range.Start - index.Lines[line].Start + 1:N0}"
                : "End of text";
            return range.Length == 0 ? $"Gap · {location}" : location;
        }

        private string Preview(TextLineIndex index, TextRange range)
        {
            if (range.Length == 0)
                return "(no text)";
            var line = index.Lines[index.FindLine(range.Start)];
            bool showEnding = Plan.Granularity == MergeGranularity.Lines || range == line.Ending;
            int bodyLength = showEnding ? range.Length - line.Ending.Length : range.Length;
            int length = Math.Min(bodyLength, 240);
            if (length < bodyLength && char.IsHighSurrogate(index.Text[range.Start + length - 1]))
                length--;
            string preview = index.Text.Substring(range.Start, length).Replace("\t", "→").Replace(" ", "·");
            if (length < bodyLength)
                preview += "…";
            if (showEnding)
                preview += (length > 0 ? " " : "") + $"[{ComparisonReport.EndingLabel(index, line)}]";
            return preview;
        }
    }
}
