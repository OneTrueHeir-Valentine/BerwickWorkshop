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
        var save = new Button { Content = "Save preference", IsDefault = true, Style = (Style)FindResource("PrimaryButton") };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Theme", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(choices);
        panel.Children.Add(new TextBlock { Text = "Restart Workshop to change the theme. This does not change your project.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(save);
        var window = new Window { Title = "Appearance", Owner = this, Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        save.Click += (_, _) =>
        {
            if (choices.SelectedItem is not string mode) return;
            try { ThemePalette.SavePreference(mode); window.DialogResult = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(window, ex.Message, "Could not save appearance", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        if (window.ShowDialog() == true) Status.Text = "Appearance saved. Restart Workshop to apply it.";
    }
}
