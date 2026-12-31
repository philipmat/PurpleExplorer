using Avalonia;

namespace PurpleExplorer.Tests;

public class LogPanelTests
{
    [AvaloniaTheory]
    [InlineData("{}", 100)]
    [InlineData("{\"LogPanelHeight\":175}", 175)]
    public void LogHeightRestoresAndUpdatesWhenDraggingDivider(string settingsJson, double expectedHeight)
    {
        var state = new AppState { AppSettings = JsonConvert.DeserializeObject<AppSettings>(settingsJson)! };
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        var window = new MainWindow
        {
            PromptForConnectionOnOpen = false, DataContext = new MainWindowViewModel(), Width = 1200, Height = 700
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var splitter = window.FindControl<GridSplitter>("LogSplitter")!;
            var log = window.FindControl<TextBox>("LogBox")!;
            var messages = window.FindControl<TabControl>("MessageTabs")!;
            Assert.Equal(expectedHeight, log.Bounds.Height);
            var messagesHeight = messages.Bounds.Height;
            var start = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value;
            var end = start.WithY(start.Y - 60);

            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            window.UpdateLayout();

            Assert.Equal(expectedHeight + 60, log.Bounds.Height);
            Assert.Equal(messagesHeight - 60, messages.Bounds.Height);
            var saved = JsonConvert.SerializeObject(state);
            Assert.Equal(log.Bounds.Height, JsonConvert.DeserializeObject<AppState>(saved)!.AppSettings.LogPanelHeight);
        }
        finally
        {
            window.Close();
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }
}
