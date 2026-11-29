using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private StackPanel? characterDetailPanel;
    private int characterTabIndex;

    private StackPanel[] BuildCharacterTabs()
    {
        CharacterFields.Children.Clear();
        var tabs = new TabControl { Margin = new Thickness(0, 8, 0, 0) };
        string[] names = ["Stats", "Growths", "Skills", "Items", "Other", "Events"];
        var panels = names.Select(name =>
        {
            var panel = new StackPanel { Margin = new Thickness(8, 2, 8, 8) };
            tabs.Items.Add(new TabItem { Header = name, Content = panel });
            return panel;
        }).ToArray();
        tabs.SelectedIndex = Math.Clamp(characterTabIndex, 0, panels.Length - 1);
        tabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == tabs && tabs.SelectedIndex >= 0) characterTabIndex = tabs.SelectedIndex;
        };
        System.Windows.Automation.AutomationProperties.SetName(tabs, "Character details");
        CharacterFields.Children.Add(tabs);
        return panels;
    }
}
