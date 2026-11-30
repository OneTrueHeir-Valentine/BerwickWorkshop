using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Berwick.Workshop;

internal static class ThemePalette
{
    internal static readonly string[] Modes = ["Classic light", "Soft dark", "Warm dark", "System"];
    private static string PreferencePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Berwick Workshop", "appearance.txt");

    private static readonly Dictionary<string, (string Light, string Dark, string Warm)> Colors = new()
    {
        ["Ink"] = ("#26332F", "#E2E6E3", "#E9E0D3"),
        ["Muted"] = ("#59655D", "#B4BEB8", "#C5B9A9"),
        ["Line"] = ("#DADFD7", "#424A4D", "#4B453D"),
        ["Accent"] = ("#385E4D", "#A4D3B5", "#D6BD89"),
        ["Surface"] = ("#FFFFFF", "#25292D", "#2B2825"),
        ["WindowSurface"] = ("#F5F5F0", "#1B1E21", "#211F1D"),
        ["ActionFill"] = ("#385E4D", "#385E4D", "#625032"),
        ["ActionInk"] = ("#FFFFFF", "#FFFFFF", "#FFFFFF"),
        ["ControlLine"] = ("#79867B", "#78828A", "#8D8070"),
        ["FocusLine"] = ("#9A6C1D", "#D8B76B", "#E6BD77"),
        ["AlternateRow"] = ("#FAFBF8", "#292E32", "#302C28"),
        ["GridLine"] = ("#EDF0E9", "#383F43", "#423B34"),
        ["HeaderSurface"] = ("#EFF2EB", "#30363B", "#36312C"),
        ["HeaderInk"] = ("#526051", "#D0D9D1", "#DFD0BD"),
        ["SelectedSurface"] = ("#E1EBDD", "#344C40", "#594936"),
        ["SelectedInk"] = ("#243C2F", "#EDF6EE", "#F7E8D1"),
        ["HelpSurface"] = ("#EAF0E5", "#303C35", "#3B342B"),
        ["InsetSurface"] = ("#F6F7F3", "#202529", "#24211E"),
        ["WarningSurface"] = ("#FFF1D9", "#433523", "#483726"),
        ["WarningLine"] = ("#DFCC9E", "#8B7149", "#9C8052"),
        ["WarningInk"] = ("#725221", "#F0CD8C", "#F4D39A"),
        ["ErrorInk"] = ("#9A3B2E", "#FFB4A8", "#FFB9AA"),
        ["EditSurface"] = ("#FFFDF5", "#323127", "#373027"),
        ["NavSurface"] = ("#253A31", "#202E29", "#302C24"),
        ["NavActive"] = ("#3C5445", "#3C5445", "#554735"),
        ["NavInk"] = ("#DBE4DB", "#DBE4DB", "#E9E0D3"),
        ["NavMuted"] = ("#C1CBB9", "#BBC9C0", "#CFBFA6"),
        ["NavDivider"] = ("#496050", "#53675C", "#6A5A44"),
        ["NavThumb"] = ("#5F7766", "#788E80", "#8F7A5E"),
        ["NavTitle"] = ("#F7F6EC", "#F7F6EC", "#F7F6EC"),
        ["HintInk"] = ("#68736B", "#B4BEB8", "#C5B9A9"),
    };

    internal static string ReadPreference()
    {
        try
        {
            string mode = File.ReadAllText(PreferencePath).Trim();
            return Modes.Contains(mode) ? mode : Modes[1];
        }
        catch (IOException) { return Modes[1]; }
        catch (UnauthorizedAccessException) { return Modes[1]; }
    }

    internal static void SavePreference(string mode)
    {
        if (!Modes.Contains(mode)) throw new ArgumentException("Unknown appearance.", nameof(mode));
        Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
        File.WriteAllText(PreferencePath, mode);
    }

    internal static bool IsDark(string mode)
    {
        if (mode == Modes[1] || mode == Modes[2]) return true;
        if (mode != Modes[3]) return false;
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is int value && value == 0;
        }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    private static readonly Dictionary<string, SolidColorBrush> LiveBrushes = new();

    internal static void Apply(Application app, string mode, bool dark)
    {
#pragma warning disable WPF0001
        app.ThemeMode = SystemParameters.HighContrast ? System.Windows.ThemeMode.System
            : dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.None;
#pragma warning restore WPF0001
        foreach (var (key, colors) in Colors)
        {
            string hex = mode == Modes[2] ? colors.Warm : dark ? colors.Dark : colors.Light;
            SetBrush(app, key, Create(hex).Color);
        }
        if (!SystemParameters.HighContrast) return;
        foreach (string key in Colors.Keys)
        {
            var brush = key switch
            {
                "SelectedSurface" or "NavActive" or "ActionFill" => SystemColors.HighlightBrush,
                "SelectedInk" or "ActionInk" => SystemColors.HighlightTextBrush,
                "NavInk" or "NavMuted" or "NavTitle" or "Ink" or "Muted" or "HeaderInk" or "HintInk" or "WarningInk" or "ErrorInk" or "Accent" => SystemColors.WindowTextBrush,
                "Line" or "ControlLine" or "FocusLine" or "GridLine" or "NavDivider" or "NavThumb" or "WarningLine" => SystemColors.WindowTextBrush,
                _ => SystemColors.WindowBrush
            };
            SetBrush(app, key, brush.Color);
        }
    }

    private static void SetBrush(Application app, string key, Color color)
    {
        if (!LiveBrushes.TryGetValue(key, out var brush) || brush.IsFrozen)
            LiveBrushes[key] = brush = new SolidColorBrush(color);
        else
            brush.Color = color;
        app.Resources[key] = new SolidColorBrush(color);
    }

    internal static Brush Brush(string key) => LiveBrushes.TryGetValue(key, out var brush)
        ? brush : Create(Colors[key].Light);

    private static SolidColorBrush Create(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
}
