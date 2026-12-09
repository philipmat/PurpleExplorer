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

    public async Task ShowSettings()
    {
        AppSettings settings = _appState.AppSettings;
        ThemePreference previousTheme = settings.Theme;
        MessageContentFormat previousContentFormat = settings.DefaultMessageContentFormat;
        MessageContentFontPreference previousContentFont = settings.MessageContentFont;
        bool previousAutomaticallyFormat = settings.AutomaticallyFormatMessageContent;
        bool previousHighlightSyntax = settings.HighlightMessageContentSyntax;
        bool previousShowCommandBar = settings.ShowCommandBar;
        bool previousSeparateWindows = settings.OpenConnectionsInSeparateWindows;
        bool previousSecureConnectionDisplay = settings.SecureConnectionDisplay;
        StartupConnectionPreference previousStartupConnection = settings.StartupConnection;
        await ModalWindowHelper.ShowModalWindow<AppSettingsWindow>((AppState)_appState);
        foreach (MainWindowViewModel viewModel in WindowHelper.MainWindowViewModels)
            viewModel.OnTreeFilterHistoryLimitChanged();

        if (settings.Theme == previousTheme &&
            settings.DefaultMessageContentFormat == previousContentFormat &&
            settings.MessageContentFont == previousContentFont &&
            settings.AutomaticallyFormatMessageContent == previousAutomaticallyFormat &&
            settings.HighlightMessageContentSyntax == previousHighlightSyntax &&
            settings.ShowCommandBar == previousShowCommandBar &&
            settings.OpenConnectionsInSeparateWindows == previousSeparateWindows &&
            settings.SecureConnectionDisplay == previousSecureConnectionDisplay &&
            settings.StartupConnection == previousStartupConnection) return;

        try
        {
            await Locator.Current.GetService<ISuspensionDriver>()!.SaveState(_appState);
        }
        catch (Exception ex)
        {
            await MessageBoxHelper.ShowError($"Could not save app settings: {ex.Message}");
        }
    }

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

    /// <summary>Closes every window; closing only the first one would leave the others running.</summary>
    public void Exit()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }
}
