using System.Text;

namespace PurpleExplorer.Services;

public class LoggingService : ReactiveObject, ILoggingService
{
    private readonly StringBuilder _log = new();

    public string Logs => _log.ToString();

    public void Log(string message)
    {
        _log.Append($"[{DateTime.Now:dd/MM/yyyy hh:mm:ss tt}] {message}\n");
        this.RaisePropertyChanged(nameof(Logs));
    }
}
