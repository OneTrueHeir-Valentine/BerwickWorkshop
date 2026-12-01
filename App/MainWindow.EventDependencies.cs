using Berwick.Core;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private ScriptDependencyIndex? eventDependencyIndex;
    private EventLibrary? eventDependencySource;
    private sealed record DependencyRow(ScriptDependencySite Site, string Text);

    private async Task ShowEventDependencies(EventLibrary library)
    {
        if (eventDependencySource != library || eventDependencyIndex is null)
        {
            EventDependencyStatus.Text = "Finding references in event scripts...";
            var overrides = new Dictionary<int, byte[]>();
            if (session is not null)
            {
                foreach (int number in session.EditedRecords
                    .Where(r => r.Table is EditSession.Scripts or EditSession.ScriptValues)
                    .Select(r => r.Table == EditSession.Scripts ? r.Id : ScriptValues.Split(r.Id).Event)
                    .Distinct())
                {
                    if (session.EventScript(number) is { } bytes) overrides[number] = bytes;
                }
            }
            ScriptDependencyIndex? index;
            try
            {
                index = await ReadLifetime<EventLibrary>.RunAsync(library, () => ScriptDependencyIndex.Build(library.Numbers, n =>
                {
                    if (overrides.TryGetValue(n, out var bytes)) return bytes;
                    lock (library) return library.Bytes(n);
                }, library.CommandNames));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                if (!closing && events == library) EventDependencyStatus.Text = "Could not index event references: " + ex.Message;
                return;
            }
            if (events != library) return;
            eventDependencyIndex = index;
            eventDependencySource = library;
        }
        RefreshEventDependencies();
    }

    /// <summary>
    /// Builds a read-only item-reference index from the disc and project overrides, independently of the
    /// Events page.
    /// </summary>
    private async Task<ScriptDependencyIndex> DependencyIndexForRandomizerAsync(bool reopenDisc = false)
    {
        // Rebuild on each randomizer preview. A cached event index may precede project script edits.
        if (session is null) throw new InvalidOperationException("There is no active project.");
        var overrides = new Dictionary<int, byte[]>();
        foreach (int number in session.EditedRecords
            .Where(r => r.Table is EditSession.Scripts or EditSession.ScriptValues)
            .Select(r => r.Table == EditSession.Scripts ? r.Id : ScriptValues.Split(r.Id).Event).Distinct())
            if (session.EventScript(number) is { } bytes) overrides[number] = bytes;
        if (!reopenDisc && events is { } opened)
        {
            var built = await ReadLifetime<EventLibrary>.RunAsync(opened, () => ScriptDependencyIndex.Build(opened.Numbers, n =>
            {
                if (overrides.TryGetValue(n, out var updated)) return updated;
                lock (opened) return opened.Bytes(n);
            }, opened.CommandNames));
            if (events == opened) { eventDependencyIndex = built; eventDependencySource = opened; }
            return built;
        }
        string path = session.Disc.Path;
        return await Task.Run(() =>
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var library = new EventLibrary(new GameArchives(new IsoImage(stream)));
            return ScriptDependencyIndex.Build(library.Numbers, n => overrides.TryGetValue(n, out var updated)
                ? updated : library.Bytes(n), library.CommandNames);
        });
    }

    private static readonly ScriptDependencyKind?[] DependencyFamilies =
    [
        null, ScriptDependencyKind.Flags, ScriptDependencyKind.Quests,
        ScriptDependencyKind.Classes, ScriptDependencyKind.Skills,
        ScriptDependencyKind.InventoryOperations, ScriptDependencyKind.ItemReferences,
        ScriptDependencyKind.Shops, ScriptDependencyKind.Horses, ScriptDependencyKind.Units
    ];

    private void EventDependencyCategoryChanged(object sender, SelectionChangedEventArgs e) => RefreshEventDependencies();
    private void EventDependencySearchChanged(object sender, TextChangedEventArgs e) => RefreshEventDependencies();

    private void RefreshEventDependencies()
    {
        if (EventDependencyList is null || EventDependencyStatus is null || EventDependencySearch is null
            || EventDependencyKind is null
            || eventDependencyIndex is not { } index) return;
        int selection = EventDependencyKind.SelectedIndex;
        ScriptDependencyKind? family = selection >= 0 && selection < DependencyFamilies.Length
            ? DependencyFamilies[selection] : null;
        string query = EventDependencySearch.Text.Trim();
        var rows = index.Filter(family)
            .Where(site => query.Length == 0 || site.Event.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)
                || site.Command.Contains(query, StringComparison.OrdinalIgnoreCase)
                || site.Arguments.Any(a => a.Value?.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) == true))
            .Take(6000)
            .Select(site => new DependencyRow(site, $"Event {site.Event}: {site.Command} "
                + $"({string.Join(", ", site.Arguments.Select(a => a.IsResolved ? a.Value!.Value.ToString() : "?"))})"
                + (site.Conditional ? " [conditional]" : "")))
            .ToArray();
        EventDependencyList.ItemsSource = rows;
        EventDependencyStatus.Text = $"{rows.Length:N0} references shown"
            + (rows.Length == 6000 ? " (limit 6,000; refine your search)" : "")
            + $". Searched {index.IndexedEvents:N0} events. Unreadable: {index.UnreadableEvents.Count}.\n"
            + "These references come from scripts, not gameplay tests. Double-click a result to open its event.";
    }

    private void EventDependencySelected(object sender, SelectionChangedEventArgs e)
    {
        if (EventDependencyList?.SelectedItem is not DependencyRow row) return;
        var site = row.Site;
        EventDependencyStatus.Text = $"Event {site.Event}, {site.Command} (0x{site.Opcode:X}): "
            + $"{site.Arguments.Count} arguments, {site.EditableNumberIndices.Count} editable numbers. "
            + (site.Conditional ? "This command is conditional. " : "")
            + "Not tested in game. Double-click to open the event.";
    }

    private async void EventDependencyNavigate(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (EventDependencyList?.SelectedItem is not DependencyRow row || events is not { } library) return;
        int target = row.Site.Event;
        if (!library.Numbers.Contains(target)) return;
        ShowEventList(library.Numbers, $"{library.Numbers.Count:N0} events");
        EventList.SelectedValue = target;
        EventList.ScrollIntoView(EventList.SelectedItem);
        ScriptTabs.SelectedIndex = 0;
        await ShowEvent(library, target, scrollHome: true);
        if (events != library || EventList.SelectedValue is not int selected || selected != target) return;
        if (row.Site.EditableNumberIndices.FirstOrDefault(-1) is int place && place >= 0)
        {
            int key = ScriptValues.Key(target, place);
            ScriptNumberList.SelectedValue = key;
            if (ScriptNumberList.SelectedItem is not null)
                ScriptNumberList.ScrollIntoView(ScriptNumberList.SelectedItem);
        }
    }

    private void ExportEventDependencyIndex(object sender, RoutedEventArgs e)
    {
        if (eventDependencyIndex is not { } index || primary is null)
        {
            EventDependencyStatus.Text = "Open Dependencies before exporting the index.";
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export event reference index",
            Filter = "JSON reference index (*.json)|*.json",
            DefaultExt = ".json",
            FileName = "berwick-source-dependencies.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        // Export research data without changing the project.
        var snapshot = new
        {
            Schema = "berwick-workshop.source-dependencies",
            SchemaVersion = 1,
            SourceEdition = primary.Edition,
            SourceSha256 = primary.Sha256,
            Evidence = "SourceObserved; behavior untested; conditional scripts may never execute",
            IndexCoverage = new { index.IndexedEvents, index.UnreadableEvents },
            SourceItemReferences = index.ItemReferences,
            Sites = index.Sites
        };
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(snapshot,
                new JsonSerializerOptions { WriteIndented = true, Converters =
                { new System.Text.Json.Serialization.JsonStringEnumConverter() } }));
            EventDependencyStatus.Text = "Reference index saved. No project changes.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EventDependencyStatus.Text = "Export failed: " + ex.Message;
        }
    }
}
