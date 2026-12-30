using System.Text;

namespace PurpleExplorer.Services;

public class LoggingService : ReactiveObject, ILoggingService
{
    private readonly StringBuilder _log = new();

    public string Logs => _log.ToString();

    public static string FormatLastRetrieved(DateTimeOffset retrieved, DateTimeOffset now)
    {
        TimeSpan elapsed = now - retrieved;
        (int count, string unit) = elapsed switch
        {
            { Days: > 0 } => (elapsed.Days, "day"),
            { Hours: > 0 } => (elapsed.Hours, "hour"),
            { Minutes: > 0 } => (elapsed.Minutes, "minute"),
            _ => (elapsed.Seconds, "second")
        };
        string age = count <= 0 ? "just now" : $"{count} {unit}{(count == 1 ? "" : "s")} ago";
        return $"Last retrieved {retrieved.LocalDateTime:G} ({age})";
    }

    public void Log(string message)
    {
        if (_log.Length > 0)
        {
            _log.Append("\n");
        }
        _log.Append($"[{DateTime.Now:s}] {message}");
        this.RaisePropertyChanged(nameof(Logs));
    }
}
