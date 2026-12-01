using Berwick.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private int relatedRecordRequest;
    private bool CanLeaveEvent() => editing is null && !textEditing && AddLinePanel.Visibility != Visibility.Visible;

    private async Task ShowEventRelatedRecords(EventLibrary library, int number)
    {
        int request = ++relatedRecordRequest;
        var source = session;
        EventRelatedRecords.Children.Clear();
        if (source is null) return;
        AddText(EventRelatedRecords, "Reading this event's current project references...");
        try
        {
            byte[]? edited = source.EventScript(number);
            var index = await ReadLifetime<EventLibrary>.RunAsync(library, () => ScriptDependencyIndex.Build([number], n =>
            {
                if (edited is not null) return edited;
                lock (library) return library.Bytes(n);
            }, library.CommandNames));
            if (request != relatedRecordRequest || session != source || events != library || view != View.Events ||
                ScriptTabs.SelectedIndex != 5 || EventList.SelectedValue is not int selected || selected != number) return;
            EventRelatedRecords.Children.Clear();
            AddText(EventRelatedRecords, "Literal references in this event. Conditional or indirect relationships may be incomplete.");
            if (index.UnreadableEvents.Count > 0) AddText(EventRelatedRecords, "This event could not be indexed completely.");
            foreach (var reference in RelatedEvents.RecordsInEvent(number, index))
            {
                int id = reference.Id;
                switch (reference.Record)
                {
                    case RelatedRecord.Item:
                        if (rows.FirstOrDefault(r => r.Item.Id == id) is { } item)
                            AddRecordLink($"Item: {item.Item.DisplayName} ({id})", reference.Reason, () => {
                                view = View.Items; UpdatePage(); Unused.IsChecked = true; Category.SelectedItem = "All types";
                                OnlyDifferences.IsChecked = false; Search.Text = id.ToString(); ApplyFilter();
                                ItemGrid.SelectedItem = ItemGrid.Items.Cast<ItemRow>().FirstOrDefault(r => r.Item.Id == id);
                                return Task.CompletedTask;
                            });
                        else AddText(EventRelatedRecords, $"Item {id}: no selectable record.");
                        break;
                    case RelatedRecord.Character:
                        if (characterRows.FirstOrDefault(r => r.Character.Id == id) is { } character)
                            AddRecordLink($"Character: {character.Character.Name} ({id})", reference.Reason, () => {
                                view = View.Characters; UpdatePage(); CharacterDifferencesOnly.IsChecked = false;
                                CharacterSearch.Text = id.ToString(); ApplyCharacterFilter();
                                CharacterGrid.SelectedItem = CharacterGrid.Items.Cast<CharacterRow>().FirstOrDefault(r => r.Character.Id == id);
                                return Task.CompletedTask;
                            });
                        else AddText(EventRelatedRecords, $"Character {id}: no selectable record.");
                        break;
                    case RelatedRecord.Class:
                        if (classRows.FirstOrDefault(r => r.Class.Id == id) is { } cls)
                            AddRecordLink($"Class: {cls.Class.Name} ({id})", reference.Reason, () => {
                                view = View.Classes; UpdatePage(); StartingClassesOnly.IsChecked = false; ClassDifferencesOnly.IsChecked = false;
                                ClassSearch.Text = id.ToString(); ApplyClassFilter();
                                ClassGrid.SelectedItem = ClassGrid.Items.Cast<ClassRow>().FirstOrDefault(r => r.Class.Id == id);
                                return Task.CompletedTask;
                            });
                        else AddText(EventRelatedRecords, $"Class {id}: no selectable record.");
                        break;
                }
            }
            if (PromotionCatalogue.Read(primary) is { OriginalSourceVerified: true } catalogue)
                foreach (var path in catalogue.DisplayPaths.Where(p => RelatedEvents.Promotion(p).Any(e => e.Event == number)))
                {
                    int id = path.UnitId;
                    AddRecordLink($"Promotion: character {id}", "Original route; may differ from current scripts", () => {
                        view = View.Promotions; UpdatePage(); PromotionTabs.SelectedIndex = 0;
                        PromotionGrid.SelectedItem = PromotionGrid.Items.Cast<PromotionPath>().FirstOrDefault(p => p.UnitId == id);
                        return Task.CompletedTask;
                    });
                }
            foreach (var piece in FurniturePrices.Names)
            {
                int id = piece.Key;
                var links = FurnitureEvents.Known(id).Where(e => e.Event == number)
                    .Concat(FurnitureEvents.Discover(id, index).Where(e => e.Event == number && !e.Reason.Contains("shared display flags"))).ToArray();
                if (links.Length == 0) continue;
                AddRecordLink($"Furniture: {piece.Value}", string.Join("; ", links.Select(e => e.Reason).Distinct()), () => {
                    view = View.Furniture; UpdatePage();
                    FurnitureGrid.SelectedItem = FurnitureGrid.Items.Cast<FurnitureRow>().FirstOrDefault(r => r.Id == id);
                    return Task.CompletedTask;
                });
            }
            if (number is 602 or 138 or 659)
                AddShopRecordLink(number == 659 ? PavilionRow : StableRow, number == 659 ? "Kingfisher Pavilion" : "Stable", "Known shared event");
            // Shops are read through the established shop reader; the button only appears after a verified lookup.
            await OpenShops();
            if (request != relatedRecordRequest || session != source || view != View.Events || ScriptTabs.SelectedIndex != 5 || EventList.SelectedValue is not int current || current != number) return;
            foreach (var shop in shops ?? [])
                if (shop.Event == number || ShopItems(shop).Any(i => i.Sale == ShopSale.Special && i.Extra == number))
                    AddShopRecordLink(shop.Event, $"Shop event {shop.Event}", shop.Event == number ? "Shop stock script" : "Special purchase reference");
            if (EventRelatedRecords.Children.Count <= 1) AddText(EventRelatedRecords, "No directly linked records found.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EditException or InvalidOperationException)
        {
            if (request == relatedRecordRequest && session == source && view == View.Events && ScriptTabs.SelectedIndex == 5)
                AddText(EventRelatedRecords, "Reference search incomplete: " + ex.Message);
        }
    }

    private void AddShopRecordLink(int id, string name, string reason) => AddRecordLink(name, reason, async () => {
        var source = session;
        view = View.Shops; UpdatePage(); await OpenShops();
        if (session == source && view == View.Shops)
            ShopGrid.SelectedItem = ShopGrid.Items.Cast<ShopRow>().FirstOrDefault(r => r.Event == id);
    });

    private void AddRecordLink(string name, string reason, Func<Task> navigate)
    {
        var button = new Button { Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap },
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(button, "Open " + name);
        var originSession = session;
        int? originEvent = EventList.SelectedValue as int?;
        button.Click += async (_, _) => {
            if (session is null || session != originSession || loading is not null || view != View.Events ||
                originEvent is null || EventList.SelectedValue is not int current || current != originEvent.Value) return;
            if (!CanLeaveEvent()) { Status.Text = "Apply or cancel the current event edit first."; return; }
            try { await navigate(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or EditException) { Status.Text = ex.Message; }
        };
        EventRelatedRecords.Children.Add(button);
        AddText(EventRelatedRecords, reason);
    }
}
