using Berwick.Core;
using System.Windows;
using System.Windows.Controls;

namespace Berwick.Workshop;

public partial class MainWindow
{
    private List<PromotionPath> promotionRows = [];
    private bool promotionStacked;
    private double promotionWideShare = ViewPreferences.Current.ReadSplit("PromotionsPage:columns", .42);
    private double promotionStackedShare = ViewPreferences.Current.ReadSplit("PromotionsPage:rows", .40);
    private double promotionLastWidth = -1;
    private double promotionLastHeight = -1;

    // Reflow the list above the details when the available tab width no longer fits both.
    // Preserve manual splitter proportions on subsequent window resizes.
    private void PromotionSplit_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PromotionListColumn is null || PromotionSplit is null || PromotionSplitter is null)
            return;
        double width = e.NewSize.Width, height = e.NewSize.Height;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 1 || height < 1)
            return;

        bool stacked = width < 1050;
        if (stacked == promotionStacked
            && Math.Abs(width - promotionLastWidth) < 1
            && Math.Abs(height - promotionLastHeight) < 1)
            return;
        promotionLastWidth = width;
        promotionLastHeight = height;
        promotionStacked = stacked;

        if (stacked)
        {
            PromotionListColumn.Width = new GridLength(1, GridUnitType.Star);
            PromotionDividerColumn.Width = new GridLength(0);
            PromotionDetailColumn.Width = new GridLength(0);
            PromotionListRow.Height = new GridLength(Math.Clamp(height * promotionStackedShare, 150, Math.Max(150, height - 140)));
            PromotionDividerRow.Height = new GridLength(10);
            PromotionDetailRow.Height = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(PromotionListPane, 0);
            Grid.SetRow(PromotionListPane, 0);
            Grid.SetColumn(PromotionDetailPane, 0);
            Grid.SetRow(PromotionDetailPane, 2);
            Grid.SetColumn(PromotionSplitter, 0);
            Grid.SetRow(PromotionSplitter, 1);
            PromotionSplitter.ResizeDirection = GridResizeDirection.Rows;
            PromotionSplitter.Width = double.NaN;
            PromotionSplitter.Height = 10;
            PromotionSplitter.Cursor = System.Windows.Input.Cursors.SizeNS;
            PromotionSplitter.ToolTip = "Drag to resize the list and promotion details";
        }
        else
        {
            PromotionListRow.Height = new GridLength(1, GridUnitType.Star);
            PromotionDividerRow.Height = new GridLength(0);
            PromotionDetailRow.Height = new GridLength(0);
            double listWidth = Math.Clamp((width - 12) * promotionWideShare, 460, Math.Max(460, width - 460));
            PromotionListColumn.Width = new GridLength(listWidth);
            PromotionDividerColumn.Width = new GridLength(12);
            PromotionDetailColumn.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(PromotionListPane, 0);
            Grid.SetRow(PromotionListPane, 0);
            Grid.SetColumn(PromotionDetailPane, 2);
            Grid.SetRow(PromotionDetailPane, 0);
            Grid.SetColumn(PromotionSplitter, 1);
            Grid.SetRow(PromotionSplitter, 0);
            PromotionSplitter.ResizeDirection = GridResizeDirection.Columns;
            PromotionSplitter.Height = double.NaN;
            PromotionSplitter.Width = 12;
            PromotionSplitter.Cursor = System.Windows.Input.Cursors.SizeWE;
            PromotionSplitter.ToolTip = "Drag to resize the promotion list";
        }
    }

    private void PromotionSplitter_DragCompleted(object sender,
        System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        if (PromotionSplit is null) return;
        if (promotionStacked)
        {
            if (PromotionSplit.ActualHeight > 10)
            {
                promotionStackedShare = Math.Clamp(PromotionListPane.ActualHeight / (PromotionSplit.ActualHeight - 10), 0.2, 0.8);
                ViewPreferences.Current.SaveSplit("PromotionsPage:rows", promotionStackedShare);
            }
        }
        else
        {
            if (PromotionSplit.ActualWidth > 12)
            {
                promotionWideShare = Math.Clamp(PromotionListPane.ActualWidth / (PromotionSplit.ActualWidth - 12), 0.2, 0.8);
                ViewPreferences.Current.SaveSplit("PromotionsPage:columns", promotionWideShare);
            }
        }
    }

    private void RefreshPromotions()
    {
        if (primary is null) return;
        var catalogue = PromotionCatalogue.Read(primary);
        PromotionsNav.IsEnabled = primary.Supported;
        promotionRows = catalogue.DisplayPaths.ToList();
        if (session is not null)
        {
            promotionRows = promotionRows.Select(path =>
            {
                if (path.StoryPromotion) return path;
                try
                {
                    return path with
                    {
                        ProjectMinimumLevel = PromotionRequirements.ReadLevel(session, path.UnitId).Level,
                        ProjectDestinationClassId = PromotionDestinations.TryCurrentTarget(session, path.UnitId)
                    };
                }
                catch (Exception ex) when (ex is EditException or System.IO.IOException) { return path; }
            }).ToList();
        }
        OtherClassChangeGrid.ItemsSource = catalogue.OtherClassChanges;
        OtherClassChangeStatus.Text = catalogue.OriginalSourceVerified
            ? "Other class changes (read-only)."
            : "Open a verified original ISO to view these class changes.";
        PromotionSourceText.Text = catalogue.SourceDescription
            + (session?.ChangeCount > 0 && catalogue.OriginalSourceVerified
                ? " Editable fields show your project settings. Original requirements are listed separately."
                : "");
        int? prior = (PromotionGrid.SelectedItem as PromotionPath)?.UnitId;
        PromotionGrid.ItemsSource = promotionRows;
        PromotionCount.Text = catalogue.OriginalSourceVerified
            ? $"{promotionRows.Count} known promotions"
            : "Original promotion requirements are unavailable for this disc.";
        PromotionCoverageText.Text = catalogue.OriginalSourceVerified
            ? catalogue.StoryPaths.Count > 0 ? "Story promotions are read-only." : "Story promotions have not been catalogued for this edition."
            : "";
        var shown = PromotionGrid.ItemsSource.Cast<PromotionPath>().ToList();
        PromotionGrid.SelectedItem = shown.FirstOrDefault(r => r.UnitId == prior)
            ?? shown.FirstOrDefault();
        if (promotionRows.Count == 0) ClearPromotion();
    }

    private void ShowPromotions(object sender, RoutedEventArgs e)
    {
        view = View.Promotions;
        UpdatePage();
    }

    private void PromotionTabChanged(object sender, SelectionChangedEventArgs e)
    {
        // WPF SelectionChanged bubbles from DataGrids. Only react to a tab change.
        if (PromotionTabs is null || !ReferenceEquals(e.Source, PromotionTabs) || PromotionCount is null)
            return;
        var showingPromotions = PromotionTabs.SelectedIndex == 0;
        PromotionCount.Visibility = showingPromotions ? Visibility.Visible : Visibility.Collapsed;
        PromotionCoverageText.Visibility = showingPromotions ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearPromotion()
    {
        if (PromotionName is null) return;
        PromotionName.Text = "Select a promotion";
        PromotionIdentity.Text = "";
        PromotionDetails.Children.Clear();
    }

    private void PromotionSelected(object sender, SelectionChangedEventArgs e)
    {
        if (PromotionName is null) return;
        if (PromotionGrid.SelectedItem is not PromotionPath path) { ClearPromotion(); return; }
        PromotionDetails.Children.Clear();
        PromotionName.Text = path.CharacterName;
        var destinationName = primary?.Classes.FirstOrDefault(c => c.Id == path.DestinationClassId)?.Name;
        PromotionIdentity.Text = $"{path.UnitText}  ·  {path.DestinationText}"
            + (destinationName is null ? "" : $" ({destinationName})")
            + $"  ·  {path.MinimumLevelText}";
        if (path.ProjectDestinationClassId is int projectClass && projectClass != path.DestinationClassId)
            PromotionIdentity.Text += $"  ·  Project destination class 0x{projectClass:X2}";
        if (path.StoryPromotion)
        {
            AddSection(PromotionDetails, "Requirements");
            AddText(PromotionDetails, "This story promotion cannot be edited yet.");
            foreach (var condition in path.KnownConditions) AddText(PromotionDetails, condition.Expression);
            AddSection(PromotionDetails, "What changes");
            foreach (var detail in path.KnownConsequences) AddText(PromotionDetails, detail);
            AddSection(PromotionDetails, "Related events");
            foreach (var link in RelatedEvents.Promotion(path)) AddRelatedEventButton(PromotionDetails, link.Event, link.Reason);
            foreach (var unknown in path.UnresolvedConditions) AddText(PromotionDetails, unknown);
            AddPromotionClassComparison(path);
            return;
        }
        AddSection(PromotionDetails, "Verification");
        AddText(PromotionDetails, path.Evidence == EvidenceLevel.Verified
            ? "Promotion events identified. Full gameplay verification is pending."
            : "Some promotion events have not been identified.");
        if (path.Evidence != EvidenceLevel.Verified)
            AddText(PromotionDetails, "Additional requirements may apply. Test any changes in the game.");
        AddSection(PromotionDetails, "Original requirements");
        AddText(PromotionDetails, $"Level {path.MinimumLevel} or higher. The character must be in the main team and not already in the destination class.");
        var proficiency = path.KnownConditions.FirstOrDefault(c => c.Scope == "Shared destination, event 237");
        if (proficiency is not null)
        {
            string ClassName(int id) => primary?.Classes.FirstOrDefault(c => c.Id == id)?.Name ?? $"Class {id}";
            string requirements = proficiency.Expression;
            if (path.DestinationClassId == 160)
                requirements = requirements.Replace("IF current class 231 THEN ", $"From {ClassName(231)}: ")
                    .Replace("; ELSE ", "\nFrom other classes: ").Replace(", including current class 158", "");
            if (requirements.StartsWith("No additional proficiency test"))
                requirements = "No additional proficiency requirement has been found";
            else if (requirements.StartsWith("Destination branch unverified"))
                requirements = "The proficiency requirements for this class are not confirmed";
            requirements = requirements.Replace("Effective derived Mind", "Effective Mind")
                .Replace(" >= ", " at least ").Replace(" AND ", " and ").Replace(" OR ", " or ")
                .Replace("(", "").Replace(")", "");
            AddText(PromotionDetails, requirements + ".");
        }
        if (path.UnitId == 124)
        {
            AddText(PromotionDetails, "Chapter 10 must be complete. An additional story condition applies (see Technical notes).");
            AddText(PromotionDetails, "Changing the campaign window alone will not remove the Chapter 10 requirement.");
        }
        AddText(PromotionDetails, "These are minimum requirements. Story and recruitment conditions may also apply; see Technical notes.");
        AddPromotionClassComparison(path);
        AddPromotionDestinationEditor(path);
        AddPromotionLevelEditor(path);
        AddPromotionThresholdEditors(path);
        AddPromotionWindowEditor(path);
        var details = new StackPanel();
        PromotionDetails.Children.Add(new Expander { Header = "Technical notes", Content = details, Margin = new Thickness(0, 10, 0, 0) });
        AddSection(details, "Original requirements");
        AddText(details, "AND means all listed conditions must be met. OR means at least one must be met.");
        foreach (var condition in path.KnownConditions)
        {
            AddText(details, condition.Scope);
            AddText(details, condition.Expression);
        }
        AddSection(details, "Original event route");
        foreach (var link in RelatedEvents.Promotion(path)) AddRelatedEventButton(details, link.Event, link.Reason);
        AddPair(details, "Caller", $"Event {path.CallerEvent}");
        AddPair(details, "Quest", path.QuestText);
        AddPair(details, "Check", path.CheckEvent is int check ? $"Event {check}" : "Not traced");
        AddPair(details, "Application", path.ApplicationEvent is int apply ? $"Event {apply}" : "Not traced");
        AddPair(details, "Town entry", path.RootText);
        if (path.UnitId is 87 or 88)
        {
            AddPair(details, "Promotion ceremony", path.UnitId == 87 ? "Event 1354" : "Event 1368");
            AddPair(details, "Iron Lance request", path.UnitId == 87 ? "Event 168" : "Event 170");
            AddPair(details, "Item delivery", "Events 129 and 131");
        }
        // Town entry can precede the event that applies the promotion.
        if (NativePromotionRoutes.ForUnit(path.UnitId) is { } native)
        {
            AddSection(details, "Quest and ceremony data");
            AddText(details, "Quest data matches both original editions. Some event behavior and quest refresh timing still need testing.");
            AddPair(details, "Quest check", $"Event {native.CheckEvent} / {native.CheckHash}");
            AddPair(details, "Promotion event", $"{native.ApplicationText} / {native.ApplicationHash}");
            if (native.IntroEvent is int intro)
                AddPair(details, "Quest introduction", $"Event {intro} (not the application event)");
            AddPair(details, "Class change event", $"Event {native.ConversionEvent}");
            AddPair(details, "Town scene setup", native.SceneSetup);
            AddPair(details, "Ceremony events", string.Join(", ", native.SceneEvents.Select(e => $"Event {e}")));
            if (native.RelatedItemEvents.Count > 0)
                AddPair(details, "Item or horse-related events", string.Join(", ", native.RelatedItemEvents.Select(e => $"Event {e}")));
            AddText(details, native.ResearchNote);
            if (!native.ResolvedApplication)
                AddText(details, "The event that applies this promotion has not been identified. Its address is read-only.");
        }
        AddSection(details, "Shared destination");
        AddText(details, "Known promotions to this class: " + string.Join(", ", path.ConfirmedDestinationUsers
            .Select(id => CharacterDecoder.LoadRoster().FirstOrDefault(c => c.Id == id)?.Name ?? $"Unit 0x{id:X3}")) + ".");
        AddText(details, "Other units may promote to this class.");
        AddSection(details, "Effects on later events");
        if (path.KnownConsequences.Count == 0) AddText(details, "Not fully traced.");
        else foreach (var detail in path.KnownConsequences) AddText(details, detail);
        AddSection(details, "Unverified details");
        foreach (var unknown in path.UnresolvedConditions) AddText(details, unknown);
        AddSection(details, "Current save");
        AddText(details, "Workshop does not read promotion eligibility from your save.");
    }
}
