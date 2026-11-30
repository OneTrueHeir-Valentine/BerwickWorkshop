using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private StackPanel? characterDetailPanel;
    private int characterTabIndex;
    private static readonly string[] CharacterTabNames = ["Stats", "Growths", "Proficiency", "Skills", "Items", "Food", "Other", "Events"];
    private TabControl? characterEditTabs;
    private readonly Dictionary<(string Table, string Key), int> characterFieldTabs = [];

    private static int CharacterEditTab(EditSection section) => section.Title switch
    {
        "Growth rates" => 1,
        "Weapon levels" or "Weapon growth" => 2,
        "Personal skills" or "Learned skills (experimental)" => 3,
        "Starting items" or "Equipped slots (experimental)" or "Starting item flags (experimental)" or "Bag contents" => 4,
        "Dish tastes" => 5,
        "Partners" or "Mercenary fee" => 6,
        _ => 0
    };

    private StackPanel[] BuildCharacterEditTabs()
    {
        var tabs = new TabControl { Margin = new Thickness(0, 8, 0, 0), Style = (Style)FindResource("CharacterTabs") };
        var panels = CharacterTabNames.Take(7).Select(name =>
        {
            var panel = new StackPanel { Margin = new Thickness(8, 2, 8, 8) };
            tabs.Items.Add(new TabItem { Header = name, Content = panel });
            return panel;
        }).ToArray();
        tabs.SelectedIndex = characterTabIndex < panels.Length ? characterTabIndex : 0;
        tabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == tabs && tabs.SelectedIndex >= 0) characterTabIndex = tabs.SelectedIndex;
        };
        characterEditTabs = tabs;
        System.Windows.Automation.AutomationProperties.SetName(tabs, "Edit character");
        return panels;
    }

    private void ShowCharacterField(string table, string key)
    {
        if (characterEditTabs is { } tabs && characterFieldTabs.TryGetValue((table, key), out int index))
        {
            tabs.SelectedIndex = index;
            tabs.UpdateLayout();
        }
    }

    private StackPanel[] BuildCharacterTabs()
    {
        CharacterFields.Children.Clear();
        var tabs = new TabControl { Margin = new Thickness(0, 8, 0, 0), Style = (Style)FindResource("CharacterTabs") };
        var panels = CharacterTabNames.Select(name =>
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
