using Avalonia.Interactivity;

namespace PurpleExplorer.Views;

public class AboutWindow : Window
{
    public AboutWindow()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnOkClick(object? sender, RoutedEventArgs e) => Close();
}
