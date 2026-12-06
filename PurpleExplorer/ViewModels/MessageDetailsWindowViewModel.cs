using System;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using MsBox.Avalonia.Enums;
using PurpleExplorer.Helpers;
using PurpleExplorer.Models;
using PurpleExplorer.Services;
using ReactiveUI;
using Splat;

namespace PurpleExplorer.ViewModels;

public class MessageDetailsWindowViewModel : ViewModelBase
{
    private readonly bool _automaticallyFormatContent;
    private readonly Message? _currentMessage;
    private readonly MessageContentFormat _defaultContentFormat;
    private readonly bool _highlightContentSyntax;
    private readonly ILoggingService _loggingService;
    private readonly IQueueHelper _queueHelper;
    private readonly ITopicHelper _topicHelper;
    private string? _contentFormatError;
    private string? _formattedContent;

    public MessageDetailsWindowViewModel(
        ITopicHelper? topicHelper = null,
        ILoggingService? loggingService = null,
        IQueueHelper? queueHelper = null)
    {
        _loggingService = loggingService ?? new LoggingService();
        _topicHelper = topicHelper ?? Locator.Current.GetService<ITopicHelper>()!;
        _queueHelper = queueHelper ?? Locator.Current.GetService<IQueueHelper>()!;
        AppSettings settings = Locator.Current.GetService<IAppState>()?.AppSettings ?? new AppSettings();
        _defaultContentFormat = settings.DefaultMessageContentFormat;
        _automaticallyFormatContent = settings.AutomaticallyFormatMessageContent;
        _highlightContentSyntax = settings.HighlightMessageContentSyntax;

        DeleteMessageCommand = ReactiveCommand.CreateFromTask<Window>(DeleteMessage);
        CloseWindowCommand = ReactiveCommand.Create<Window>(CloseWindow);
        ResubmitMessageCommand = ReactiveCommand.CreateFromTask<Window>(ResubmitMessage);
        DeadLetterMessageCommand = ReactiveCommand.CreateFromTask(DeadLetterMessage);
        ToggleContentFormatCommand = ReactiveCommand.Create(ToggleContentFormat);
    }

    public required ServiceBusSubscription? Subscription { get; init; }
    public required ServiceBusQueue? Queue { get; init; }

    public ICommand DeleteMessageCommand { get; }
    public ICommand CloseWindowCommand { get; }
    public ICommand ResubmitMessageCommand { get; }
    public ICommand DeadLetterMessageCommand { get; }
    public ICommand ToggleContentFormatCommand { get; }

    public required Message? CurrentMessage
    {
        get => _currentMessage;
        init
        {
            _currentMessage = value;
            if (_automaticallyFormatContent && value is { } message && ContentFormat is { } format)
                _formattedContent = MessageContentFormatter.TryFormat(message.Content, format);
        }
    }

    public bool MessageDeleted { get; private set; }

    public MessageContentFormat? ContentSyntax => _highlightContentSyntax ? ContentFormat : null;
    public bool CanFormatContent => ContentFormat.HasValue;
    public string? DisplayContent => _formattedContent ?? CurrentMessage?.Content;
    public string ContentFormatAction => _formattedContent is null ? $"Format as {ContentFormatName}" : "Show Original";

    public string? ContentFormatError
    {
        get => _contentFormatError;
        private set => this.RaiseAndSetIfChanged(ref _contentFormatError, value);
    }

    private MessageContentFormat? ContentFormat =>
        CurrentMessage is { } message && !string.IsNullOrWhiteSpace(message.Content)
            ? MessageContentFormatter.ResolveFormat(message.ContentType, _defaultContentFormat)
            : null;

    private string? ContentFormatName => ContentFormat?.ToString().ToUpperInvariant();

    // The namespace the message belongs to; with several namespaces open, any other connection is the wrong one.
    private ServiceBusConnectionString? MessageConnectionString =>
        Subscription?.Topic?.ServiceBus?.ConnectionString ?? Queue?.ServiceBus?.ConnectionString;

    private void ToggleContentFormat()
    {
        if (CurrentMessage is not { } message || ContentFormat is not { } format) return;

        if (_formattedContent is null)
        {
            _formattedContent = MessageContentFormatter.TryFormat(message.Content, format);
            ContentFormatError = _formattedContent is null ? $"Could not format content as {ContentFormatName}." : null;
        }
        else
        {
            _formattedContent = null;
        }

        this.RaisePropertyChanged(nameof(DisplayContent));
        this.RaisePropertyChanged(nameof(ContentFormatAction));
    }

    private async Task DeleteMessage(Window window)
    {
        if (CurrentMessage is null) return;
        if (MessageConnectionString is null) return;

        _loggingService.Log(
            "DANGER NOTE: Deleting requires receiving all the messages up to the selected message to perform this action and this increases the DeliveryCount of the messages");
        string? deletingPath = null;
        if (Subscription is { Topic: not null })
            deletingPath = CurrentMessage.IsDlq
                ? $"{Subscription.Topic.Name}/{Subscription.Name}/$DeadLetterQueue"
                : $"{Subscription.Topic.Name}/{Subscription.Name}";

        if (Queue != null)
            deletingPath = CurrentMessage.IsDlq
                ? $"{Queue.Name}/$DeadLetterQueue"
                : $"{Queue.Name}";
        if (string.IsNullOrEmpty(deletingPath)) return;

        ButtonResult buttonResult = await MessageBoxHelper.ShowConfirmation(
            $"Deleting message from {deletingPath}",
            $"DANGER!!! READ CAREFULLY \n" +
            $"Deleting requires receiving all the messages up to the selected message to perform this action and this increases the DeliveryCount of the messages. \n" +
            $"There can be consequences to other messages in this subscription, Are you sure? \n \n" +
            $"Are you sure you would like to delete the message with ID: {CurrentMessage.MessageId} AND increase the delivery count of ALL the messages before it?");

        // Because buttonResult can be None or No
        if (buttonResult != ButtonResult.Yes) return;

        _loggingService.Log(
            $"User accepted to receive messages in order to delete message {CurrentMessage.MessageId}. This is going to increases the DeliveryCount of the messages before it.");
        _loggingService.Log($"Deleting message {CurrentMessage.MessageId}... (might take some seconds)");

        try
        {
            if (Subscription != null)
            {
                ServiceBusConnectionString? connectionString = Subscription.Topic?.ServiceBus?.ConnectionString;
                if (connectionString == null)
                    throw new InvalidOperationException("The subscription connection is no longer available.");
                if (connectionString != null)
                {
                    await _topicHelper.DeleteMessage(
                        connectionString,
                        Subscription.Topic!.Name,
                        Subscription.Name,
                        CurrentMessage,
                        CurrentMessage.IsDlq);

                    if (!CurrentMessage.IsDlq)
                        Subscription.RemoveMessage(CurrentMessage.SequenceNumber);
                    else
                        Subscription.RemoveDlqMessage(CurrentMessage.SequenceNumber);
                }
            }

            else if (Queue != null)
            {
                ServiceBusConnectionString? connectionString = Queue.ServiceBus?.ConnectionString;
                if (connectionString == null)
                    throw new InvalidOperationException("The queue connection is no longer available.");

                if (connectionString != null)
                {
                    await _queueHelper.DeleteMessage(
                        connectionString,
                        Queue.Name,
                        CurrentMessage,
                        CurrentMessage.IsDlq);

                    if (!CurrentMessage.IsDlq)
                        Queue.RemoveMessage(CurrentMessage.SequenceNumber);
                    else
                        Queue.RemoveDlqMessage(CurrentMessage.SequenceNumber);
                }
            }
            else
            {
                throw new InvalidOperationException("The message's queue or subscription is no longer available.");
            }

            _loggingService.Log($"Message deleted, MessageId: {CurrentMessage.MessageId}");
            MessageDeleted = true;
            window.Close();
        }
        catch (Exception ex)
        {
            _loggingService.Log($"Error deleting message: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not delete the message: {ex.Message}");
        }
    }

    private static void CloseWindow(Window window)
    {
        // _loggingService.Log("Closing window");
        window.Close();
    }

    private async Task ResubmitMessage(Window window)
    {
        if (CurrentMessage is null) return;
        if (MessageConnectionString is not { } connectionString) return;
        _loggingService.Log($"Resending DLQ message: {CurrentMessage!.MessageId}");

        try
        {
            if (Subscription is { Topic: not null })
                await _topicHelper.ResubmitDlqMessage(
                    connectionString,
                    Subscription.Topic.Name,
                    Subscription.Name,
                    CurrentMessage);

            else if (Queue != null)
                await _queueHelper.ResubmitDlqMessage(connectionString, Queue.Name, CurrentMessage);
            else
                throw new InvalidOperationException("The message's queue or subscription is no longer available.");

            _loggingService.Log($"Resent DLQ message: {CurrentMessage.MessageId}");
            if (Subscription is not null)
                Subscription.RemoveDlqMessage(CurrentMessage.SequenceNumber);
            else if (Queue is not null)
                Queue.RemoveDlqMessage(CurrentMessage.SequenceNumber);
            MessageDeleted = true;
            window.Close();
        }
        catch (Exception ex)
        {
            _loggingService.Log($"Error resubmitting message: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not resubmit the message: {ex.Message}");
        }
    }

    private async Task DeadLetterMessage()
    {
        if (CurrentMessage is null) return;
        if (MessageConnectionString is not { } connectionString) return;

        _loggingService.Log(
            "DANGER NOTE: Sending to dead-letter requires receiving all the messages up to the selected message to perform this action and this increases the DeliveryCount of the messages");
        ButtonResult buttonResult = await MessageBoxHelper.ShowConfirmation(
            "Sending message to dead-letter",
            $"DANGER!!! READ CAREFULLY \n" +
            $"Sending to dead-letter requires receiving all the messages up to the selected message to perform this action and this increases the DeliveryCount of the messages. \n" +
            $"There can be consequences to other messages in this subscription, Are you sure? \n \n" +
            $"Are you sure you would like to send the message {CurrentMessage.MessageId} AND increase the delivery count of ALL the messages before it?");

        // Because buttonResult can be None or No
        if (buttonResult != ButtonResult.Yes) return;

        _loggingService.Log(
            $"User accepted to receive messages in order to send message {CurrentMessage.MessageId} to dead-letter. This is going to increases the DeliveryCount of the messages before it.");
        _loggingService.Log($"Sending message: {CurrentMessage.MessageId} to dead-letter");

        try
        {
            if (Subscription is { Topic: not null })
                await _topicHelper.DeadLetterMessage(
                    connectionString,
                    Subscription.Topic.Name,
                    Subscription.Name,
                    CurrentMessage);

            else if (Queue != null)
                await _queueHelper.DeadletterMessage(connectionString, Queue.Name, CurrentMessage);
            else
                throw new InvalidOperationException("The message's queue or subscription is no longer available.");

            _loggingService.Log($"Sent message: {CurrentMessage.MessageId} to dead-letter");
        }
        catch (Exception ex)
        {
            _loggingService.Log($"Error sending message to dead-letter: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not send the message to dead-letter: {ex.Message}");
        }
    }
}
