using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Windows.Tests;

public class PreviewTests
{
    [Fact]
    public Task ClipboardCommandsPreserveMixedEndingsAndAreUndoable() => RunStaAsync(async () =>
    {
        const string text = "a\r\nb\nc\rd\t👩‍💻\u2028";
        string clipboard = text;
        var editor = new ComparisonEditor(() => clipboard, value => clipboard = value);
        editor.Measure(new Size(500, 400));
        editor.Arrange(new Rect(0, 0, 500, 400));
        editor.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        Assert.True(ApplicationCommands.Paste.CanExecute(null, editor.TextArea));
        ApplicationCommands.Paste.Execute(null, editor.TextArea);
        Assert.Equal(text, editor.Text);
        Assert.Equal(0, editor.SelectionLength);
        Assert.Equal(text.Length, editor.CaretOffset);
        Assert.True(editor.CanUndo);
        editor.Undo();
        Assert.Empty(editor.Text);
        editor.Redo();
        Assert.Equal(text, editor.Text);

        editor.SelectAll();
        clipboard = string.Empty;
        ApplicationCommands.Copy.Execute(null, editor.TextArea);
        Assert.Equal(text, clipboard);
        ApplicationCommands.Cut.Execute(null, editor.TextArea);
        Assert.Empty(editor.Text);
        Assert.Equal(text, clipboard);
        editor.Undo();
        Assert.Equal(text, editor.Text);
    });

    [Fact]
    public Task PreviewBindsManualComparisonAndFilters() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            Assert.True(window.LeftEditor.ShowLineNumbers);
            Assert.Empty(window.LeftEditor.Text);
            Assert.Empty(window.RightEditor.Text);

            window.LiveComparisonCheck.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            window.LeftEditor.InsertPlainText("Case");
            window.RightEditor.InsertPlainText("case");
            Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
            Click(window.CompareButton);
            await workspace.PendingComparison;
            Assert.Equal(ComparisonStatus.Different, workspace.Result!.Status);
            Assert.Equal("1 changed block", window.ComparisonStatusText.Text);

            window.IgnoreCaseCheck.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Assert.Null(workspace.Result);
            Click(window.CompareButton);
            await workspace.PendingComparison;
            Assert.Equal(ComparisonStatus.EqualWithFilters, workspace.Result!.Status);
            Assert.Equal("Equal with active filters", window.ComparisonStatusText.Text);

            Click(window.ResetFiltersButton);
            Assert.False(workspace.IgnoreCase);
            Assert.Equal(false, window.IgnoreCaseCheck.IsChecked);
            Assert.Equal("Case", window.LeftEditor.Text);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task NavigationRendersDifferencesAndBulkEditsKeepUndoHistory() => RunStaAsync(async () =>
    {
        const string left = "Meeting notes\r\nShip the colour update on Monday.\r\nKeep existing settings.\r\nRemove this sentence.\r\nEnd.\r\n";
        const string right = "Meeting notes\r\nShip the color update on Friday.\r\nKeep existing settings.\r\nEnd.\r\nAdd a follow-up reminder.\r\n";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            await workspace.PendingDetails;
            Assert.Equal(new ChangeCounts(1, 1, 1), workspace.Counts);
            Assert.Equal(new[] { 0, 1, 2 }, workspace.InlineDetails.Keys.Order());
            Assert.True(window.NextButton.IsEnabled);
            Assert.True(window.UndoLeftButton.IsEnabled);
            Assert.True(window.UndoRightButton.IsEnabled);

            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.Equal(0, workspace.SelectedChangeIndex);
            Assert.NotNull(workspace.SelectedDetails);
            Assert.Equal(left, window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            Assert.False(window.PreviousButton.IsEnabled);

            var bitmap = Render(window);
            SavePreviewIfRequested(bitmap);
            Assert.True(ContainsColor(bitmap, 255, 235, 237), "Left change background was not rendered.");
            Assert.True(ContainsColor(bitmap, 229, 246, 234), "Right change background was not rendered.");
            Assert.True(ContainsColor(bitmap, 249, 180, 185), "Selected word changes were not rendered.");

            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            Assert.Equal(1, workspace.SelectedChangeIndex);
            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.Shift));
            await workspace.PendingDetails;
            Assert.Equal(0, workspace.SelectedChangeIndex);

            Click(window.SwapButton);
            Assert.Equal(right, window.LeftEditor.Text);
            Assert.Equal(left, window.RightEditor.Text);
            Execute(window.UndoLeftButton);
            Execute(window.UndoRightButton);
            Assert.Equal(left, window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            await LayoutAsync(window);
            Assert.True(window.RedoLeftButton.IsEnabled);
            Execute(window.RedoLeftButton);
            Assert.Equal(right, window.LeftEditor.Text);
            Execute(window.UndoLeftButton);

            Click(window.ClearLeftButton);
            Assert.Empty(window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            window.LeftEditor.Undo();
            Assert.Equal(left, window.LeftEditor.Text);
            await workspace.PendingComparison;
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task NavigationScrollsBothPanesToTheirOwnOriginalOffsets() => RunStaAsync(async () =>
    {
        string prefix = string.Concat(Enumerable.Range(0, 240).Select(line => $"Line {line}\r\n"));
        string longPrefix = string.Concat(Enumerable.Repeat("same ", 100));
        string left = prefix + longPrefix + "old";
        string right = "extra\r\n" + prefix + longPrefix + "new";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);

            Assert.Equal(2, workspace.ChangeCount);
            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            await workspace.PendingDetails;
            await LayoutAsync(window);

            var block = workspace.SelectedChange!.Value;
            Assert.True(window.LeftEditor.VerticalOffset > 0);
            Assert.True(window.RightEditor.VerticalOffset > 0);
            Assert.True(window.LeftEditor.HorizontalOffset > 0);
            Assert.True(window.RightEditor.HorizontalOffset > 0);
            AssertVisible(window.LeftEditor, block.Left.Text.Start);
            AssertVisible(window.RightEditor, block.Right.Text.Start);
            Assert.Equal(left, window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);

            // Editing in manual mode immediately removes the old result from both views.
            workspace.LiveComparison = false;
            window.RightEditor.Document.Insert(0, "new input\r\n");
            await LayoutAsync(window);
            var cleared = Render(window);
            Assert.False(ContainsColor(cleared, 255, 235, 237));
            Assert.False(ContainsColor(cleared, 229, 246, 234));
            Assert.Null(workspace.Result);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task AlignedReviewShowsGapsAndCopiesSelectedChangeInEitherDirection() => RunStaAsync(async () =>
    {
        const string left = "Title\u2028left colour\ncommon\nend\n";
        const string right = "Title\u2028right color\ncommon\nadded\nend\n";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            window.SetAlignedView(true);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);

            Assert.Equal(5, window.ReviewList.Items.Count);
            Assert.Equal(Visibility.Visible, window.ReviewSurface.Visibility);
            Assert.Equal(Visibility.Collapsed, window.EditorSurface.Visibility);
            Assert.Equal(-1, workspace.Alignment!.Rows[3].LeftLine);
            Assert.Equal(3, workspace.Alignment.Rows[3].RightLine);
            Assert.Equal(new[] { 0, 1 }, workspace.InlineDetails.Keys.Order());

            var bitmap = Render(window);
            Assert.True(ContainsColor(bitmap, 255, 235, 237));
            Assert.True(ContainsColor(bitmap, 229, 246, 234));
            Assert.True(ContainsColor(bitmap, 249, 180, 185));
            SavePreviewIfRequested(bitmap, "KEELCOMPARE_ALIGNED_PREVIEW_PATH");

            window.ReviewList.SelectedIndex = 1;
            await workspace.PendingDetails;
            Assert.Equal(0, workspace.SelectedChangeIndex);
            Assert.True(window.CopyToLeftButton.IsEnabled);
            Click(window.CopyToLeftButton);
            await workspace.PendingComparison;
            Assert.Equal("Title\u2028right color\ncommon\nend\n", window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            Assert.Equal(1, workspace.ChangeCount);
            window.LeftEditor.Undo();
            await workspace.PendingComparison;
            Assert.Equal(left, window.LeftEditor.Text);

            window.SetAlignedView(false);
            await LayoutAsync(window);
            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            await workspace.PendingDetails;
            Click(window.CopyToRightButton);
            await workspace.PendingComparison;
            Assert.Equal("Title\u2028left colour\ncommon\nadded\nend\n", window.RightEditor.Text);
            window.RightEditor.Undo();
            await workspace.PendingComparison;
            Assert.Equal(right, window.RightEditor.Text);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ScrollLinkUsesAlignedRowsAndCanBeUnlocked() => RunStaAsync(async () =>
    {
        string left = string.Concat(Enumerable.Range(0, 400).Select(i => $"row {i}\n"));
        string right = string.Concat(Enumerable.Range(0, 80).Select(i => $"inserted {i}\n")) + left;
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            var alignment = workspace.Alignment!;

            window.LeftEditor.ScrollToTopPosition(alignment.Left.Lines[100].Start);
            await LayoutAsync(window);
            Assert.True(window.RightEditor.TryGetTopPosition(out int rightOffset, out double rightWithin));
            window.LeftEditor.TryGetTopPosition(out int sourceOffset, out double sourceWithin);
            Assert.True(alignment.Right.Lines[180].Start == rightOffset,
                $"Source {sourceOffset}/{sourceWithin}, expected {alignment.Right.Lines[180].Start}, actual {rightOffset}/{rightWithin}, Y {window.RightEditor.VerticalOffset}");

            window.RightEditor.ScrollToTopPosition(alignment.Right.Lines[260].Start);
            await LayoutAsync(window);
            Assert.True(window.LeftEditor.TryGetTopPosition(out int leftOffset, out _));
            Assert.Equal(alignment.Left.Lines[180].Start, leftOffset);

            window.LinkScrollingCheck.IsChecked = false;
            double previous = window.RightEditor.VerticalOffset;
            window.LeftEditor.ScrollToTopPosition(alignment.Left.Lines[50].Start);
            await LayoutAsync(window);
            Assert.Equal(previous, window.RightEditor.VerticalOffset);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ReviewVirtualizesLargeInputsAndUpdatesCharacterHighlights() => RunStaAsync(async () =>
    {
        string prefix = string.Concat(Enumerable.Range(0, 10_000).Select(i => $"row {i}\n"));
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace);
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(prefix + "colour");
            window.RightEditor.InsertPlainText(prefix + "color");
            await workspace.PendingComparison;
            await LayoutAsync(window);
            window.SetAlignedView(true);
            await LayoutAsync(window);
            Assert.Equal(10_001, window.ReviewList.Items.Count);
            // Only a viewport's rows should have WPF containers.
            Assert.Null(window.ReviewList.ItemContainerGenerator.ContainerFromIndex(5_000));

            window.ReviewList.RevealRow(10_000);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.NotNull(window.ReviewList.ItemContainerGenerator.ContainerFromIndex(10_000));
            Assert.Contains(0, workspace.InlineDetails.Keys);
            Assert.Equal(-1, workspace.SelectedChangeIndex);

            window.HighlightModeCombo.SetCurrentValue(Selector.SelectedItemProperty, InlineDetailLevel.Characters);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            var detail = Assert.Single(workspace.InlineDetails[0]);
            Assert.Equal("u", leftSlice(detail));
            Assert.Equal(0, detail.Right.Length);
            Assert.True(ContainsColor(Render(window), 249, 180, 185));

            string leftSlice(KeelCompare.Core.TextChange change) =>
                workspace.Inputs.LeftText.Substring(change.Left.Start, change.Left.Length);
        }
        finally
        {
            window.Close();
        }
    });

    private static void AssertVisible(ComparisonEditor editor, int offset)
    {
        var line = editor.Document.GetLineByOffset(offset);
        Assert.Contains(editor.TextArea.TextView.VisualLines,
            visual => visual.FirstDocumentLine.LineNumber <= line.LineNumber &&
                      visual.LastDocumentLine.LineNumber >= line.LineNumber);
    }

    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    }

    private static void Execute(Button button)
    {
        Assert.True(button.IsEnabled);
        var command = Assert.IsType<RoutedUICommand>(button.Command);
        Assert.NotNull(button.CommandTarget);
        command.Execute(button.CommandParameter, button.CommandTarget);
    }

    private static async Task LayoutAsync(MainWindow window)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(1200, 720));
        content.Arrange(new Rect(0, 0, 1200, 720));
        content.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static RenderTargetBitmap Render(MainWindow window)
    {
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap(1200, 720, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var drawing = background.RenderOpen())
            drawing.DrawRectangle(window.Background, null, new Rect(0, 0, 1200, 720));
        bitmap.Render(background);
        bitmap.Render(content);
        return bitmap;
    }

    private static bool ContainsColor(BitmapSource bitmap, byte red, byte green, byte blue)
    {
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        for (int index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] == blue && pixels[index + 1] == green &&
                pixels[index + 2] == red && pixels[index + 3] == 255)
                return true;
        }
        return false;
    }

    private static void SavePreviewIfRequested(BitmapSource bitmap, string variable = "KEELCOMPARE_PREVIEW_PATH")
    {
        string? path = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(path))
            return;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static Task RunStaAsync(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Exception? failure = null;
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                dispatcher.BeginInvoke(async () =>
                {
                    try
                    {
                        await test();
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                    }
                });
                Dispatcher.Run();
                if (failure is { } exception)
                    completion.TrySetException(exception);
                else
                    completion.TrySetResult();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
