namespace PurpleExplorer.Services;

/// <summary>
/// Locates <c>appstate.json</c>: in a <c>PurpleExplorer</c> folder under <see cref="Environment.SpecialFolder.ApplicationData"/>.
/// Earlier versions wrote it to the current directory; <see cref="LegacyFilePath"/> points there so it can be migrated.
/// </summary>
public static class AppStateLocation
{
    private const string FileName = "appstate.json";
    private const string FolderName = "PurpleExplorer";

    private static readonly string[] CompanionSuffixes = ["", ".backup"];

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        FolderName,
        FileName);

    public static string LegacyFilePath => Path.GetFullPath(FileName);

    /// <summary>
    /// True when a state file (or its backup) exists in the current directory but neither exists in the application
    /// data folder yet. The backup counts because the suspension driver falls back to it when the main file is missing.
    /// </summary>
    public static bool IsLegacyMigrationAvailable() =>
        CompanionSuffixes.Any(suffix => File.Exists(LegacyFilePath + suffix)) &&
        !CompanionSuffixes.Any(suffix => File.Exists(FilePath + suffix));

    /// <summary>
    /// Ensures the application data folder exists, so the state file can be written there.
    /// </summary>
    public static void EnsureFolderExists() => Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

    /// <summary>
    /// Moves the state file (and its backup, if any) from the current directory to the application data folder.
    /// </summary>
    public static void MoveLegacyFile()
    {
        EnsureFolderExists();
        foreach (string suffix in CompanionSuffixes)
        {
            string source = LegacyFilePath + suffix;
            string target = FilePath + suffix;
            if (File.Exists(source) && !File.Exists(target))
                File.Move(source, target);
        }
    }
}
