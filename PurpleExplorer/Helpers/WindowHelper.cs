using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using PurpleExplorer.ViewModels;
using PurpleExplorer.Views;

namespace PurpleExplorer.Helpers;

/// <summary>
///     Tracks the open main windows (one per connection when <c>OpenConnectionsInSeparateWindows</c> is set) and picks
///     the window that dialogs belong to.
/// </summary>
public static class WindowHelper
{
    private static MainWindow? _lastActiveMainWindow;

    public static IEnumerable<MainWindow> MainWindows => Desktop?.Windows.OfType<MainWindow>() ?? [];

    public static IEnumerable<MainWindowViewModel> MainWindowViewModels =>
        MainWindows.Select(window => window.DataContext).OfType<MainWindowViewModel>();

    private static IClassicDesktopStyleApplicationLifetime? Desktop =>
        Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    /// <summary>
    ///     The window a dialog should be modal to: the active window (which may itself be a dialog), else the main
    ///     window used last, so a dialog raised while the app is in the background still lands on that window.
    /// </summary>
    public static Window? GetDialogOwner()
    {
        if (Desktop is not { } desktop) return null;

        return desktop.Windows.FirstOrDefault(window => window.IsActive)
               ?? (_lastActiveMainWindow is { } last && desktop.Windows.Contains(last) ? last : null)
               ?? desktop.Windows.OfType<MainWindow>().FirstOrDefault()
               ?? desktop.MainWindow;
    }

    public static MainWindow OpenMainWindow(MainWindowViewModel viewModel, bool promptForConnection)
    {
        var window = new MainWindow
        {
            DataContext = viewModel,
            PromptForConnectionOnOpen = promptForConnection
        };
        if (Desktop is { } desktop) desktop.MainWindow ??= window;
        window.Show();
        return window;
    }

    public static MainWindow? FindWindow(MainWindowViewModel viewModel) =>
        MainWindows.FirstOrDefault(window => ReferenceEquals(window.DataContext, viewModel));

    internal static void OnMainWindowActivated(MainWindow window) => _lastActiveMainWindow = window;

    /// <summary>Keeps <c>desktop.MainWindow</c> pointing at an open window once the first one closes.</summary>
    internal static void OnMainWindowClosed(MainWindow window)
    {
        if (ReferenceEquals(_lastActiveMainWindow, window)) _lastActiveMainWindow = null;
        if (Desktop is { } desktop && ReferenceEquals(desktop.MainWindow, window))
            desktop.MainWindow = desktop.Windows.OfType<MainWindow>().FirstOrDefault(other => other != window);
    }
}
