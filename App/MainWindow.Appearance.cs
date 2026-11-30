using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private void ShowAppearance(object sender, RoutedEventArgs e)
    {
        var choices = new ComboBox { ItemsSource = ThemePalette.Modes, SelectedItem = ThemePalette.ReadPreference(), Margin = new Thickness(0, 8, 0, 16) };
        System.Windows.Automation.AutomationProperties.SetName(choices, "Theme");
        var preferences = ViewPreferences.Current;
        var sizes = new ComboBox { ItemsSource = new[] { 12, 14, 16, 18 }, SelectedItem = preferences.TextSize, Margin = new Thickness(0, 6, 0, 12) };
        System.Windows.Automation.AutomationProperties.SetName(sizes, "Default text size");
        var density = new CheckBox { Content = "Compact tables", IsChecked = preferences.Compact, Margin = new Thickness(0, 0, 0, 12) };
        var save = new Button { Content = "Apply", IsDefault = true, Style = (Style)FindResource("PrimaryButton") };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Theme", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(choices);
        panel.Children.Add(new TextBlock { Text = "Default text size", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(sizes);
        panel.Children.Add(density);
        panel.Children.Add(new TextBlock { Text = "Changes apply immediately and do not affect your project.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(save);
        var window = new Window { Title = "Appearance", Owner = this, Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        save.Click += (_, _) =>
        {
            if (choices.SelectedItem is not string mode) return;
            try
            {
                ThemePalette.SavePreference(mode);
                preferences.TextSize = sizes.SelectedItem is int size ? size : 14;
                preferences.Compact = density.IsChecked == true;
                preferences.Save();
                ThemePalette.Apply(Application.Current, mode, ThemePalette.IsDark(mode));
                preferences.Apply();
                window.DialogResult = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(window, ex.Message, "Could not save appearance", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        if (window.ShowDialog() == true) Status.Text = "Appearance saved.";
    }
}
