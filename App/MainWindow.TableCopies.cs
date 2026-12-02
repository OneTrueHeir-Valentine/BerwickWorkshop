using Berwick.Core;
using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

// Discs edited before (by another tool or an older version) can hold two different copies of a table record.
// Workshop shows the copy the game reads (see TableCopies); these helpers say where the copies differ, so it's clear
// before an edit which fields can't be exported yet, and let the user choose what both copies hold.
public partial class MainWindow
{
    private IReadOnlyDictionary<(string Table, int Id), IReadOnlyList<CopyDifference>> copyDifferences =
        new Dictionary<(string Table, int Id), IReadOnlyList<CopyDifference>>();

    private static readonly (string Table, string Label, string Plural)[] CopyTables =
    [
        (EditSession.Items, "Item tables", "items"), (EditSession.Characters, "Character tables", "characters"),
        (EditSession.Growths, "Growth tables", "characters"), (EditSession.Classes, "Class tables", "classes"),
        (EditSession.Terrain, "Terrain tables", "movement types"), (EditSession.TerrainKinds, "Terrain effect tables", "terrain kinds"),
        (EditSession.Partners, "Partner tables", "characters"), (EditSession.Bags, "Starting bag tables", "characters"),
    ];

    /// <summary>Reads the second copy of every two-copy table. An original release always matches, so only modified discs are read.</summary>
    private static async Task<IReadOnlyDictionary<(string Table, int Id), IReadOnlyList<CopyDifference>>> FindCopyDifferences(EditSession? session)
    {
        if (session is null || !session.Disc.IsModified) return new Dictionary<(string Table, int Id), IReadOnlyList<CopyDifference>>();
        var found = await Task.Run(() => TableCopies.Find(session));
        return found.GroupBy(d => (d.Table, d.Id)).ToDictionary(g => g.Key, g => (IReadOnlyList<CopyDifference>)g.ToList());
    }

    private void NotifyCopyDifferences()
    {
        int records = copyDifferences.Count;
        if (records == 0) return;
        Notify($"On this disc, the game's two copies of the data differ in {(records == 1 ? "1 record" : $"{records} records")}. " +
            "Workshop shows the copy the game reads, and exporting a change to a field that differs will stop until you choose what both copies should hold.",
            "Show list", () => { view = View.Copies; UpdatePage(); });
    }

    private string CopyTableText(string table, string plural)
    {
        var ids = copyDifferences.Keys.Where(k => k.Table == table).Select(k => k.Id).Order().ToList();
        if (ids.Count == 0) return "Both copies match.";
        var names = ids.Take(6).Select(id => session?.RecordName(table, id) ?? id.ToString()).ToList();
        string list = string.Join(", ", names) + (ids.Count > names.Count ? $" and {ids.Count - names.Count} more" : "");
        return $"The two copies differ for {ids.Count} {(ids.Count == 1 ? plural.TrimEnd('s') : plural)}: {list}. " +
            $"Values shown are from the {(TableCopies.GameCopy(table) == 0 ? "first" : "second")} copy, which the game reads.";
    }

    /// <summary>A warning at the top of a record's panel listing the fields whose copies differ, when there are any.</summary>
    private void AddCopyWarning(Panel panel, int id, params string[] tables)
    {
        if (session is null) return;
        var differences = tables.SelectMany(t => copyDifferences.TryGetValue((t, id), out var list) ? list : []).ToList();
        if (differences.Count == 0) return;
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = ThemePalette.Brush("WarningInk") };
        text.Inlines.Add(new System.Windows.Documents.Run("The disc's two copies of this record differ") { FontWeight = FontWeights.SemiBold });
        bool open = false;
        foreach (var d in differences)
        {
            bool chosen = session.CopyAgreements(d.Table, d.Id).ContainsKey(d.Field.Key);
            open |= !chosen;
            text.Inlines.Add(new System.Windows.Documents.Run("\n• " + TableCopies.Describe(session, d)
                + (chosen ? $". Both copies get {TableCopies.Show(session, d.Field, session.Value(d.Table, d.Id, d.Field.Key))}." : "")));
        }
        text.Inlines.Add(new System.Windows.Documents.Run(open
            ? "\nWorkshop shows and edits the copy the game reads. Until you choose on the Table copies page what both copies should hold, changing one of these fields stops the export. Other fields export normally."
            : "\nExport writes the chosen values to both copies."));
        panel.Children.Insert(0, new Border
        {
            Background = ThemePalette.Brush("WarningSurface"), BorderBrush = ThemePalette.Brush("WarningLine"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 10), Child = text,
        });
    }

    /// <summary>The note under an editor field whose other copy (the one the game doesn't read) holds another value.</summary>
    private TextBlock? CopyNote(string table, int id, TableField field)
    {
        if (session is null || !copyDifferences.TryGetValue((table, id), out var list) || list.FirstOrDefault(d => d.Field.Key == field.Key) is not { } difference) return null;
        bool chosen = session.CopyAgreements(table, id).ContainsKey(field.Key);
        return new TextBlock
        {
            Text = chosen
                ? $"The other copy on the disc, which the game doesn't read, holds {TableCopies.Show(session, field, TableCopies.Other(difference))}. Export writes this field's value to both copies."
                : $"The other copy on the disc, which the game doesn't read, holds {TableCopies.Show(session, field, TableCopies.Other(difference))}. Changing this stops the export until you choose on the Table copies page what both copies should hold.",
            Foreground = ThemePalette.Brush("WarningInk"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, -4, 0, 8),
        };
    }

    /// <summary>Where a review row's record is shown: its page, and the record itself when the page can select one.</summary>
    private static Location ReviewLocation(string table, int id) => table switch
    {
        EditSession.Items or EditSession.Recipes or EditSession.StablePrices => new(View.Items, id.ToString()),
        EditSession.Characters or EditSession.Growths or EditSession.Partners or EditSession.Bags or EditSession.Mercenaries or EditSession.Tastes => new(View.Characters, id.ToString()),
        EditSession.Classes or EditSession.MapSprites => new(View.Classes, id.ToString()),
        EditSession.Rules => new(View.Rules, id.ToString()),
        EditSession.Scripts => new(View.Events, id.ToString()),
        EditSession.ScriptValues => new(View.Events, ScriptValues.Split(id).Item1.ToString()),
        EditSession.Terrain => new(View.Movement),
        EditSession.TerrainKinds => new(View.Terrain),
        EditSession.Dishes => new(View.Dishes),
        EditSession.FurniturePrices => new(View.Furniture),
        EditSession.ArmyUnits => new(View.Armies),
        EditSession.Deployments or EditSession.Placements => new(View.Maps),
        EditSession.Texts => new(View.Texts),
        EditSession.AnimationSets or EditSession.AnimationPalettes => new(View.Animations),
        _ => new(View.Disc),
    };

    private void ShowCopies(object sender, RoutedEventArgs e) { view = View.Copies; UpdatePage(); }

    // "Reese" or "Reese (growths)": the table is named when the noun alone could mean another table.
    private string CopyRecordLabel(string table, int id)
    {
        string noun = session!.Table(table).Noun;
        string name = session.RecordName(table, id) ?? $"{noun} {id}";
        return table.Equals(noun + "s", StringComparison.OrdinalIgnoreCase) ? name : $"{name} ({CopyTables.First(t => t.Table == table).Label.Replace(" tables", "").ToLowerInvariant()})";
    }

    /// <summary>Records whose two copies differ, each field with both values and buttons to choose what both copies hold or open the record.</summary>
    private void BuildCopiesPage()
    {
        CopiesList.Children.Clear();
        if (session is null) return;
        var all = copyDifferences.Values.SelectMany(l => l).ToList();
        int open = all.Count(d => !session.CopyAgreements(d.Table, d.Id).ContainsKey(d.Field.Key));
        CopiesList.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
            Text = "The game keeps its main tables twice on the disc. On this disc the two copies differ in the fields below, usually because " +
                "an earlier edit changed only one copy. The game reads the first copy of items, growths, classes, terrain and partners, and the " +
                "second copy of characters' starting records and bags (checked in game at the title screen and the first battle). Workshop shows " +
                "the copy the game reads, and export stops at a field that differs until you choose what both copies should hold. Keeping what " +
                "the game reads changes nothing in play. Choices are saved in the project and can be undone.",
        });
        var summary = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        if (open > 0)
        {
            var keepAll = new Button { Content = "Keep what the game reads for all", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "For every field without a choice, both copies get the value the game reads now." };
            keepAll.Click += (_, _) => KeepGameCopies(all.Where(d => !session.CopyAgreements(d.Table, d.Id).ContainsKey(d.Field.Key)).ToList());
            DockPanel.SetDock(keepAll, Dock.Right);
            summary.Children.Add(keepAll);
        }
        summary.Children.Add(new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold,
            Text = open == 0 ? $"All {all.Count} {(all.Count == 1 ? "field has" : "fields have")} a choice. Export writes the chosen values to both copies."
                : $"{open} of {all.Count} {(all.Count == 1 ? "field needs" : "fields need")} a choice.",
        });
        CopiesList.Children.Add(summary);
        foreach (var ((table, id), differences) in copyDifferences.OrderBy(c => Array.FindIndex(CopyTables, t => t.Table == c.Key.Table)).ThenBy(c => c.Key.Id))
        {
            var card = new StackPanel();
            CopiesList.Children.Add(new Border
            {
                Background = ThemePalette.Brush("Surface"), BorderBrush = ThemePalette.Brush("Line"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10), Child = card,
            });
            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var openRecord = new Button { Content = "Open record", Padding = new Thickness(10, 3, 10, 3) };
            openRecord.Click += async (_, _) => await Jump(ReviewLocation(table, id));
            DockPanel.SetDock(openRecord, Dock.Right); heading.Children.Add(openRecord);
            heading.Children.Add(new TextBlock { Text = CopyRecordLabel(table, id), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            card.Children.Add(heading);
            var agreements = session.CopyAgreements(table, id);
            foreach (var d in differences)
            {
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                foreach (var width in new[] { 1.3, 1.2, 1.2, 1.6 }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
                void Cell(int column, string text, string? caption = null)
                {
                    var block = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                    if (caption is not null) block.Inlines.Add(new System.Windows.Documents.Run(caption + "\n") { Foreground = ThemePalette.Brush("Muted"), FontSize = 11 });
                    block.Inlines.Add(new System.Windows.Documents.Run(text));
                    Grid.SetColumn(block, column); row.Children.Add(block);
                }
                Cell(0, d.Field.Group.Length > 0 ? $"{d.Field.Group}: {d.Field.Label}" : d.Field.Label);
                bool firstRead = TableCopies.GameCopy(table) == 0;
                Cell(1, TableCopies.Show(session, d.Field, d.First), firstRead ? "First copy (the game reads this)" : "First copy");
                Cell(2, TableCopies.Show(session, d.Field, d.Second), firstRead ? "Second copy" : "Second copy (the game reads this)");
                var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                if (agreements.ContainsKey(d.Field.Key))
                {
                    actions.Children.Add(new TextBlock
                    {
                        Text = $"Both copies get {TableCopies.Show(session, d.Field, session.Value(table, id, d.Field.Key))}", TextWrapping = TextWrapping.Wrap,
                        Foreground = ThemePalette.Brush("Accent"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4),
                    });
                    var undo = new Button { Content = "Undo choice", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 0, 4) };
                    undo.Click += (_, _) => ClearCopyChoice(all, d);
                    actions.Children.Add(undo);
                }
                else
                {
                    var useFirst = new Button { Content = "Use first copy", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 4) };
                    var useSecond = new Button { Content = "Use second copy", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 0, 4) };
                    useFirst.Click += (_, _) => ChooseCopies(TableCopies.WithSharedBytes(all, [d]), false);
                    useSecond.Click += (_, _) => ChooseCopies(TableCopies.WithSharedBytes(all, [d]), true);
                    System.Windows.Automation.AutomationProperties.SetName(useFirst, $"{CopyRecordLabel(table, id)}, {d.Field.Label}: use first copy");
                    System.Windows.Automation.AutomationProperties.SetName(useSecond, $"{CopyRecordLabel(table, id)}, {d.Field.Label}: use second copy");
                    actions.Children.Add(useFirst); actions.Children.Add(useSecond);
                }
                Grid.SetColumn(actions, 3); row.Children.Add(actions);
                card.Children.Add(row);
            }
        }
    }

    /// <summary>Both copies get the value the game reads now, field by field (the first copy for base data, the second for starting records).</summary>
    private void KeepGameCopies(IReadOnlyList<CopyDifference> differences)
    {
        if (session is null || differences.Count == 0 || loading is not null) return;
        if (editing is not null) { Notify("Apply or cancel the changes you are editing first."); return; }
        try
        {
            if (session.KeepGameCopies(differences)) { RefreshDocument(); Status.Text = $"Both copies of {differences.Count} {(differences.Count == 1 ? "field" : "fields")} will hold what the game reads now."; }
        }
        catch (EditException ex) { Notify(ex.Message); }
    }

    private void ChooseCopies(IReadOnlyList<CopyDifference> differences, bool useSecond)
    {
        if (session is null || differences.Count == 0 || loading is not null) return;
        if (editing is not null) { Notify("Apply or cancel the changes you are editing first."); return; }
        try
        {
            if (session.AgreeCopies(differences, useSecond))
            {
                RefreshDocument();
                Status.Text = differences.Count == 1 ? $"Both copies of {differences[0].Field.Label} will get the {(useSecond ? "second" : "first")} copy's value."
                    : $"{differences.Count} fields will get the {(useSecond ? "second" : "first")} copy's value in both copies.";
            }
        }
        catch (EditException ex) { Notify(ex.Message); }
    }

    private void ClearCopyChoice(IReadOnlyList<CopyDifference> all, CopyDifference difference)
    {
        if (session is null || loading is not null) return;
        if (editing is not null) { Notify("Apply or cancel the changes you are editing first."); return; }
        var chosen = TableCopies.WithSharedBytes(all, [difference]).Where(d => session.CopyAgreements(d.Table, d.Id).ContainsKey(d.Field.Key)).ToList();
        if (session.ClearCopyAgreements(chosen)) { RefreshDocument(); Status.Text = "Choice undone. Changing this field stops the export again."; }
    }

    private async Task OpenFromReview(ChangeReviewWindow review)
    {
        if (review.OpenRecord is not { } record) return;
        await Jump(ReviewLocation(record.Table, record.Id));
    }
}
