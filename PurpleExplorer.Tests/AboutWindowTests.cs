using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PurpleExplorer.Models;
using PurpleExplorer.ViewModels;
using PurpleExplorer.Views;
using Xunit;

namespace PurpleExplorer.Tests;

public class AboutWindowTests
{
    [AvaloniaFact]
    public void ShowsVersionAndProjectLink()
    {
        var viewModel = new AppViewModel(new AppState());
        var window = new AboutWindow { DataContext = viewModel };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var link = window.GetVisualDescendants().OfType<HyperlinkButton>().Single();
            Assert.Equal(new Uri("https://github.com/philipmat/PurpleExplorer"), link.NavigateUri);
            Assert.True(link is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Focusable: true });

            string?[] texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("https://github.com/philipmat/PurpleExplorer", texts);
            Assert.Contains($"Purple Explorer v{viewModel.AppVersionText}", texts);
            Assert.Contains("(Windows, macOS, Linux) / MIT Licensed", texts);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Escape)]
    [InlineData(PhysicalKey.Enter)]
    public void KeyboardClosesWindow(PhysicalKey key)
    {
        var window = new AboutWindow { DataContext = new AppViewModel(new AppState()) };
        window.Show();

        window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.IsVisible);
    }
}
