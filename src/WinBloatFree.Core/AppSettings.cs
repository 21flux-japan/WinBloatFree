using System.Text.Json;

namespace WinBloatFree.Core;

/// <summary>Local preferences, saved under ProgramData\WinBloatFree next to the history folder.</summary>
public sealed class AppSettings
{
    public string Language { get; set; } = Loc.System;

    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WinBloatFree");

    public static string DefaultPath() => Path.Combine(DefaultDirectory(), "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath();
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), SelectionProfile.JsonOptions);
                if (s is not null)
                {
                    var lang = (s.Language ?? Loc.System).Trim().ToLowerInvariant();
                    s.Language = lang is Loc.System or Loc.English or Loc.Japanese ? lang : Loc.System;
                    return s;
                }
            }
        }
        catch (JsonException) { }
        catch (IOException) { }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath();
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, SelectionProfile.JsonOptions));
    }
}
