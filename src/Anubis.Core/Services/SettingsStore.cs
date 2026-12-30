using System.Text.Json;
using System.Text.Json.Serialization;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string FilePath { get; }
    public AppSettings Settings { get; private set; }

    public SettingsStore(string? baseDir = null)
    {
        baseDir ??= DefaultDataDir();
        Directory.CreateDirectory(baseDir);
        FilePath = Path.Combine(baseDir, "settings.json");
        Settings = Load();
    }

    public static string DefaultDataDir()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(appData, "Anubis");
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (s != null)
                {
                    if (s.RelayPort is <= 1024 or >= 65535) s.RelayPort = 31416;
                    if (s.Language != "en") s.Language = "ar";
                    return s;
                }
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Settings, JsonOptions));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { }
    }
}
