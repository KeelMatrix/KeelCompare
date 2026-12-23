using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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
    public Task CloseOnceRestoresBothPanesAndRemembersOnlyTheKeepChoice() => RunStaAsync(async () =>
    {
        string directory = Directory.CreateTempSubdirectory("KeelDrafts-").FullName;
        try
        {
            string path = Path.Combine(directory, "source.txt");
            await File.WriteAllTextAsync(path, "original");
            var store = new ViewPreferencesStore(Path.Combine(directory, "view.json"));
            var drafts = new DraftStore(directory);
            var interaction = new TestFileInteraction { CloseChoice = CloseDecision.AlwaysKeepDrafts };
            var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
            var window = new MainWindow(workspace, interaction, store, drafts: drafts);
            await LayoutAsync(window);
            workspace.LoadFiles(await TextFileStore.OpenAsync(path), null);
            workspace.SetTexts("modified\r\n\u2028⛵", "unsaved right");
            var snapshot = workspace.CaptureDraft();
            await CloseAndWait(window);
            Assert.Equal(1, interaction.ClosePrompts);
            Assert.Equal("original", await File.ReadAllTextAsync(path));
            string encrypted = Assert.Single(Directory.GetFiles(directory, "*.draft"));
            Assert.DoesNotContain("unsaved right", await File.ReadAllTextAsync(encrypted));
            await File.WriteAllTextAsync(path, "changed outside");

            var next = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
            var restored = new MainWindow(next, interaction, store, drafts: drafts);
            await LayoutAsync(restored);
            Assert.Equal(snapshot, next.CaptureDraft());
            Assert.Equal(snapshot.Inputs.LeftText, restored.LeftEditor.Text);
            Assert.Equal(snapshot.Inputs.RightText, restored.RightEditor.Text);
            Assert.True(next.LeftDocument.IsDirty && next.RightDocument.IsDirty);
            Assert.True(restored.KeepDraftsMenu.IsChecked);
            Assert.False(File.Exists(encrypted));
            await CloseAndWait(restored);
            Assert.Equal(1, interaction.ClosePrompts);
            Assert.Equal("changed outside", await File.ReadAllTextAsync(path));

            var last = new MainWindow(new WorkspaceViewModel(new TextComparer()), interaction, store, drafts: drafts);
            last.KeepDraftsMenu.IsChecked = false;
            interaction.CloseChoice = CloseDecision.DiscardAll;
            await CloseAndWait(last);
            Assert.Equal(2, interaction.ClosePrompts);
            Assert.Empty(Directory.GetFiles(directory, "*.draft"));
            Assert.False(store.Load().KeepDraftsOnClose);
        }
        finally { Directory.Delete(directory, true); }
    });

    private static async Task CloseAndWait(Window window)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => completion.TrySetResult();
        window.Close();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public Task DamagedDraftIsKeptAndDoesNotReplaceTheWorkspace() => RunStaAsync(async () =>
    {
        string directory = Directory.CreateTempSubdirectory("KeelDrafts-").FullName;
        try
        {
            string draft = Path.Combine(directory, "damaged.draft");
            await File.WriteAllTextAsync(draft, "invalid data");
            var workspace = new WorkspaceViewModel(new TextComparer());
            var window = new MainWindow(workspace, new TestFileInteraction(), drafts: new DraftStore(directory));
            Assert.Contains("could not", window.FileStatusText.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, window.LeftEditor.Text);
            Assert.Equal("invalid data", await File.ReadAllTextAsync(draft));
            await CloseAndWait(window);
        }
        finally { Directory.Delete(directory, true); }
    });

    [Fact]
    public Task CancelledSaveAndFailedDraftLeaveBothPanesOpen() => RunStaAsync(async () =>
    {
        string path = Path.GetTempFileName();
        try
        {
            var interaction = new TestFileInteraction { CloseChoice = CloseDecision.SaveAll };
            var workspace = new WorkspaceViewModel(new TextComparer());
            var window = new MainWindow(workspace, interaction, drafts: new DraftStore(path));
            await LayoutAsync(window);
            workspace.SetTexts("left", "right");
            window.Close();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal(1, interaction.ClosePrompts);
            Assert.True(window.IsEnabled);
            window.KeepDraftsMenu.IsChecked = true;
            window.Close();
            for (int i = 0; i < 100 && interaction.Error is null; i++)
                await Task.Delay(20);
            Assert.Contains("still open", interaction.Error);
            Assert.False(window.KeepDraftsMenu.IsChecked);
            Assert.True(window.IsEnabled);
            Assert.Equal("left", window.LeftEditor.Text);
            Assert.Equal("right", window.RightEditor.Text);
            interaction.CloseChoice = CloseDecision.DiscardAll;
            await CloseAndWait(window);
            Assert.Equal(2, interaction.ClosePrompts);
        }
        finally { File.Delete(path); }
    });

    [Fact]
    public Task ViewPreferencesRestoreAcrossWindows() => RunStaAsync(async () =>
    {
        string directory = Path.Combine(Path.GetTempPath(), $"KeelCompareView-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var store = new ViewPreferencesStore(Path.Combine(directory, "view.json"));
        try
        {
            var workspace = new WorkspaceViewModel(new TextComparer());
            var first = new MainWindow(workspace, new TestFileInteraction(), store);
            await LayoutAsync(first);
            first.WordWrapMenu.IsChecked = true;
            first.WhitespaceMenu.IsChecked = true;
            first.LinkScrollingCheck.IsChecked = false;
            first.ChangesOnlyCheck.IsChecked = true;
            first.DarkModeMenu.IsChecked = true;
            first.HighlightModeCombo.SelectedItem = InlineDetailLevel.Characters;
            first.HandleShortcut(Key.Add, ModifierKeys.Control);
            first.Close();
            var restored = new MainWindow(new WorkspaceViewModel(new TextComparer()), new TestFileInteraction(), store);
            try
            {
                await LayoutAsync(restored);
                Assert.True(restored.LeftEditor.WordWrap);
                Assert.True(restored.LeftEditor.Options.ShowSpaces);
                Assert.False(restored.LinkScrollingCheck.IsChecked);
                Assert.True(restored.ChangesOnlyCheck.IsChecked);
                Assert.True(restored.DarkModeMenu.IsChecked);
                Assert.Equal(InlineDetailLevel.Characters, restored.HighlightModeCombo.SelectedItem);
                Assert.Equal("110%", restored.ZoomLevelButton.Content);
                Assert.Empty(restored.LeftEditor.Text);
            }
            finally { restored.Close(); }
        }
        finally { Directory.Delete(directory, true); }
    });

    [Fact]
    public Task FileDropTargetsTheResizedPaneAndReviewUsesItsOwnDivider() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            window.EditorSurface.ColumnDefinitions[0].Width = new GridLength(700);
            await LayoutAsync(window);
            Assert.True(window.EditorSurface.ActualWidth / 2 < 650);
            Assert.Equal(ComparisonSide.Left, window.DropSideAt(new Point(650, 15)));
            Assert.Equal(ComparisonSide.Right, window.DropSideAt(new Point(730, 15)));
            window.EditorSurface.ColumnDefinitions[0].Width = new GridLength(360);
            await LayoutAsync(window);
            Assert.Equal(ComparisonSide.Right, window.DropSideAt(new Point(450, 15)));

            window.LeftEditor.Text = "left";
            window.RightEditor.Text = "right";
            await workspace.PendingComparison;
            window.SetAlignedView(true);
            await LayoutAsync(window);
            Assert.Equal(ComparisonSide.Left, window.DropSideAt(new Point(450, 15)));
            Assert.Equal(ComparisonSide.Right, window.DropSideAt(new Point(730, 15)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ZoomLimitsDisableBothMenuAndFooterCommands() => RunStaAsync(async () =>
    {
        var window = new MainWindow(new WorkspaceViewModel(new TextComparer()), new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            for (int i = 0; i < 15; i++) window.HandleShortcut(Key.Add, ModifierKeys.Control);
            Assert.Equal("200%", window.ZoomLevelButton.Content);
            Assert.False(window.ZoomInButton.IsEnabled);
            Assert.False(window.ZoomInMenu.IsEnabled);
            for (int i = 0; i < 15; i++) window.HandleShortcut(Key.Subtract, ModifierKeys.Control);
            Assert.Equal("70%", window.ZoomLevelButton.Content);
            Assert.False(window.ZoomOutButton.IsEnabled);
            Assert.False(window.ZoomOutMenu.IsEnabled);
            window.HandleShortcut(Key.D0, ModifierKeys.Control);
            Assert.True(window.ZoomInMenu.IsEnabled);
            Assert.True(window.ZoomOutMenu.IsEnabled);
            Assert.Equal("100%", window.ZoomLevelButton.Content);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task LiveWindowAutomationAndLargeFilesKeepChangesNavigable() => RunStaAsync(async () =>
    {
        string directory = Path.Combine(Path.GetTempPath(), $"KeelCompareLarge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction())
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            ShowInTaskbar = false, ShowActivated = false
        };
        try
        {
            string left = Path.Combine(directory, "left.txt"), right = Path.Combine(directory, "right.txt");
            await File.WriteAllLinesAsync(left, Enumerable.Range(0, 100_000).Select(i => $"Harbor manifest row {i:D6}"));
            await File.WriteAllLinesAsync(right, Enumerable.Range(0, 100_000).Select(i =>
                i is 100 or 50_000 or 99_900 ? $"Updated row {i:D6}" : $"Harbor manifest row {i:D6}"));
            window.Show();
            await LayoutAsync(window);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Assert.True(await window.Files.DropAsync([left, right], ComparisonSide.Left));
            await workspace.PendingComparison;
            await LayoutAsync(window);
            double loadMs = timer.Elapsed.TotalMilliseconds;
            Assert.Equal(3, workspace.ChangeCount);

            Assert.Equal("Left text editor", AutomationProperties.GetName(window.LeftEditor.TextArea));
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            Assert.NotEqual(IntPtr.Zero, handle);
            await Task.Run(() =>
            {
                var root = AutomationElement.FromHandle(handle);
                var toggle = root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, "Aligned review"));
                Assert.NotNull(toggle);
                ((TogglePattern)toggle.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            });
            await LayoutAsync(window);
            Assert.Equal(Visibility.Visible, window.ReviewSurface.Visibility);
            timer.Restart();
            ToggleAutomation(window.ChangesOnlyCheck);
            await LayoutAsync(window);
            double projectionMs = timer.Elapsed.TotalMilliseconds;
            Assert.InRange(window.ReviewList.Items.Count, 3, 40);
            var gap = Assert.IsType<ReviewRow>(window.ReviewList.Items[0]);
            Assert.True(gap.HiddenCount > 0);
            window.ReviewList.RevealRow(gap.Index);
            await LayoutAsync(window);
            var container = Assert.IsType<ListBoxItem>(window.ReviewList.ItemContainerGenerator.ContainerFromIndex(0));
            var button = Assert.IsType<Button>(FindVisualChild<Button>(container));
            var peer = new ButtonAutomationPeer(button);
            Assert.Contains("hidden context rows", peer.GetName());
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
            await LayoutAsync(window);
            Assert.Equal(0, Assert.IsType<ReviewRow>(window.ReviewList.Items[0]).HiddenCount);
            Assert.True(window.ReviewList.HasExpandedContext);
            window.ReviewList.CollapseContext();
            await LayoutAsync(window);
            Assert.False(window.ReviewList.HasExpandedContext);
            Assert.InRange(window.ReviewList.Items.Count, 3, 40);

            window.ReviewList.SelectedIndex = 0;
            var source = PresentationSource.FromVisual(window.ReviewList)!;
            var enter = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent
            };
            window.ReviewList.RaiseEvent(enter);
            Assert.True(enter.Handled);
            Assert.True(window.ReviewList.HasExpandedContext);
            window.ReviewList.CollapseContext();
            for (int i = 0; i < 3; i++)
            {
                var next = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.F7)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent
                };
                window.ReviewList.RaiseEvent(next);
                Assert.True(next.Handled);
            }
            await LayoutAsync(window);
            Assert.Equal(2, workspace.SelectedChangeIndex);
            Assert.Equal(99_900, Assert.IsType<ReviewRow>(window.ReviewList.SelectedItem).Row.LeftLine);
            Assert.NotNull(window.ReviewList.ItemContainerGenerator.ContainerFromIndex(window.ReviewList.SelectedIndex));
            await LayoutAsync(window, 864, 550);
            AssertFits(window, window.ChangesOnlyCheck);
            AssertFits(window, window.NextButton);
            var highDpi = new RenderTargetBitmap(1728, 1100, 192, 192, PixelFormats.Pbgra32);
            highDpi.Render((FrameworkElement)window.Content);
            Assert.Equal(192, highDpi.DpiX);
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            string metrics = $"100,000 lines per pane; open/compare/layout {loadMs:F0} ms; changes-only projection/layout {projectionMs:F0} ms; test process working set {process.WorkingSet64 / 1024.0 / 1024:F0} MiB";
            string? metricsPath = Environment.GetEnvironmentVariable("KEELCOMPARE_QA_PERF_PATH");
            if (!string.IsNullOrWhiteSpace(metricsPath))
                File.WriteAllText(metricsPath, metrics);
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, true);
        }

        static void ToggleAutomation(CheckBox checkBox)
        {
            var peer = new CheckBoxAutomationPeer(checkBox);
            ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
        }
    });

    [Fact]
    public Task BrandingUsesEmbeddedArtworkAndLeavesTheEditorsUnobstructed() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            var logo = Assert.IsType<BitmapImage>(window.BrandMark.Source);
            Assert.True(logo.PixelWidth > 0);
            Assert.NotNull(window.Icon);
            Assert.Same(logo, window.EmptyStateMascot.Source);
            Assert.Equal(Visibility.Visible, window.EmptyStateMascot.Visibility);
            Assert.False(window.EmptyStateMascot.IsHitTestVisible);
            AssertFits(window, window.BrandMark);
            SavePreviewIfRequested(Render(window), "KEELCOMPARE_BRAND_EMPTY_PATH");

            const string plan = "Harbor survey  /  Saturday\n\n" +
                "Meet at 09:30 by the south pier.\nBring the tide chart and a spare radio.\n\n" +
                "Before departure\n- Check the weather forecast.\n- Collect the spare lines.\n- Test the radio on channel 12.\n\n" +
                "Survey route\nFollow the coast to Beacon Point.\nRecord depth every 15 minutes.\nReturn to the harbor before sunset.";
            window.LeftEditor.InsertPlainText(plan);
            window.RightEditor.InsertPlainText(plan.Replace("09:30", "10:00").Replace("south", "north")
                .Replace("- Collect the spare lines.\n", "").Replace("\n\nSurvey route", "\n- Notify the harbor office.\n\nSurvey route")
                .Replace("15 minutes", "10 minutes"));
            await workspace.PendingComparison;
            await LayoutAsync(window);
            Assert.Equal(Visibility.Collapsed, window.EmptyStateMascot.Visibility);
            Assert.Same(logo, window.BrandMark.Source);
            Assert.True(window.HandleShortcut(Key.F7, ModifierKeys.None));
            await workspace.PendingDetails;
            await LayoutAsync(window, 1040, 630);
            SavePreviewIfRequested(Render(window, 1040, 630), "KEELCOMPARE_BRAND_PREVIEW_PATH");

            if (window.DarkModeMenu.IsEnabled)
            {
                Toggle(window.DarkModeMenu);
                await LayoutAsync(window, 1040, 630);
                Assert.Same(logo, window.BrandMark.Source);
                SavePreviewIfRequested(Render(window, 1040, 630), "KEELCOMPARE_BRAND_DARK_PATH");
            }

            var about = new AboutWindow(PreviewPalette.Dark);
            try
            {
                Assert.Equal("About KeelCompare", about.Title);
                Assert.NotNull(about.Icon);
                Assert.True(Assert.IsType<BitmapImage>(about.MascotArtwork.Source).PixelWidth > 0);
                Assert.Same(PreviewPalette.Dark.Page, about.Background);
                var version = (System.Reflection.AssemblyInformationalVersionAttribute)typeof(AboutWindow).Assembly
                    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false).Single();
                Assert.Equal($"Windows preview · {version.InformationalVersion.Split('+', 2)[0]}", about.VersionText.Text);
            }
            finally
            {
                about.Close();
            }

            workspace.ClearLeft();
            workspace.ClearRight();
            await LayoutAsync(window, 864, 480);
            Assert.Equal(Visibility.Visible, window.EmptyStateMascot.Visibility);
            var prompt = window.LeftPrompt.TransformToAncestor(window.EditorSurface)
                .TransformBounds(new Rect(window.LeftPrompt.RenderSize));
            var mascot = window.EmptyStateMascot.TransformToAncestor(window.EditorSurface)
                .TransformBounds(new Rect(window.EmptyStateMascot.RenderSize));
            Assert.True(mascot.Height > 0 && mascot.Top >= prompt.Bottom);
            AssertFits(window, window.BrandMark);
            AssertFits(window, window.TopMenu);
            AssertFits(window, window.CompareButton);
            AssertFits(window, window.LiveComparisonCheck);
            AssertFits(window, window.NormalizeUnicodeCheck);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task UnicodeLineNumbersMatchOriginalPhysicalLinesAndSurviveEdits() => RunStaAsync(async () =>
    {
        var window = new MainWindow(new WorkspaceViewModel(new TextComparer()), new TestFileInteraction());
        try
        {
            var editor = window.LeftEditor;
            const string original = "a\u0085b\u2028c\u2029d\u2028\u2028e\u0085\r\nf\u2029";
            editor.Text = original;
            await LayoutAsync(window);
            AssertPhysicalNumbers(editor, [0, 2, 4, 6, 8, 9, 11, 13, 15]);
            editor.CaretOffset = 10;
            Assert.Equal(6, editor.CaretLineNumber);
            editor.CaretOffset = 15;
            Assert.Equal(9, editor.CaretLineNumber);

            editor.Document.Replace(1, 3, "\nX\u0085");
            await LayoutAsync(window);
            AssertPhysicalNumbers(editor, PhysicalStarts(editor.Text));
            editor.Undo();
            await LayoutAsync(window);
            Assert.Equal(original, editor.Text);
            AssertPhysicalNumbers(editor, PhysicalStarts(original));

            Toggle(window.WhitespaceMenu);
            await LayoutAsync(window);
            AssertPhysicalNumbers(editor, PhysicalStarts(original));
            Assert.Equal(original, editor.Text);

            editor.Text = new string('x', 170) + "\u0085\u2029Z\n";
            Toggle(window.WordWrapMenu);
            await LayoutAsync(window);
            AssertPhysicalNumbers(editor, PhysicalStarts(editor.Text));
            Assert.True(editor.TextArea.TextView.VisualLines[0].TextLines.Count > 4);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task UnicodeLineIndexTracksRandomEditsUndoAndDocumentReplacement() => RunStaAsync(() =>
    {
        var editor = new ComparisonEditor();
        var random = new Random(491);
        string[] inserts = ["\u0085", "\r\n", "\u2028", "\u2029", "🙂", "abc", "\r", "\n", ""];
        for (int i = 0; i < 200; i++)
        {
            int offset = random.Next(editor.Document.TextLength + 1);
            int length = random.Next(Math.Min(editor.Document.TextLength - offset, 6) + 1);
            editor.Document.Replace(offset, length, inserts[random.Next(inserts.Length)]);
            Check();
            if (i % 7 == 0 && editor.CanUndo)
            {
                editor.Undo();
                Check();
                editor.Redo();
                Check();
            }
        }
        var oldDocument = editor.Document;
        editor.Document = new ICSharpCode.AvalonEdit.Document.TextDocument("x\u2028y\n");
        Check();
        oldDocument.Insert(0, "\u0085");
        Check();
        return Task.CompletedTask;

        void Check()
        {
            int[] starts = PhysicalStarts(editor.Text);
            Assert.Equal(starts.Length, editor.PhysicalLineCount);
            for (int offset = 0; offset <= editor.Document.TextLength; offset++)
            {
                editor.CaretOffset = offset;
                Assert.Equal(starts.Count(start => start <= offset), editor.CaretLineNumber);
            }
        }
    });

    [Fact]
    public Task FindNavigatesEitherPaneWithoutChangingTheComparison() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            window.LeftEditor.Text = "😀One one ONE";
            window.RightEditor.Text = "two one one";
            await workspace.PendingComparison;
            await LayoutAsync(window);
            var result = workspace.Result;
            Assert.True(window.HandleShortcut(Key.F, ModifierKeys.Control));
            window.FindTextBox.Text = "one";
            await window.PendingFindSearch;
            Assert.Equal(2, window.LeftEditor.SelectionStart);
            Assert.Equal("One", window.LeftEditor.SelectedText);
            Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.None));
            Assert.Equal(6, window.LeftEditor.SelectionStart);
            Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.None));
            Assert.Equal(10, window.LeftEditor.SelectionStart);
            Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.None));
            Assert.Equal(2, window.LeftEditor.SelectionStart);
            Assert.Equal("Match (wrapped)", window.FindStatus.Text);
            Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.Shift));
            Assert.Equal(10, window.LeftEditor.SelectionStart);

            window.FindCaseCheck.IsChecked = true;
            window.FindCaseCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await window.PendingFindSearch;
            Assert.Equal(6, window.LeftEditor.SelectionStart);
            window.FindSideCombo.SelectedIndex = 1;
            await window.PendingFindSearch;
            Assert.Equal(4, window.RightEditor.SelectionStart);
            window.FindTextBox.Text = "missing";
            await window.PendingFindSearch;
            Assert.Equal("No matches", window.FindStatus.Text);
            Assert.Equal(0, window.RightEditor.SelectionLength);
            Assert.True(window.HandleShortcut(Key.Escape, ModifierKeys.None));
            Assert.Equal(Visibility.Collapsed, window.FindBar.Visibility);
            Assert.Same(result, workspace.Result);

            window.SetAlignedView(true);
            window.FindTextBox.Text = "one";
            Assert.True(window.HandleShortcut(Key.F, ModifierKeys.Control));
            await window.PendingFindSearch;
            await LayoutAsync(window, 864, 480);
            Assert.Equal(Visibility.Visible, window.EditorSurface.Visibility);
            Assert.Equal(Visibility.Visible, window.FindBar.Visibility);
            Assert.Equal("one", window.RightEditor.SelectedText);
            AssertFits(window, window.FindTextBox);
            AssertFits(window, window.CloseFindButton);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ThemeZoomWrapAndWhitespaceApplyToEditorsAndAlignedReview() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            string left = "old word\t\r\n" + new string('x', 190) + "\u0085end";
            string right = "new word\t\n" + new string('x', 190) + "\u0085end";
            window.LeftEditor.Text = left;
            window.RightEditor.Text = right;
            await workspace.PendingComparison;
            await LayoutAsync(window);
            var result = workspace.Result;
            Toggle(window.WhitespaceMenu);
            Toggle(window.WordWrapMenu);
            Toggle(window.DarkModeMenu);
            Assert.True(window.HandleShortcut(Key.OemPlus, ModifierKeys.Control));
            await LayoutAsync(window);

            foreach (var editor in new[] { window.LeftEditor, window.RightEditor })
            {
                Assert.True(editor.WordWrap);
                Assert.True(editor.Options.ShowSpaces && editor.Options.ShowTabs && editor.Options.ShowEndOfLine);
                Assert.Equal(15.4, editor.FontSize, 3);
                Assert.Same(PreviewPalette.Dark.Ink, editor.Foreground);
                Assert.Same(PreviewPalette.Dark.Surface, editor.Background);
            }
            Assert.Equal("110%", window.ZoomLevelButton.Content);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.True(ContainsColor(Render(window), 135, 45, 64));
            Assert.True(ContainsColor(Render(window), 23, 99, 67));
            SavePreviewIfRequested(Render(window), "KEELCOMPARE_QA_DARK_PATH");
            Assert.True(window.HandleShortcut(Key.F, ModifierKeys.Control));
            window.FindTextBox.Text = "word";
            await LayoutAsync(window, 864, 480);
            AssertFits(window, window.CloseFindButton);
            SavePreviewIfRequested(Render(window, 864, 480), "KEELCOMPARE_QA_DARK_FIND_PATH");
            Assert.True(window.HandleShortcut(Key.Escape, ModifierKeys.None));
            window.SetAlignedView(true);
            await LayoutAsync(window);
            Assert.Equal(110, window.ReviewList.Appearance.ZoomPercent);
            Assert.True(window.ReviewList.Appearance.ShowWhitespace);
            Assert.Same(PreviewPalette.Dark, window.ReviewList.Appearance.Palette);
            Assert.True(ContainsColor(Render(window), 135, 45, 64));
            Assert.True(ContainsColor(Render(window), 23, 99, 67));
            SavePreviewIfRequested(Render(window), "KEELCOMPARE_QA_DARK_REVIEW_PATH");

            Assert.True(window.HandleShortcut(Key.D0, ModifierKeys.Control));
            Toggle(window.DarkModeMenu);
            Toggle(window.WordWrapMenu);
            Toggle(window.WhitespaceMenu);
            await LayoutAsync(window);
            Assert.Equal(14, window.LeftEditor.FontSize);
            Assert.False(window.RightEditor.WordWrap);
            Assert.False(window.RightEditor.Options.ShowSpaces);
            Assert.Same(PreviewPalette.Light, window.ReviewList.Appearance.Palette);
            Assert.Equal(left, window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            Assert.Same(result, workspace.Result);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task HighContrastCustomRenderersUseSystemColorsAndKeepChangeMarkers() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            window.LeftEditor.Text = "old\u2028same";
            window.RightEditor.Text = "new\u2028same";
            await workspace.PendingComparison;
            var palette = PreviewPalette.HighContrast();
            var appearance = new PreviewAppearance(palette, 150, true, true);
            palette.Apply(window.Resources);
            window.LeftEditor.ApplyAppearance(appearance);
            window.RightEditor.ApplyAppearance(appearance);
            window.ReviewList.Appearance = appearance;
            await LayoutAsync(window);
            Assert.Equal(SystemColors.WindowColor, ((SolidColorBrush)window.LeftEditor.Background).Color);
            Assert.Equal(SystemColors.WindowTextColor, ((SolidColorBrush)window.LeftEditor.Foreground).Color);
            Assert.Equal(SystemColors.HighlightTextColor, ((SolidColorBrush)window.LeftEditor.TextArea.SelectionForeground).Color);
            Assert.True(window.LeftEditor.SelectMarkerAt(5));
            Assert.Equal(0, workspace.SelectedChangeIndex);
            _ = Render(window);
            window.SetAlignedView(true);
            await LayoutAsync(window);
            _ = Render(window);
            Assert.Equal(150, window.ReviewList.Appearance.ZoomPercent);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task UnicodeChangesHaveDistinctMarkersAndLinkedScrollPositions() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            string prefix = "a\u0085old\u0085b\u0085old\u0085";
            string suffix = string.Join('\u2028', Enumerable.Range(0, 100).Select(i => $"line {i}"));
            window.LeftEditor.Text = prefix + suffix;
            window.RightEditor.Text = "a\u0085new\u0085b\u0085new\u0085" + suffix;
            await workspace.PendingComparison;
            await LayoutAsync(window);
            var editor = window.LeftEditor;
            var second = editor.VisibleLineNumbers().Single(line => line.Number == 2);
            var fourth = editor.VisibleLineNumbers().Single(line => line.Number == 4);
            Assert.True(editor.SelectMarkerAt(second.Top + second.Height / 2));
            Assert.Equal(0, workspace.SelectedChangeIndex);
            Assert.True(editor.SelectMarkerAt(fourth.Top + fourth.Height / 2));
            Assert.Equal(1, workspace.SelectedChangeIndex);
            await LayoutAsync(window);

            int target = TextLineIndex.Create(editor.Text).Lines[42].Start;
            editor.ScrollToTopPosition(target);
            await LayoutAsync(window);
            Assert.True(editor.TryGetTopPosition(out int actual, out _));
            Assert.Equal(target, actual);
            Assert.True(window.RightEditor.TryGetTopPosition(out int right, out _));
            Assert.Equal(target, right);
            Assert.Contains(editor.VisibleLineNumbers(), line => line.Number == 43);
        }
        finally { window.Close(); }
    });

    private static void AssertPhysicalNumbers(ComparisonEditor editor, int[] starts)
    {
        var numbers = editor.VisibleLineNumbers().ToArray();
        Assert.Equal(starts.Length, editor.PhysicalLineCount);
        Assert.Equal(starts, numbers.Select(line => line.Offset));
        Assert.Equal(Enumerable.Range(1, starts.Length), numbers.Select(line => line.Number));
        Assert.All(numbers.Zip(numbers.Skip(1)), pair => Assert.True(pair.First.Top < pair.Second.Top));
    }

    [Fact]
    public Task RegexFindReplaceCountsMatchesAndUndoesOneOperationAtATime() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            const string original = "😀 red:1 blue:22 green:3";
            window.LeftEditor.Text = original;
            window.RightEditor.Text = "unchanged";
            await LayoutAsync(window);
            Assert.True(window.HandleShortcut(Key.H, ModifierKeys.Control));
            window.FindRegexCheck.IsChecked = true;
            window.FindTextBox.Text = @"(\w+):(\d+)";
            await window.PendingFindSearch;
            Assert.Equal("red:1", window.LeftEditor.SelectedText);
            Assert.Equal("1 of 3 matches", window.FindCountText.Text);
            window.ReplacementTextBox.Text = "$2-$1";
            await LayoutAsync(window, 880, 600);
            AssertFits(window, window.ReplaceCurrentButton);
            AssertFits(window, window.ReplaceAllButton);
            AssertFits(window, window.ReplacementTextBox);
            AssertFits(window, window.PresetCombo);
            SavePreviewIfRequested(Render(window, 880, 600), "KEELCOMPARE_QA_REPLACE_PATH");
            Assert.True(window.LeftEditor.ActualHeight >= 80, $"Editor height: {window.LeftEditor.ActualHeight}");

            Assert.True(await window.ReplaceMatchesAsync(false));
            Assert.Equal("😀 1-red blue:22 green:3", window.LeftEditor.Text);
            Assert.Equal("blue:22", window.LeftEditor.SelectedText);
            Assert.Equal("1 of 2 matches", window.FindCountText.Text);
            window.LeftEditor.Undo();
            await window.PendingFindSearch;
            Assert.Equal(original, window.LeftEditor.Text);

            Assert.True(await window.ReplaceMatchesAsync(true));
            Assert.Equal("😀 1-red 22-blue 3-green", window.LeftEditor.Text);
            Assert.Equal("Replaced 3 matches", window.FindStatus.Text);
            Assert.Equal("0 matches", window.FindCountText.Text);
            Assert.Equal("unchanged", window.RightEditor.Text);
            window.LeftEditor.Undo();
            await window.PendingFindSearch;
            Assert.Equal(original, window.LeftEditor.Text);
            Assert.Equal("3 matches", window.FindCountText.Text);

            window.FindTextBox.Text = "[";
            await window.PendingFindSearch;
            Assert.Equal("Invalid regular expression", window.FindStatus.Text);
            Assert.False(window.ReplaceAllButton.IsEnabled);
            window.FindTextBox.Text = "$";
            await window.PendingFindSearch;
            Assert.Equal(original.Length, window.LeftEditor.SelectionStart);
            Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.None));
            Assert.Equal("Match (wrapped)", window.FindStatus.Text);
            window.ReplacementTextBox.Text = "!";
            Assert.True(await window.ReplaceMatchesAsync(false));
            Assert.Equal(original + "!", window.LeftEditor.Text);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task MergePreviewNamesDifferentUnicodeEndingsInBothModes() => RunStaAsync(async () =>
    {
        var result = new TextComparer().Compare("line\u0085", "line\u2028", new());
        var dialog = new MergePartsWindow(LineAlignment.Create(result), 0, PreviewPalette.Light, null);
        try
        {
            foreach (var mode in new[] { MergeGranularity.Lines, MergeGranularity.Words })
            {
                dialog.GranularityCombo.SelectedItem = mode;
                await dialog.PendingParts;
                var content = (FrameworkElement)dialog.Content;
                content.Measure(new Size(760, 480));
                content.Arrange(new Rect(0, 0, 760, 480));
                content.UpdateLayout();
                var row = Assert.IsType<ListBoxItem>(dialog.PartsList.ItemContainerGenerator.ContainerFromIndex(0));
                string description = AutomationProperties.GetName(row);
                Assert.Contains("[NEL]", description);
                Assert.Contains("[LS]", description);
                Assert.StartsWith("1 changed part.", dialog.StatusText.Text);
            }
        }
        finally { dialog.Close(); }
    });

    [Fact]
    public Task GranularMergeDialogAndApplyWorkInReviewAndPreserveUndo() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            window.LeftEditor.Text = "red boat\nold deck";
            window.RightEditor.Text = "blue boat\nnew deck";
            await workspace.PendingComparison;
            Assert.True(workspace.SelectChange(0));
            window.SetAlignedView(true);
            await LayoutAsync(window, 864, 480);
            Assert.True(window.MergePartsButton.IsEnabled);
            AssertFits(window, window.MergePartsButton);
            var alignment = Assert.IsType<LineAlignment>(workspace.Alignment);
            var dialog = new MergePartsWindow(alignment, 0, PreviewPalette.Dark, null);
            try
            {
                await dialog.PendingParts;
                Assert.Equal(2, dialog.PartsList.Items.Count);
                var content = (FrameworkElement)dialog.Content;
                content.Measure(new Size(760, 480));
                content.Arrange(new Rect(0, 0, 760, 480));
                content.UpdateLayout();
                Assert.Equal(0, dialog.PartsList.SelectedIndex);
                Assert.True(dialog.CopyRightButton.IsEnabled);
                dialog.GranularityCombo.SelectedItem = MergeGranularity.Words;
                await dialog.PendingParts;
                Assert.Equal(2, dialog.PartsList.Items.Count);
            }
            finally { dialog.Close(); }

            var plan = MergeParts.Create(alignment, 0, MergeGranularity.Words);
            Assert.True(await window.ApplyMergePartAsync(plan, 0, ComparisonSide.Right));
            Assert.Equal("red boat\nnew deck", window.RightEditor.Text);
            Assert.Equal("red boat\nold deck", window.LeftEditor.Text);
            Assert.Equal(Visibility.Visible, window.ReviewSurface.Visibility);
            Assert.False(await window.ApplyMergePartAsync(plan, 1, ComparisonSide.Right));
            window.RightEditor.Undo();
            Assert.Equal("blue boat\nnew deck", window.RightEditor.Text);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ChangedSearchOrDocumentCancelsStaleFindAndReplaceWork() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer()) { LiveComparison = false };
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            window.LeftEditor.Text = new string('a', 10000) + "!";
            await LayoutAsync(window);
            Assert.True(window.HandleShortcut(Key.H, ModifierKeys.Control));
            window.FindRegexCheck.IsChecked = true;
            window.FindTextBox.Text = "^(a+)+$";
            Task staleSearch = window.PendingFindSearch;
            window.FindTextBox.Text = "!";
            await window.PendingFindSearch;
            await staleSearch;
            Assert.Equal("!", window.LeftEditor.SelectedText);
            Assert.Equal("Match found", window.FindStatus.Text);

            const int count = 80_000;
            window.LeftEditor.Text = string.Concat(Enumerable.Repeat("match\n", count));
            window.FindTextBox.Text = "^match$";
            await window.PendingFindSearch;
            window.ReplacementTextBox.Text = "changed";
            Task<bool> replacement = window.ReplaceMatchesAsync(true);
            window.LeftEditor.Document.Insert(0, "manual\n");
            Assert.False(await replacement);
            await window.PendingFindSearch;
            Assert.StartsWith("manual\nmatch\n", window.LeftEditor.Text);
            Assert.DoesNotContain("changed", window.LeftEditor.Text);
            Assert.Equal($"{count:N0} matches", window.FindCountText.Text);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task PresetsAndOptInFilePairsAreAvailableAcrossWindows() => RunStaAsync(async () =>
    {
        string folder = Path.Combine(Path.GetTempPath(), $"KeelCompareLocalUI-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string presetsPath = Path.Combine(folder, "presets.json");
            string pairsPath = Path.Combine(folder, "pairs.json");
            string left = Path.Combine(folder, "first.txt"), right = Path.Combine(folder, "second.txt");
            await File.WriteAllTextAsync(left, "Cafe\u0301");
            await File.WriteAllTextAsync(right, "Café");
            var interaction = new TestFileInteraction { OpenPaths = [left, right] };
            var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
            var window = new MainWindow(workspace, interaction, presets: new(presetsPath), recentPairs: new(pairsPath));
            try
            {
                await LayoutAsync(window, 864, 480);
                Assert.False(window.RememberPairsMenu.IsChecked);
                Assert.True(await window.Files.OpenPairAsync());
                Assert.False(File.Exists(pairsPath));
                Assert.True(window.SetRememberPairs(true));
                Assert.True(window.ClearPairsMenu.IsEnabled);
                Assert.Equal(4, window.RecentPairsMenu.Items.Count);

                window.PresetCombo.SelectedIndex = 1;
                Assert.True(workspace.NormalizeUnicode);
                Assert.True(workspace.IgnoreAllWhitespace);
                await workspace.PendingComparison;
                Assert.Equal(ComparisonStatus.EqualWithFilters, workspace.Result!.Status);
                window.IgnoreAllWhitespaceCheck.IsChecked = false;
                Assert.True(window.SaveCurrentPreset("Unicode text"));
                Assert.True(window.DeletePresetButton.IsEnabled);
                window.PresetCombo.SelectedIndex = 0;
                Assert.False(workspace.HasFilters);
                window.PresetCombo.SelectedIndex = 3;
                Assert.True(workspace.NormalizeUnicode);
                Assert.False(workspace.IgnoreAllWhitespace);
                AssertFits(window, window.ResetFiltersButton);
            }
            finally { window.Close(); }

            var reopened = new MainWindow(new WorkspaceViewModel(new TextComparer()), new TestFileInteraction(),
                presets: new(presetsPath), recentPairs: new(pairsPath));
            try
            {
                await LayoutAsync(reopened);
                Assert.True(reopened.RememberPairsMenu.IsChecked);
                Assert.Equal(4, reopened.RecentPairsMenu.Items.Count);
                Assert.True(await reopened.ReopenRecentPairAsync(new RecentComparisonPair(left, right)));
                Assert.Equal("Café", reopened.RightEditor.Text);
                reopened.PresetCombo.SelectedIndex = 3;
                Assert.True(reopened.NormalizeUnicodeCheck.IsChecked);
                Assert.True(reopened.DeletePreset("Unicode text"));
                Assert.True(reopened.SetRememberPairs(false));
                Assert.False(reopened.ClearPairsMenu.IsEnabled);
            }
            finally { reopened.Close(); }
        }
        finally { Directory.Delete(folder, true); }
    });

    private static int[] PhysicalStarts(string text)
    {
        var starts = TextLineIndex.Create(text).Lines.Select(line => line.Start).ToList();
        if (text.Length == 0 || text[^1] is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029')
            starts.Add(text.Length);
        return starts.ToArray();
    }

    private static void Toggle(MenuItem item)
    {
        Assert.True(item.IsEnabled);
        item.IsChecked = !item.IsChecked;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
    }

    [Fact]
    public Task OpenDropAndSaveUpdateEditorsWithoutReplayingOldUndoHistory() => RunStaAsync(async () =>
    {
        string directory = Path.Combine(Path.GetTempPath(), $"KeelComparePreview-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var interaction = new TestFileInteraction();
        var window = new MainWindow(workspace, interaction);
        try
        {
            string left = Path.Combine(directory, "left.txt");
            string right = Path.Combine(directory, "right.txt");
            await TextFileStore.SaveAsync(left, "a\r\n", TextFileEncoding.Utf16LittleEndian, false);
            await TextFileStore.SaveAsync(right, "b\n", TextFileEncoding.Utf8, false);
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText("previous draft");
            interaction.OpenPaths = [left];
            Assert.True(await window.Files.OpenAsync(ComparisonSide.Left));
            Assert.Equal("a\r\n", window.LeftEditor.Text);
            Assert.False(window.LeftEditor.CanUndo);
            Assert.Equal(TextFileEncoding.Utf16LittleEndian, workspace.LeftDocument.Encoding);
            Assert.True(await window.Files.DropAsync([right], ComparisonSide.Right));
            Assert.Equal("b\n", window.RightEditor.Text);
            Assert.Equal(right, workspace.RightDocument.Path);
            Assert.False(workspace.HasUnsavedChanges);
            window.LeftEditor.Document.Insert(0, "new ");
            Assert.True(workspace.LeftDocument.IsDirty);
            Assert.True(await window.Files.SaveAsync(ComparisonSide.Left));
            var saved = await TextFileStore.OpenAsync(left);
            Assert.Equal("new a\r\n", saved.Text);
            Assert.Equal(TextFileEncoding.Utf16LittleEndian, saved.Encoding);
            Assert.False(workspace.LeftDocument.IsDirty);
            Assert.Null(interaction.Error);
            await workspace.PendingComparison;
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, true);
        }
    });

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

        editor.Select(3, 1);
        clipboard = "X\nY";
        ApplicationCommands.Paste.Execute(null, editor.TextArea);
        Assert.Equal(text[..3] + clipboard + text[4..], editor.Text);
        editor.Undo();
        Assert.Equal(text, editor.Text);
        editor.Select(3, 1);
        clipboard = string.Empty;
        ApplicationCommands.Paste.Execute(null, editor.TextArea);
        Assert.Equal(text, editor.Text);
        Assert.Equal(1, editor.SelectionLength);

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
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            Assert.Equal(1, window.LeftEditor.PhysicalLineCount);
            Assert.Equal(1, Assert.Single(window.LeftEditor.VisibleLineNumbers()).Number);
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
    public Task FirstRunControlsAndExplicitCompareGuideTheUserToAChange() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window, 864, 480);
            Assert.False(window.AlignedViewCheck.IsEnabled);
            Assert.False(window.ClearLeftButton.IsEnabled);
            Assert.False(window.ClearRightButton.IsEnabled);
            Assert.False(window.SwapButton.IsEnabled);
            Assert.False(window.CopyToLeftButton.IsEnabled);
            Assert.Contains("two files", window.ComparisonStatusText.Text);
            Assert.Equal(Visibility.Collapsed, window.CancelComparisonButton.Visibility);
            window.WorkspaceRoot.IsEnabled = false;
            Assert.False(window.CompareButton.IsEnabled);
            window.WorkspaceRoot.IsEnabled = true;
            Assert.True(window.CompareButton.IsEnabled);
            window.SetAlignedView(true);
            Assert.Equal(Visibility.Visible, window.EditorSurface.Visibility);
            Assert.Equal(Visibility.Collapsed, window.ReviewSurface.Visibility);
            SavePreviewIfRequested(Render(window, 864, 480), "KEELCOMPARE_QA_STARTUP_PATH");

            window.LeftEditor.InsertPlainText("old\nanchor\nend\n");
            window.RightEditor.InsertPlainText("new\nanchor\nextra\nend\n");
            await workspace.PendingComparison;
            await LayoutAsync(window, 864, 480);
            Assert.Equal(-1, workspace.SelectedChangeIndex);
            Assert.True(window.AlignedViewCheck.IsEnabled);
            var result = workspace.Result;

            Click(window.CompareButton);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Same(result, workspace.Result);
            Assert.Equal(0, workspace.SelectedChangeIndex);
            Assert.True(window.CopyToLeftButton.IsEnabled);
            Assert.Equal("1 of 2", window.NavigationStatusText.Text);

            var added = workspace.Result!.Changes[1].Right.Text;
            var view = window.RightEditor.TextArea.TextView;
            int lineNumber = window.RightEditor.Document.GetLineByOffset(added.Start).LineNumber;
            var visual = view.GetVisualLine(lineNumber);
            Assert.NotNull(visual);
            Assert.True(window.RightEditor.SelectMarkerAt(visual.VisualTop - view.VerticalOffset + visual.Height / 2));
            await LayoutAsync(window, 864, 480);
            Assert.Equal(1, workspace.SelectedChangeIndex);
            Assert.Equal("Remove right block", window.CopyToRightButton.Content);
            AssertFits(window, window.CopyToRightButton);
            AssertFits(window, window.NextButton);
            AssertFits(window, window.ClearRightButton);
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
        var window = new MainWindow(workspace, new TestFileInteraction());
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
        var window = new MainWindow(workspace, new TestFileInteraction());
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
        var window = new MainWindow(workspace, new TestFileInteraction());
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
            Assert.False(ContainsColor(bitmap, 255, 235, 237));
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
    public Task ManualReviewUndoRestoresTextAndOffersAnExitWhileResultsAreStale() => RunStaAsync(async () =>
    {
        const string left = "anchor\nend";
        const string right = "anchor\nextra\nend";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero) { LiveComparison = false };
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.CompareNowAsync();
            await LayoutAsync(window);
            window.SetAlignedView(true);
            await LayoutAsync(window);
            window.ReviewList.SelectedIndex = 1;
            Assert.Equal("Remove right block", window.CopyToRightButton.Content);
            Click(window.CopyToRightButton);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            Assert.Equal(left, window.RightEditor.Text);
            Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);

            Execute(window.ReviewUndoRightButton);
            await LayoutAsync(window);
            Assert.Equal(right, window.RightEditor.Text);
            Assert.Null(workspace.Result);
            Assert.True(window.AlignedViewCheck.IsEnabled);
            Assert.Contains("return to editing", workspace.ReviewStatusText);
            Assert.False(window.CopyToRightButton.IsEnabled);

            window.SetAlignedView(false);
            await LayoutAsync(window);
            Assert.Equal(Visibility.Visible, window.EditorSurface.Visibility);
            Assert.False(window.AlignedViewCheck.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task MissingWrappedParagraphKeepsEditedSuccessorsAligned() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero) { IgnoreLineEndings = true };
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window, 1500, 1000);
            Toggle(window.WordWrapMenu);
            string fifth = "5. " + string.Concat(Enumerable.Repeat("A long paragraph. ", 20));
            window.LeftEditor.Text = $"4. Intro\r\n\r\n{fifth}\r\n\r\n6. Rehearse before departure\r\n\r\n7. Open the gate\r\n\r\n8. Verify cargo";
            window.RightEditor.Text = "4. Intro\n\n\n\n6. Rehearse before arrival\n\n7. Prepare the gate\n\n8. Verify manifest";
            await workspace.PendingComparison;
            await LayoutAsync(window, 1500, 1000);
            await LayoutAsync(window, 1500, 1000);
            foreach (string label in new[] { "6.", "7.", "8." })
            {
                double Top(ComparisonEditor editor) => editor.VisibleLineNumbers()
                    .Single(line => editor.Text.AsSpan(line.Offset).StartsWith(label, StringComparison.Ordinal)).Top;
                Assert.Equal(Top(window.LeftEditor), Top(window.RightEditor), 1);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task LinkedBottomStaysAlignedWhenOffscreenRowsWrap() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            Toggle(window.WordWrapMenu);
            string common = string.Join("\n", Enumerable.Range(1, 1500)) + "\n";
            var l = window.LeftEditor;
            var r = window.RightEditor;
            l.Text = common + "short\nlast";
            r.Text = common + string.Concat(Enumerable.Repeat("wrap this ", 70)) + "\nlast";
            await workspace.PendingComparison;
            await LayoutAsync(window);
            l.ScrollToEnd();
            for (int i = 0; i < 4; i++)
                await LayoutAsync(window);
            foreach (var editor in new[] { l, r })
            {
                var view = (IScrollInfo)editor.TextArea.TextView;
                Assert.Equal(view.ExtentHeight - view.ViewportHeight, view.VerticalOffset, 1);
                Assert.Equal(editor.ExtentHeight - editor.ViewportHeight, editor.VerticalOffset, 1);
            }
            Assert.Equal(1502, r.VisibleLineNumbers().Last().Number);
            Assert.Equal(l.VisibleLineNumbers().Last().Top, r.VisibleLineNumbers().Last().Top, 1);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task LargeLeadingGapKeepsFirstLineEditableAndUnnumberedSpaceEmpty() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            var l = window.LeftEditor;
            var r = window.RightEditor;
            l.Text = "tail";
            r.Text = string.Concat(Enumerable.Repeat("inserted\n", 9000)) + l.Text;
            await workspace.PendingComparison;
            await LayoutAsync(window);
            await LayoutAsync(window);
            Assert.Empty(l.VisibleLineNumbers());
            Assert.Equal(r.ExtentHeight, l.ExtentHeight, 1);
            r.ScrollToEnd();
            await LayoutAsync(window);
            Assert.Equal(r.VisibleLineNumbers().Last().Top, Assert.Single(l.VisibleLineNumbers()).Top, 1);
            l.CaretOffset = 0;
            l.InsertPlainText("new ");
            Assert.Equal("new tail", l.Text);
            l.Undo();
            Assert.Equal("tail", l.Text);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task LinkedGapsPreserveTextAndAlignWrappedRowsAndBottom() => RunStaAsync(async () =>
    {
        string left = "head\r\nshort\r\nanchor\r\n" + string.Join("\r\n", Enumerable.Range(1, 80));
        string right = "head\n\n" + string.Concat(Enumerable.Repeat("long words ", 25)) + "\nanchor\n" +
            string.Join("\n", Enumerable.Range(1, 80)) + "\nextra\nend";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            Toggle(window.WordWrapMenu);
            var l = window.LeftEditor;
            var r = window.RightEditor;
            l.Text = left;
            r.Text = right;
            await workspace.PendingComparison;
            await LayoutAsync(window);
            await LayoutAsync(window);
            Assert.Equal(left, l.Text);
            Assert.Equal(right, r.Text);
            double Anchor(ComparisonEditor editor) => editor.VisibleLineNumbers()
                .Single(n => n.Offset == editor.Text.IndexOf("anchor", StringComparison.Ordinal)).Top;
            Assert.Equal(Anchor(r), Anchor(l), 1);
            Assert.Equal(r.ExtentHeight, l.ExtentHeight, 1);
            l.ScrollToEnd();
            await LayoutAsync(window);
            Assert.Equal(r.ExtentHeight - r.ViewportHeight, r.VerticalOffset, 1);
            r.ScrollToHome();
            await LayoutAsync(window);
            Assert.Equal(0, l.VerticalOffset);
            window.LinkScrollingCheck.IsChecked = false;
            await LayoutAsync(window);
            await LayoutAsync(window);
            Assert.True(Anchor(l) < Anchor(r));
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
        var window = new MainWindow(workspace, new TestFileInteraction());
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

            // Scroll again before idle processing resumes. The initiating pane
            // must remain able to update its linked destination.
            window.LeftEditor.ScrollToTopPosition(alignment.Left.Lines[120].Start);
            await Dispatcher.Yield(DispatcherPriority.Background);
            window.LeftEditor.ScrollToTopPosition(alignment.Left.Lines[140].Start);
            await LayoutAsync(window);
            Assert.True(window.RightEditor.TryGetTopPosition(out rightOffset, out _));
            Assert.Equal(alignment.Right.Lines[220].Start, rightOffset);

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
        var window = new MainWindow(workspace, new TestFileInteraction());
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

    [Fact]
    public Task VisibleHighlightCacheFollowsScrollingAndEvictsOffscreenBlocks() => RunStaAsync(async () =>
    {
        string left = string.Concat(Enumerable.Range(0, 600).Select(i => $"row {i}\n"));
        string right = string.Concat(Enumerable.Range(0, 600)
            .Select(i => i is 5 or 300 or 595 ? $"change {i}\n" : $"row {i}\n"));
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            window.LinkScrollingCheck.IsChecked = false;
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            var alignment = workspace.Alignment!;

            ScrollBoth(0);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            Assert.Equal(new[] { 0 }, workspace.InlineDetails.Keys.Order());

            ScrollBoth(285);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            Assert.Equal(new[] { 1 }, workspace.InlineDetails.Keys.Order());

            void ScrollBoth(int line)
            {
                window.LeftEditor.ScrollToTopPosition(alignment.Left.Lines[line].Start);
                window.RightEditor.ScrollToTopPosition(alignment.Right.Lines[line].Start);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task UnusualUtf16AndControlCharactersSurviveRenderingAndTransfer() => RunStaAsync(async () =>
    {
        const string left = "a\0b\ud800\nHebrew אבג and 😀";
        const string right = "a\0c\udc00\nHebrew אבג and 😀";
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            Assert.Equal(left, window.LeftEditor.Text);
            Assert.Equal(right, window.RightEditor.Text);
            Assert.Equal(1, workspace.ChangeCount);
            _ = Render(window);

            window.SetAlignedView(true);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            _ = Render(window);
            window.ReviewList.SelectedIndex = 0;
            Click(window.CopyToRightButton);
            await workspace.PendingComparison;
            Assert.Equal(left, window.RightEditor.Text);
            Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task DenseSingleLineDifferencesRenderInBothViews() => RunStaAsync(async () =>
    {
        string left = string.Concat(Enumerable.Repeat("same old ", 3000));
        string right = string.Concat(Enumerable.Repeat("same new ", 3000));
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            window.LeftEditor.InsertPlainText(left);
            window.RightEditor.InsertPlainText(right);
            await workspace.PendingComparison;
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.Equal(3000, workspace.InlineDetails[0].Length);
            Assert.True(ContainsColor(Render(window), 249, 180, 185));

            window.SetAlignedView(true);
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.Single(window.ReviewList.Items);
            var review = Render(window);
            Assert.False(ContainsColor(review, 229, 246, 234));
            Assert.True(ContainsColor(review, 166, 227, 184));
            Assert.True(ContainsColor(review, 249, 180, 185));
            var scroll = FindVisualChild<ScrollViewer>(window.ReviewList);
            Assert.NotNull(scroll);
            Assert.True(scroll.ScrollableHeight > 0);
            scroll.ScrollToEnd();
            await LayoutAsync(window, 864, 480);
            Assert.True(scroll.VerticalOffset > 0);
            var text = FindVisualChild<ReviewTextElement>(window.ReviewList);
            Assert.NotNull(text);
            Assert.True(text.ActualHeight + text.Margin.Top + text.Margin.Bottom + 1 >= text.DesiredSize.Height);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task RapidEditingFilterAndHighlightChangesLeaveOnlyTheFinalResult() => RunStaAsync(async () =>
    {
        var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.FromMilliseconds(20));
        var window = new MainWindow(workspace, new TestFileInteraction());
        try
        {
            await LayoutAsync(window);
            for (int i = 0; i < 40; i++)
            {
                window.LeftEditor.Document.Replace(0, window.LeftEditor.Document.TextLength, $"left {i}\ncommon\n");
                window.RightEditor.Document.Replace(0, window.RightEditor.Document.TextLength, $"right {i}\ncommon\n");
                workspace.IgnoreCase = i % 2 == 0;
                workspace.DetailLevel = (InlineDetailLevel)(i % 3);
                if (i % 4 == 0)
                {
                    _ = workspace.CompareNowAsync();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                }
            }

            workspace.ResetFilters();
            workspace.DetailLevel = InlineDetailLevel.Characters;
            await workspace.CompareNowAsync();
            await LayoutAsync(window);
            await workspace.PendingDetails;
            await LayoutAsync(window);
            Assert.Equal(window.LeftEditor.Text, workspace.Result!.Left);
            Assert.Equal(window.RightEditor.Text, workspace.Result.Right);
            Assert.Same(workspace.Result, workspace.Alignment!.Comparison);
            Assert.Equal(ComparisonActivity.Complete, workspace.Activity);
            Assert.Equal(1, workspace.ChangeCount);
            Assert.All(workspace.InlineDetails.Keys, index => Assert.Equal(0, index));
        }
        finally
        {
            window.Close();
        }
    });

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T match)
            return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (FindVisualChild<T>(VisualTreeHelper.GetChild(parent, i)) is { } found)
                return found;
        }
        return null;
    }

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

    private static void AssertFits(MainWindow window, FrameworkElement element)
    {
        var content = (FrameworkElement)window.Content;
        var bounds = element.TransformToAncestor(content).TransformBounds(new Rect(element.RenderSize));
        Assert.InRange(bounds.Left, 0, content.ActualWidth);
        Assert.InRange(bounds.Top, 0, content.ActualHeight);
        Assert.True(bounds.Right <= content.ActualWidth + 1);
        Assert.True(bounds.Bottom <= content.ActualHeight + 1);
    }

    private static async Task LayoutAsync(MainWindow window, int width = 1200, int height = 720)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static RenderTargetBitmap Render(MainWindow window, int width = 1200, int height = 720)
    {
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var drawing = background.RenderOpen())
            drawing.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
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
