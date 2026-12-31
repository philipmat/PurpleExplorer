namespace PurpleExplorer.Views;

public class MessageDetailsWindow : Window
{
    public MessageDetailsWindow()
    {
        InitializeComponent();
        // On quit, every window is asked to close; wait for the main window to ask the user about this one.
        Closing += (_, e) =>
        {
            if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown &&
                HasPendingWork && Opener is { IsCloseConfirmed: false })
                e.Cancel = true;
        };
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

    /// <summary>The main window that opened the current message; this window closes along with it.</summary>
    internal MainWindow? Opener { get; private set; }

    /// <summary>The window's place among the stepped positions of open message windows.</summary>
    internal int CascadeSlot { get; init; }

    internal bool HasPendingWork => DataContext is MessageDetailsWindowViewModel { CanBeReplaced: false };

    /// <summary>Shows a message, replacing the current one if there is any.</summary>
    internal void SetMessage(MessageDetailsWindowViewModel viewModel, MainWindow opener)
    {
        Opener = opener;
        DataContext = viewModel;
        this.FindControl<ScrollViewer>("DetailsScrollViewer")!.ScrollToHome();
    }

    private async void ExportMessage_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MessageDetailsWindowViewModel { CurrentMessage: { } message })
            await MessageExportHelper.Export(this, [message]);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
