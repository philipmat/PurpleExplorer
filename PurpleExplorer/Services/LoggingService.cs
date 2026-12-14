using System.Text;

namespace PurpleExplorer.Services;

public class LoggingService : ReactiveObject, ILoggingService
{
    private readonly StringBuilder _log = new();

    public string Logs => _log.ToString();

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
