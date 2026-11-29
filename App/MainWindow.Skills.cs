using Berwick.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private sealed record SkillEntry(string Name, SkillInfo? Info, string Holders, string SearchText);
    private List<SkillEntry> skillEntries = [];
    private string? selectedSkill;
    private bool updatingSkillList;

    private void BuildSkillBrowser(IReadOnlyList<CharacterRecord> characters, IReadOnlyList<ClassRecord> classes)
    {
        var groups = GameRules.All.Where(r => r.EditorVisible && r.Section == GameRules.SkillsSection).Select(r => r.Group);
        skillEntries = SkillCatalog.All.Select(s => s.Name).Concat(groups).Distinct().Order(StringComparer.OrdinalIgnoreCase).Select(name =>
        {
            var info = SkillCatalog.Find(name);
            var people = characters.Where(c => c.Skills.Contains(name)).Select(c => c.Name).ToList();
            var kinds = classes.Where(k => k.Skills.Contains(name)).Select(k => k.Name).ToList();
            string holders = (people.Count > 0 ? $"Characters: {string.Join(", ", people)}. " : "")
                + (kinds.Count > 0 ? $"Classes: {string.Join(", ", kinds.Take(12))}{(kinds.Count > 12 ? $" and {kinds.Count - 12} more" : "")}." : "");
            var fields = GameRules.All.Where(r => r.EditorVisible && r.Group == name && r.Section == GameRules.SkillsSection);
            string text = $"{name} {holders} {string.Join(" ", kinds)} {info?.Summary} {info?.Details} {(GameRules.GroupDescriptions.TryGetValue(name, out var description) ? description : "")} {string.Join(" ", fields.Select(r => $"{r.Name} {r.Short}"))}";
            return new SkillEntry(name, info, holders, text);
        }).ToList();
        var row = new DockPanel { LastChildFill = true };
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = ThemePalette.Brush("Muted"), Margin = new Thickness(12, 0, 0, 0) };
        DockPanel.SetDock(count, Dock.Right); row.Children.Add(count);
        var clear = new Button { Content = "Clear", Style = (Style)FindResource("SmallButton") };
        DockPanel.SetDock(clear, Dock.Right); row.Children.Add(clear);
        var search = new TextBox { Text = skillSearch, ToolTip = "Search skills (Ctrl+F)" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search skills");
        var hint = new TextBlock { Text = "Search skills", IsHitTestVisible = false, Foreground = ThemePalette.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
        var field = new Grid(); field.Children.Add(search); field.Children.Add(hint);
        row.Children.Add(field); SkillsSearchBar.Children.Add(row);
        skillSearchBox = search;
        void Filter()
        {
            skillSearch = search.Text;
            hint.Visibility = skillSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var query = skillSearch.Trim();
            var matches = skillEntries.Where(s => query.Length == 0 || s.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            updatingSkillList = true;
            try
            {
                SkillPicker.ItemsSource = matches;
                SkillPicker.SelectedItem = matches.FirstOrDefault(s => s.Name == selectedSkill) ?? matches.FirstOrDefault();
            }
            finally { updatingSkillList = false; }
            count.Text = $"{matches.Count} of {skillEntries.Count}";
            clear.IsEnabled = search.Text.Length > 0;
            RenderSelectedSkill();
        }
        search.TextChanged += (_, _) => Filter();
        clear.Click += (_, _) => { search.Clear(); search.Focus(); };
        Filter();
    }

    private void SkillPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!updatingSkillList && ready) RenderSelectedSkill();
    }

    private void RenderSelectedSkill()
    {
        foreach (int id in ruleTargets.Keys.Where(id => GameRules.ById(id).Section == GameRules.SkillsSection).ToArray()) ruleTargets.Remove(id);
        SkillsList.Children.Clear();
        if (SkillPicker.SelectedItem is not SkillEntry skill)
        {
            SkillsList.Children.Add(new TextBlock { Text = "No matching skills.", Margin = new Thickness(12) });
            return;
        }
        selectedSkill = skill.Name;
        BuildRuleGroup(skill.Name, SkillsList, skill.Info, holders: skill.Holders);
        SkillsScroll.ScrollToTop();
    }

    private bool SelectSkillForRule(string name)
    {
        var skill = skillEntries.FirstOrDefault(s => s.Name == name);
        if (skill is null) return false;
        if (skillSearch.Length > 0) skillSearchBox?.Clear();
        SkillPicker.SelectedItem = skill;
        SkillPicker.ScrollIntoView(skill);
        return true;
    }
}
