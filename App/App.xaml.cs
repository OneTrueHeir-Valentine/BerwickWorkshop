using System.Windows;

namespace Berwick.Workshop;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        string mode = ThemePalette.ReadPreference();
        bool dark = ThemePalette.IsDark(mode);
        ThemePalette.Apply(this, mode, dark);
        ViewPreferences.Current.Apply();
        base.OnStartup(e);
    }
}
