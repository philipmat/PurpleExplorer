using System.Text;
using Avalonia.Platform.Storage;
using Newtonsoft.Json;

namespace PurpleExplorer.Helpers;

public static class MessageExportHelper
{
    public static async Task Export(Window window, IReadOnlyCollection<Message> messages)
    {
        if (messages.Count == 0)
        {
            await MessageBoxHelper.ShowError("Select one or more messages to export.", window);
            return;
        }

        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export messages",
                SuggestedFileName = $"SBMessages-{DateTime.Now:yyyy-MM-dd'T'HH-mm-ss}.json",
                DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            if (file is null) return;

            var exports = messages.Select(message =>
            {
                var fields = typeof(ServiceBusReceivedMessage).GetProperties()
                    .Where(property => property.CanRead && property.GetIndexParameters().Length == 0 && property.Name != "Body")
                    .ToDictionary(property => property.Name, property => property.GetValue(message.ReceivedMessage));
                byte[] body = message.ReceivedMessage.Body.ToArray();
                try
                {
                    fields["Body"] = new UTF8Encoding(false, true).GetString(body);
                }
                catch (DecoderFallbackException)
                {
                    fields["BodyBase64"] = Convert.ToBase64String(body);
                }
                fields["IsDeadLetterQueue"] = message.IsDlq;
                return fields;
            }).ToArray();
            string json = JsonConvert.SerializeObject(exports, Formatting.Indented);
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(json);
        }
        catch (Exception ex)
        {
            await MessageBoxHelper.ShowError($"Could not export messages: {ex.Message}", window);
        }
    }
}
