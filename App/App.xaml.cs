using System.Windows;

namespace Berwick.Workshop;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        string mode = ThemePalette.ReadPreference();
        bool dark = ThemePalette.IsDark(mode);
#pragma warning disable WPF0001
        if (SystemParameters.HighContrast) ThemeMode = System.Windows.ThemeMode.System;
        else if (dark) ThemeMode = System.Windows.ThemeMode.Dark;
#pragma warning restore WPF0001
        ThemePalette.Apply(this, mode, dark);
        base.OnStartup(e);
    }
}
