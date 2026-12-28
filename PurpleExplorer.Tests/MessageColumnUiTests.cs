using System.ComponentModel;
using Avalonia.Interactivity;
using MenuItem = Avalonia.Controls.MenuItem;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Projektanker.Icons.Avalonia;
using Projektanker.Icons.Avalonia.FontAwesome;
using Projektanker.Icons.Avalonia.MaterialDesign;
using PurpleExplorer.Models;
using PurpleExplorer.ViewModels;
using PurpleExplorer.Views;
using Splat;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(PurpleExplorer.Tests.ColumnTestApp))]

namespace PurpleExplorer.Tests;

public class ColumnTestApp : Application
{
    static ColumnTestApp() =>
        IconProvider.Current.Register<FontAwesomeIconProvider>().Register<MaterialDesignIconProvider>();

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<ColumnTestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public override void Initialize()
    {
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://PurpleExplorer.Tests/"))
        {
            Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml")
        });
    }
}

public class MessageColumnUiTests
{
    [AvaloniaFact]
    public void SettingsDragAndVisibilityOnlyAffectSelectedGrid()
    {
        var state = new AppState();
        var window = new AppSettingsWindow { DataContext = state };
        window.SelectMessageColumns(true);
        window.Show();
        try
        {
            var rows = window.FindControl<StackPanel>("MessageColumnRows")!;
            Assert.Equal(8, rows.Children.Count);
            var first = rows.Children[0].GetVisualDescendants().OfType<CheckBox>().Single();
            Click(window, first, MouseButton.Left);
            Assert.False(state.AppSettings.DlqMessageColumns[0].IsVisible);
            var handle = rows.Children[0].GetVisualDescendants().OfType<TextBlock>().First();
            var start = Center(window, handle);
            var end = Center(window, rows.Children[2]);
            Assert.Same(handle, window.InputHitTest(start));
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new MessageColumn("SequenceNumber", false), state.AppSettings.DlqMessageColumns[2]);
            Assert.Equal(new MessageColumn("SequenceNumber"), state.AppSettings.ActiveMessageColumns[0]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsSidebarProtectsLastVisibleColumnAndCanReset()
    {
        var state = new AppState();
        var settings = state.AppSettings;
        settings.ActiveMessageColumns = settings.ActiveMessageColumns
            .Select(c => c with { IsVisible = c.Id == "Content" }).ToArray();
        var window = new AppSettingsWindow { DataContext = state };
        window.Show();
        try
        {
            Click(window, window.FindControl<ListBoxItem>("MessageColumnsItem")!, MouseButton.Left);
            var rows = window.FindControl<StackPanel>("MessageColumnRows")!;
            var boxes = rows.GetVisualDescendants().OfType<CheckBox>().ToArray();
            Assert.Equal(7, boxes.Length);
            Assert.False(Assert.Single(boxes, box => box.IsChecked == true).IsEnabled);
            var reset = window.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, "Reset to defaults"));
            Click(window, reset, MouseButton.Left);
            Assert.All(settings.ActiveMessageColumns, c => Assert.True(c.IsVisible));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TogglingColumnKeepsKeyboardFocus()
    {
        var state = new AppState();
        var window = new AppSettingsWindow { DataContext = state };
        window.SelectMessageColumns(false);
        window.Show();
        try
        {
            var rows = window.FindControl<StackPanel>("MessageColumnRows")!;
            var box = rows.Children[1].GetVisualDescendants().OfType<CheckBox>().Single();
            Assert.True(box.Focus(NavigationMethod.Tab));
            foreach (bool expected in new[] { false, true })
            {
                window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(expected, state.AppSettings.ActiveMessageColumns[1].IsVisible);
                Assert.Same(box, window.FocusManager!.GetFocusedElement());
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeaderActionsUpdateOnlyTheSelectedGrid(bool dlq)
    {
        var state = new AppState();
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        var window = new MainWindow
        {
            PromptForConnectionOnOpen = false, DataContext = new MainWindowViewModel(), Width = 1200, Height = 700
        };
        window.Show();
        try
        {
            window.FindControl<TabControl>("MessageTabs")!.SelectedIndex = dlq ? 1 : 0;
            window.UpdateLayout();
            var grid = window.FindControl<DataGrid>(dlq ? "DlqMessagesGrid" : "ActiveMessagesGrid")!;
            var header = grid.GetVisualDescendants().OfType<DataGridColumnHeader>()
                .Single(h => Equals(h.Content, "Message Id"));

            void InvokeMenu(string action)
            {
                Click(window, header, MouseButton.Right);
                Assert.True(header.ContextMenu?.IsOpen);
                var item = header.ContextMenu!.Items.OfType<MenuItem>().Single(i => Equals(i.Header, action));
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                header.ContextMenu.Close();
                Dispatcher.UIThread.RunJobs();
            }

            InvokeMenu("Sort Descending");
            Assert.Equal(ListSortDirection.Descending, Assert.Single(grid.CollectionView.SortDescriptions).Direction);
            InvokeMenu("Sort Ascending");
            Assert.Equal(ListSortDirection.Ascending, Assert.Single(grid.CollectionView.SortDescriptions).Direction);
            InvokeMenu("Hide Column");
            Assert.False(state.AppSettings.GetMessageColumns(dlq)[1].IsVisible);
            Assert.True(state.AppSettings.GetMessageColumns(!dlq)[1].IsVisible);
            Assert.False(grid.Columns[1].IsVisible);
            Assert.Empty(grid.CollectionView.SortDescriptions);
            state.AppSettings.ResetMessageColumns(dlq);
            Assert.True(grid.Columns[1].IsVisible);
            window.UpdateLayout();

            var start = Center(window, header);
            var end = Center(window, grid.GetVisualDescendants().OfType<DataGridColumnHeader>()
                .Single(h => Equals(h.Content, "Sequence Number"))) - new Point(20, 0);
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start - new Point(15, 0), RawInputModifiers.LeftMouseButton);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("MessageId", state.AppSettings.GetMessageColumns(dlq)[0].Id);
            Assert.Equal("SequenceNumber", state.AppSettings.GetMessageColumns(!dlq)[0].Id);

            state.AppSettings.SetMessageColumns(dlq, state.AppSettings.GetMessageColumns(dlq)
                .Select(c => c with { IsVisible = c.Id == "MessageId" }).ToArray());
            window.UpdateLayout();
            Click(window, header, MouseButton.Right);
            Assert.False(header.ContextMenu!.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Hide Column")).IsEnabled);
        }
        finally
        {
            window.Close();
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }

    private static Point Center(Window window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Click(Window window, Control control, MouseButton button)
    {
        var point = Center(window, control);
        window.MouseMove(point);
        window.MouseDown(point, button);
        window.MouseUp(point, button);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
