using System.Text.Json;

namespace UncheckyNg.Core;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string GetAppDataDir()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "UncheckyNg");
    }

    public static string GetDefaultSettingsPath() =>
        Path.Combine(GetAppDataDir(), "settings.json");

    public static AppSettings Load(string? path = null)
    {
        var target = path ?? GetDefaultSettingsPath();
        if (!File.Exists(target))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(target);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings, string? path = null)
    {
        var target = path ?? GetDefaultSettingsPath();
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(target, json);
    }
}
