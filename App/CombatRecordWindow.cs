using Berwick.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Berwick.Workshop;

public sealed class CombatRecordWindow : Window
{
    private sealed record Choice(int Id,string Name);
    public CombatRecordWindow(EditSession session,string key)
    {
        Title=Formulas.ByKey(key).Name+": compare selected records"; Width=820; Height=680; MinWidth=520; MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner; ShowInTaskbar=false;
        var panel=new StackPanel{Margin=new(16)};
        TextBlock Text(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,8)};
        panel.Children.Add(Text("Might and weight come from the original and modified item records. Starting class plus personal stats are displayed for reference; enter effective stats and additional attack or weight contributions for each scenario. This is not a battle forecast."));
        ComboBox Pick(string label,IEnumerable<Choice> values)
        {
            panel.Children.Add(Text(label));var b=new ComboBox{ItemsSource=values.ToList(),DisplayMemberPath=nameof(Choice.Name),Margin=new(0,0,0,8)};
            AutomationProperties.SetName(b,label);panel.Children.Add(b);return b;
        }
        var unit=Pick("Character",session.EditedCharacters().Select(c=>new Choice(c.Id,c.Name+" ("+c.IdText+")")));
        var item=Pick("Weapon or spell",session.EditedItems().Where(i=>!i.IsUnused&&WeaponFamilies.LevelFor(i.Category)!=null).Select(i=>new Choice(i.Id,i.DisplayName+" ("+i.IdText+")")));
        ComboBox? shield=key=="speed"?Pick("Shield",new[]{new Choice(-1,"No shield")}.Concat(session.EditedItems().Where(i=>!i.IsUnused&&(i.Category is "Small shield" or "Medium shield" or "Large shield")).Select(i=>new Choice(i.Id,i.DisplayName)))):null;
        if(shield!=null)shield.SelectedIndex=0;
        var references=new TextBlock[2];var primary=new TextBox[2];var carry=new TextBox[2];var extra=new TextBox[2];
        TextBox Number(string name){panel.Children.Add(Text(name));var b=new TextBox{Width=120,HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,0,0,8)};AutomationProperties.SetName(b,name);panel.Children.Add(b);return b;}
        for(int i=0;i<2;i++){
            panel.Children.Add(Text(i==0?"Original disc":"Current project"));references[i]=Text("");panel.Children.Add(references[i]);
            primary[i]=Number("Effective selected attack or speed stat");carry[i]=key=="speed"?Number("Effective selected carrying stat"):new TextBox();
            extra[i]=Number(key=="speed"?"Other weight adjustment (enter 0 if none)":"Other attack contribution including ammunition (enter 0 if none)");
        }
        var result=Text("");var calculate=new Button{Content="Calculate",HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,4,0,8)};panel.Children.Add(calculate);panel.Children.Add(result);
        FormulaRecordPair Pair(){if(unit.SelectedItem is not Choice u||item.SelectedItem is not Choice w)throw new EditException("Choose a character and weapon.");return FormulaRecordContext.Read(session,u.Id,w.Id);}
        ItemRecord? Shield(bool original){if(shield?.SelectedItem is not Choice c||c.Id<0)return null;return original?session.Disc.Items.Single(x=>x.Id==c.Id):session.EditedItem(c.Id);}
        void Refresh(){result.Text="";for(int i=0;i<2;i++){primary[i].Clear();carry[i].Clear();extra[i].Clear();references[i].Text="";}
            try{var pair=Pair();for(int i=0;i<2;i++){bool original=i==0;var s=original?pair.Original:pair.Project;int p=CombatRecordEstimates.Setting(session,key=="physical"?95:key=="magic"?96:99,original);
                string Stat(int n)=>$"{GameRules.StatNames[n]} (starting value {CombatRecordEstimates.StartingStat(s,n)?.ToString()??"unknown"})";
                references[i].Text=$"{s.Unit.Name}; {s.Item.DisplayName}, Might {s.Item.Might}, weight {s.Item.Weight}; selected stat: {Stat(p)}"+(key=="speed"?$"; carrying stat: {Stat(CombatRecordEstimates.Setting(session,100,original))}; shield weight: {Shield(original)?.Weight??0}":"");}}
            catch(EditException e){references[0].Text=e.Message;}}
        unit.SelectionChanged+=(_,_)=>Refresh();item.SelectionChanged+=(_,_)=>Refresh();if(shield!=null)shield.SelectionChanged+=(_,_)=>Refresh();
        foreach(var b in primary.Concat(carry).Concat(extra))b.TextChanged+=(_,_)=>result.Text="";
        calculate.Click+=(_,_)=>{try{var pair=Pair();int? N(TextBox b)=>int.TryParse(b.Text.Trim(),out int n)?n:null;
            var a=CombatRecordEstimates.Evaluate(session,key,true,pair.Original,Shield(true),N(primary[0]),N(carry[0]),N(extra[0]));
            var b=CombatRecordEstimates.Evaluate(session,key,false,pair.Project,Shield(false),N(primary[1]),N(carry[1]),N(extra[1]));
            result.Text=$"Original: {a.Value?.ToString()??"not calculated"}\n{a.Steps}\nProject: {b.Value?.ToString()??"not calculated"}\n{b.Steps}";
        }catch(EditException e){result.Text=e.Message;}catch(OverflowException){result.Text="Input overflow.";}};
        Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Refresh();
    }
}
