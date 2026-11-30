using Berwick.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private FrameworkElement WithChoiceSearch(ComboBox picker, IReadOnlyList<Choice> choices, string label, bool items)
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
            if (FindChoice(choices, picker.SelectedValue as int?, label, items) is int value)
                picker.SelectedValue = value;
        };
        return row;
    }

    private int? FindChoice(IReadOnlyList<Choice> choices, int? selected, string label, bool items)
    {
        var dialog = new Window { Title = "Find " + label, Owner = this, Width = 640, Height = 620,
            MinWidth = 320, MinHeight = 260, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        var panel = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox { Margin = new Thickness(0,0,0,8), ToolTip = "Search by name or ID" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search by name or ID");
        DockPanel.SetDock(search, Dock.Top); panel.Children.Add(search);
        var catalog = items ? (session?.EditedItems() ?? primary!.Items).ToDictionary(i => i.Id) : new Dictionary<int, ItemRecord>();
        var category = new ComboBox { Margin = new Thickness(0,0,0,6), ItemsSource = new[] { "All categories" }.Concat(catalog.Values.Where(i => !i.IsUnused).Select(i => i.Category).Distinct().OrderBy(c => c)).ToList(), SelectedIndex = 0 };
        var unused = new CheckBox { Content = "Show unused items", Margin = new Thickness(0,0,0,8) };
        System.Windows.Automation.AutomationProperties.SetName(category, "Item category");
        if (items)
        {
            unused.IsChecked = selected is int id && catalog.TryGetValue(id, out var original) && original.IsUnused;
            DockPanel.SetDock(category, Dock.Top); panel.Children.Add(category);
            DockPanel.SetDock(unused, Dock.Top); panel.Children.Add(unused);
        }
        var count = new TextBlock { Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(count, Dock.Top); panel.Children.Add(count);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var choose = new Button { Content = "Select", IsDefault = true, Margin = new Thickness(8,0,0,0) };
        buttons.Children.Add(cancel); buttons.Children.Add(choose);
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,0) };
        if (items) { DockPanel.SetDock(preview, Dock.Bottom); panel.Children.Add(preview); }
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
        void UpdatePreview()
        {
            if (!items) return;
            if (list.SelectedItem is not Choice c) { preview.Text = "No item selected."; return; }
            if (!catalog.TryGetValue(c.Value, out var item)) { preview.Text = c.Text; return; }
            preview.Text = $"{item.DisplayName} ({item.IdText}) | {item.Category} | Price: {item.Price}"
                + (item.Type is >= 0 and <= 22 ? $"\nMight: {item.Might}   Accuracy: {item.Accuracy}   Weight: {item.Weight}   Range: {item.Range}   Critical: {item.Critical}   Level: {item.Level}" : "")
                + (item.IsUnused ? "\nUnused item slot." : "");
        }
        void Filter()
        {
            int? prior = list.SelectedValue as int? ?? selected;
            var terms = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var matches = choices.Where(c => terms.All(t => c.Text.Contains(t, StringComparison.OrdinalIgnoreCase)))
                .Where(c => !items || !catalog.TryGetValue(c.Value, out var item) ||
                    ((unused.IsChecked == true || !item.IsUnused) && (category.SelectedIndex <= 0 || item.Category == (category.SelectedItem as string))))
                .Where(c => !items || category.SelectedIndex <= 0 || catalog.ContainsKey(c.Value)).ToList();
            list.ItemsSource = matches;
            list.SelectedValue = prior;
            if (list.SelectedIndex < 0 && matches.Count > 0) list.SelectedIndex = 0;
            count.Text = $"{matches.Count} of {choices.Count}";
            choose.IsEnabled = list.SelectedItem is Choice;
            UpdatePreview();
        }
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => { choose.IsEnabled = list.SelectedItem is Choice; UpdatePreview(); };
        category.SelectionChanged += (_, _) => Filter();
        unused.Checked += (_, _) => Filter();
        unused.Unchecked += (_, _) => Filter();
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
            FindChoice(choices.ToList(), ShopItemChoice.SelectedValue as int?, "item", true) is int value)
            ShopItemChoice.SelectedValue = value;
    }
}
