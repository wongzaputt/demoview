using System.Text.Json;

namespace DemoView;

// %APPDATA%\DemoView\settings.json: belongs to this PC and this user.
public static class SettingsFile
{
    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DemoView", "settings.json");

    public static Settings Load()
    {
        try { return File.Exists(Path) ? Settings.FromJson(File.ReadAllText(Path)) : new Settings(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Write("Settings not read, starting with the usual ones: " + e.GetType().Name);
            return new Settings();
        }
    }

    // Settings that cannot be written never stop a demonstration.
    public static void Save(Settings settings)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var draft = Path + ".new"; // so that a power cut cannot leave half a file
            File.WriteAllText(draft, settings.ToJson());
            File.Move(draft, Path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("Settings not saved: " + e.GetType().Name); }
    }
}
