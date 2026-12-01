using Berwick.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Berwick.Workshop;

/// <summary>Uses the real original and current records, with stated assumptions for values only known in battle.</summary>
public sealed class RecordFormulaWindow : Window
{
    private sealed record Choice(int Id, string Name);
    public RecordFormulaWindow(EditSession session, string key)
    {
        Title = "Compare selected records: " + Formulas.ByKey(key).Name;
        Width = 860; Height = 720; MinWidth = 520; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var panel = new StackPanel { Margin = new(16) };
        TextBlock Text(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new(0,0,0,8) };
        panel.Children.Add(Text("Compare the same record IDs on the loaded disc and in the project. This is a starting-record estimate, not a live forecast. It doesn't check item use, whether the fight can happen, or exact rounding."));
        ComboBox Pick(string label, IEnumerable<Choice> values)
        {
            panel.Children.Add(Text(label));
            var box = new ComboBox { ItemsSource = values.ToList(), DisplayMemberPath = nameof(Choice.Name), Margin = new(0,0,0,8) };
            AutomationProperties.SetName(box,label); panel.Children.Add(box); return box;
        }
        var units = session.EditedCharacters().Select(c=>new Choice(c.Id,$"{c.Name} ({c.IdText})")).ToList();
        var unit = Pick("Character",units);
        var item = Pick("Item (selected, not necessarily carried)",session.EditedItems().Where(i=>!i.IsUnused).Select(i=>new Choice(i.Id,$"{i.DisplayName} ({i.IdText})")));
        ComboBox? target = key == "hit" ? Pick("Opponent",units) : null;
        var summary = Text(""); panel.Children.Add(summary);
        var input = new Dictionary<string,TextBox>(); var checks = new Dictionary<string,CheckBox>();
        void Number(string name, string label)
        {
            panel.Children.Add(Text(label)); var box=new TextBox { Width=120, HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,0,0,8) };
            AutomationProperties.SetName(box,label); panel.Children.Add(box); input[name]=box;
        }
        void Tick(string name,string label)
        {
            var box=new CheckBox { Content=label,Margin=new(0,0,0,8) }; panel.Children.Add(box); checks[name]=box;
        }
        if (key == "hit")
        {
            panel.Children.Add(Text("Supply the battle-only inputs for each side; attack speed isn't inferred from raw Agility. Include ammunition, item, skill, food and other contributions in the bonus inputs as appropriate."));
            foreach (var side in new[] { "disc", "project" })
            {
                Number(side+"hit",side+": other Hit bonuses"); Number(side+"speed",side+": target attack speed");
                Number(side+"terrain",side+": target terrain Avoid"); Number(side+"avoid",side+": target other Avoid");
                Tick(side+"ranged",side+": attack comes from range 2 or more");
            }
        }
        else if (key == "block")
        {
            panel.Children.Add(Text("Set whether a block roll happens, and Shieldfaire, for each case. The record alone doesn't prove the shield is usable in a particular battle."));
            foreach(var side in new[]{"disc","project"}) { Tick(side+"eligible",side+": eligible shield roll"); Tick(side+"faire",side+": Shieldfaire applies"); }
        }
        else panel.Children.Add(Text("Uses the recorded character level as the comparison level; Expert, Limited and other rank adjustments aren't inferred."));
        var result=Text(""); var calculate=new Button { Content="Calculate",Margin=new(0,4,0,8),HorizontalAlignment=HorizontalAlignment.Left };
        panel.Children.Add(calculate); panel.Children.Add(result);
        FormulaRecordPair Selected()
        {
            if(unit.SelectedItem is not Choice u || item.SelectedItem is not Choice i || key=="hit" && target?.SelectedItem is not Choice)
                throw new EditException("Select the required character, item and opponent.");
            return FormulaRecordContext.Read(session,u.Id,i.Id,(target?.SelectedItem as Choice)?.Id);
        }
        string Describe(FormulaRecordSide s)
        {
            string level=s.ProficiencyTenths is int raw ? CharacterRecord.WeaponLevel(raw) : "not applicable";
            string opponent=s.Opponent is { } o ? $"; opponent {o.Name}, Lv {o.Level}, raw Agility {(s.OpponentClass is { } c ? (c.Agility+o.AgilityBonus).ToString() : "unknown")} (not attack speed)" : "";
            return $"{s.Unit.Name}, Lv {s.Unit.Level}, {s.Class?.Name ?? "unknown class"}; {s.Item.DisplayName}, {s.Item.Category}, accuracy {s.Item.Accuracy}, rank {s.Item.Level}, weight {s.Item.Weight}, proficiency {level}, cap {s.Cap?.ToString() ?? "unknown"}{opponent}";
        }
        void Refresh()
        {
            result.Text="";
            try { var pair=Selected(); summary.Text="Disc: "+Describe(pair.Original)+"\nProject: "+Describe(pair.Project); }
            catch(EditException ex) { summary.Text=ex.Message; }
        }
        unit.SelectionChanged+=(_,_)=>Refresh(); item.SelectionChanged+=(_,_)=>Refresh(); if(target is not null)target.SelectionChanged+=(_,_)=>Refresh();
        foreach(var box in input.Values)box.TextChanged+=(_,_)=>result.Text="";
        foreach(var box in checks.Values){box.Checked+=(_,_)=>result.Text="";box.Unchecked+=(_,_)=>result.Text="";}
        calculate.Click+=(_,_)=>
        {
            int N(string name)=>int.TryParse(input[name].Text.Trim(),out int value)?value:throw new EditException("Enter all runtime inputs as whole numbers.");
            bool B(string name)=>checks[name].IsChecked==true;
            try
            {
                var pair=Selected();
                FormulaResult Eval(FormulaRecordSide s,string side)
                {
                    if(key=="failure")return Formulas.Failure(session,new(s.Item.Level,s.Unit.Level));
                    if(key=="block")
                    {
                        if(s.Item.Category is not ("Small shield" or "Medium shield" or "Large shield"))throw new EditException("Choose a shield in both records.");
                        return Formulas.Block(session,new(s.Item.Accuracy,B(side+"eligible")?s.CappedLevel():0,B(side+"faire"),B(side+"eligible")));
                    }
                    if(WeaponFamilies.LevelFor(s.Item.Category) is null || WeaponFamilies.IsSupport(s.Item.Category))throw new EditException("Choose an attacking weapon in both records.");
                    return Formulas.Hit(session,new(s.Item.Accuracy,s.CappedLevel(),N(side+"hit"),N(side+"speed"),N(side+"terrain"),N(side+"avoid"),B(side+"ranged")));
                }
                var r=FormulaRecordContext.Compare(Eval(pair.Original,"disc"),Eval(pair.Project,"project"));
                result.Text=$"Raw estimates: disc {r.Original?.ToString()??"not calculated"}; project {r.Current?.ToString()??"not calculated"}.\nDisc: {r.OriginalSteps}\nProject: {r.CurrentSteps}";
            }
            catch(EditException ex){result.Text=ex.Message;}
            catch(OverflowException){result.Text="Inputs are too large.";}
        };
        Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }; Refresh();
    }
}
