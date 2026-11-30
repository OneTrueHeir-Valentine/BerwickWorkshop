using System.IO;
using System.Text.Json;
using System.Windows;

namespace Berwick.Workshop;

internal sealed class ViewPreferences
{
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Berwick Workshop", "view-preferences.json");
    internal static ViewPreferences Current { get; } = Load();
    public ViewPreferences() { }

    public int TextSize { get; set; } = 14;
    public bool Compact { get; set; }
    public Dictionary<string, double> SplitShares { get; set; } = new();
    public Dictionary<string, List<string>> Bookmarks { get; set; } = new();

    private static ViewPreferences Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<ViewPreferences>(File.ReadAllText(FilePath));
            if (settings is not null)
            {
                settings.TextSize = Math.Clamp(settings.TextSize, 12, 18);
                settings.SplitShares ??= new();
                settings.Bookmarks ??= new();
                return settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    internal void Apply()
    {
        var resources = Application.Current.Resources;
        resources["InterfaceTextSize"] = (double)TextSize;
        resources["TableRowHeight"] = (double)(Compact ? 30 : 38) + Math.Max(0, TextSize - 14) * 2;
        resources["TableHeaderHeight"] = (double)(Compact ? 32 : 40) + Math.Max(0, TextSize - 14) * 2;
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }

    internal double ReadSplit(string key, double fallback) =>
        SplitShares.TryGetValue(key, out double share) && double.IsFinite(share) ? Math.Clamp(share, .2, .8) : fallback;

    internal void SaveSplit(string key, double share)
    {
        if (key.Length == 0 || !double.IsFinite(share)) return;
        SplitShares[key] = share;
        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
