using System.Reactive.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using PurpleExplorer.Views;
using Splat;

namespace PurpleExplorer.ViewModels;

/// <summary>
///     Application-wide commands, shared by every main window and bound by the macOS application menu, which belongs
///     to the application rather than to any one window.
/// </summary>
public class AppViewModel : ViewModelBase
{
    private readonly IAppState _appState;

    public AppViewModel(IAppState? appState = null)
    {
        _appState = appState ?? Locator.Current.GetService<IAppState>()!;
    }

    public string? AppVersionText { get; } = typeof(AppViewModel).Assembly.GetName().Version?.ToString(3);

    public Task ShowSettings() => OpenSettings();

    public Task SelectMessageColumns(bool dlq) => OpenSettings(dlq);

    public async Task ShowAbout()
    {
        await MessageBoxHelper.ShowMessage(
            "About Purple Explorer",
            $"""
             Purple Explorer v{AppVersionText}
             Cross-platform Azure Service Bus explorer (Windows, macOS, Linux)

             Thank you for using Purple Explorer!
             For updated information on the functionalities that Purple Explorer supports, please visit:
             https://github.com/philipmat/PurpleExplorer
             """);
    }

    /// <summary>Closes every window; closing only the first one would leave the others running. A window can object.</summary>
    public void Exit()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.TryShutdown();
    }

    private async Task OpenSettings(bool? columnsForDlq = null)
    {
        await ModalWindowHelper.ShowModalWindow<AppSettingsWindow>((AppState)_appState, window =>
        {
            if (columnsForDlq is bool dlq) window.SelectMessageColumns(dlq);
        });
        foreach (MainWindowViewModel viewModel in WindowHelper.MainWindowViewModels)
            viewModel.OnTreeFilterHistoryLimitChanged();
    }
}
