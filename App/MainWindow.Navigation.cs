using Berwick.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private sealed record Location(View Page, string Key = "")
    {
        public string BookmarkKey => $"{Page}:{Key}";
    }
    private sealed record SearchEntry(Location Location, string Label, string SearchText);
    private readonly List<Location> backHistory = [];
    private readonly List<Location> forwardHistory = [];
    private readonly List<Location> recentRecords = [];
    private Location? currentLocation;
    private string lastRuleKey = "";
    private bool navigating, refreshingNavigation;

    private void InitializeNavigation()
    {
        Watch(ItemGrid, View.Items);
        Watch(CharacterGrid, View.Characters);
        Watch(ClassGrid, View.Classes);
        Watch(PromotionGrid, View.Promotions);
        Watch(SkillPicker, View.Skills);
        Watch(EventList, View.Events);
        void Watch(Selector selector, View page)
        {
            selector.SelectionChanged += (_, e) =>
            {
                if (ReferenceEquals(e.Source, selector) && selector.IsKeyboardFocusWithin && view == page)
                    RememberLocation(CaptureLocation(page));
            };
        }
        UpdateNavigationButtons();
    }

    private Location CaptureLocation(View page) => page switch
    {
        View.Items when ItemGrid.SelectedItem is ItemRow item => new(page, item.Item.Id.ToString()),
        View.Characters when CharacterGrid.SelectedItem is CharacterRow character => new(page, character.Character.Id.ToString()),
        View.Classes when ClassGrid.SelectedItem is ClassRow kind => new(page, kind.Class.Id.ToString()),
        View.Promotions when PromotionGrid.SelectedItem is PromotionPath promotion => new(page, promotion.UnitId.ToString()),
        View.Skills when SkillPicker.SelectedItem is SkillEntry skill => new(page, skill.Name),
        View.Events when EventList.SelectedValue is int number => new(page, number.ToString()),
        View.Rules => new(page, lastRuleKey),
        _ => new(page)
    };

    private void ResetNavigation()
    {
        backHistory.Clear(); forwardHistory.Clear(); recentRecords.Clear();
        currentLocation = null; lastRuleKey = "";
        UpdateNavigationButtons();
    }

    private void RememberLocation(Location location)
    {
        if (!ready || navigating || refreshingNavigation || loading is not null || primary?.Supported != true) return;
        if (currentLocation == location) return;
        if (currentLocation is { } previous) PushHistory(backHistory, previous);
        currentLocation = location;
        forwardHistory.Clear();
        RememberRecent(location);
        UpdateNavigationButtons();
    }

    private static void PushHistory(List<Location> history, Location location)
    {
        if (history.LastOrDefault() != location) history.Add(location);
        if (history.Count > 100) history.RemoveAt(0);
    }

    private void RememberRecent(Location location)
    {
        if (location.Key.Length == 0) return;
        recentRecords.Remove(location); recentRecords.Insert(0, location);
        if (recentRecords.Count > 40) recentRecords.RemoveAt(40);
    }

    private void UpdateNavigationButtons()
    {
        if (BackNav is null || ForwardNav is null || FindRecordNav is null) return;
        BackNav.IsEnabled = !navigating && backHistory.Count > 0;
        ForwardNav.IsEnabled = !navigating && forwardHistory.Count > 0;
        FindRecordNav.IsEnabled = !navigating && loading is null && primary?.Supported == true;
    }

    private bool CanNavigateRecord()
    {
        if (primary?.Supported != true || loading is not null || navigating) return false;
        if (editing is null && !textEditing && AddLinePanel.Visibility != Visibility.Visible) return true;
        Status.Text = "Apply or cancel the current edit first.";
        return false;
    }

    private void NavigationPageChanged()
    {
        if (!ready || navigating || refreshingNavigation) return;
        if (primary?.Supported == true && currentLocation?.Page != view)
        {
            if (currentLocation is { } previous) currentLocation = CaptureLocation(previous.Page);
            RememberLocation(CaptureLocation(view));
        }
        UpdateNavigationButtons();
    }

    private async Task<bool> Visit(Location target)
    {
        int.TryParse(target.Key, out int id);
        if (target.Key.Length > 0)
        {
            switch (target.Page)
            {
                case View.Items:
                    if (!rows.Any(r => r.Item.Id == id)) return false;
                    Search.Clear(); Category.SelectedIndex = 0; OnlyDifferences.IsChecked = false;
                    if (rows.Any(r => r.Item.Id == id && r.Item.IsUnused)) Unused.IsChecked = true;
                    ApplyFilter();
                    ItemGrid.SelectedItem = ItemGrid.ItemsSource.Cast<ItemRow>().FirstOrDefault(r => r.Item.Id == id);
                    if (ItemGrid.SelectedItem is not null) ItemGrid.ScrollIntoView(ItemGrid.SelectedItem);
                    break;
                case View.Characters:
                    if (!characterRows.Any(r => r.Character.Id == id)) return false;
                    CharacterSearch.Clear(); CharacterDifferencesOnly.IsChecked = false; ApplyCharacterFilter();
                    CharacterGrid.SelectedItem = CharacterGrid.ItemsSource.Cast<CharacterRow>().FirstOrDefault(r => r.Character.Id == id);
                    if (CharacterGrid.SelectedItem is not null) CharacterGrid.ScrollIntoView(CharacterGrid.SelectedItem);
                    break;
                case View.Classes:
                    if (!classRows.Any(r => r.Class.Id == id)) return false;
                    ClassSearch.Clear(); StartingClassesOnly.IsChecked = false; ClassDifferencesOnly.IsChecked = false; ApplyClassFilter();
                    ClassGrid.SelectedItem = ClassGrid.ItemsSource.Cast<ClassRow>().FirstOrDefault(r => r.Class.Id == id);
                    if (ClassGrid.SelectedItem is not null) ClassGrid.ScrollIntoView(ClassGrid.SelectedItem);
                    break;
                case View.Promotions:
                    if (!promotionRows.Any(r => r.UnitId == id)) return false;
                    PromotionTabs.SelectedIndex = 0; PromotionVerifiedOnly.IsChecked = false;
                    PromotionGrid.SelectedItem = PromotionGrid.ItemsSource.Cast<PromotionPath>().FirstOrDefault(r => r.UnitId == id);
                    if (PromotionGrid.SelectedItem is not null) PromotionGrid.ScrollIntoView(PromotionGrid.SelectedItem);
                    break;
                case View.Skills:
                    if (!SelectSkillForRule(target.Key)) return false;
                    break;
                case View.Rules:
                    if (!GameRules.All.Any(r => r.Id == id && r.EditorVisible && r.Section.Length == 0) || !ruleTargets.ContainsKey(id)) return false;
                    OpenLinkedRule(id); lastRuleKey = target.Key;
                    return true;
                case View.Events:
                    await OpenEvents();
                    if (events is not { } library || !library.Numbers.Contains(id)) return false;
                    EventSearch.Clear(); ShowEventList(library.Numbers, $"{library.Numbers.Count:N0} events");
                    EventList.SelectedValue = id;
                    if (EventList.SelectedItem is not null) EventList.ScrollIntoView(EventList.SelectedItem);
                    break;
                default: return false;
            }
        }
        view = target.Page; UpdatePage();
        if (target.Page == View.Events) await OpenEvents();
        else if (target.Page == View.Maps) await OpenMaps();
        else if (target.Page == View.Animations) await OpenAnimations();
        else if (target.Page == View.Shops) await OpenShops();
        else if (target.Page == View.Texts) ApplyTextList();
        return true;
    }

    private async Task Jump(Location target, int direction = 0)
    {
        if (!CanNavigateRecord()) return;
        var previous = CaptureLocation(view);
        var source = primary;
        navigating = true; UpdateNavigationButtons();
        try
        {
            if (!await Visit(target) || primary != source)
            {
                Status.Text = "This record is not available on the opened disc."; return;
            }
            if (direction < 0)
            {
                backHistory.RemoveAt(backHistory.Count - 1); PushHistory(forwardHistory, previous);
            }
            else if (direction > 0)
            {
                forwardHistory.RemoveAt(forwardHistory.Count - 1); PushHistory(backHistory, previous);
            }
            else if (previous != target)
            {
                PushHistory(backHistory, previous); forwardHistory.Clear();
            }
            currentLocation = CaptureLocation(view); RememberRecent(currentLocation);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or EditException)
        { Status.Text = "Could not open the record: " + ex.Message; }
        finally { navigating = false; UpdateNavigationButtons(); }
    }

    private async void NavigateBack(object sender, RoutedEventArgs e)
    {
        if (backHistory.Count > 0) await Jump(backHistory[^1], -1);
    }
    private async void NavigateForward(object sender, RoutedEventArgs e)
    {
        if (forwardHistory.Count > 0) await Jump(forwardHistory[^1], 1);
    }

    private List<SearchEntry> SearchIndex()
    {
        var result = new List<SearchEntry>();
        void Add(View page, string key, string name, string details = "") =>
            result.Add(new(new(page, key), $"{page}: {name}", $"{name} {key} {details}"));
        foreach (var row in characterRows) Add(View.Characters, row.Character.Id.ToString(), row.Character.Name, row.Character.IdText + " " + row.Character.ClassName);
        foreach (var row in rows.Where(r => !r.Item.IsUnused)) Add(View.Items, row.Item.Id.ToString(), row.Item.DisplayName, row.Item.IdText + " " + row.Item.Category);
        foreach (var row in classRows) Add(View.Classes, row.Class.Id.ToString(), row.Class.Name, row.Class.IdText);
        foreach (var path in promotionRows) Add(View.Promotions, path.UnitId.ToString(), path.CharacterName, path.DestinationDisplay);
        foreach (var skill in skillEntries) Add(View.Skills, skill.Name, skill.Name, skill.SearchText);
        foreach (var rule in GameRules.All.Where(r => r.EditorVisible && r.Section.Length == 0 && ruleTargets.ContainsKey(r.Id)))
            Add(View.Rules, rule.Id.ToString(), rule.Name, rule.Group + " " + rule.Description);
        if (events is { } library)
            foreach (int number in library.Numbers) Add(View.Events, number.ToString(), $"Event {number}");
        else if (primary is not null && ViewPreferences.Current.Bookmarks.TryGetValue(primary.Sha256, out var saved) && saved is not null)
            foreach (string key in saved.Where(k => k is not null && k.StartsWith("Events:", StringComparison.Ordinal)).Distinct())
                if (int.TryParse(key.AsSpan(7), out int number)) Add(View.Events, number.ToString(), $"Event {number}", "Bookmark; verified when opened");
        return result;
    }

    private async void ShowRecordSearch(object sender, RoutedEventArgs e)
    {
        if (!CanNavigateRecord() || primary is null) return;
        var index = SearchIndex();
        var settings = ViewPreferences.Current;
        string scope = primary.Sha256;
        if (!settings.Bookmarks.TryGetValue(scope, out var saved) || saved is null) settings.Bookmarks[scope] = saved = [];
        var panel = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search records");
        DockPanel.SetDock(search, Dock.Top); panel.Children.Add(search);
        var modes = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(modes, Dock.Top); panel.Children.Add(modes);
        var all = new Button { Content = "All" }; var bookmarks = new Button { Content = "Bookmarks" }; var recent = new Button { Content = "Recent" };
        foreach (var button in new[] { all, bookmarks, recent }) { button.Margin = new Thickness(0, 0, 6, 0); modes.Children.Add(button); }
        var footer = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var open = new Button { Content = "Open", IsDefault = true };
        var mark = new Button { Content = "Bookmark" };
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        foreach (var button in new[] { open, mark }) { button.Margin = new Thickness(0, 0, 6, 0); footer.Children.Add(button); }
        footer.Children.Add(count);
        var hint = new TextBlock { Text = "Search units, items, classes, skills, promotions and rules. Event IDs appear after the Events page is loaded.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        var list = new ListBox { DisplayMemberPath = nameof(SearchEntry.Label) };
        System.Windows.Automation.AutomationProperties.SetName(list, "Matching records");
        panel.Children.Add(list);
        var window = new Window { Owner = this, Title = "Find a record", Width = 650, Height = 610, MinWidth = 380, MinHeight = 330, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
        string mode = "All";
        void Selection()
        {
            var selected = list.SelectedItem as SearchEntry;
            open.IsEnabled = mark.IsEnabled = selected is not null;
            mark.Content = selected is not null && saved.Contains(selected.Location.BookmarkKey) ? "Remove bookmark" : "Bookmark";
        }
        void Filter()
        {
            var query = search.Text.Trim();
            var current = (list.SelectedItem as SearchEntry)?.Location ?? CaptureLocation(view);
            IEnumerable<SearchEntry> candidates = index;
            if (mode == "Bookmarks") candidates = candidates.Where(x => saved.Contains(x.Location.BookmarkKey));
            if (mode == "Recent") candidates = recentRecords.Select(x => index.FirstOrDefault(r => r.Location == x)).OfType<SearchEntry>();
            if (query.Length > 0) candidates = candidates.Where(x => (x.Label + " " + x.SearchText).Contains(query, StringComparison.OrdinalIgnoreCase));
            var matches = candidates.Take(500).ToList();
            list.ItemsSource = matches; list.SelectedItem = matches.FirstOrDefault(x => x.Location == current) ?? matches.FirstOrDefault();
            count.Text = matches.Count == 500 ? "First 500 matches" : $"{matches.Count} matches";
            Selection();
        }
        all.Click += (_, _) => { mode = "All"; Filter(); };
        bookmarks.Click += (_, _) => { mode = "Bookmarks"; Filter(); };
        recent.Click += (_, _) => { mode = "Recent"; Filter(); };
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => Selection();
        open.Click += (_, _) => { if (list.SelectedItem is SearchEntry) window.DialogResult = true; };
        list.MouseDoubleClick += (_, _) => { if (list.SelectedItem is SearchEntry) window.DialogResult = true; };
        mark.Click += (_, _) =>
        {
            if (list.SelectedItem is not SearchEntry entry) return;
            string key = entry.Location.BookmarkKey;
            if (!saved.Remove(key)) saved.Add(key);
            try { settings.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(window, ex.Message, "Could not save bookmarks"); }
            Filter();
        };
        Filter(); window.Loaded += (_, _) => search.Focus();
        if (window.ShowDialog() == true && list.SelectedItem is SearchEntry chosen) await Jump(chosen.Location);
    }
}
