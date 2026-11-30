using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;

internal static class TabLayoutTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Tab headers stay in place when selection changes", () =>
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { CheckLayout(); }
                catch (Exception e) { failure = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure is not null) throw failure;
        });
    }

    private static void CheckLayout()
    {
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var root = XDocument.Load(AccessKeyTests.SourceFile("App", "App.xaml")).Root!;
        var style = new XElement(root.Descendants(wpf + "Style").Single(e => (string?)e.Attribute("TargetType") == "TabControl"));
        style.SetAttributeValue(XNamespace.Xmlns + "x", xaml.NamespaceName);
        style.SetAttributeValue("xmlns", wpf.NamespaceName);
        var tabs = new TabControl { Style = (Style)XamlReader.Parse(style.ToString()), FontSize = 14 };
        foreach (string name in new[] { "Numbers", "References", "Commands", "Dependencies", "Lines", "Related records" })
            tabs.Items.Add(new TabItem { Header = name, Content = new TextBlock { Text = name } });
        tabs.ApplyTemplate();
        foreach (double width in new[] { 260.0, 850.0 })
        {
            Point[]? original = null;
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                tabs.Measure(new Size(width, 450));
                tabs.Arrange(new Rect(0, 0, width, 450));
                tabs.UpdateLayout();
                var positions = tabs.Items.Cast<TabItem>().Select(item => item.TranslatePoint(new Point(), tabs)).ToArray();
                if (width == 260 && positions.Select(pos => pos.Y).Distinct().Count() < 2)
                    throw new Exception("The narrow tab strip did not wrap.");
                if (original is not null && !original.SequenceEqual(positions))
                    throw new Exception($"Tab headers moved after selecting tab {i + 1} at width {width}.");
                if (!ReferenceEquals(tabs.SelectedContent, ((TabItem)tabs.Items[i]).Content))
                    throw new Exception("Selecting a tab did not change its content.");
                original ??= positions;
            }
        }
    }
}
