using System.Xml.Linq;

/// <summary>
/// Checks which pages use the responsive list and details layout, and that each has the shape it needs.
/// </summary>
internal static class ResponsiveLayoutXamlTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] Pages =
    [
        "ItemPage", "ArmyPage", "CharacterPage", "ClassPage", "MovementPage", "TerrainPage",
        "ShopsPage", "FurniturePage", "TextsPage", "DishesPage", "LivePage", "SkillsPage"
    ];

    public static void Run(Action<string, Action> test)
    {
        test("Appearance palettes preserve contrast and match the light XAML defaults", () =>
        {
            var app = XDocument.Load(AccessKeyTests.SourceFile("App", "App.xaml"));
            var source = File.ReadAllText(AccessKeyTests.SourceFile("App", "ThemePalette.cs"));
            var colors = System.Text.RegularExpressions.Regex.Matches(source, """\["(?<key>[^"]+)"\] = \("(?<light>#[0-9A-F]{6})", "(?<dark>#[0-9A-F]{6})", "(?<warm>#[0-9A-F]{6})"\)""")
                .ToDictionary(m => m.Groups["key"].Value, m => new[] { m.Groups["light"].Value, m.Groups["dark"].Value, m.Groups["warm"].Value });
            foreach (var (key, values) in colors)
            {
                var brush = app.Descendants(Wpf + "SolidColorBrush").Single(b => (string?)b.Attribute(Xaml + "Key") == key);
                Check((string?)brush.Attribute("Color") == values[0], $"Light theme differs for {key}");
            }
            foreach (var (fg, bg, minimum) in new[] { ("Ink", "Surface", 4.5), ("Muted", "Surface", 4.5), ("Muted", "HelpSurface", 4.5), ("Accent", "Surface", 4.5), ("ActionInk", "ActionFill", 4.5), ("SelectedInk", "SelectedSurface", 4.5), ("WarningInk", "WarningSurface", 4.5), ("ErrorInk", "Surface", 4.5), ("HeaderInk", "HeaderSurface", 4.5), ("NavInk", "NavActive", 4.5), ("ControlLine", "Surface", 3.0), ("FocusLine", "Surface", 3.0) })
                for (int i = 0; i < 3; i++)
                {
                    double a = Luminance(colors[fg][i]), b = Luminance(colors[bg][i]);
                    Check((Math.Max(a,b) + .05) / (Math.Min(a,b) + .05) >= minimum, $"Theme {i}: {fg} on {bg}");
                }
        });
        test("Dropdowns use theme resources for both selection and popup", () =>
        {
            var app = XDocument.Load(AccessKeyTests.SourceFile("App", "App.xaml"));
            var combo = app.Descendants(Wpf + "Style").Single(s => (string?)s.Attribute("TargetType") == "ComboBox");
            var popup = combo.Descendants(Wpf + "Popup").Single();
            Check((string?)popup.Attribute(Xaml + "Name") == "PART_Popup", "Dropdown template must expose the popup part.");
            Check((string?)popup.Element(Wpf + "Border")?.Attribute("Background") == "{DynamicResource Surface}", "Popup background must follow the selected theme.");
            Check(combo.Descendants(Wpf + "TextBox").Any(b => (string?)b.Attribute(Xaml + "Name") == "PART_EditableTextBox"), "Editable dropdowns need their text part.");
            var selection = combo.Descendants(Wpf + "ContentPresenter").Single(e => (string?)e.Attribute(Xaml + "Name") == "Selection");
            Check((string?)selection.Attribute("ContentTemplateSelector") == "{TemplateBinding ItemTemplateSelector}", "Selected item must use its display-member template.");
            var toggle = combo.Descendants(Wpf + "ToggleButton").Single();
            Check((string?)toggle.Attribute("OverridesDefaultStyle") == "True" && (string?)toggle.Attribute("HorizontalAlignment") == "Stretch", "Dropdown button must fill its control.");
            var item = app.Descendants(Wpf + "Style").Single(s => (string?)s.Attribute("TargetType") == "ComboBoxItem");
            Check(item.Descendants(Wpf + "Setter").Any(s => (string?)s.Attribute("Property") == "Foreground" && (string?)s.Attribute("Value") == "{DynamicResource Ink}"), "Dropdown text must follow the selected theme.");
        });
        test("Sidebar groups collapse and the map toolbar wraps", () =>
        {
            var main = XDocument.Load(AccessKeyTests.SourceFile("App", "MainWindow.xaml"));
            foreach (string name in new[] { "UnitsGroup", "EquipmentGroup", "MapsGroup", "MechanicsGroup", "ToolsGroup" })
            {
                var group = main.Descendants(Wpf + "Expander").Single(e => (string?)e.Attribute(Xaml + "Name") == name);
                Check(group.Element(Wpf + "StackPanel")?.Elements(Wpf + "Button").Any() == true, "Navigation group has no pages.");
            }
            var maps = XDocument.Load(AccessKeyTests.SourceFile("App", "MapEditorView.xaml"));
            Check(maps.Descendants(Wpf + "WrapPanel").Any(e => e.Descendants(Wpf + "CheckBox").Any(c => (string?)c.Attribute(Xaml + "Name") == "MapMoveBox")), "Map tools must wrap.");
        });
        test("Skills and rules keep search outside the scrolling cards", () =>
        {
            var root = XDocument.Load(AccessKeyTests.SourceFile("App", "MainWindow.xaml")).Root!;
            foreach (string name in new[] { "Skills", "Rules" })
            {
                var page = root.Descendants(Wpf + "DockPanel").Single(e => (string?)e.Attribute(Xaml + "Name") == name + "Page");
                var toolbar = page.Elements(Wpf + "StackPanel").Single(e => (string?)e.Attribute(Xaml + "Name") == name + "SearchBar");
                Check((string?)toolbar.Attribute("DockPanel.Dock") == "Top", name + " search must remain above the cards.");
                var scroll = page.Descendants(Wpf + "ScrollViewer").Single(e => (string?)e.Attribute(Xaml + "Name") == name + "Scroll");
                var cards = scroll.Elements(Wpf + "StackPanel").Single(e => (string?)e.Attribute(Xaml + "Name") == name + "List");
                Check(cards.Attribute("MaxWidth") is null && (string?)cards.Attribute("HorizontalAlignment") != "Left", name + " cards must use the available width.");
            }
        });
        test("Character edit tabs retain the shared apply and field validation path", () =>
        {
            var tabs = File.ReadAllText(AccessKeyTests.SourceFile("App", "MainWindow.CharacterTabs.cs"));
            var editor = File.ReadAllText(AccessKeyTests.SourceFile("App", "MainWindow.xaml.cs"));
            Check(tabs.Contains("\"Proficiency\"") && tabs.Contains("\"Food\""), "Missing character tabs.");
            Check(editor.Contains("host=characterPanels[tab]") && editor.Contains("outer.Children.Add(Buttons(true))"), "Character fields must use the shared editor and apply action.");
            Check(editor.Contains("ShowCharacterField(table,field.Key)"), "Validation must reveal the tab with the invalid field.");
            Check(editor.Contains("characterFieldTabs.Clear()"), "Closing an editor must clear its field index.");
            var main = XDocument.Load(AccessKeyTests.SourceFile("App", "MainWindow.xaml")).Root!;
            var apply = main.Descendants(Wpf + "Button").Single(e => (string?)e.Attribute("Content") == "Apply all");
            Check((string?)apply.Attribute("Click") == "ApplyEdit" && !apply.Ancestors(Wpf + "ScrollViewer").Any(), "Character Apply all must stay outside the scrolling form.");
            Check(!main.Descendants().Any(e => (string?)e.Attribute(Xaml + "Name") == "PromotionVerifiedOnly"), "Promotion list must not hide partially traced routes.");
        });
        test("Event references are not hidden by a verification filter", () =>
        {
            var main = XDocument.Load(AccessKeyTests.SourceFile("App", "MainWindow.xaml"));
            Check(!main.Descendants().Any(e => (string?)e.Attribute(Xaml + "Name") == "EventDependencyVerifiedOnly"), "All event references must remain visible.");
            var code = File.ReadAllText(AccessKeyTests.SourceFile("App", "MainWindow.EventDependencies.cs"));
            Check(code.Contains("index.Filter(family)"), "The reference list must include untested script references.");
        });
        test("All tab controls share a fixed-order header layout", () =>
        {
            var app = XDocument.Load(AccessKeyTests.SourceFile("App", "App.xaml")).Root!;
            var style = app.Descendants(Wpf + "Style").Single(e => (string?)e.Attribute("TargetType") == "TabControl");
            Check(style.Attribute(Xaml + "Key") is null, "The tab style must apply to controls created in code as well as XAML.");
            Check(style.Descendants(Wpf + "WrapPanel").Any() && !style.Descendants(Wpf + "TabPanel").Any(), "Tab rows must not reorder on selection.");
            Check(style.Descendants(Wpf + "ContentPresenter").Any(e => (string?)e.Attribute(Xaml + "Name") == "PART_SelectedContentHost"), "Tabs must display the selected page.");
            var folder = Path.GetDirectoryName(AccessKeyTests.SourceFile("App", "App.xaml"))!;
            foreach (var file in Directory.EnumerateFiles(folder, "*.xaml", SearchOption.TopDirectoryOnly))
            {
                var document = XDocument.Load(file);
                foreach (var tab in document.Descendants(Wpf + "TabControl"))
                    Check(tab.Attribute("Style") is null && tab.Attribute("Template") is null && tab.Attribute("ItemsPanel") is null
                        && !tab.Elements().Any(e => e.Name.LocalName is "TabControl.Template" or "TabControl.ItemsPanel" or "TabControl.Style"),
                        $"{Path.GetFileName(file)} overrides the shared tab layout.");
            }
            foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.TopDirectoryOnly))
                Check(!File.ReadAllText(file).Contains("FindResource(\"CharacterTabs\")"), $"{Path.GetFileName(file)} uses the old character tab style.");
        });
        test("Responsive layout is enabled on the list and details pages", () =>
        {
            var root = XDocument.Load(AccessKeyTests.SourceFile("App", "MainWindow.xaml")).Root!;
            var grids = root.Descendants(Wpf + "Grid")
                .Where(grid => grid.Attributes().Any(a => a.Name.LocalName == "ResponsiveSplit.Enabled" && a.Value == "True"))
                .ToList();
            var pages = grids.Select(PageOf).ToList();
            Check(pages.Order().SequenceEqual(Pages.Order()), "Responsive pages: " + string.Join(", ", pages));
            foreach (var grid in grids)
            {
                string page = PageOf(grid);
                var columns = grid.Element(Wpf + "Grid.ColumnDefinitions")?.Elements(Wpf + "ColumnDefinition").ToList() ?? [];
                Check(columns.Count == 3, $"{page} needs three columns.");
                Check(grid.Element(Wpf + "Grid.RowDefinitions") is null, $"{page} must not define rows.");
                Check(columns[2].Attribute("Width")?.Value is { } width && double.TryParse(width, out _),
                    $"{page} needs a fixed details width for the default split.");
                var children = grid.Elements().Where(e => !e.Name.LocalName.StartsWith("Grid.", StringComparison.Ordinal)).ToList();
                Check(children.Count == 3, $"{page} needs one list, one splitter and one details panel.");
                Check(children.Count(c => c.Name == Wpf + "GridSplitter" && Column(c) == 1) == 1, $"{page} needs its splitter in column 1.");
                Check(children.Count(c => c.Name != Wpf + "GridSplitter" && Column(c) == 0) == 1, $"{page} needs its list in column 0.");
                Check(children.Count(c => c.Name != Wpf + "GridSplitter" && Column(c) == 2) == 1, $"{page} needs its details in column 2.");
            }
        });
    }

    private static double Luminance(string hex)
    {
        double Channel(int start)
        {
            double value = Convert.ToInt32(hex.Substring(start, 2), 16) / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        return .2126 * Channel(1) + .7152 * Channel(3) + .0722 * Channel(5);
    }

    private static int Column(XElement element) => int.Parse(element.Attribute("Grid.Column")?.Value ?? "0");

    private static string PageOf(XElement element) =>
        element.Ancestors().Select(a => a.Attribute(Xaml + "Name")?.Value).FirstOrDefault(name => name?.EndsWith("Page") == true) ?? "(no page)";

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
