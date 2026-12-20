using System.IO;
using System.Windows;
using System.Windows.Controls;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private readonly RecentPairs _recentPairs;

    private void InitializeRecentPairs()
    {
        _files.PairAccessed += OnPairAccessed;
        RecentPairsMenu.SubmenuOpened += (_, e) =>
        {
            if (ReferenceEquals(e.Source, RecentPairsMenu))
            {
                _recentPairs.Reload();
                RefreshRecentPairs();
            }
        };
        RefreshRecentPairs();
    }

    private void OnPairAccessed(RecentComparisonPair pair)
    {
        if (!_recentPairs.TryRecord(pair))
            _fileInteraction.ShowError("Could not save the recent file pair.");
        RefreshRecentPairs();
    }

    private void OnRememberPairs(object sender, RoutedEventArgs e) => SetRememberPairs(RememberPairsMenu.IsChecked);

    internal bool SetRememberPairs(bool remember)
    {
        var current = _workspace.LeftDocument.Path is { } left && _workspace.RightDocument.Path is { } right
            ? new RecentComparisonPair(left, right) : null;
        bool saved = _recentPairs.TrySetRemember(remember, current);
        if (!saved)
            _fileInteraction.ShowError("Could not update recent-pair history.");
        RefreshRecentPairs();
        return saved;
    }

    private void OnClearPairs(object sender, RoutedEventArgs e)
    {
        if (!_recentPairs.TryClear())
            _fileInteraction.ShowError("Could not clear recent-pair history.");
        RefreshRecentPairs();
    }

    private void RefreshRecentPairs()
    {
        RememberPairsMenu.IsChecked = _recentPairs.Remember;
        ClearPairsMenu.IsEnabled = _recentPairs.Pairs.Length > 0;
        while (RecentPairsMenu.Items.Count > 3)
            RecentPairsMenu.Items.RemoveAt(3);

        if (_recentPairs.Pairs.IsEmpty)
        {
            RecentPairsMenu.Items.Add(new MenuItem
            {
                Header = _recentPairs.Remember ? "No recent pairs" : "History is off", IsEnabled = false
            });
            return;
        }
        foreach (var pair in _recentPairs.Pairs)
        {
            var item = new MenuItem
            {
                Header = new TextBlock
                {
                    Text = $"{Path.GetFileName(pair.LeftPath)} ↔ {Path.GetFileName(pair.RightPath)}",
                    MaxWidth = 430, TextTrimming = TextTrimming.CharacterEllipsis
                },
                ToolTip = $"Left: {pair.LeftPath}\nRight: {pair.RightPath}"
            };
            System.Windows.Automation.AutomationProperties.SetName(item, $"Left {pair.LeftPath}, right {pair.RightPath}");
            item.Click += async (_, _) => await ReopenRecentPairAsync(pair);
            RecentPairsMenu.Items.Add(item);
        }
    }

    internal async Task<bool> ReopenRecentPairAsync(RecentComparisonPair pair)
    {
        bool opened = await _files.ReopenPairAsync(pair);
        if (opened && !_closed)
            FocusPane(_activeSide);
        return opened;
    }
}
