using MsBox.Avalonia;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using MsBox.Avalonia.Models;

namespace PurpleExplorer.Helpers;

public static class MessageBoxHelper
{
    public static async Task<ButtonResult> ShowConfirmation(string title, string message, Window? owner = null)
        => await ShowMessageBox(ButtonEnum.YesNo, Icon.Warning, title, message, owner);

    // ReSharper disable once UnusedMethodReturnValue.Global
    public static async Task<ButtonResult> ShowError(string message, Window? owner = null)
        => await ShowMessageBox(ButtonEnum.Ok, Icon.Error, "Error", message, owner);

    // ReSharper disable once UnusedMethodReturnValue.Global
    public static async Task<ButtonResult> ShowMessage(string title, string message, Window? owner = null)
        => await ShowMessageBox(ButtonEnum.Ok, Icon.Info, title, message, owner);

    public static async Task<bool?> ConfirmClearingTreeFilters()
    {
        if (WindowHelper.GetDialogOwner() is not { } owner)
            return null;

        const string clearFilters = "Clear existing filters";
        const string keepFilters = "Keep existing filters";
        IMsBox<string> box = MessageBoxManager.GetMessageBoxCustom(
            new MessageBoxCustomParams
            {
                ContentTitle = "Apply message filter",
                ContentMessage = "Clear the existing filters or keep them applied?",
                ButtonDefinitions =
                [
                    new ButtonDefinition { Name = clearFilters },
                    new ButtonDefinition { Name = keepFilters, IsDefault = true },
                    new ButtonDefinition { Name = "Cancel", IsCancel = true }
                ],
                Icon = Icon.Info,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            });

        return await box.ShowWindowDialogAsync(owner) switch
        {
            clearFilters => true,
            keepFilters => false,
            _ => null
        };
    }

    /// <summary>
    /// Asks whether to move a state file found in the current directory to the application data folder.
    /// Shown as a standalone window at startup, before any other window exists.
    /// </summary>
    /// <returns>
    /// True to move the file; false to start with a new, empty state file; null when the dialog was closed without a
    /// choice.
    /// </returns>
    public static async Task<bool?> ConfirmMovingLegacyAppState(string legacyPath, string newPath)
    {
        const string moveFile = "Move file";
        const string startNew = "Start with a new file";
        IMsBox<string> box = MessageBoxManager.GetMessageBoxCustom(
            new MessageBoxCustomParams
            {
                ContentTitle = "Move settings file",
                ContentMessage =
                    $"""
                    PurpleExplorer now stores its settings, saved connections and saved messages in the application data folder.

                    A settings file was found in the current directory:
                    {legacyPath}

                    Move it to:
                    {newPath}

                    If you choose not to move it, PurpleExplorer starts with a new, empty settings file and the existing file is left where it is.
                    """,
                ButtonDefinitions =
                [
                    new ButtonDefinition { Name = moveFile, IsDefault = true },
                    new ButtonDefinition { Name = startNew, IsCancel = true }
                ],
                Icon = Icon.Question,
                CanResize = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            });

        return await box.ShowWindowAsync() switch
        {
            moveFile => true,
            startNew => false,
            _ => null
        };
    }

    /// <summary>
    /// Shows an error as a standalone window, for use before the main window exists.
    /// </summary>
    public static async Task ShowStartupError(string message)
    {
        IMsBox<ButtonResult> box = MessageBoxManager.GetMessageBoxStandard(
            new MessageBoxStandardParams
            {
                ButtonDefinitions = ButtonEnum.Ok,
                ContentTitle = "Error",
                ContentMessage = message,
                Icon = Icon.Error,
                CanResize = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            });
        await box.ShowWindowAsync();
    }

    /// <param name="owner">The window the box belongs to; when null or already closed, the active window is used.</param>
    private static async Task<ButtonResult> ShowMessageBox(
        ButtonEnum buttons,
        Icon icon,
        string title,
        string message,
        Window? owner = null)
    {
        IMsBox<ButtonResult> box = MessageBoxManager.GetMessageBoxStandard(
            new MessageBoxStandardParams
            {
                ButtonDefinitions = buttons,
                ContentTitle = title,
                ContentMessage = message,
                Icon = icon,
                CanResize = true,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            });

        Window? dialogOwner = owner is { IsVisible: true } ? owner : WindowHelper.GetDialogOwner();
        if (dialogOwner != null)
            return await box.ShowWindowDialogAsync(dialogOwner);

        return ButtonResult.None;
    }
}
