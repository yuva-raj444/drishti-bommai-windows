using System.IO;
using System.Text.Json;

namespace LuckyCharm.Windows;

public sealed class CharmSettings
{
    public string? FrontImage { get; set; }
    public string? BackImage { get; set; }
    public string CardColor { get; set; } = "#F4F5F7";
    public string StrapColor { get; set; } = "#17191F";
    public bool Topmost { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public double? Left { get; set; }
    public double? Top { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LuckyCharm", "settings.json");

    public static CharmSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<CharmSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
