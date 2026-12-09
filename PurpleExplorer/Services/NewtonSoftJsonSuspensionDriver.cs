using System.Reactive;
using System.Reactive.Linq;
using Newtonsoft.Json;

namespace PurpleExplorer.Services;

public class NewtonsoftJsonSuspensionDriver(string file) : ISuspensionDriver
{
    private readonly object _saveLock = new();

    private readonly JsonSerializerSettings _settings = new()
    {
        TypeNameHandling = TypeNameHandling.All,
        Formatting = Formatting.Indented
    };

    public IObservable<Unit> InvalidateState()
    {
        if (File.Exists(file))
        {
            ConsoleColor initial = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Detected invalid state. Will move {file} to {file}.broken");
            Console.ForegroundColor = initial;

            try
            {
                if (File.Exists(file + ".broken")) File.Delete(file + ".broken");
                File.Move(file, file + ".broken");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error moving invalid state file: {ex.Message}");
            }
        }

        return Observable.Return(Unit.Default);
    }

    public IObservable<object> LoadState()
    {
        try
        {
            string? lines = ReadLocked(file);
            if (lines != null)
            {
                var state = JsonConvert.DeserializeObject<object>(lines, _settings);
                if (state != null) return Observable.Return(state);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading state from {file}: {ex.Message}");
        }

        string backupFile = file + ".backup";
        try
        {
            string? lines = ReadLocked(backupFile);
            if (lines != null)
            {
                Console.WriteLine($"Attempting to load state from backup: {Path.GetFullPath(backupFile)}");
                var state = JsonConvert.DeserializeObject<object>(lines, _settings);
                if (state != null) return Observable.Return(state);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading state from backup {backupFile}: {ex.Message}");
        }

        return Observable.Throw<object>(new FileNotFoundException(file));
    }

    public IObservable<Unit> SaveState(object state)
    {
        try
        {
            string lines = JsonConvert.SerializeObject(state, _settings);
            Console.WriteLine($"Saving state: will write {lines.Length} characters to {Path.GetFullPath(file)}");

            string backupFile = file + ".backup";
            string tempFile = file + ".tmp";

            lock (_saveLock)
            {
                File.WriteAllText(tempFile, lines);
                if (File.Exists(file)) File.Copy(file, backupFile, true);
                File.Move(tempFile, file, true);
            }

            return Observable.Return(Unit.Default);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving state: {ex.Message}");
            return Observable.Throw<Unit>(ex);
        }
    }

    private string? ReadLocked(string path)
    {
        lock (_saveLock)
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }
}
