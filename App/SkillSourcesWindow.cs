using Berwick.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Berwick.Workshop;

public sealed class SkillSourcesWindow : Window
{
    private sealed record MealChoice(int? Id, string Name);
    public SkillSourcesWindow(EditSession session, int characterId)
    {
        Title = "Skill sources: " + session.EditedCharacter(characterId).Name;
        Width = 880; Height = 620; MinWidth = 540; MinHeight = 420;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new(16) };
        var options = new StackPanel(); DockPanel.SetDock(options, Dock.Top); layout.Children.Add(options);
        options.Children.Add(new TextBlock { Text = "Starting records, plus an optional meal. This doesn't check who has the skill in a running game.", TextWrapping = TextWrapping.Wrap, Margin = new(0,0,0,8) });
        var meals = new List<MealChoice> { new(null,"No selected meal") };
        meals.AddRange(session.Disc.DishBytes.Keys.Order().Select(id => new MealChoice(id,DishData.Name(id))));
        var meal = new ComboBox { ItemsSource = meals, DisplayMemberPath = nameof(MealChoice.Name), Margin = new(0,0,0,8), SelectedIndex = 0 };
        AutomationProperties.SetName(meal,"Assumed meal"); options.Children.Add(meal);
        var furniture = new CheckBox { Content = "Assume the furniture Miracle trigger is active (Reese only)", IsEnabled = characterId == 83, Margin = new(0,0,0,8) };
        options.Children.Add(furniture);
        var notes = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0,8,0,0) }; DockPanel.SetDock(notes,Dock.Bottom);layout.Children.Add(notes);
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single };
        foreach (var (header,path) in new[] { ("Skill",nameof(SkillSourceRow.Skill)),("Source",nameof(SkillSourceRow.Source)),("Evidence / condition",nameof(SkillSourceRow.Evidence)) })
            {
            var style=new Style(typeof(TextBlock)); style.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));
            grid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new System.Windows.Data.Binding(path), Width = new DataGridLength(1,DataGridLengthUnitType.Star), ElementStyle=style });
        }
        layout.Children.Add(grid); Content=layout;
        void Refresh()
        {
            try
            {
                var report=SkillSourceInspection.Read(session,characterId,(meal.SelectedItem as MealChoice)?.Id,furniture.IsChecked == true);
                grid.ItemsSource=report.Rows; notes.Text=string.Join("\n",report.Notes);
            }
            catch(EditException ex) { grid.ItemsSource=null; notes.Text=ex.Message; }
        }
        meal.SelectionChanged+=(_,_)=>Refresh(); furniture.Checked+=(_,_)=>Refresh(); furniture.Unchecked+=(_,_)=>Refresh(); Refresh();
    }
}
