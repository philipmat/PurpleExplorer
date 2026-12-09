namespace PurpleExplorer.Views;

public class MessageDetailsWindow : Window
{
    public MessageDetailsWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif
        /*
        Opened += (sender, e) =>
        {
            var firstField = this.FindControl<Control>("MessageId");
            // firstField?.Focus();
        };
        */
    }

    private async void ExportMessage_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MessageDetailsWindowViewModel { CurrentMessage: { } message })
            await MessageExportHelper.Export(this, [message]);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
