using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private FrameworkElement WithChoiceSearch(ComboBox picker, IReadOnlyList<Choice> choices, string label)
    {
        var row = new DockPanel { LastChildFill = true, Margin = picker.Margin };
        picker.Margin = new Thickness(0);
        var find = new Button { Content = "Find...", Style = (Style)FindResource("SmallButton"), Margin = new Thickness(6,0,0,0) };
        System.Windows.Automation.AutomationProperties.SetName(find, "Find " + label);
        DockPanel.SetDock(find, Dock.Right);
        row.Children.Add(find);
        row.Children.Add(picker);
        find.Click += (_, _) =>
        {
            if (FindChoice(choices, picker.SelectedValue as int?, label) is int value)
                picker.SelectedValue = value;
        };
        return row;
    }

    private int? FindChoice(IReadOnlyList<Choice> choices, int? selected, string label)
    {
        var dialog = new Window { Title = "Find " + label, Owner = this, Width = 560, Height = 540,
            MinWidth = 320, MinHeight = 260, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        var panel = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox { Margin = new Thickness(0,0,0,8), ToolTip = "Search by name or ID" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search by name or ID");
        DockPanel.SetDock(search, Dock.Top); panel.Children.Add(search);
        var count = new TextBlock { Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(count, Dock.Top); panel.Children.Add(count);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var choose = new Button { Content = "Select", IsDefault = true, Margin = new Thickness(8,0,0,0) };
        buttons.Children.Add(cancel); buttons.Children.Add(choose);
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var list = new ListBox { DisplayMemberPath = nameof(Choice.Text), SelectedValuePath = nameof(Choice.Value) };
        System.Windows.Automation.AutomationProperties.SetName(list, "Matching choices");
        VirtualizingStackPanel.SetIsVirtualizing(list, true);
        VirtualizingStackPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        panel.Children.Add(list); dialog.Content = panel;
        int? result = null;
        void Accept()
        {
            if (list.SelectedItem is not Choice choice) return;
            result = choice.Value; dialog.DialogResult = true;
        }
        void Filter()
        {
            int? prior = list.SelectedValue as int? ?? selected;
            var terms = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var matches = choices.Where(c => terms.All(t => c.Text.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
            list.ItemsSource = matches;
            list.SelectedValue = prior;
            if (list.SelectedIndex < 0 && matches.Count > 0) list.SelectedIndex = 0;
            count.Text = $"{matches.Count} of {choices.Count}";
            choose.IsEnabled = list.SelectedItem is Choice;
        }
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => choose.IsEnabled = list.SelectedItem is Choice;
        choose.Click += (_, _) => Accept();
        list.MouseDoubleClick += (_, e) => { if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is ListBoxItem) Accept(); };
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || list.Items.Count == 0) return;
            list.Focus(); list.ScrollIntoView(list.SelectedItem); e.Handled = true;
        };
        Filter();
        if (list.SelectedItem is not null) list.ScrollIntoView(list.SelectedItem);
        dialog.Loaded += (_, _) => search.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }
    private void FindShopItem(object sender, RoutedEventArgs e)
    {
        if (ShopItemChoice.ItemsSource is IEnumerable<Choice> choices &&
            FindChoice(choices.ToList(), ShopItemChoice.SelectedValue as int?, "item") is int value)
            ShopItemChoice.SelectedValue = value;
    }
}
