using System.Reactive.Linq;
using Splat;

namespace PurpleExplorer.ViewModels;

public class AddMessageWindowViewModal : DialogViewModelBase
{
    private readonly IAppState _appState;
    private readonly ISuspensionDriver _suspensionDriver;

    public AddMessageWindowViewModal(IAppState? appState = null, ISuspensionDriver? suspensionDriver = null)
    {
        _appState = appState ?? Locator.Current.GetService<IAppState>()!;
        _suspensionDriver = suspensionDriver ?? Locator.Current.GetService<ISuspensionDriver>()!;
        SavedMessages = _appState.SavedMessages;
        ApplicationProperties = new ObservableCollection<ApplicationProperty>();
    }

    public string? Message
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? Title
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<SavedMessage> SavedMessages { get; set; }

    public ObservableCollection<ApplicationProperty> ApplicationProperties { get; set; }

    public async Task SaveMessage()
    {
        if (string.IsNullOrWhiteSpace(Message) || string.IsNullOrWhiteSpace(Title)) return;

        var newMessage = new SavedMessage
        {
            Message = Message,
            Title = Title,
            ApplicationProperties = [.. ApplicationProperties]
        };
        SavedMessages.Add(newMessage);

        try
        {
            await _suspensionDriver.SaveState(_appState);
        }
        catch (Exception ex)
        {
            SavedMessages.Remove(newMessage);
            await MessageBoxHelper.ShowError($"Could not save the message: {ex.Message}");
        }
    }
}
