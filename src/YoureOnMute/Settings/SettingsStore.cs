using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YoureOnMute.Settings;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as settings.json in the app's local data folder:
/// the package's LocalFolder when installed from MSIX, or %LOCALAPPDATA%\YoureOnMute when run
/// unpackaged (dotnet run). A missing or damaged file falls back to the defaults.
/// </summary>
public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string FilePath { get; } = Path.Combine(GetFolder(), "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Damaged or unreadable: start from the defaults. The next save replaces the file.
        }
        return new AppSettings();
    }

    /// <summary>Writes to a temporary file first and then swaps it in, so a crash can't leave half a file.</summary>
    public static void Save(AppSettings settings)
    {
        try
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not worth interrupting the user over: the setting still applies until the app quits.
        }
    }

    private static string GetFolder()
    {
        string folder;
        try
        {
            folder = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        }
        catch (InvalidOperationException)
        {
            // No package identity (unpackaged dev run).
            folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoureOnMute");
        }
        Directory.CreateDirectory(folder);
        return folder;
    }
}
