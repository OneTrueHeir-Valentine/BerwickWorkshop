using Berwick.Core;
using CoreCharacterFields = Berwick.Core.CharacterFields;
using CoreClassFields = Berwick.Core.ClassFields;
using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Berwick.Workshop;

public partial class MainWindow : Window
{
    private InspectionResult? primary, comparison;
    private List<ItemRow> rows=[];
    private List<CharacterRow> characterRows=[];
    private List<ClassRow> classRows=[];
    private List<MovementRow> movementRows=[];
    private List<TerrainKindRow> terrainRows=[];
    private enum View { Items, Characters, Randomizer, Armies, Classes, Promotions, Movement, Terrain, Furniture, Dishes, Texts, Shops, Live, Skills, Rules, Maps, Events, Mechanics, Disc, Animations, Copies }
    private View view=View.Items;
    private CancellationTokenSource? loading;
    private bool ready, closing;
    private EditSession? session;
    private EditTarget? editing;
    private readonly List<(string Table,TableField Field,Control Input,TextBlock Error)> editors=[];
    private Dictionary<int,ClassRecord> classLookup=[];
    private TextBlock? editorError;

    public MainWindow()
    {
        InitializeComponent();
        MapsPage.StatusChanged += text => Status.Text = text;
        MapsPage.ProjectChanged += RefreshDocument;
        MapsPage.SelectionChanging += () => { if (editing?.Page == View.Maps) EndEdit(); };
        MapsPage.SelectionChanged += UpdateEditButtons;
        MapsPage.EditUnitRequested += BeginMapUnitEdit;
        MapsPage.UnitChangesRequested += (panel, key) => AddChangeList(panel,
            change => change.Table == EditSession.ArmyUnits && change.Id == key, () => session!.Revert(EditSession.ArmyUnits, key));
        Category.Items.Add("All types");
        foreach(string type in ItemDecoder.Types) Category.Items.Add(type);
        Category.Items.Add("Other"); Category.SelectedIndex=0;
        DiscNav.IsEnabled=false; RandomizerNav.IsEnabled=false; ready=true;
        BuildMechanics();
        InitializeNavigation();
    }

    private string? PickIso(string title)
    {
        var picker=new OpenFileDialog { Title=title,Filter="ISO disc images (*.iso)|*.iso",CheckFileExists=true,Multiselect=false };
        if(primary is not null) picker.InitialDirectory=Path.GetDirectoryName(primary.Path);
        else
        {
            string parent=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));
            if(Directory.Exists(parent)) picker.InitialDirectory=parent;
        }
        return picker.ShowDialog(this)==true ? picker.FileName : null;
    }
    private async void OpenPrimary(object sender,RoutedEventArgs e)
    {
        if(loading is not null)return;
        if(!ConfirmDiscard())return;
        if(PickIso("Open a Berwick Saga ISO") is { } path) await LoadDisc(path,false);
    }
    private void OpenBulkEdit(object sender,RoutedEventArgs e)
    {
        if(loading is not null)return;
        if(session is null || primary?.Supported!=true){Notify("Open a disc first. Bulk edits change the open project.");return;}
        if(editing is not null){Notify("Apply or cancel the changes you are editing before using bulk edit.");return;}
        new BulkEditWindow(session,()=>{RefreshDocument();UpdateProjectBar();Status.Text="Bulk edit applied.";}){Owner=this}.ShowDialog();
    }
    private void OpenIsoPatches(object sender,RoutedEventArgs e)
    {
        if(loading is not null)return;
        new IsoPatchesWindow(()=>
        {
            if(primary is null || session is null)return null;
            if(!primary.IsVerifiedOriginal)throw new EditException("Open the original disc before making a patch from this project.");
            if(editing is not null)throw new EditException("Finish editing the open record before making a patch from this project.");
            if(session.ChangeCount==0)throw new EditException("Make a project change before creating a patch from the project.");
            return new PatchProject(primary.Path,primary.Sha256,Exporter.PatchesFor(session,primary),ProjectTitle,primary.Edition,session.ChangeCount);
        }){Owner=this}.ShowDialog();
    }
    private async void OpenComparison(object sender,RoutedEventArgs e)
    {
        if(loading is not null || primary?.Supported!=true)return;
        if(PickIso("Choose a disc to compare") is { } path) await LoadDisc(path,true);
    }
    private async Task<bool> LoadDisc(string path,bool asComparison)
    {
        if(loading is not null)return false;
        using var cancellation=new CancellationTokenSource();loading=cancellation;
        SetBusy(true);MessageBar.Visibility=Visibility.Collapsed;
        Status.Text="Opening disc";Progress.Value=0;
        var progress=new Progress<InspectionProgress>(p=>
        {
            if(closing || loading!=cancellation)return;
            Progress.Value=p.Fraction*100;Status.Text=$"{p.Message} · {p.Fraction:P0}";
        });
        try
        {
            var result=await Task.Run(()=>Inspector.Inspect(path,progress,cancellation.Token));
            if(closing)return false;
            if(asComparison)
            {
                if(!result.Supported) { Notify("This disc isn't a supported edition. The current comparison has been kept.");Status.Text="Comparison not changed";return false; }
                comparison=result;
            }
            else
            {
                EndEdit();CloseEvents();EndLive();ResetNavigation();primary=result;comparison=null;
                session=result.Supported?new EditSession(result):null;
                copyDifferences=await FindCopyDifferences(session);
                Search.Clear();Category.SelectedIndex=0;OnlyDifferences.IsChecked=false;
                CharacterSearch.Clear();CharacterDifferencesOnly.IsChecked=false;
                ClassSearch.Clear();ClassDifferencesOnly.IsChecked=false;StartingClassesOnly.IsChecked=true;
                view=result.Supported?(view is View.Characters or View.Randomizer or View.Classes or View.Promotions?view:View.Items):View.Disc;
                if(!result.Supported) Notify("This image doesn't match a supported edition. Disc details are available, but item data hasn't been loaded.");
            }
            RefreshDocument();if(!asComparison)NotifyCopyDifferences();Status.Text="Disc checked. No files changed.";return true;
        }
        catch(OperationCanceledException) { if(!closing)Status.Text="Canceled. No files changed.";return false; }
        catch(InvalidDataException ex) { if(!closing){Notify(ex.Message);Status.Text="Disc couldn't be opened";}return false; }
        catch(UnauthorizedAccessException) { if(!closing){Notify("This file couldn't be opened. Choose a disc image you have permission to read.");Status.Text="Disc couldn't be opened";}return false; }
        catch(IOException) { if(!closing){Notify("The disc couldn't be read. Check that the file is available and isn't being changed by another program.");Status.Text="Disc couldn't be opened";}return false; }
        catch(Exception) { if(!closing){Notify("The disc couldn't be opened. Try another ISO image.");Status.Text="Disc couldn't be opened";}return false; }
        finally { loading=null;if(!closing){SetBusy(false);NavigationPageChanged();} }
    }
    private void SetBusy(bool busy)
    {
        OpenButton.IsEnabled=!busy;EmptyOpenButton.IsEnabled=!busy;
        RandomizerNav.IsEnabled=!busy && primary?.Supported==true;
        CompareButton.IsEnabled=!busy && primary?.Supported==true;
        OpenProjectButton.IsEnabled=!busy;SaveProjectButton.IsEnabled=!busy;
        ExportButton.IsEnabled=!busy && session?.ChangeCount>0;
        foreach(var b in new[]{EditItemButton,EditCharacterButton,EditArmyUnitButton,EditFurnitureButton,EditDishButton,EditClassButton,EditMovementButton,EditTerrainButton}) b.IsEnabled=!busy;
        if(busy){UndoButton.IsEnabled=false;RedoButton.IsEnabled=false;}
        else{UndoButton.IsEnabled=session?.CanUndo==true;RedoButton.IsEnabled=session?.CanRedo==true;}
        CancelButton.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        Progress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        UpdateNavigationButtons();
    }
    private void RefreshDocument()
    {
        eventReferenceIndex = null;
        eventReferenceSource = null;
        eventDependencyIndex = null;
        eventDependencySource = null;
        if(primary is null)return;
        refreshingNavigation = true;
        try
        {
        GameNames.SetOverrides(session is null?new Dictionary<string,string>():session.ChangedTextStrings);
        MapsPage.RefreshProject(session, editing?.Page == View.Maps);
        DiscStrip.Visibility=Visibility.Visible;EmptyState.Visibility=Visibility.Collapsed;DiscNav.IsEnabled=true;
        EditionText.Text=primary.Edition;FileText.Text=Path.GetFileName(primary.Path);FileText.ToolTip=primary.Path;
        VerifiedText.Text=!primary.Supported?"Unknown disc":primary.IsModified?"Modified disc":"Verified disc";
        VerifiedText.ToolTip=primary.IsModified?$"Not an original release. Its game code and data layout show it's a modified copy of {primary.Profile!.Name}.":null;
        VerifiedText.Foreground=!primary.Supported?ThemePalette.Brush("WarningInk"):primary.IsModified?ThemePalette.Brush("WarningInk"):ThemePalette.Brush("Accent");
        var items=session?.EditedItems()??primary.Items;
        var differences=comparison is null?[]:ItemComparison.Compare(items,comparison.Items);
        var groups=differences.GroupBy(d=>d.Id).ToDictionary(g=>g.Key,g=>g.ToArray());
        rows=items.Select(i=>new ItemRow(i,groups.TryGetValue(i.Id,out var list)?list:[],comparison is not null) { Edited=session?.IsEdited(i.Id)==true }).ToList();
        UpdateProjectBar();
        ComparisonBar.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        ChangeColumn.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        if(comparison is not null)
        {
            ComparisonText.Text=$"{primary.Edition} / {comparison.Edition}\n"+(differences.Count==0?$"All {rows.Count} items match in the compared fields.":$"{groups.Count} items have differences in the compared fields.");
        }
        var characters=session?.EditedCharacters()??primary.Characters;
        var classes=session?.EditedClasses()??primary.Classes;
        classLookup=classes.ToDictionary(c=>c.Id);
        var characterDifferences=comparison is null?[]:RecordComparison.Compare(characters,comparison.Characters);
        var characterGroups=characterDifferences.GroupBy(d=>d.Id).ToDictionary(g=>g.Key,g=>g.ToArray());
        characterRows=characters.Select(c=>new CharacterRow(c,characterGroups.TryGetValue(c.Id,out var list)?list:[],comparison is not null)
            { Edited=session is not null && CharacterTables.Any(t=>session.IsEdited(t,c.Id)) }).ToList();
        CharactersNav.IsEnabled=primary.Supported; RandomizerNav.IsEnabled=primary.Supported;
        armyRows=BuildArmyRows();ArmiesNav.IsEnabled=primary.Supported && armyRows.Count>0;
        CharacterComparisonBar.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        CharacterChangeColumn.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        if(comparison is not null)
            CharacterComparisonText.Text=$"{primary.Edition} / {comparison.Edition}\n"+(characterDifferences.Count==0?$"All {characterRows.Count} characters match in the compared fields.":$"{characterGroups.Count} characters have differences in the compared fields.");
        var classDifferences=comparison is null?[]:ClassComparison.Compare(classes,comparison.Classes);
        var classGroups=classDifferences.GroupBy(d=>d.Id).ToDictionary(g=>g.Key,g=>g.ToArray());
        var starters=primary.Characters.GroupBy(c=>c.ClassId).ToDictionary(g=>g.Key,g=>(IReadOnlyList<string>)g.Select(c=>c.Name).ToList());
        classRows=classes.Select(k=>new ClassRow(k,classGroups.TryGetValue(k.Id,out var list)?list:[],comparison is not null,starters.TryGetValue(k.Id,out var s)?s:[])
            { Edited=session?.IsEdited(EditSession.Classes,k.Id)==true }).ToList();
        ClassesNav.IsEnabled=primary.Supported;
        RefreshPromotions();
        ClassComparisonBar.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        ClassChangeColumn.Visibility=comparison is null?Visibility.Collapsed:Visibility.Visible;
        if(comparison is not null)
            ClassComparisonText.Text=$"{primary.Edition} / {comparison.Edition}\n"+(classDifferences.Count==0?$"All {classRows.Count} classes match in the compared fields.":$"{classGroups.Count} classes have differences in the compared fields.");
        var byType=classes.GroupBy(k=>k.MovementType).ToDictionary(g=>g.Key,g=>(IReadOnlyList<string>)g.Select(k=>k.Name).ToList());
        movementRows=(session?.EditedMovementTypes()??primary.MovementTypes).Select(m=>new MovementRow(m,byType.TryGetValue(m.Id,out var names)?names:[])
            { Edited=session?.IsEdited(EditSession.Terrain,m.Id)==true }).ToList();
        MovementNav.IsEnabled=primary.Supported && movementRows.Count>0;
        terrainRows=(session?.EditedTerrainKinds()??primary.TerrainKinds).Select(k=>new TerrainKindRow(k){ Edited=session?.IsEdited(EditSession.TerrainKinds,k.Id)==true }).ToList();
        TerrainNav.IsEnabled=primary.Supported && terrainRows.Count>0;
        FurnitureNav.IsEnabled=primary.Supported && primary.FurniturePriceBytes.Count>0;
        DishesNav.IsEnabled=primary.Supported && primary.DishBytes.Count>0;
        TextNav.IsEnabled=primary.Supported;
        ShopsNav.IsEnabled=primary.Supported;
        LiveNav.IsEnabled=primary.Supported;
        RulesNav.IsEnabled=primary.Supported;SkillsNav.IsEnabled=primary.Supported;EventsNav.IsEnabled=primary.Supported;MapsNav.IsEnabled=primary.Supported;AnimationsNav.IsEnabled=primary.Supported;
        PopulateDiscDetails();ApplyFilter();ApplyCharacterFilter();ApplyArmyFilter();ApplyClassFilter();ApplyMovementList();ApplyTerrainList();ApplyFurnitureList();ApplyDishList();ApplyTextList();BuildRules(characters,classes);UpdatePage();
        if(copyDifferences.Count==0 && primary.DifferentTableRecords>0) Notify($"The disc contains {primary.DifferentTableRecords} items with differing table copies. Values shown are from the first copy.");
        if(view==View.Events && events is { } library && EventList.SelectedValue is int shown)_=ShowEvent(library,shown,scrollHome:false);
        if(shops is not null)ApplyShopList();
        if(animationTable is not null && editing?.Page!=View.Animations)RefreshAnimationClass();
        }
        finally { refreshingNavigation = false; }
        NavigationPageChanged();
    }
    private void PopulateDiscDetails()
    {
        DiscFields.Children.Clear();if(primary is null)return;
        AddInfo(DiscFields,"Edition",primary.Edition);
        if(primary.Supported && primary.RuleWords.Count>0) AddInfo(DiscFields,"Game rules",string.Join(", ",GameRules.All.Where(r=>r.Confirmed && r.Group.Length==0 && primary.RuleWords.ContainsKey(r.Id)).Select(r=>$"{r.Name}: {r.Describe(r.Decode(primary.RuleWords[r.Id].Span)??r.Default)}")));
        if(primary.Supported) AddInfo(DiscFields,"Recognized by",primary.IsModified?"The game code and data layout match a supported edition, but this disc differs from the original release.":"Exact match with the original release.");AddInfo(DiscFields,"Serial",primary.Serial);
        AddInfo(DiscFields,"Disc version",primary.DiscVersion);AddInfo(DiscFields,"Size",$"{primary.Size:N0} bytes");
        AddInfo(DiscFields,"Executable CRC",primary.Crc);AddInfo(DiscFields,"Image SHA-256",primary.Sha256);
        AddInfo(DiscFields,"Executable SHA-256",primary.ExecutableSha256);AddInfo(DiscFields,"File",primary.Path);
        // The game keeps its main tables twice; on a modified disc every record of both copies is compared.
        if(primary.Supported)
            foreach(var (table,label,plural) in CopyTables)
            {
                if(table==EditSession.TerrainKinds && primary.TerrainKinds.Count==0 || table==EditSession.Terrain && primary.MovementTypes.Count==0)continue;
                AddInfo(DiscFields,label,CopyTableText(table,plural));
            }
        FilesGrid.ItemsSource=primary.Files;
    }
    private static void AddInfo(Panel panel,string label,string text)
    {
        var grid=new Grid { Margin=new Thickness(0,0,0,13) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(190) });grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock {Text=label,Foreground=ThemePalette.Brush("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,12,0)});
        var value=new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap };Grid.SetColumn(value,1);grid.Children.Add(value);panel.Children.Add(grid);
    }
    private void ApplyFilter()
    {
        if(!ready)return;
        string query=Search.Text.Trim();SearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        int? selected=(ItemGrid.SelectedItem as ItemRow)?.Item.Id;
        string category=Category.SelectedItem as string??"All types";
        var filtered=rows.Where(r=>(Unused.IsChecked==true || !r.Item.IsUnused)
            && (category=="All types" || r.Item.Category==category)
            && (OnlyDifferences.IsChecked!=true || comparison is null || r.Differences.Count>0)
            && (query.Length==0 || r.Item.DisplayName.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.Item.Name.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.Item.IdText.Equals(query,StringComparison.OrdinalIgnoreCase)
                || r.Item.Id.ToString()==query)).ToList();
        ItemGrid.ItemsSource=filtered;
        NoResults.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        ItemCount.Text=$"{filtered.Count:N0} of {rows.Count:N0} items";
        if(filtered.Count>0) ItemGrid.SelectedItem=filtered.FirstOrDefault(r=>r.Item.Id==selected)??filtered[0];
        else ClearItem();
    }
    private void FilterChanged(object sender,TextChangedEventArgs e)=>ApplyFilter();
    private void CategoryChanged(object sender,SelectionChangedEventArgs e)=>ApplyFilter();
    private void UnusedChanged(object sender,RoutedEventArgs e)=>ApplyFilter();
    private void ItemSelected(object sender,SelectionChangedEventArgs e)
    {
        if(ItemGrid.SelectedItem is not ItemRow row){ClearItem();return;}
        var item=row.Item;ItemName.Text=item.DisplayName;ItemIdentity.Text=$"{item.IdText} · {item.Category}";
        int? createdFrom=session?.CopiedFrom(EditSession.Items,item.Id);
        if(createdFrom is int fromId) ItemIdentity.Text+=$" · New item based on {primary?.Items.FirstOrDefault(i=>i.Id==fromId)?.DisplayName??$"0x{fromId:X3}"}";
        if(editing?.Page==View.Items && editing.Id!=item.Id) EndEdit();
        UpdateEditButtons();
        DetailFields.Children.Clear();
        AddCopyWarning(DetailFields,item.Id,EditSession.Items);
        string Was(params string[] keys)
        {
            if(session is null || createdFrom is not null || !keys.Any(k=>session.Value(item.Id,k)!=session.OriginalValue(item.Id,k)))return "";
            int O(string k)=>session.OriginalValue(item.Id,k);
            return keys switch
            {
                ["minRange","maxRange"]=>O("minRange")==O("maxRange")?$"was {O("minRange")}":$"was {O("minRange")} to {O("maxRange")}",
                ["durability"]=>$"was {"SABCDEF"[Math.Clamp(O("durability"),0,6)]}",
                ["price"]=>$"was {O("price"):N0}",
                _=>$"was {O(keys[0])}"
            };
        }
        foreach(var (label,value,was) in new (string,string,string)[]{("Might",item.Might.ToString(),Was("might")),("Accuracy",item.Accuracy.ToString(),Was("accuracy")),("Weight",item.Weight.ToString(),Was("weight")),("Range",item.Range,Was("minRange","maxRange")),("Critical",item.Critical.ToString(),Was("critical")),("Level",item.Level.ToString(),Was("level")),("Base price",item.Price.ToString("N0"),Was("price")),("Durability",item.DurabilityText,Was("durability")),("Durability pool",item.Uses.ToString(),Was("uses"))})
        {
            var grid=new Grid {Margin=new Thickness(0,0,0,10)};grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            grid.Children.Add(new TextBlock {Text=label,Foreground=ThemePalette.Brush("Muted"),FontSize=13});
            var text=new TextBlock {HorizontalAlignment=HorizontalAlignment.Right};
            if(was.Length>0) text.Inlines.Add(new System.Windows.Documents.Run(was+"   ") {Foreground=ThemePalette.Brush("Muted"),FontSize=11});
            text.Inlines.Add(new System.Windows.Documents.Run(value) {FontWeight=FontWeights.SemiBold,Foreground=was.Length>0?ThemePalette.Brush("Accent"):ThemePalette.Brush("Ink")});
            Grid.SetColumn(text,1);grid.Children.Add(text);DetailFields.Children.Add(grid);
        }
        if(primary?.StablePriceBytes.ContainsKey(item.Id)==true)
        {
            int stable=session?.Value(EditSession.StablePrices,item.Id,StablePrices.Field.Key)??System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(primary.StablePriceBytes[item.Id].Span);
            bool stableEdited=session?.IsEdited(EditSession.StablePrices,item.Id)==true;
            var grid=new Grid {Margin=new Thickness(0,0,0,10)};grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            grid.Children.Add(new TextBlock {Text="Stable price",Foreground=ThemePalette.Brush("Muted"),FontSize=13,ToolTip="What the stable charges for this horse. It is separate from the base price."});
            var text=new TextBlock {HorizontalAlignment=HorizontalAlignment.Right};
            if(stableEdited) text.Inlines.Add(new System.Windows.Documents.Run($"was {session!.OriginalValue(EditSession.StablePrices,item.Id,StablePrices.Field.Key):N0}   ") {Foreground=ThemePalette.Brush("Muted"),FontSize=11});
            text.Inlines.Add(new System.Windows.Documents.Run(stable.ToString("N0")) {FontWeight=FontWeights.SemiBold,Foreground=stableEdited?ThemePalette.Brush("Accent"):ThemePalette.Brush("Ink")});
            Grid.SetColumn(text,1);grid.Children.Add(text);DetailFields.Children.Add(grid);
        }
        AddRecipeDetails(item.Id);
        AddRecordEvents(DetailFields, View.Items, RelatedRecord.Item, item.Id);
        if(session?.IsEdited(item.Id)==true || session?.IsEdited(EditSession.StablePrices,item.Id)==true || session?.IsEdited(EditSession.Recipes,item.Id)==true)
        {
            var actions=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,4,0,0)};
            if(createdFrom is not null)
            {
                var rename=new Button {Content="Rename",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(0,0,6,0)};
                rename.Click+=(_,_)=>RenameItem(item.Id,item.DisplayName);
                actions.Children.Add(rename);
            }
            var revert=new Button {Content=createdFrom is null?"Restore original values":"Remove new item",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(0)};
            revert.Click+=(_,_)=>{if(loading is not null)return;if(session.IsEdited(item.Id))session.Revert(item.Id);if(session.IsEdited(EditSession.StablePrices,item.Id))session.Revert(EditSession.StablePrices,item.Id);if(session.IsEdited(EditSession.Recipes,item.Id))session.Revert(EditSession.Recipes,item.Id);RefreshDocument();Status.Text=createdFrom is null?"Item restored. Save the project to keep this change.":"New item removed. Its slot is free again.";};
            actions.Children.Add(revert);
            DetailFields.Children.Add(actions);
        }
        var helpButton = new Button { Content="Item help in the game", Style=(Style)FindResource("SmallButton"), Margin=new Thickness(0,8,0,8), ToolTip="Show this item's help text from the game." };
        helpButton.Click += (_,_) => ShowItemHelp(item.Id);
        DetailFields.Children.Add(helpButton);
        ItemEffect.Text=item.EffectDescription;
        ItemComparisonText.Text=!row.HasComparison?"":row.Differences.Count==0?"This item's compared fields match.":string.Join("\n",row.Differences.Select(d=>$"{d.Field}: {d.First} → {d.Second}"));
    }
    // Atelier recipes: the recipe that makes this item, and the recipes that use it.
    private int RecipeValue(int id,string key)=>session?.Value(EditSession.Recipes,id,key)
        ??System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(primary!.RecipeBytes[id].Span[(8+(int.Parse(key["ingredient".Length..])-1)*4)..]);
    private List<int> RecipeIngredients(int id)=>Enumerable.Range(1,RecipeData.Ingredients).Select(i=>RecipeValue(id,$"ingredient{i}")).Where(v=>v!=0).ToList();
    private string ItemLabel(int id)=>(session?.EditedItems()??primary!.Items).FirstOrDefault(i=>i.Id==id)?.DisplayName??$"Item 0x{id:X3}";
    private void AddRecipeDetails(int itemId)
    {
        if(primary is null || primary.RecipeBytes.Count==0)return;
        void Heading(string t)=>DetailFields.Children.Add(new TextBlock {Text=t,Style=(Style)FindResource("Caption"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,6)});
        void Line(string t)=>DetailFields.Children.Add(new TextBlock {Text=t,TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new Thickness(0,0,0,6)});
        if(primary.RecipeBytes.TryGetValue(itemId,out var recipe))
        {
            Heading("ATELIER RECIPE");
            Line($"{RecipeData.Craftsman(RecipeData.Type(recipe.Span))} makes this from {string.Join(", ",RecipeIngredients(itemId).Select(ItemLabel))}."+(session?.IsEdited(EditSession.Recipes,itemId)==true?" (edited)":""));
        }
        var uses=primary.RecipeBytes.Keys.Where(r=>RecipeIngredients(r).Contains(itemId)).Select(ItemLabel).ToList();
        if(uses.Count>0){Heading("USED AT THE ATELIER FOR");Line(string.Join(", ",uses));}
    }
    private void ClearItem()
    {
        if(ItemName is null)return;if(editing?.Page==View.Items)EndEdit();UpdateEditButtons();ItemName.Text="Select an item";ItemIdentity.Text="";DetailFields.Children.Clear();ItemEffect.Text="";ItemComparisonText.Text="";
    }
    private void ShowItemHelp(int itemId)
    {
        string key = primary?.Edition.Contains("English",StringComparison.OrdinalIgnoreCase)==true ? $"{EnglishItemHelp.ArchivePath}:item{itemId:D3}" : HelpEntryWords.ItemKey(itemId);
        ShowTexts(this, null!);
        if (TextKindBox.Items.Count > 0) TextKindBox.SelectedIndex = 0;
        TextSearch.Text = key;
        ApplyTextList();
        var row = textRows.FirstOrDefault(x => x.Name == key);
        if (row is null)
        {
            if (key.StartsWith(EnglishItemHelp.ArchivePath, StringComparison.Ordinal))
            {
                GameTextNote.Text = "The translated item-help entry is unavailable or couldn't be read.";
                return;
            }
            GameTextNote.Text = discTexts?.HelpStatus switch
            {
                HelpArchiveStatus.Missing => "This disc has no item-help archive.",
                HelpArchiveStatus.Unreadable => "The item-help archive couldn't be read.",
                _ => "No indexed help entry was found on this disc."
            };
            return;
        }
        TextGrid.SelectedItem = row;
        TextGrid.ScrollIntoView(row);
    }
    private void ShowItems(object sender,RoutedEventArgs e) { view=View.Items;UpdatePage(); }
    private void ShowCharacters(object sender,RoutedEventArgs e) { view=View.Characters;UpdatePage(); }
    private void ShowRandomizer(object sender,RoutedEventArgs e) { if (session is null || loading is not null) return; view=View.Randomizer;UpdatePage(); }
    private void ShowArmies(object sender,RoutedEventArgs e) { view=View.Armies;UpdatePage(); }
    private void ShowFurniture(object sender,RoutedEventArgs e) { view=View.Furniture;UpdatePage(); }
    private void ShowDishes(object sender,RoutedEventArgs e) { view=View.Dishes;UpdatePage(); }
    private void ShowTexts(object sender,RoutedEventArgs e) { view=View.Texts;UpdatePage();ApplyTextList(); }
    private void ShowShops(object sender,RoutedEventArgs e) { view=View.Shops;UpdatePage();_=OpenShops(); }
    private void ShowClasses(object sender,RoutedEventArgs e) { view=View.Classes;UpdatePage(); }
    private void ShowMovement(object sender,RoutedEventArgs e) { view=View.Movement;UpdatePage(); }
    private void ShowTerrain(object sender,RoutedEventArgs e) { view=View.Terrain;UpdatePage(); }
    private void ShowRules(object sender,RoutedEventArgs e) { view=View.Rules;UpdatePage(); }
    private void ShowSkills(object sender,RoutedEventArgs e) { view=View.Skills;UpdatePage(); }
    private void ShowMechanics(object sender,RoutedEventArgs e) { view=View.Mechanics;UpdatePage(); }
    private void ShowEvents(object sender,RoutedEventArgs e) { view=View.Events;UpdatePage();_=OpenEvents(); }
    private void ShowMaps(object sender,RoutedEventArgs e) { view=View.Maps;UpdatePage();_=OpenMaps(); }
    private void ShowAnimations(object sender,RoutedEventArgs e) { view=View.Animations;UpdatePage();_=OpenAnimations(); }

    // Shops: read from the event scripts through the event library; each item change is a script change in the project.
    private List<Shop>? shops;
    private string? shopsPath;
    private Dictionary<int,string> shopBattleNames=[];
    private sealed record ShopRow(int Event,string Name,string Where,int Count,bool Edited){public string EditedText=>Edited?"Edited":"";}
    private async Task OpenShops()
    {
        if(primary is null || !primary.Supported)return;
        if(shopsPath==primary.Path && shops is not null)return;
        await OpenEvents();
        if(events is not { } library || primary is null)return;
        string path=primary.Path;var exeEntry=primary.ExecutableFile!;
        ShopCount.Text="Reading the shops...";
        try
        {
            var (list,names)=await ReadLifetime<EventLibrary>.RunAsync(library,()=>
            {
                byte[] exe;
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var iso=new IsoImage(stream)) exe=iso.ReadRange(exeEntry.Offset,(int)exeEntry.Length,(int)exeEntry.Length);
                lock(library)
                {
                    var titles=LiveGame.Battles(exe,ArmyData.LoadBattleTitles(library.Archives)).GroupBy(b=>b.Battle).ToDictionary(g=>g.Key,g=>g.First().Text);
                    return (Shops.Read(library).ToList(),titles);
                }
            });
            if(events!=library)return;
            shops=list;shopBattleNames=names;shopsPath=path;
            ApplyShopList();
        }
        catch(Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException){if(!closing && events==library)ShopCount.Text="The shops couldn't be read from this disc.";}
    }
    // Base shop descriptions, keyed by shop name.
    private static readonly Dictionary<string,string> GoodsNames=new()
    {
        ["Knife"]="knives",["Sword"]="swords",["Blade"]="blades",["Mace"]="maces",["Spear"]="spears",["Lance"]="lances",["Fork"]="forks",["Axe"]="axes",
        ["Bow"]="bows",["Crossbow"]="crossbows",["Ballista"]="ballistae",["Fire"]="fire tomes",["Thunder"]="thunder tomes",["Wind"]="wind tomes",
        ["Holy"]="holy tomes",["Dark"]="dark tomes",["Healing"]="healing staves",["Dark healing"]="dark staves",["Small shield"]="small shields",
        ["Medium shield"]="medium shields",["Large shield"]="large shields",["Arrow"]="arrows",["Bolt"]="bolts",["Accessory"]="accessories",["Consumable"]="items",
    };
    private (string Name,string Where) ShopTitle(Shop shop,IReadOnlyList<ShopItem> items)
    {
        if(shop.Battle>0)return (shop.Spot,shopBattleNames.TryGetValue(shop.Battle,out var b)?b:$"Battle {shop.Battle}");
        var catalog=(session?.EditedItems()??primary!.Items).ToDictionary(i=>i.Id);
        var goods=items.Where(i=>catalog.ContainsKey(i.Item)).GroupBy(i=>catalog[i.Item].Category).OrderByDescending(g=>g.Count()).Select(g=>GoodsNames.TryGetValue(g.Key,out var n)?n:g.Key.ToLowerInvariant()).Take(3).ToList();
        string list=goods.Count switch {0=>"Goods",1=>goods[0],2=>$"{goods[0]} and {goods[1]}",_=>$"{goods[0]}, {goods[1]} and {goods[2]}"};
        return (char.ToUpperInvariant(list[0])+list[1..],"At the base");
    }
    private IReadOnlyList<ShopItem> ShopItems(Shop shop)=>session is not null && (session.HasScript(shop.Event) || ScriptChanges(shop.Event).Count>0)
        ?Shops.Items(ScriptParser.Parse(session.EventScript(shop.Event)!)):shop.Items;
    private void ApplyShopList()
    {
        if(shops is null || primary is null)return;
        int? selected=(ShopGrid.SelectedItem as ShopRow)?.Event;
        var rows=shops.Select(s=>{var items=ShopItems(s);var (name,where)=ShopTitle(s,items);return new ShopRow(s.Event,name,where,items.Count,session is not null && (session.HasScript(s.Event) || ScriptChanges(s.Event).Count>0));})
            .OrderBy(r=>r.Where=="At the base"?0:1).ThenBy(r=>r.Where).ThenBy(r=>r.Name).ToList();
        if(primary.StablePriceBytes.Count>0)
            rows.Insert(0,new ShopRow(StableRow,"Stable","At the base",primary.StablePriceBytes.Count,primary.StablePriceBytes.Keys.Any(id=>session?.IsEdited(EditSession.StablePrices,id)==true) || ScriptChanges(StableStock.Event).Count>0));
        foreach(var (rowId,type) in new[]{(AtelierWeapons,0),(AtelierMagic,5)})
        {
            var made=AtelierRecipes(type);
            if(made.Count>0)rows.Insert(rows.Count(r=>r.Event<0),new ShopRow(rowId,$"Atelier, {RecipeData.Craftsman(type)}","At the base",made.Count,made.Any(id=>session?.IsEdited(EditSession.Recipes,id)==true)));
        }
        if(events is not null)rows.Insert(rows.Count(r=>r.Event<0),new ShopRow(PavilionRow,"Kingfisher Pavilion","At the base",0,session?.HasScript(Pavilion.ServerEvent)==true));
        ShopGrid.ItemsSource=rows;
        ShopCount.Text=$"{rows.Count} shops, {rows.Count(r=>r.Where=="At the base")} at the base";
        if(rows.Count>0)ShopGrid.SelectedItem=rows.FirstOrDefault(r=>r.Event==selected)??rows[0];
    }
    private Shop? SelectedShop=>ShopGrid.SelectedItem is ShopRow row?shops?.FirstOrDefault(s=>s.Event==row.Event):null;
    private List<ShopItem> shownShopItems=[];
    private void ShopSelected(object sender,SelectionChangedEventArgs e)
    {
        ShopItemPicker.Visibility=Visibility.Collapsed;
        bool pavilion=ShopGrid.SelectedItem is ShopRow{Event:PavilionRow};
        bool specialized=ShopGrid.SelectedItem is ShopRow{Event:StableRow or AtelierWeapons or AtelierMagic or PavilionRow};
        ShopDetailsScroll.HorizontalScrollBarVisibility=specialized?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;
        ShopDetailsRow.Height=new GridLength(specialized?2:1,GridUnitType.Star);
        ShopItemActions.Visibility=specialized?Visibility.Collapsed:Visibility.Visible;
        ShopItemList.Visibility=pavilion?Visibility.Collapsed:Visibility.Visible;
        ShopListRow.MinHeight=pavilion?0:100;
        ShopListRow.Height=pavilion?new GridLength(0):new GridLength(1,GridUnitType.Star);
        if(ShopGrid.SelectedItem is ShopRow{Event:StableRow}){ShowStable();return;}
        if(ShopGrid.SelectedItem is ShopRow{Event:AtelierWeapons or AtelierMagic} atelier){ShowAtelier(atelier.Event==AtelierWeapons?0:5);return;}
        if(ShopGrid.SelectedItem is ShopRow{Event:PavilionRow}){ShowPavilion();return;}
        if(SelectedShop is not { } shop || ShopGrid.SelectedItem is not ShopRow row){ShopName.Text="Select a shop";ShopWhere.Text="";ShopItemList.ItemsSource=null;UpdateShopButtons();return;}
        int? keep=ShopItemList.SelectedIndex>=0?ShopItemList.SelectedIndex:null;
        var catalog=(session?.EditedItems()??primary!.Items).ToDictionary(i=>i.Id);
        shownShopItems=ShopItems(shop).ToList();
        ShopName.Text=row.Name;ShopWhere.Text=$"{row.Where} · event {shop.Event}";
        ShopItemList.ItemsSource=shownShopItems.Select((it,i)=>new Choice(i,$"{(catalog.TryGetValue(it.Item,out var item)?item.DisplayName:$"Item 0x{it.Item:X3}")}{it.Sale switch {ShopSale.Stock=>"  (stock)",ShopSale.Special=>"  (special)",_=>""}}")).ToList();
        if(keep is int k && k<shownShopItems.Count)ShopItemList.SelectedIndex=k;
        ShopNotes.Children.Clear();
        AddRelatedEventButton(ShopNotes, shop.Event, "Shop stock and opening script");
        foreach (var special in shownShopItems.Where(i => i.Sale == ShopSale.Special && i.Extra > 0).Select(i => i.Extra).Distinct().Order())
            AddRelatedEventButton(ShopNotes, special, "Special purchase event");
        if(session?.HasScript(shop.Event)==true || ScriptChanges(shop.Event).Count>0)
        {
            AddText(ShopNotes,"This shop is changed in this project.");
            var restore=new Button {Content="Restore this shop",Style=(Style)FindResource("SmallButton"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,0)};
            restore.Click+=(_,_)=>
            {
                var records=session!.EditedRecords.Where(r=>r.Table==EditSession.Scripts && r.Id==shop.Event || r.Table==EditSession.ScriptValues && ScriptValues.Split(r.Id).Event==shop.Event).ToArray();
                session.Revert(records);RefreshDocument();Status.Text="Shop restored. Save the project to keep this change.";
            };
            ShopNotes.Children.Add(restore);
        }
        UpdateShopButtons();ShopItemSelected(this,null!);
    }
    private void ShopItemSelected(object sender,SelectionChangedEventArgs e)
    {
        UpdateShopButtons();
        if(ShopGrid.SelectedItem is ShopRow{Event:StableRow}){StableHorseSelected();return;}
        if(ShopGrid.SelectedItem is ShopRow{Event:AtelierWeapons or AtelierMagic}){AtelierRecipeSelected();return;}
        if(ShopGrid.SelectedItem is ShopRow{Event:PavilionRow}){ShopItemNote.Text="";return;}
        if(ShopItemList.SelectedIndex<0 || ShopItemList.SelectedIndex>=shownShopItems.Count){ShopItemNote.Text="";return;}
        var it=shownShopItems[ShopItemList.SelectedIndex];
        var catalog=(session?.EditedItems()??primary!.Items).ToDictionary(i=>i.Id);
        string price=catalog.TryGetValue(it.Item,out var item)?$"Base price {item.Price:N0}. ":"";
        ShopItemNote.Text=price+it.Sale switch
        {
            ShopSale.Stock=>$"Sold from a stock that refills over time (stock {it.Extra}). A changed item keeps the stock of the one it replaces.",
            ShopSale.Special=>$"A special purchase: buying it sets off event {it.Extra}.",
            _=>"Always for sale.",
        };
    }
    private void UpdateShopButtons()
    {
        bool can=session is not null && editing is null && SelectedShop is not null;
        bool item=can && ShopItemList.SelectedIndex>=0 && ShopItemList.SelectedIndex<shownShopItems.Count;
        ChangeShopItemButton.IsEnabled=item;RemoveShopItemButton.IsEnabled=item && shownShopItems.Count>1;AddShopItemButton.IsEnabled=can && shownShopItems.Count>0;
    }
    // The stable is not a script shop: its horses and prices come from event 602, edited through the stable price table.
    private const int StableRow=-602;
    private List<int> stableHorses=[];
    private int StablePrice(int id)=>session?.Value(EditSession.StablePrices,id,StablePrices.Field.Key)
        ??System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(primary!.StablePriceBytes[id].Span);
    private void ShowStable()
    {
        int? keep=ShopItemList.SelectedIndex>=0?ShopItemList.SelectedIndex:null;
        var catalog=(session?.EditedItems()??primary!.Items).ToDictionary(i=>i.Id);
        stableHorses=StablePrices.Slots.Select(s=>s.Item).Where(id=>primary!.StablePriceBytes.ContainsKey(id)).ToList();
        shownShopItems=[];
        ShopName.Text="Stable";ShopWhere.Text="At the base";
        ShopItemList.ItemsSource=stableHorses.Select((id,i)=>new Choice(i,$"{(catalog.TryGetValue(id,out var item)?item.DisplayName:$"Item 0x{id:X3}")}  {StablePrice(id):N0}{(session?.IsEdited(EditSession.StablePrices,id)==true?"  (edited)":"")}")).ToList();
        if(keep is int k && k<stableHorses.Count)ShopItemList.SelectedIndex=k;
        ShopNotes.Children.Clear();
        AddText(ShopNotes,"The list above shows all 11 horses the stable can sell, not the current chapter\u0027s stock. Select a horse to edit its stable price. Changing its item price doesn't change this price.");
        AddStableStock();
        var technical=new StackPanel();
        AddRelatedEventButton(technical,602,"Stable prices");
        AddRelatedEventButton(technical,StableStock.Event,"Chapter stock");
        AddRelatedEventButton(technical,603,"Horse stock slots");
        ShopNotes.Children.Add(new Expander{Header="Technical notes",Content=technical,Margin=new Thickness(0,12,0,0)});
        UpdateShopButtons();StableHorseSelected();
    }
    // Which horses are for sale each chapter: numbers in event 138, edited as script values.
    private IReadOnlyList<ScriptNumber>? StableStockNumbers()
    {
        if(events is not { } library || session?.HasScript(StableStock.Event)==true)return null;
        byte[] bytes;
        lock(library)bytes=library.Bytes(StableStock.Event);
        var changes=ScriptChanges(StableStock.Event);
        if(changes.Count>0)bytes=ScriptValues.Apply(bytes,changes);
        return ScriptValues.Numbers(StableStock.Event,ScriptParser.Parse(bytes));
    }
    private void SetStableStock(Dictionary<int,int> values,string done)
    {
        if(session is null)return;
        var fresh=values.Select(v=>(Key:ScriptValues.Key(StableStock.Event,v.Key),v.Value)).ToList();
        foreach(var (key,value) in fresh)
            if(ScriptFitProblem(key,value) is string problem){Status.Text=problem;return;}
        bool any=false;
        foreach(var (key,value) in fresh)any|=session.Apply(EditSession.ScriptValues,key,new Dictionary<string,int>{[ScriptValues.Field.Key]=value});
        if(any){RefreshDocument();Status.Text=done+" Save the project to keep this change.";}
    }
    private void AddStableStock()
    {
        var numbers=StableStockNumbers();
        AddSection(ShopNotes,"Chapter stock");
        AddText(ShopNotes,"The stable chooses its stock each chapter. Originally, Plain Horses are offered every chapter; Spry and Tough Horses are offered in odd chapters. There is a 25% chance of a Strong Horse and a separate 20% chance of one randomly selected rare horse.");
        AddText(ShopNotes,"Thin Horses fill the remaining places up to the stock total. Each selected horse type counts once toward that total, regardless of the quantity set for that type. For example, in an original odd chapter with no Strong or rare horse selected, Plain, Spry and Tough account for three of the six places, leaving three Thin Horses.");
        AddText(ShopNotes,"Set a quantity of 0 to leave a horse out. The rare horse chance is for the entire group of six, not for each horse separately. These controls edit the chapter stock rules, not a live save.");
        if(numbers is null){AddText(ShopNotes,"This project replaces event 138's script, so these numbers are edited on the Events page.");return;}
        if(numbers.Count<=StableStock.Numbers.Max(n=>n.Index)){AddText(ShopNotes,"Event 138 doesn't have the layout this editor expects. Edit it on the Events page.");return;}
        bool edit=session is not null;
        var chapter=new StackPanel{Margin=new Thickness(0,8,0,0)};
        chapter.Children.Add(new TextBlock{Text="Chapters with Spry and Tough Horses",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)});
        int? current=StableStock.ChapterChoice(numbers[StableStock.DivisorIndex].Value,numbers[StableStock.RemainderIndex].Value);
        var pick=new ComboBox{MaxWidth=180,HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=edit && current is not null,ItemsSource=StableStock.ChapterChoices,SelectedIndex=current??-1};
        System.Windows.Automation.AutomationProperties.SetName(pick,"Chapters with the Spry and Tough Horses");
        pick.SelectionChanged+=(_,_)=>
        {
            if(pick.SelectedIndex<0 || pick.SelectedIndex==current)return;
            var (d,r)=StableStock.ChapterWords(pick.SelectedIndex);
            SetStableStock(new(){[StableStock.DivisorIndex]=d,[StableStock.RemainderIndex]=r},"Stable chapters changed.");
        };
        chapter.Children.Add(pick);
        if(current is null)AddText(chapter,"Custom chapter condition. Edit it on the Events page.");
        ShopNotes.Children.Add(chapter);
        foreach(var n in StableStock.Numbers)
        {
            var line=new StackPanel{Margin=new Thickness(0,8,0,0)};
            var controls=new WrapPanel();
            int value=numbers[n.Index].Value;
            bool changed=value!=n.Original;
            line.Children.Add(new TextBlock{Text=n.Label+(changed?$" (original: {n.Original})":""),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)});
            var box=new TextBox{Width=60,Text=value.ToString(),IsEnabled=edit,Margin=new Thickness(0,0,6,0)};
            System.Windows.Automation.AutomationProperties.SetName(box,n.Label);
            controls.Children.Add(box);
            if(edit)
            {
                var set=new Button{Content="Set",Style=(Style)FindResource("SmallButton")};
                set.Click+=(_,_)=>
                {
                    if(!int.TryParse(box.Text.Trim(),out int v) || v<n.Min || v>n.Max){Status.Text=$"{n.Label}: enter a whole number from {n.Min} to {n.Max}.";return;}
                    SetStableStock(new(){[n.Index]=v},"Stable stock changed.");
                };
                controls.Children.Add(set);
            }
            line.Children.Add(controls);
            ShopNotes.Children.Add(line);
        }
    }
    private void StableHorseSelected()
    {
        int index=ShopItemList.SelectedIndex;
        ShopItemNote.Text="";
        var old=ShopNotes.Children.OfType<FrameworkElement>().Where(x=>x.Tag as string=="stablePrice").ToList();foreach(var x in old)ShopNotes.Children.Remove(x);
        if(index<0 || index>=stableHorses.Count)return;
        int id=stableHorses[index];
        ShopItemNote.Text=session?.IsEdited(EditSession.StablePrices,id)==true?$"Stable price {StablePrice(id):N0}, was {session.OriginalValue(EditSession.StablePrices,id,StablePrices.Field.Key):N0}.":$"Stable price {StablePrice(id):N0}.";
        if(session is null)return;
        var row=new WrapPanel{Margin=new Thickness(0,0,0,8),Tag="stablePrice"};
        var box=new TextBox{Width=110,Text=StablePrice(id).ToString(),Margin=new Thickness(0,0,6,0)};
        System.Windows.Automation.AutomationProperties.SetName(box,"Stable price");
        var apply=new Button{Content="Set price",Style=(Style)FindResource("SmallButton")};
        apply.Click+=(_,_)=>
        {
            if(!int.TryParse(box.Text.Replace(",","").Trim(),out int value) || value<ScriptPrices.Minimum || value>ScriptPrices.Maximum)
            {Status.Text=$"A stable price must be a whole number from {ScriptPrices.Minimum:N0} to {ScriptPrices.Maximum:N0}.";return;}
            if(session.Apply(EditSession.StablePrices,id,new Dictionary<string,int>{[StablePrices.Field.Key]=value})){RefreshDocument();Status.Text="Stable price changed. Save the project to keep this change.";}
        };
        row.Children.Add(box);row.Children.Add(apply);ShopNotes.Children.Insert(0,row);
    }
    // The Atelier makes items from recipes in the game program; each recipe is edited on the Items page of the item it makes.
    // The Kingfisher Pavilion serves meals; its options rewrite the server's event (659).
    private const int PavilionRow=-659;
    private void ShowPavilion()
    {
        shownShopItems=[];
        ShopName.Text="Kingfisher Pavilion";ShopWhere.Text="At the base · meals";
        ShopItemList.ItemsSource=null;
        ShopNotes.Children.Clear();
        AddSection(ShopNotes,"Original behavior");
        AddText(ShopNotes,"The Pavilion serves meals while a mission is selected. Eight units can occupy its seats. Talk to a seated unit to order a meal for it. Each unit can eat once per chapter, and food effects carry into the next battle. Seats stay taken until the game clears them.");
        AddSection(ShopNotes,"Project settings");
        if(events is not { } library){UpdateShopButtons();return;}
        if(library.CommandNames is not { } commandNames)
        {
            AddText(ShopNotes,"The Pavilion server event can't be edited because its command list is unavailable.");
            UpdateShopButtons();
            return;
        }
        byte[]? current=session?.EventScript(Pavilion.ServerEvent);
        if(current is null){lock(library)current=library.Bytes(Pavilion.ServerEvent);}
        bool anyUnit=Pavilion.IsAnyUnit(current,commandNames);
        bool other=session?.HasScript(Pavilion.ServerEvent)==true && !anyUnit;
        var box=new CheckBox{Content=new TextBlock{Text="Any unit can order",TextWrapping=TextWrapping.Wrap},IsChecked=anyUnit,IsEnabled=session is not null && !other,Margin=new Thickness(0,8,0,0)};
        box.Click+=(_,_)=>
        {
            if(session is null)return;
            if(box.IsChecked==true)
            {
                try
                {
                    var bytes=Pavilion.AnyUnitServer(commandNames);
                    CheckEventFits(library,Pavilion.ServerEvent,bytes);
                    if(session.SetScript(Pavilion.ServerEvent,bytes)){RefreshDocument();Status.Text="The Pavilion's server now takes orders for any unit. Save the project to keep this change.";}
                }
                catch(EditException ex){Status.Text=ex.Message;box.IsChecked=false;}
            }
            else{session.Revert((EditSession.Scripts,Pavilion.ServerEvent));RefreshDocument();Status.Text="Original Pavilion ordering restored.";}
        };
        ShopNotes.Children.Add(box);
        if(other)AddText(ShopNotes,"This project replaces the ordering event. Restore event 659 on the Events page to use this option.");
        AddText(ShopNotes,"When enabled, talk to the server (not the owner), select a unit and order a meal. The one-meal-per-chapter limit still applies. Cancel the unit list to return to the server's usual dialogue.");
        var technical=new StackPanel();
        AddRelatedEventButton(technical,659,"Ordering script");
        AddRelatedEventButton(technical,648,"Serving availability");
        AddRelatedEventButton(technical,667,"Seat assignments");
        AddRelatedEventButton(technical,649,"Meal menu");
        ShopNotes.Children.Add(new Expander{Header="Technical notes",Content=technical,Margin=new Thickness(0,12,0,0)});
        UpdateShopButtons();
    }
    private const int AtelierWeapons=-723,AtelierMagic=-732;
    private List<int> atelierShown=[];
    private List<int> AtelierRecipes(int type)=>primary is null?[]:primary.RecipeRows.OrderBy(p=>p.Value).Select(p=>p.Key).Where(id=>RecipeData.Type(primary.RecipeBytes[id].Span)==type).ToList();
    private void ShowAtelier(int type)
    {
        int? keep=ShopItemList.SelectedIndex>=0?ShopItemList.SelectedIndex:null;
        atelierShown=AtelierRecipes(type);shownShopItems=[];
        ShopName.Text=$"Atelier, {RecipeData.Craftsman(type)}";ShopWhere.Text=type==0?"At the base · weapons and shields":"At the base · magic and potions";
        ShopItemList.ItemsSource=atelierShown.Select((id,i)=>new Choice(i,$"{ItemLabel(id)}{(session?.IsEdited(EditSession.Recipes,id)==true?"  (edited)":"")}")).ToList();
        if(keep is int k && k<atelierShown.Count)ShopItemList.SelectedIndex=k;
        ShopNotes.Children.Clear();
        AddSection(ShopNotes,"Recipes");
        AddText(ShopNotes,$"{RecipeData.Craftsman(type)} crafts the items listed above when you bring all required ingredients. Select a product to see its current ingredients. To edit them, open that product on the Items page and change its Atelier recipe. The product list here can't be edited.");
        UpdateShopButtons();AtelierRecipeSelected();
    }
    private void AtelierRecipeSelected()
    {
        int index=ShopItemList.SelectedIndex;
        ShopItemNote.Text=index<0 || index>=atelierShown.Count?"":$"Required ingredients:\n{string.Join("\n",RecipeIngredients(atelierShown[index]).Select(ItemLabel))}";
    }
    private bool shopAdding;
    private void BeginChangeShopItem(object sender,RoutedEventArgs e)=>OpenShopPicker(adding:false);
    private void BeginAddShopItem(object sender,RoutedEventArgs e)=>OpenShopPicker(adding:true);
    private void OpenShopPicker(bool adding)
    {
        if(SelectedShop is null)return;
        shopAdding=adding;
        ShopPickerLabel.Text=adding?"Item to add (always for sale, after the last item)":"Sell this item instead";
        ShopItemChoice.ItemsSource=ItemChoices().Where(c=>c.Value!=0).ToList();
        if(!adding && ShopItemList.SelectedIndex>=0 && ShopItemList.SelectedIndex<shownShopItems.Count)ShopItemChoice.SelectedValue=shownShopItems[ShopItemList.SelectedIndex].Item;
        ShopPickerError.Visibility=Visibility.Collapsed;ShopItemPicker.Visibility=Visibility.Visible;ShopItemChoice.Focus();
    }
    private void CancelShopPicker(object sender,RoutedEventArgs e){ShopItemPicker.Visibility=Visibility.Collapsed;}
    // Changes a shop's script as one undoable step, after checking it still fits the disc.
    private bool ChangeShop(Shop shop,Func<byte[],byte[]> change,string done,Action<string>? fail=null)
    {
        if(session is null || events is not { } library)return false;
        try
        {
            var updated=change(session.EventScript(shop.Event)!);
            CheckEventFits(library,shop.Event,updated);
            if(!session.SetScript(shop.Event,updated)){Status.Text="Nothing was changed.";return false;}
        }
        catch(EditException ex){if(fail is not null)fail(ex.Message);else Status.Text=ex.Message;return false;}
        RefreshDocument();Status.Text=done+" Save the project to keep your changes.";
        return true;
    }
    private void ApplyShopPicker(object sender,RoutedEventArgs e)
    {
        if(SelectedShop is not { } shop || session is null)return;
        void Fail(string message){ShopPickerError.Text=message;ShopPickerError.Visibility=Visibility.Visible;}
        if(ShopItemChoice.SelectedValue is not int item){Fail("Choose an item from the list.");return;}
        if(shopAdding)
        {
            var last=shownShopItems[^1];
            if(ChangeShop(shop,b=>ScriptLines.InsertAfter(b,last.Path,ScriptLines.Command(Shops.AddItem,item.ToString())),"Item added.",Fail))ShopItemPicker.Visibility=Visibility.Collapsed;
            return;
        }
        if(ShopItemList.SelectedIndex<0 || ShopItemList.SelectedIndex>=shownShopItems.Count)return;
        var it=shownShopItems[ShopItemList.SelectedIndex];
        if(it.Item==item){ShopItemPicker.Visibility=Visibility.Collapsed;return;}
        if(ChangeShop(shop,b=>ScriptValues.Apply(b,new Dictionary<int,int>{[it.NumberIndex]=item}),"Item changed.",Fail))ShopItemPicker.Visibility=Visibility.Collapsed;
    }
    private void RemoveShopItem(object sender,RoutedEventArgs e)
    {
        if(SelectedShop is not { } shop || ShopItemList.SelectedIndex<0 || ShopItemList.SelectedIndex>=shownShopItems.Count)return;
        var it=shownShopItems[ShopItemList.SelectedIndex];
        ChangeShop(shop,b=>ScriptLines.Remove(b,it.Path),"Item removed.");
    }

    // Event scripts are read from the disc on demand, so the disc stays open while the page is used.
    private EventLibrary? events;
    private string? eventsPath;
    private int eventLoadVersion;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<EventLibrary,Dictionary<int,string>> eventTextCaches=new();
    private void CloseEvents(){eventLoadVersion++;eventReferenceIndex=null;eventReferenceSource=null;eventDependencyIndex=null;eventDependencySource=null;shops=null;shopsPath=null;ShopGrid.ItemsSource=null;ShopItemList.ItemsSource=null;ShopCount.Text="";if(textEditing)EndTextEdit();fixedTops=null;MapsPage.Reset();CloseAnimations();var previous=events;events=null;eventsPath=null;argumentCounts=null;if(previous is not null)ReadLifetime<EventLibrary>.Retire(previous);EventList.ItemsSource=null;EventText.Text="";EventCount.Text="";}
    private async Task OpenEvents()
    {
        if(primary is null || !primary.Supported)return;
        if(events is not null && eventsPath==primary.Path)return;
        CloseEvents();
        int version=eventLoadVersion;
        EventCount.Text="Reading the event list...";
        string path=primary.Path;
        try
        {
            var (stream,library)=await Task.Run(()=>
            {
                var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                try{return (s,new EventLibrary(new GameArchives(new IsoImage(s))));}
                catch{s.Dispose();throw;}
            });
            if(closing || version!=eventLoadVersion || primary?.Path!=path){stream.Dispose();return;}
            ReadLifetime<EventLibrary>.Attach(library,stream);events=library;eventsPath=path;
            ShowEventList(library.Numbers,$"{library.Numbers.Count:N0} events");
        }
        catch(Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if(!closing && version==eventLoadVersion)EventCount.Text="Couldn't read the event scripts from this disc.";
        }
    }
    private void ShowEventList(IReadOnlyList<int> numbers,string caption)
    {
        EventList.DisplayMemberPath="Text";EventList.SelectedValuePath="Value";
        EventList.ItemsSource=numbers.Select(n=>new Choice(n,$"Event {n}")).ToList();
        EventCount.Text=caption;
        if(numbers.Count>0) EventList.SelectedIndex=0; else EventText.Text="";
    }
    private string EventScript(EventLibrary library,int number)
    {
        var cache=eventTextCaches.GetValue(library,_=>new());
        lock(cache)
        {
            if(cache.TryGetValue(number,out var t))return t;
        }
        string text;
        lock(library) text=library.Text(number);
        lock(cache) cache[number]=text;
        return text;
    }
    private async void EventSelected(object sender,SelectionChangedEventArgs e)
    {
        if(events is not { } library || EventList.SelectedValue is not int number)return;
        if(editing?.Page==View.Events)EndEdit();
        AddLinePanel.Visibility=Visibility.Collapsed;
        await ShowEvent(library,number,scrollHome:true);
    }
    // Selected event text and numeric operands, including project overrides.
    private async Task ShowEvent(EventLibrary library,int number,bool scrollHome)
    {
        var requestedSession=session;
        var changes=ScriptChanges(number);
        bool replaced=session?.HasScript(number)==true;
        byte[]? projectScript=replaced?session!.EventScript(number):null;
        try
        {
            var (text,numbers,lines)=await ReadLifetime<EventLibrary>.RunAsync(library,()=>
            {
                byte[] bytes;
                if(projectScript is not null)bytes=projectScript;
                else{lock(library)bytes=library.Bytes(number);if(changes.Count>0)bytes=ScriptValues.Apply(bytes,changes);}
                var nodes=ScriptParser.Parse(bytes);
                return (changes.Count>0 || replaced?ScriptText.Format(nodes,library.CommandNames):EventScript(library,number),ScriptValues.Numbers(number,nodes,library.CommandNames),ScriptLines.Lines(nodes,library.CommandNames));
            });
            if(closing || events!=library || session!=requestedSession || EventList.SelectedValue is not int now || now!=number)return;
            double offset=EventText.VerticalOffset;
            if(!textEditing)
            {
                EventText.Text=text;
                if(scrollHome)EventText.ScrollToHome();else EventText.ScrollToVerticalOffset(offset);
            }
            int? selected=ScriptNumberList.SelectedValue as int?;
            scriptNumbers=numbers.ToList();
            ScriptNumberList.ItemsSource=numbers.Select(n=>new Choice(ScriptValues.Key(number,n.Index),
                $"{n.Index+1}. {(n.Command.Length>0?n.Command:"value")}{(n.Argument>0?$", argument {n.Argument}":"")}: {n.Value}{(changes.ContainsKey(n.Index)?"  (changed)":"")}")).ToList();
            if(selected is int key && ScriptValues.Split(key).Event==number)ScriptNumberList.SelectedValue=key;
            if(numbers.Count==0){ScriptNumberFields.Children.Clear();AddText(ScriptNumberFields,"This event has no numbers.");}
            int? line=lineEvent==number?ScriptLineList.SelectedIndex:null;
            scriptLines=lines.ToList();lineEvent=number;
            ScriptLineList.ItemsSource=lines.Select((l,i)=>new Choice(i,new string(' ',l.Depth*2)+l.Text)).ToList();
            if(pendingLine is { } wanted)
            {
                int found=lines.ToList().FindIndex(x=>x.Path.SequenceEqual(wanted));
                ScriptLineList.SelectedIndex=found>=0?found:Math.Min(line??0,lines.Count-1);pendingLine=null;
            }
            else if(line is int keep && keep>=0)ScriptLineList.SelectedIndex=Math.Min(keep,lines.Count-1);
            ShowLineNotes(number);
            UpdateTextButtons(number);
            if (ScriptTabs.SelectedIndex is 1 or 2) await ShowEventReferences(library, number);
            else if (ScriptTabs.SelectedIndex == 3) await ShowEventDependencies(library);
            else if (ScriptTabs.SelectedIndex == 5) await ShowEventRelatedRecords(library, number);
        }
        catch(Exception ex) when (ex is IOException or InvalidDataException){if(!closing && events==library && session==requestedSession && EventList.SelectedValue is int selectedNumber && selectedNumber==number){EventText.Text="Couldn't read this event. Try selecting it again.";ScriptNumberList.ItemsSource=null;scriptNumbers=[];}}
        UpdateEditButtons();
    }
    private List<ScriptNumber> scriptNumbers=[];
    // Archives holding the tables read at fixed places; events there can only grow up to their next sector.
    private IReadOnlySet<int>? fixedTops;
    // The numbers this project changes in one event, by their place in the script.
    private Dictionary<int,int> ScriptChanges(int number)=>session is null?[]:session.EditedRecords.Where(r=>r.Table==EditSession.ScriptValues && ScriptValues.Split(r.Id).Event==number)
        .ToDictionary(r=>ScriptValues.Split(r.Id).Index,r=>session.Value(EditSession.ScriptValues,r.Id,ScriptValues.Field.Key));
    private void ScriptNumberSelected(object sender,SelectionChangedEventArgs e)
    {
        if(editing?.Page==View.Events)EndEdit();
        ScriptNumberFields.Children.Clear();UpdateEditButtons();
        if(ScriptNumberList.SelectedValue is not int key)return;
        var (number,index)=ScriptValues.Split(key);
        if(index>=scriptNumbers.Count)return;
        var n=scriptNumbers[index];
        AddPair(ScriptNumberFields,"Event",number.ToString());
        if(n.Line.Length>0)AddPair(ScriptNumberFields,"In",n.Line);
        if(n.Argument>0)AddPair(ScriptNumberFields,"Argument",n.Argument.ToString());
        bool replaced=session?.HasScript(number)==true;
        if(!replaced && session?.IsEdited(EditSession.ScriptValues,key)==true)AddPair(ScriptNumberFields,"Value on the disc",session.OriginalValue(EditSession.ScriptValues,key,ScriptValues.Field.Key).ToString());
        AddPair(ScriptNumberFields,"Value",n.Value.ToString());
        if(replaced)AddText(ScriptNumberFields,"The lines of this event were changed, so a changed number is kept as part of its new script.");
        else if(session is not null)AddChangeList(ScriptNumberFields,ch=>ch.Table==EditSession.ScriptValues && ch.Id==key,()=>session.Revert(EditSession.ScriptValues,key));
    }
    private bool textEditing;
    private void UpdateTextButtons(int number)
    {
        EditTextButton.IsEnabled=session is not null && editing is null && !textEditing && number is not (602 or 727);
        EditTextButton.ToolTip=number is 602 or 727?"This event holds the shop's prices, which are changed on their own pages.":"Change the script as text";
        if(!textEditing)EventTextNote.Text=session?.HasScript(number)==true?"This event is changed in this project.":"";
    }
    private void BeginTextEdit(object sender,RoutedEventArgs e)
    {
        if(session is null || EventList.SelectedValue is not int number || number is 602 or 727)return;
        if(editing is not null)EndEdit();
        textEditing=true;AddLinePanel.Visibility=Visibility.Collapsed;
        EventText.IsReadOnly=false;EventText.AcceptsReturn=true;EventText.AcceptsTab=true;EventText.Background=ThemePalette.Brush("EditSurface");
        EventList.IsEnabled=false;EventSearch.IsEnabled=false;ScriptTabs.IsEnabled=false;
        EditTextButton.Visibility=Visibility.Collapsed;CancelTextButton.Visibility=Visibility.Visible;ApplyTextButton.Visibility=Visibility.Visible;
        EventTextNote.Foreground=ThemePalette.Brush("Muted");
        EventTextNote.Text="Edit the script, keeping four spaces of indent for each level, then choose Apply text.";
        EventText.Focus();
    }
    private void EndTextEdit()
    {
        textEditing=false;
        EventText.IsReadOnly=true;EventText.AcceptsReturn=false;EventText.AcceptsTab=false;EventText.Background=ThemePalette.Brush("Surface");
        EventList.IsEnabled=true;EventSearch.IsEnabled=true;ScriptTabs.IsEnabled=true;
        EditTextButton.Visibility=Visibility.Visible;CancelTextButton.Visibility=Visibility.Collapsed;ApplyTextButton.Visibility=Visibility.Collapsed;
        EventTextNote.Foreground=ThemePalette.Brush("Muted");EventTextNote.Text="";
    }
    private void CancelTextEdit(object sender,RoutedEventArgs e)
    {
        EndTextEdit();
        if(events is { } library && EventList.SelectedValue is int number)_=ShowEvent(library,number,scrollHome:false);
        Status.Text="Text edit canceled.";
    }
    private void ApplyTextEdit(object sender,RoutedEventArgs e)
    {
        if(session is null || events is not { } library || EventList.SelectedValue is not int number)return;
        try
        {
            var bytes=ScriptWriter.Write(ScriptCompiler.Compile(EventText.Text,library.CommandNames));
            CheckEventFits(library,number,bytes);
            bool changed=session.SetScript(number,bytes);
            EndTextEdit();RefreshDocument();
            Status.Text=changed?"Script updated. Save the project to keep your changes.":"The script is the same as before.";
        }
        catch(EditException ex)
        {
            EventTextNote.Foreground=ThemePalette.Brush("ErrorInk");EventTextNote.Text=ex.Message;
            // Select the line identified by the error message.
            var m=System.Text.RegularExpressions.Regex.Match(ex.Message,@"^Line (\d+):");
            if(m.Success && int.TryParse(m.Groups[1].Value,out int line) && line-1<EventText.LineCount)
            {
                EventText.Focus();EventText.CaretIndex=EventText.GetCharacterIndexFromLineIndex(line-1);EventText.ScrollToLine(line-1);
            }
        }
    }
    private List<ScriptLine> scriptLines=[];
    private int? lineEvent;
    private IReadOnlyList<(int Arg,int Item)>? pendingLine;
    // Calculates the new position within the line's enclosing script block.
    private static IReadOnlyList<(int Arg,int Item)> Sibling(IReadOnlyList<(int Arg,int Item)> path,int by)=>[..path.Take(path.Count-1),(path[^1].Arg,Math.Max(0,path[^1].Item+by))];
    private IReadOnlyDictionary<int,IReadOnlySet<int>>? argumentCounts;
    private void CheckEventFits(EventLibrary library,int number,byte[] edited)
    {
        lock(library)EventCopies.CheckFits(library.Archives,number,edited,fixedTops??=ArchiveEditing.FixedTops(library.Archives,primary?.Profile));
    }
    private void ShowLineNotes(int number)
    {
        ScriptLineNotes.Children.Clear();
        bool can=session is not null && editing is null && number is not (602 or 727);
        foreach(var b in new[]{AddLineButton,DuplicateLineButton,RemoveLineButton,LineUpButton,LineDownButton})b.IsEnabled=can && ScriptLineList.SelectedIndex>=0 && ScriptLineList.SelectedIndex<scriptLines.Count && scriptLines[ScriptLineList.SelectedIndex].Text!="else";
        if(number is 602 or 727){AddText(ScriptLineNotes,"This event holds the shop's prices, which are changed on their own pages, so its lines aren't changed here.");return;}
        AddText(ScriptLineNotes,"Changing lines changes what the game does at this point. Removing an if or while removes the lines under it too.");
        if(session?.HasScript(number)==true)
        {
            AddText(ScriptLineNotes,"The lines of this event are changed in this project.");
            var restore=new Button {Content="Restore the event's lines",Style=(Style)FindResource("SmallButton"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,0)};
            restore.Click+=(_,_)=>{session.Revert(EditSession.Scripts,number);RefreshDocument();Status.Text=$"Event {number} restored. Save the project to keep this change.";};
            ScriptLineNotes.Children.Add(restore);
        }
    }
    private void ScriptLineSelected(object sender,SelectionChangedEventArgs e){if(lineEvent is int n)ShowLineNotes(n);}
    private ScriptLine? SelectedLine=>ScriptLineList.SelectedIndex>=0 && ScriptLineList.SelectedIndex<scriptLines.Count?scriptLines[ScriptLineList.SelectedIndex]:null;
    // Applies a change to the selected event's lines as one undoable step, after checking the event still fits the disc.
    private void ChangeLines(Func<byte[],byte[]> change,string done,IReadOnlyList<(int Arg,int Item)> select)
    {
        if(session is null || events is not { } library || EventList.SelectedValue is not int number)return;
        try
        {
            var updated=change(session.EventScript(number)!);
            CheckEventFits(library,number,updated);
            if(!session.SetScript(number,updated)){Status.Text="Nothing was changed.";return;}
        }
        catch(EditException ex){Status.Text=ex.Message;return;}
        pendingLine=select;
        RefreshDocument();
        Status.Text=done+" Save the project to keep your changes.";
    }
    private void DuplicateLine(object sender,RoutedEventArgs e){if(SelectedLine is { } l)ChangeLines(b=>ScriptLines.Duplicate(b,l.Path),"Line duplicated.",Sibling(l.Path,1));}
    private void RemoveLine(object sender,RoutedEventArgs e){if(SelectedLine is { } l)ChangeLines(b=>ScriptLines.Remove(b,l.Path),"Line removed.",l.Path);}
    private void MoveLineUp(object sender,RoutedEventArgs e){if(SelectedLine is { } l)ChangeLines(b=>ScriptLines.Move(b,l.Path,-1),"Line moved up.",Sibling(l.Path,-1));}
    private void MoveLineDown(object sender,RoutedEventArgs e){if(SelectedLine is { } l)ChangeLines(b=>ScriptLines.Move(b,l.Path,1),"Line moved down.",Sibling(l.Path,1));}
    private async void BeginAddLine(object sender,RoutedEventArgs e)
    {
        if(SelectedLine is null || events is not { } library)return;
        AddLinePanel.Visibility=Visibility.Visible;AddLineError.Visibility=Visibility.Collapsed;
        if(argumentCounts is null)
        {
            AddLineHint.Text="Reading how each command is used...";
            try
            {
                var counts=await ReadLifetime<EventLibrary>.RunAsync(library,()=>{lock(library)return ScriptLines.ArgumentCounts(library.Numbers.Select(library.Bytes).ToList());});
                if(closing || events!=library)return;
                argumentCounts=counts;
            }
            catch(Exception ex) when (ex is IOException or InvalidDataException)
            {
                if(!closing && events==library)AddLineHint.Text="The command list couldn't be read.";
                return;
            }
        }
        var names=library.CommandNames??[];
        AddLineCommand.ItemsSource=argumentCounts.Keys.Where(c=>c<names.Count).Select(c=>new Choice(c,ScriptText.Name(c,names))).OrderBy(c=>c.Text,StringComparer.OrdinalIgnoreCase).ToList();
        AddLineHint.Text="Choose a command, or type its name.";
        AddLineCommand.Focus();
    }
    private void AddLineCommandChanged(object sender,SelectionChangedEventArgs e)
    {
        if(AddLineCommand.SelectedValue is not int command || argumentCounts is null || !argumentCounts.TryGetValue(command,out var counts))return;
        var list=counts.Order().ToList();
        AddLineHint.Text=$"{ScriptText.Name(command,events?.CommandNames)} is used with {(list.Count==1?list[0].ToString():string.Join(", ",list.Take(list.Count-1))+" or "+list[^1])} {(list.Count==1 && list[0]==1?"argument":"arguments")} in the game's scripts.";
    }
    private void CancelAddLine(object sender,RoutedEventArgs e){AddLinePanel.Visibility=Visibility.Collapsed;}
    private void ApplyAddLine(object sender,RoutedEventArgs e)
    {
        if(SelectedLine is not { } l || argumentCounts is null)return;
        void Fail(string message){AddLineError.Text=message;AddLineError.Visibility=Visibility.Visible;}
        int? command=AddLineCommand.SelectedValue as int?;
        if(command is null && AddLineCommand.ItemsSource is IEnumerable<Choice> choices)
            command=choices.FirstOrDefault(c=>c.Text.Equals(AddLineCommand.Text.Trim(),StringComparison.OrdinalIgnoreCase))?.Value;
        if(command is not int chosen || !argumentCounts.TryGetValue(chosen,out var counts)){Fail("Choose a command from the list.");return;}
        ScriptNode node;
        try{node=ScriptLines.Command(chosen,AddLineArguments.Text);}
        catch(EditException ex){Fail(ex.Message);return;}
        if(!counts.Contains(node.Args.Count)){Fail($"{ScriptText.Name(chosen,events?.CommandNames)} isn't used with {node.Args.Count} {(node.Args.Count==1?"argument":"arguments")} in the game's scripts. {AddLineHint.Text}");return;}
        AddLinePanel.Visibility=Visibility.Collapsed;AddLineArguments.Text="";
        ChangeLines(b=>ScriptLines.InsertAfter(b,l.Path,node),"Line added.",Sibling(l.Path,1));
    }
    private void BeginScriptNumberEdit(object sender,RoutedEventArgs e)
    {
        if(ScriptNumberList.SelectedValue is not int key)return;
        OpenEditor(new(View.Events,key,"Number",ScriptNumberEditor,ScriptNumberFields,EditScriptNumberButton,
            [new("",EditSession.ScriptValues,[ScriptValues.Field])],
            "The new value goes into every copy of this event. A script that grows larger than its space moves the files after it, or its archive moves to unused space on the disc."));
    }
    // A changed number must leave the event small enough for every copy's space on the disc.
    private string? ScriptFitProblem(int key,int value)
    {
        if(events is not { } library)return null;
        var (number,index)=ScriptValues.Split(key);
        try
        {
            byte[] edited;
            if(session?.HasScript(number)==true)edited=ScriptValues.Apply(session.EventScript(number)!,new Dictionary<int,int>{[index]=value});
            else{var changes=ScriptChanges(number);changes[index]=value;lock(library)edited=ScriptValues.Apply(library.Bytes(number),changes);}
            CheckEventFits(library,number,edited);
            return null;
        }
        catch(EditException ex){return ex.Message;}
    }
    private async void EventSearchKey(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Enter || events is not { } library)return;
        e.Handled=true;
        string query=EventSearch.Text.Trim();
        if(query.Length==0){ShowEventList(library.Numbers,$"{library.Numbers.Count:N0} events");return;}
        if(int.TryParse(query,out int number) && library.Numbers.Contains(number))
        {
            ShowEventList(library.Numbers,$"{library.Numbers.Count:N0} events");
            EventList.SelectedValue=number;EventList.ScrollIntoView(EventList.SelectedItem);return;
        }
        EventCount.Text="Searching every event...";
        List<int> found;
        try{found=await ReadLifetime<EventLibrary>.RunAsync(library,()=>library.Numbers.Where(n=>{try{return EventScript(library,n).Contains(query,StringComparison.OrdinalIgnoreCase);}catch(InvalidDataException){return false;}}).ToList());}
        catch(Exception ex) when (ex is IOException or InvalidDataException){if(!closing && events==library)EventCount.Text="The event search couldn't be completed.";return;}
        if(closing || events!=library || EventSearch.Text.Trim()!=query)return;
        ShowEventList(found,found.Count==1?$"1 event contains \"{query}\"":$"{found.Count:N0} events contain \"{query}\"");
    }
    private void ShowDisc(object sender,RoutedEventArgs e) { view=View.Disc;UpdatePage(); }
    private void ShowLive(object sender,RoutedEventArgs e) { view=View.Live;UpdatePage(); }
    private View? lastSidebarPage;

    private void UpdatePage()
    {
        if(view is not (View.Disc or View.Mechanics) && primary is not null && !primary.Supported) view=View.Disc;
        if (lastSidebarPage != view)
        {
            var group = view switch
            {
                View.Characters or View.Classes or View.Promotions or View.Skills => UnitsGroup,
                View.Items or View.Shops or View.Furniture or View.Dishes => EquipmentGroup,
                View.Maps or View.Armies or View.Terrain or View.Movement or View.Events or View.Texts => MapsGroup,
                View.Rules or View.Mechanics or View.Randomizer => MechanicsGroup,
                _ => ToolsGroup
            };
            group.IsExpanded = true;
            lastSidebarPage = view;
        }
        if(editing is not null && editing.Page!=view) EndEdit();
        PageTitle.Text=view switch { View.Events=>"Events", View.Maps=>"Maps", View.Disc=>"Disc details", View.Characters=>"Characters", View.Randomizer=>"Randomizer", View.Armies=>"Armies", View.Furniture=>"Furniture", View.Dishes=>"Dishes", View.Texts=>"Text", View.Shops=>"Shops", View.Classes=>"Classes", View.Promotions=>"Promotions", View.Movement=>"Movement", View.Terrain=>"Terrain", View.Skills=>"Skills", View.Rules=>"Game rules", View.Mechanics=>"Mechanics", View.Live=>"Live game", View.Animations=>"Battle animations", View.Copies=>"Table copies", _=>"Item library" };
        bool supported=primary?.Supported==true;
        DiscPage.Visibility=view==View.Disc && primary is not null?Visibility.Visible:Visibility.Collapsed;
        CopiesPage.Visibility=view==View.Copies && supported?Visibility.Visible:Visibility.Collapsed;
        if(view==View.Copies)BuildCopiesPage();
        ItemPage.Visibility=view==View.Items && supported?Visibility.Visible:Visibility.Collapsed;
        CharacterPage.Visibility=view==View.Characters && supported?Visibility.Visible:Visibility.Collapsed;
        RandomizerPage.Visibility=view==View.Randomizer && supported?Visibility.Visible:Visibility.Collapsed;
        ArmyPage.Visibility=view==View.Armies && supported?Visibility.Visible:Visibility.Collapsed;
        FurniturePage.Visibility=view==View.Furniture && supported?Visibility.Visible:Visibility.Collapsed;
        DishesPage.Visibility=view==View.Dishes && supported?Visibility.Visible:Visibility.Collapsed;
        TextsPage.Visibility=view==View.Texts && supported?Visibility.Visible:Visibility.Collapsed;
        ShopsPage.Visibility=view==View.Shops && supported?Visibility.Visible:Visibility.Collapsed;
        ClassPage.Visibility=view==View.Classes && supported?Visibility.Visible:Visibility.Collapsed;
        PromotionsPage.Visibility=view==View.Promotions && supported?Visibility.Visible:Visibility.Collapsed;
        MovementPage.Visibility=view==View.Movement && supported?Visibility.Visible:Visibility.Collapsed;
        TerrainPage.Visibility=view==View.Terrain && supported?Visibility.Visible:Visibility.Collapsed;
        RulesPage.Visibility=view==View.Rules && supported?Visibility.Visible:Visibility.Collapsed;
        SkillsPage.Visibility=view==View.Skills && supported?Visibility.Visible:Visibility.Collapsed;
        EventsPage.Visibility=view==View.Events && supported?Visibility.Visible:Visibility.Collapsed;
        MapsPage.Visibility=view==View.Maps && supported?Visibility.Visible:Visibility.Collapsed;
        AnimationsPage.Visibility=view==View.Animations && supported?Visibility.Visible:Visibility.Collapsed;
        if(view!=View.Animations)animationTimer.Stop();else if(animationPlaying && animationFrames.Count>1)animationTimer.Start();
        MechanicsPage.Visibility=view==View.Mechanics?Visibility.Visible:Visibility.Collapsed;
        LivePage.Visibility=view==View.Live && supported?Visibility.Visible:Visibility.Collapsed;
        if(view==View.Mechanics) EmptyState.Visibility=Visibility.Collapsed;
        EmptyState.Visibility=primary is null && view!=View.Mechanics?Visibility.Visible:Visibility.Collapsed;
        var active=ThemePalette.Brush("NavActive");
        ItemsNav.Background=view==View.Items?active:Brushes.Transparent;
        ItemsNav.Foreground=view==View.Items && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        CharactersNav.Background=view==View.Characters?active:Brushes.Transparent;
        CharactersNav.Foreground=view==View.Characters && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        RandomizerNav.Background=view==View.Randomizer?active:Brushes.Transparent;
        RandomizerNav.Foreground=view==View.Randomizer && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        ArmiesNav.Background=view==View.Armies?active:Brushes.Transparent;
        ArmiesNav.Foreground=view==View.Armies && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        FurnitureNav.Background=view==View.Furniture?active:Brushes.Transparent;
        FurnitureNav.Foreground=view==View.Furniture && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        DishesNav.Background=view==View.Dishes?active:Brushes.Transparent;
        DishesNav.Foreground=view==View.Dishes && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        TextNav.Background=view==View.Texts?active:Brushes.Transparent;
        TextNav.Foreground=view==View.Texts && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        ShopsNav.Background=view==View.Shops?active:Brushes.Transparent;
        ShopsNav.Foreground=view==View.Shops && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        ClassesNav.Background=view==View.Classes?active:Brushes.Transparent;
        ClassesNav.Foreground=view==View.Classes && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        PromotionsNav.Background=view==View.Promotions?active:Brushes.Transparent;
        PromotionsNav.Foreground=view==View.Promotions && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        MovementNav.Background=view==View.Movement?active:Brushes.Transparent;
        MovementNav.Foreground=view==View.Movement && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        TerrainNav.Background=view==View.Terrain?active:Brushes.Transparent;
        TerrainNav.Foreground=view==View.Terrain && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        RulesNav.Background=view==View.Rules?active:Brushes.Transparent;
        RulesNav.Foreground=view==View.Rules && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        SkillsNav.Background=view==View.Skills?active:Brushes.Transparent;
        SkillsNav.Foreground=view==View.Skills && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        EventsNav.Background=view==View.Events?active:Brushes.Transparent;
        EventsNav.Foreground=view==View.Events && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        MapsNav.Background=view==View.Maps?active:Brushes.Transparent;
        MapsNav.Foreground=view==View.Maps && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        AnimationsNav.Background=view==View.Animations?active:Brushes.Transparent;
        AnimationsNav.Foreground=view==View.Animations && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        MechanicsNav.Background=view==View.Mechanics?active:Brushes.Transparent;
        MechanicsNav.Foreground=view==View.Mechanics && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        LiveNav.Background=view==View.Live?active:Brushes.Transparent;
        LiveNav.Foreground=view==View.Live && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        if(view==View.Live)UpdateLiveButtons();
        DiscNav.Background=view==View.Disc?active:Brushes.Transparent;
        DiscNav.Foreground=view==View.Disc && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        CopiesNav.Visibility=supported && copyDifferences.Count>0?Visibility.Visible:Visibility.Collapsed;
        CopiesNav.Background=view==View.Copies?active:Brushes.Transparent;
        CopiesNav.Foreground=view==View.Copies && SystemParameters.HighContrast?SystemColors.HighlightTextBrush:ThemePalette.Brush("NavInk");
        NavigationPageChanged();
    }
    private List<ArmyUnitRow> armyRows=[];
    private static readonly byte[] NoGrowth=new byte[CharacterDecoder.GrowthLength];
    private byte[] ArmyBytes(ArmyUnit unit)=>session is not null?session.EditedBytes(EditSession.ArmyUnits,unit.Key):primary!.ArmyUnitBytes[unit.Key].ToArray();
    private CharacterRecord ArmyRecord(ArmyUnit unit,IReadOnlyDictionary<int,string> itemNames)=>
        CharacterDecoder.Decode(new(unit.NameId,unit.Name,0),ArmyBytes(unit),NoGrowth,itemNames);
    private string ArmyDrops(ArmyUnit unit,CharacterRecord record)
    {
        var bytes=ArmyBytes(unit);
        var names=new List<string>();
        for(int slot=0;slot<ArmyData.ItemSlots;slot++)
        {
            int at=0xBC+slot*8;int item=bytes[at]|bytes[at+1]<<8;
            if(item!=0 && (bytes[at+3]&0x80)!=0) names.Add(record.Items.FirstOrDefault(i=>i.ItemId==item)?.Name??$"Item 0x{item:X3}");
        }
        return string.Join(", ",names);
    }
    private List<ArmyUnitRow> BuildArmyRows()
    {
        if(primary is null || !primary.Supported)return [];
        var rows=new List<ArmyUnitRow>();
        var itemNames=(session?.EditedItems()??primary.Items).ToDictionary(i=>i.Id,i=>i.DisplayName);
        foreach(var army in primary.Armies)
            foreach(var unit in army.Units)
            {
                var record=ArmyRecord(unit,itemNames);
                string className=classLookup.TryGetValue(record.ClassId,out var k)?k.Name:$"Class 0x{record.ClassId:X2}";
                rows.Add(new(army,unit,record,className,ArmyDrops(unit,record)) { Edited=session?.IsEdited(EditSession.ArmyUnits,unit.Key)==true });
            }
        return rows;
    }
    private void ApplyArmyFilter()
    {
        if(!ready)return;
        string query=ArmySearch.Text.Trim();ArmySearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        int? selected=(ArmyGrid.SelectedItem as ArmyUnitRow)?.Unit.Key;
        var filtered=armyRows.Where(r=>(NamedUnitsOnly.IsChecked!=true || r.Unit.Named || r.Edited)
            && (query.Length==0 || r.Name.Contains(query,StringComparison.OrdinalIgnoreCase) || r.ClassName.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.ArmyLabel.Contains(query,StringComparison.OrdinalIgnoreCase) || r.Army.Id.ToString()==query.TrimStart('0'))).ToList();
        ArmyGrid.ItemsSource=filtered;
        NoArmyUnits.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        ArmyCount.Text=$"{filtered.Count:N0} of {armyRows.Count:N0} units in {primary?.Armies.Count??0:N0} armies";
        if(filtered.Count>0) ArmyGrid.SelectedItem=filtered.FirstOrDefault(r=>r.Unit.Key==selected)??filtered[0];
        else ClearArmyUnit();
    }
    private void ArmyFilterChanged(object sender,TextChangedEventArgs e)=>ApplyArmyFilter();
    private void ArmyOptionChanged(object sender,RoutedEventArgs e)=>ApplyArmyFilter();
    private void ClearArmyUnit()
    {
        if(ArmyUnitName is null)return;ArmyUnitName.Text="Select a unit";ArmyUnitIdentity.Text="";ArmyUnitFields.Children.Clear();
    }
    private void ArmyUnitSelected(object sender,SelectionChangedEventArgs e)
    {
        if(ArmyGrid.SelectedItem is not ArmyUnitRow row){ClearArmyUnit();return;}
        var c=row.Record;
        if(editing?.Page==View.Armies && editing.Id!=row.Unit.Key) EndEdit();
        UpdateEditButtons();
        ArmyUnitName.Text=row.Name;
        ArmyUnitIdentity.Text=$"{row.ArmyLabel}, unit {row.Unit.Index+1} of {row.Army.Units.Count} · {row.ClassName} · Level {c.Level}";
        var panel=ArmyUnitFields;panel.Children.Clear();
        if(classLookup.TryGetValue(c.ClassId,out var k))
        {
            AddSection(panel,"Class base plus bonus");
            foreach(var (label,value) in new[]{("HP",k.Hp+c.HpBonus),("Strength",k.Strength+c.StrengthBonus),("Defense",k.Defense+c.DefenseBonus),("Agility",k.Agility+c.AgilityBonus),("Mind",k.Mind+c.MindBonus),("Move",k.Move)}) AddPair(panel,label,value.ToString());
        }
        AddPair(panel,"Luck",c.Luck.ToString());
        AddSection(panel,"Bonus over class base");
        foreach(var (label,value) in new[]{("HP",c.HpBonus),("Strength",c.StrengthBonus),("Defense",c.DefenseBonus),("Agility",c.AgilityBonus),("Mind",c.MindBonus)}) AddPair(panel,label,CharacterRecord.Signed(value));
        if(c.WeaponLevels.Count>0){AddSection(panel,"Weapon levels");foreach(var w in c.WeaponLevels)AddPair(panel,w.Weapon,CharacterRecord.WeaponLevel(w.Value));}
        AddSection(panel,"Personal skills");panel.Children.Add(new TextBlock {Text=c.Skills.Count==0?"None":string.Join(", ",c.Skills),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)});
        AddSection(panel,"Items");
        if(c.Items.Count==0)panel.Children.Add(new TextBlock {Text="None"});
        else foreach(var i in c.Items)AddPair(panel,i.Name,i.Durability.ToString());
        AddSection(panel,"Dropped when defeated");
        panel.Children.Add(new TextBlock {Text=row.Drops.Length==0?"Nothing":row.Drops,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)});
        AddChangeList(panel,ch=>ch.Table==EditSession.ArmyUnits && ch.Id==row.Unit.Key,()=>session!.Revert(EditSession.ArmyUnits,row.Unit.Key));
    }
    private void BeginArmyUnitEdit(object sender,RoutedEventArgs e)
    {
        if(ArmyGrid.SelectedItem is not ArmyUnitRow row)return;
        var fields=ArmyData.Fields;
        OpenEditor(new(View.Armies,row.Unit.Key,"Unit",ArmyUnitEditorPanel,ArmyUnitFields,EditArmyUnitButton,
        [
            new("Unit record",EditSession.ArmyUnits,fields.Where(f=>f.Group.Length==0).ToList()),
            new("Horse",EditSession.ArmyUnits,fields.Where(f=>f.Group=="Horse").ToList()),
            new("Weapon levels",EditSession.ArmyUnits,fields.Where(f=>f.Group=="Weapon levels").ToList()),
            new("Personal skills",EditSession.ArmyUnits,fields.Where(f=>f.Group=="Personal skills").ToList()),
            new("Items",EditSession.ArmyUnits,fields.Where(f=>f.Group=="Items").ToList()),
            new("Dropped when defeated",EditSession.ArmyUnits,fields.Where(f=>f.Group=="Drops").ToList()),
        ],"This unit's changes apply wherever this army is used. A class change affects only this unit; its stats become the new class's base plus its own bonus."));
    }
    private void ApplyCharacterFilter()
    {
        if(!ready)return;
        string query=CharacterSearch.Text.Trim();CharacterSearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        int? selected=(CharacterGrid.SelectedItem as CharacterRow)?.Character.Id;
        var filtered=characterRows.Where(r=>(CharacterDifferencesOnly.IsChecked!=true || comparison is null || r.Differences.Count>0)
            && (query.Length==0 || r.Character.Name.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.Character.IdText.Equals(query,StringComparison.OrdinalIgnoreCase) || r.Character.Id.ToString()==query)).ToList();
        CharacterGrid.ItemsSource=filtered;
        NoCharacters.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        CharacterCount.Text=$"{filtered.Count:N0} of {characterRows.Count:N0} characters";
        if(filtered.Count>0) CharacterGrid.SelectedItem=filtered.FirstOrDefault(r=>r.Character.Id==selected)??filtered[0];
        else ClearCharacter();
    }
    private void CharacterFilterChanged(object sender,TextChangedEventArgs e)=>ApplyCharacterFilter();
    private void CharacterOptionChanged(object sender,RoutedEventArgs e)=>ApplyCharacterFilter();
    private void ClearCharacter()
    {
        if(CharacterName is null)return;if(editing?.Page==View.Characters)EndEdit();CharacterName.Text="Select a character";CharacterIdentity.Text="";CharacterFields.Children.Clear();characterDetailPanel=null;CharacterComparisonDetail.Text="";
    }
    private void CharacterSelected(object sender,SelectionChangedEventArgs e)
    {
        if(CharacterGrid.SelectedItem is not CharacterRow row){ClearCharacter();return;}
        var c=row.Character;
        if(editing?.Page==View.Characters && editing.Id!=c.Id) EndEdit();
        UpdateEditButtons();
        CharacterName.Text=c.Name;
        CharacterIdentity.Text=string.Join(" · ",new[]{c.IdText,c.ClassName,$"Level {c.Level}",$"Luck {c.Luck}"}.Concat(c.WeaponLevels.Select(w=>$"{w.Weapon} {CharacterRecord.WeaponLevel(w.Value)}")));
        var tabs=BuildCharacterTabs();
        AddCopyWarning(CharacterFields,c.Id,EditSession.Characters,EditSession.Growths,EditSession.Partners,EditSession.Bags);
        characterDetailPanel=tabs[0];
        if(classLookup.TryGetValue(c.ClassId,out var k))
        {
            Section("Base stats");
            foreach(var (label,value) in new[]{("HP",k.Hp+c.HpBonus),("Strength",k.Strength+c.StrengthBonus),("Defense",k.Defense+c.DefenseBonus),("Agility",k.Agility+c.AgilityBonus),("Mind",k.Mind+c.MindBonus),("Move",k.Move)}) Pair(label,value.ToString());
        }
        Pair("Luck",c.Luck.ToString());
        Section("Bonus over class base");
        foreach(var (label,value) in new[]{("HP",c.HpBonus),("Strength",c.StrengthBonus),("Defense",c.DefenseBonus),("Agility",c.AgilityBonus),("Mind",c.MindBonus)}) Pair(label,CharacterRecord.Signed(value));
        characterDetailPanel=tabs[1];
        Section("Growth rates");
        foreach(var (label,value) in new[]{("HP",c.HpGrowth),("Strength",c.StrengthGrowth),("Defense",c.DefenseGrowth),("Agility",c.AgilityGrowth)}) Pair(label,$"{value}%");
        Pair("Mind",c.MindGrowthUnsupported?"Unsupported stored form":$"{c.MindGrowthPercent}%");
        Pair("Growth bracket",c.BracketText);
        if(classLookup.TryGetValue(c.ClassId,out var cls))ExpectedStats(c,cls);
        characterDetailPanel=tabs[2];
        Section("Starting proficiency");
        foreach(var w in c.WeaponLevels)Pair(w.Weapon,CharacterRecord.WeaponLevel(w.Value));
        if(c.WeaponGrowths.Count>0){Section("Proficiency growth");foreach(var w in c.WeaponGrowths)Pair(w.Weapon,$"{w.Value}%");}
        characterDetailPanel=tabs[3];
        Section("Personal skills");Text(c.Skills.Count==0?"None":string.Join(", ",c.Skills));
        Section("Learned on level up");
        if(c.Learned.Count==0)Text("None");else foreach(var l in c.Learned)Pair(l.Skill,$"Level {l.Level}");
        if(session is { } activeSession)
        {
            var inspectSkills=new Button { Content="Inspect skill sources", HorizontalAlignment=HorizontalAlignment.Left, Margin=new Thickness(0,4,0,8) };
            inspectSkills.Click+=(_,_)=>new SkillSourcesWindow(activeSession,c.Id){Owner=this}.ShowDialog();
            characterDetailPanel.Children.Add(inspectSkills);
        }
        characterDetailPanel=tabs[4];
        Section("Starting items");
        if(c.Items.Count==0)Text("None");else foreach(var i in c.Items)Pair(i.Name,i.Durability.ToString());
        if(primary?.BagBytes.TryGetValue(c.Id,out var bag)==true)
        {
            Section("Bag contents");
            int count=BagData.Count(bag.Span);bool any=false;
            for(int slot=0;slot<count;slot++)
            {
                int item=CharacterValue(EditSession.Bags,c.Id,BagData.ItemKey(slot));if(item==0)continue;any=true;
                Pair(DescribeValue(BagData.Fields.First(f=>f.Key==BagData.ItemKey(slot)),item),CharacterValue(EditSession.Bags,c.Id,BagData.UsesKey(slot)).ToString());
            }
            if(!any)Text("Empty");
        }
        characterDetailPanel=tabs[5];
        if(primary?.TasteBytes.ContainsKey(c.Id)==true)
        {
            foreach(var field in TasteData.Fields.Take(47))
                Pair(field.Label,FieldCodec.Format(field,CharacterValue(EditSession.Tastes,c.Id,field.Key)));
        }
        else Text("No food preferences recorded.");
        characterDetailPanel=tabs[6];
        if(primary?.PartnerBytes.ContainsKey(c.Id)==true)
        {
            Section("Partners");bool any=false;
            for(int slot=0;slot<PartnerData.Slots;slot++)
            {
                int partner=CharacterValue(EditSession.Partners,c.Id,PartnerData.PartnerKey(slot));if(partner==0)continue;any=true;
                int bond=CharacterValue(EditSession.Partners,c.Id,PartnerData.BondKey(slot));
                Pair(primary.Characters.FirstOrDefault(p=>p.Id==partner)?.Name??$"Character 0x{partner:X3}",bond/10>0?$"Bond {bond}, +{bond/10} hit":$"Bond {bond}");
            }
            if(!any)Text("None");
        }
        if(primary?.MercenaryBytes.ContainsKey(c.Id)==true)
        {
            Section("Mercenary fee");
            int baseFee=CharacterValue(EditSession.Mercenaries,c.Id,"mercenaryBase"),perLevel=CharacterValue(EditSession.Mercenaries,c.Id,"mercenaryPerLevel");
            Pair("Base fee",baseFee.ToString("N0"));Pair("Fee per level",perLevel.ToString("N0"));
            if(baseFee==0 && perLevel==0)Text("The game picks a random fee.");
            else Pair($"At level {c.Level}",MercenaryData.Fee(baseFee,perLevel,c.Level).ToString("N0"));
        }
        if(characterDetailPanel.Children.Count==0) Text("No partner or mercenary records.");
        characterDetailPanel=tabs[7];
        AddRecordEvents(characterDetailPanel, View.Characters, RelatedRecord.Character, c.Id);
        AddChangeList(characterDetailPanel,ch=>ch.Id==c.Id && CharacterTables.Contains(ch.Table),()=>session!.Revert(CharacterTables.Where(t=>session.IsEdited(t,c.Id)).Select(t=>(t,c.Id)).ToArray()));
        characterDetailPanel=null;
        CharacterComparisonDetail.Text=!row.HasComparison?"":row.Differences.Count==0?"This character's compared fields match.":string.Join("\n",row.Differences.Select(d=>$"{d.Field}: {d.First} → {d.Second}"));
    }
    private void ApplyClassFilter()
    {
        if(!ready)return;
        string query=ClassSearch.Text.Trim();ClassSearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        int? selected=(ClassGrid.SelectedItem as ClassRow)?.Class.Id;
        var filtered=classRows.Where(r=>(StartingClassesOnly.IsChecked!=true || r.StartingCharacters.Count>0)
            && (ClassDifferencesOnly.IsChecked!=true || comparison is null || r.Differences.Count>0)
            && (query.Length==0 || r.Class.Name.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.Class.IdText.Equals(query,StringComparison.OrdinalIgnoreCase) || r.Class.Id.ToString()==query)).ToList();
        ClassGrid.ItemsSource=filtered;
        NoClasses.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        ClassCount.Text=$"{filtered.Count:N0} of {classRows.Count:N0} classes";
        if(filtered.Count>0) ClassGrid.SelectedItem=filtered.FirstOrDefault(r=>r.Class.Id==selected)??filtered[0];
        else ClearClass();
    }
    private void ClassFilterChanged(object sender,TextChangedEventArgs e)=>ApplyClassFilter();
    private void ClassOptionChanged(object sender,RoutedEventArgs e)=>ApplyClassFilter();
    private void ClearClass()
    {
        if(ClassName is null)return;ClassName.Text="Select a class";ClassIdentity.Text="";ClassFields.Children.Clear();ClassComparisonDetail.Text="";
    }
    private void ClassSelected(object sender,SelectionChangedEventArgs e)
    {
        if(ClassGrid.SelectedItem is not ClassRow row){ClearClass();return;}
        var k=row.Class;
        if(editing?.Page==View.Classes && editing.Id!=k.Id) EndEdit();
        UpdateEditButtons();
        ClassName.Text=k.Name;ClassIdentity.Text=$"{k.IdText} · {k.MovementTypeText} movement · {k.MountText}";
        ClassFields.Children.Clear();
        AddCopyWarning(ClassFields,k.Id,EditSession.Classes);
        AddSection(ClassFields,"Base stats");
        foreach(var (label,value) in new[]{("HP",k.Hp),("Strength",k.Strength),("Defense",k.Defense),("Agility",k.Agility),("Mind",k.Mind),("Move",k.Move),("Experience value",k.Experience)}) AddPair(ClassFields,label,value.ToString());
        AddSection(ClassFields,"Class skills");AddText(ClassFields,k.SkillText);
        AddSection(ClassFields,"Weapon level caps");
        if(k.WeaponCaps.Count==0)AddText(ClassFields,"None");else foreach(var w in k.WeaponCaps)AddPair(ClassFields,w.Weapon,w.Value.ToString());
        AddSection(ClassFields,"Shield sizes");AddText(ClassFields,k.ShieldSizeText);
        AddSection(ClassFields,"Characters starting in this class");AddText(ClassFields,row.StartingCharacters.Count==0?"None":string.Join(", ",row.StartingCharacters));
        AddRecordEvents(ClassFields, View.Classes, RelatedRecord.Class, k.Id);
        AddChangeList(ClassFields,ch=>ch.Id==k.Id && ch.Table==EditSession.Classes,()=>session!.Revert(EditSession.Classes,k.Id));
        ClassComparisonDetail.Text=!row.HasComparison?"":row.Differences.Count==0?"This class's compared fields match.":string.Join("\n",row.Differences.Select(d=>$"{d.Field}: {d.First} → {d.Second}"));
    }
    // Editing and projects

    private string ProjectTitle => session?.FilePath is { } path ? Path.GetFileNameWithoutExtension(path) : "New project";
    private void UpdateProjectBar()
    {
        ProjectPanel.Visibility=session is null?Visibility.Collapsed:Visibility.Visible;
        if(session is null){Title="Berwick Workshop";return;}
        ProjectName.Text=ProjectTitle;
        string count=session.ChangeCount switch { 0=>"No changes", 1=>"1 change", var n=>$"{n} changes" };
        ProjectState.Text=session.IsDirty?$"{count} · Not saved":count;
        UndoButton.IsEnabled=session.CanUndo && loading is null;RedoButton.IsEnabled=session.CanRedo && loading is null;
        ExportButton.IsEnabled=session.ChangeCount>0 && loading is null;
        ReviewButton.IsEnabled=loading is null;
        Title=session.FilePath is null && !session.IsDirty?"Berwick Workshop":$"{ProjectTitle}{(session.IsDirty?" (not saved)":"")} · Berwick Workshop";
    }
    private bool ConfirmDiscard()
    {
        if(session?.IsDirty!=true)return true;
        var answer=MessageBox.Show(this,$"Save changes to {ProjectTitle} first?","Berwick Workshop",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
        return answer switch { MessageBoxResult.Yes=>SaveProjectFile(false), MessageBoxResult.No=>true, _=>false };
    }
    private bool SaveProjectFile(bool chooseFile)
    {
        if(session is null)return false;
        string? path=session.FilePath;
        if(chooseFile || path is null)
        {
            var picker=new SaveFileDialog {Title="Save project",Filter="Berwick Workshop project (*.bwproj)|*.bwproj",DefaultExt=".bwproj",AddExtension=true,FileName=path is null?"Berwick project":Path.GetFileName(path)};
            picker.InitialDirectory=path is null?Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):Path.GetDirectoryName(path);
            if(picker.ShowDialog(this)!=true)return false;
            path=picker.FileName;
        }
        try
        {
            if (comparison is { } other && string.Equals(Path.GetFullPath(path),Path.GetFullPath(other.Path),StringComparison.OrdinalIgnoreCase))
                throw new EditException("Choose a project file name. Open disc images are never overwritten.");
            session.Save(path,typeof(MainWindow).Assembly.GetName().Version?.ToString(3));
            UpdateProjectBar();Status.Text=$"Project saved. Your game files were not changed.";return true;
        }
        catch(EditException ex){Notify(ex.Message);return false;}
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("The project couldn't be saved. Choose a folder you can write to.");return false;
        }
    }
    private void SaveProject(object sender,RoutedEventArgs e)=>SaveProjectFile(false);
    private void OpenProject(object sender,RoutedEventArgs e)
    {
        if(primary?.Supported!=true || loading is not null || !ConfirmDiscard())return;
        var picker=new OpenFileDialog {Title="Open project",Filter="Berwick Workshop project (*.bwproj)|*.bwproj",CheckFileExists=true};
        picker.InitialDirectory=session?.FilePath is { } current?Path.GetDirectoryName(current):Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if(picker.ShowDialog(this)!=true)return;
        try
        {
            EndEdit();session=EditSession.Load(primary,picker.FileName);
            RefreshDocument();Status.Text=$"Project opened with {session.ChangeCount} changes.";
        }
        catch(EditException ex){Notify(ex.Message);}
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException){Notify("The project couldn't be opened. Check that the file is available.");}
    }
    private async void ReviewChanges(object sender,RoutedEventArgs e)
    {
        if(session is null || loading is not null)return;
        if(editing is not null){Notify("Apply or cancel the changes you are editing before reviewing.");return;}
        var review=new ChangeReviewWindow(session,false){Owner=this};review.ShowDialog();
        await OpenFromReview(review);
    }
    private async void ExportDisc(object sender,RoutedEventArgs e)
    {
        if(loading is not null || primary?.Supported!=true || session is null || session.ChangeCount==0)return;
        if(editing is not null){Notify("Apply or cancel the changes you are editing before exporting.");return;}
        var review=new ChangeReviewWindow(session,true){Owner=this};
        if(review.ShowDialog()!=true){await OpenFromReview(review);return;}
        string folder=Path.GetDirectoryName(primary.Path)??Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var picker=new SaveFileDialog {Title="Export patched disc",OverwritePrompt=false,Filter="ISO disc images (*.iso)|*.iso",DefaultExt=".iso",AddExtension=true,InitialDirectory=folder,
            FileName=$"{Path.GetFileNameWithoutExtension(primary.Path)} ({ProjectTitle}).iso"};
        if(picker.ShowDialog(this)!=true)return;
        string target=Path.GetFullPath(picker.FileName);
        if(File.Exists(target)){Notify("Choose a new file name. Existing disc images are never overwritten.");return;}
        if(new[]{primary.Path,comparison?.Path}.Any(p=>p is not null && string.Equals(Path.GetFullPath(p),target,StringComparison.OrdinalIgnoreCase)))
        {Notify("Choose a new file name. Open disc images are never overwritten.");return;}
        int records=session.EditedRecords.Count;
        string summary=$"Export a patched copy of {primary.Edition}?\n\nOriginal: {Path.GetFileName(primary.Path)} (not changed)\nNew file: {Path.GetFileName(target)}\nChanges: {session.ChangeCount} {(session.ChangeCount==1?"value":"values")} in {records} {(records==1?"record":"records")}\n\nThis writes a full copy of the disc, about {primary.Size/(1024.0*1024*1024):0.0} GB.";
        if(MessageBox.Show(this,summary,"Export disc",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        await RunExport(target);
    }
    private async Task RunExport(string target)
    {
        if(loading is not null || primary?.Supported!=true || session is null)return;
        using var cancellation=new CancellationTokenSource();loading=cancellation;
        SetBusy(true);MessageBar.Visibility=Visibility.Collapsed;Progress.Value=0;Status.Text="Exporting disc";
        var progress=new Progress<InspectionProgress>(p=>
        {
            if(closing || loading!=cancellation)return;
            Progress.Value=p.Fraction*100;Status.Text=$"{p.Message} · {p.Fraction:P0}";
        });
        var disc=primary;var edits=session;
        try
        {
            var patches=Exporter.PatchesFor(edits,disc);
            var result=await Task.Run(()=>Exporter.Export(disc.Path,disc.Sha256,target,patches,progress,cancellation.Token));
            if(closing)return;
            Status.Text="Disc exported. The original disc image wasn't changed.";
            Notify($"Exported {Path.GetFileName(result.Path)}. Load it in PCSX2 to play with your changes, or open it here to check it.");
        }
        catch(OperationCanceledException){if(!closing)Status.Text="Export canceled. No file was written.";}
        catch(EditException ex){if(!closing){Notify(ex.Message);Status.Text="Disc not exported";}}
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException){if(!closing){Notify("The disc couldn't be exported. Check that the folder can be written to and that the original disc image is available.");Status.Text="Disc not exported";}}
        finally{loading=null;if(!closing){SetBusy(false);UpdateProjectBar();}}
    }
    private void UndoEdit(object sender,RoutedEventArgs e){if(session?.CanUndo!=true || loading is not null)return;EndEdit();session.Undo();RefreshDocument();Status.Text="Undone.";}
    private void RedoEdit(object sender,RoutedEventArgs e){if(session?.CanRedo!=true || loading is not null)return;EndEdit();session.Redo();RefreshDocument();Status.Text="Redone.";}
    private sealed record EditSection(string Title,string Table,IReadOnlyList<TableField> Fields);
    private sealed record Choice(int Value,string Text);
    private List<Choice> ClassChoices() =>
        (session?.EditedClasses()??[]).OrderBy(k=>k.Name).Select(k=>new Choice(k.Id,$"{k.Name} ({k.IdText})")).ToList();
    private List<Choice> ItemChoices() =>
        [new(0,"Empty"),..(session?.EditedItems()??[]).OrderBy(i=>i.IsUnused).ThenBy(i=>i.DisplayName).Select(i=>new Choice(i.Id,$"{i.DisplayName} ({i.IdText})"))];
    private void NewItem(object sender,RoutedEventArgs e)
    {
        if(session is null || loading is not null || primary is null)return;
        EndEdit();
        var free=session.FreeItemSlots();
        if(free.Count==0){Notify("There are no free item slots left on this disc.");return;}
        var items=session.EditedItems();
        var templates=items.Where(i=>!i.IsUnused).OrderBy(i=>i.DisplayName).Select(i=>new Choice(i.Id,$"{i.DisplayName} ({i.Category})")).ToList();
        string SlotText(int id){var placeholder=primary.Items.First(i=>i.Id==id);return $"{placeholder.IdText} (among {placeholder.Category} items)";}
        var slots=free.Select(id=>new Choice(id,SlotText(id))).ToList();

        var dialog=new Window {Title="New item",Owner=this,Width=480,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var panel=new StackPanel {Margin=new Thickness(24)};
        TextBlock Label(string text)=>new() {Text=text,Foreground=ThemePalette.Brush("Muted"),FontSize=13,Margin=new Thickness(0,0,0,4)};
        var name=new TextBox {Margin=new Thickness(0,0,0,14)};
        var template=new ComboBox {ItemsSource=templates,DisplayMemberPath="Text",SelectedValuePath="Value",IsTextSearchEnabled=true,Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,0,0,14)};
        template.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        System.Windows.Automation.AutomationProperties.SetName(name,"Name");
        System.Windows.Automation.AutomationProperties.SetName(template,"Start from");
        var slot=new ComboBox {ItemsSource=slots,DisplayMemberPath="Text",SelectedValuePath="Value",Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,0,0,14)};
        System.Windows.Automation.AutomationProperties.SetName(slot,"Slot");
        template.SelectionChanged+=(_,_)=>
        {
            if(template.SelectedValue is not int t)return;
            int type=items.First(i=>i.Id==t).Type;
            int match=free.FirstOrDefault(id=>primary.Items.First(i=>i.Id==id).Type==type);
            slot.SelectedValue=match!=0?match:free[0];
        };
        int start=ItemGrid.SelectedItem is ItemRow selected && !selected.Item.IsUnused?selected.Item.Id:templates[0].Value;
        template.SelectedValue=start;if(slot.SelectedValue is null)slot.SelectedValue=free[0];
        var error=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,10)};
        panel.Children.Add(Label("Name"));panel.Children.Add(name);
        panel.Children.Add(Label("Start from"));panel.Children.Add(template);
        panel.Children.Add(Label("Slot"));panel.Children.Add(slot);
        panel.Children.Add(new TextBlock {Text="The new item starts as a full copy of the item you choose, then you can edit it like any other item. It uses one of the disc's unused item slots. Your name is saved in the project and shown in Berwick Workshop. The name shown in the game can be changed on the Text page.",
            TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),FontSize=12,LineHeight=18,Margin=new Thickness(0,0,0,14)});
        panel.Children.Add(error);
        var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,8,0)};
        var create=new Button {Content="Create",IsDefault=true,Style=(Style)FindResource("PrimaryButton")};
        create.Click+=(_,_)=>
        {
            try
            {
                if(template.SelectedValue is not int t || slot.SelectedValue is not int s){error.Text="Choose an item to start from and a slot.";return;}
                session.CreateItem(s,t,name.Text);
                dialog.DialogResult=true;
            }
            catch(EditException ex){error.Text=ex.Message;}
        };
        buttons.Children.Add(cancel);buttons.Children.Add(create);panel.Children.Add(buttons);
        dialog.Content=panel;dialog.Loaded+=(_,_)=>name.Focus();
        if(dialog.ShowDialog()!=true)return;
        int createdSlot=(int)slot.SelectedValue;
        Search.Clear();Category.SelectedIndex=0;
        RefreshDocument();
        ItemGrid.SelectedItem=rows.FirstOrDefault(r=>r.Item.Id==createdSlot);ItemGrid.ScrollIntoView(ItemGrid.SelectedItem);
        Status.Text="New item created. Edit it, give it to a character, then save the project.";
    }
    private void RandomizeItems(object sender, RoutedEventArgs e)
    {
        if (session is null || loading is not null) return;
        EndEdit();
        var dialog = new Window { Title = "Randomizer: starting items", Owner = this,
            Width = 490, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        var panel = new StackPanel { Margin = new Thickness(24) };
        CheckBox Option(string text, bool on) => new()
        {
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            IsChecked = on, Margin = new Thickness(0, 0, 0, 8), FontSize = 13
        };
        panel.Children.Add(new TextBlock {
            Text = "Select which starting items to randomize. "
                + "Reuse the seed and settings for the same results. Horses and scripted rewards stay unchanged.",
            TextWrapping = TextWrapping.Wrap, Foreground = ThemePalette.Brush("Muted"), FontSize = 12,
            Margin = new Thickness(0, 0, 0, 14)
        });
        var weapons = Option("Weapons, orbs, staves and shields", true);
        var ammunition = Option("Arrows and bolts", true);
        var other = Option("Accessories and consumables", false);
        var bags = Option("Bag contents too", true);
        var extended = Option("Randomize occupied slots 6 to 8", false);
        var level = Option("Keep replacement item levels at or below the original", true);
        foreach (var box in new[] { weapons, ammunition, other, bags, extended, level }) panel.Children.Add(box);
        panel.Children.Add(new TextBlock { Text = "Seed", Foreground = ThemePalette.Brush("Muted"), FontSize = 13,
            Margin = new Thickness(0, 5, 0, 5) });
        var seed = new TextBox { Text = Random.Shared.Next(1, 1000000).ToString(), Margin = new Thickness(0, 0, 0, 12) };
        System.Windows.Automation.AutomationProperties.SetName(seed, "Seed");
        panel.Children.Add(seed);
        var error = new TextBlock { Foreground = ThemePalette.Brush("ErrorInk"),
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var go = new Button { Content = "Preview changes", IsDefault = true,
            Style = (Style)FindResource("PrimaryButton") };
        int changed = 0;
        go.Click += async (_, _) =>
        {
            if (!int.TryParse(seed.Text.Trim(), out int value) || value < 0)
            { error.Text = "The seed must be a nonnegative whole number."; return; }
            var options = new RandomizeOptions(value) {
                Weapons = weapons.IsChecked == true, Ammunition = ammunition.IsChecked == true,
                Other = other.IsChecked == true, Bags = bags.IsChecked == true, LimitLevel = level.IsChecked == true,
                ExtendedInventory = extended.IsChecked == true
            };
            if (!options.Weapons && !options.Ammunition && !options.Other)
            { error.Text = "Choose at least one item category."; return; }
            go.IsEnabled = false; cancel.IsEnabled = false;
            try
            {
                error.Text = "Checking event references and preparing the preview...";
                ScriptDependencyIndex? index = null;
                string? auditError = null;
                try { index = await DependencyIndexForRandomizerAsync(); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EditException)
                { auditError = ex.Message; }
                if (!dialog.IsVisible || session is null) return;
                var preview = RandomizerR0.PreviewStartingItems(session, options, index);
                changed = preview.Replacements.Count;
                if (!ConfirmR0Preview(dialog, preview, auditError, out bool permitReferences, out bool permitIncomplete))
                { error.Text = "Preview cancelled; no changes applied."; return; }
                if (!dialog.IsVisible || session is null) return;
                // Reopen the disc rather than reindex a cached Events tab library.
                var inspectedSession = session;
                var freshAudit = await DependencyIndexForRandomizerAsync(reopenDisc: true);
                // While scanning, the dialog or active project may have changed.
                if (!dialog.IsVisible || !ReferenceEquals(session, inspectedSession)) return;
                RandomizerR0.Apply(inspectedSession, preview, freshAudit, permitReferences, permitIncomplete);
                dialog.DialogResult = true;
            }
            catch (EditException ex) { error.Text = ex.Message; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            { error.Text = "Could not review starting items: " + ex.Message; }
            finally { go.IsEnabled = true; cancel.IsEnabled = true; if (dialog.IsVisible && error.Text.StartsWith("Auditing")) error.Text = ""; }
        };
        buttons.Children.Add(cancel); buttons.Children.Add(go); panel.Children.Add(buttons);
        dialog.Content = panel;
        if (dialog.ShowDialog() != true) return;
        RefreshDocument();
        Status.Text = changed == 0 ? "No starting items were changed." :
            $"Applied {changed} starting-item replacements in one undo step. Save the project or select Undo.";
    }
    private void RenameItem(int id,string current)
    {
        if(session is null)return;
        var dialog=new Window {Title="Rename item",Owner=this,Width=420,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var panel=new StackPanel {Margin=new Thickness(24)};
        var name=new TextBox {Text=current,Margin=new Thickness(0,4,0,10)};
        System.Windows.Automation.AutomationProperties.SetName(name,"Item name");
        var error=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,10)};
        var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,8,0)};
        var ok=new Button {Content="Rename",IsDefault=true,Style=(Style)FindResource("PrimaryButton")};
        ok.Click+=(_,_)=>{try{session.Rename(EditSession.Items,id,name.Text);dialog.DialogResult=true;}catch(EditException ex){error.Text=ex.Message;}};
        buttons.Children.Add(cancel);buttons.Children.Add(ok);
        panel.Children.Add(new TextBlock {Text="Name",Foreground=ThemePalette.Brush("Muted"),FontSize=13});panel.Children.Add(name);panel.Children.Add(error);panel.Children.Add(buttons);
        dialog.Content=panel;dialog.Loaded+=(_,_)=>{name.Focus();name.SelectAll();};
        if(dialog.ShowDialog()==true){RefreshDocument();Status.Text="Item renamed. Save the project to keep this change.";}
    }
    private string DescribeValue(TableField field,int value)
    {
        if(field.ClassReference) return session?.Disc.Classes.FirstOrDefault(k=>k.Id==value)?.Name??$"Class 0x{value:X2}";
        if(field.ItemReference) return value==0?"Empty":session?.Disc.ItemBytes.ContainsKey(value)==true?session.EditedItem(value).DisplayName:$"Item 0x{value:X3}";
        if(field.IsFlag) return value!=0?"Added":"Removed";
        return FieldCodec.Format(field,value);
    }
    private sealed record EditTarget(View Page,int Id,string Noun,Panel Host,Panel ViewPanel,Button EditButton,IReadOnlyList<EditSection> Sections,string? Warning);
    private void BeginEdit(object sender,RoutedEventArgs e)
    {
        if(ItemGrid.SelectedItem is not ItemRow row)return;
        OpenEditor(new(View.Items,row.Item.Id,"Item",EditorPanel,DetailFields,EditItemButton,
        [
            new("",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group.Length==0).ToList()),
            new("Bonuses while equipped",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group=="Bonuses").ToList()),
            new("Resistances",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group=="Resistances").ToList()),
            new("Special effect",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group=="Special effect").ToList()),
            new("Combat effects (experimental)",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group=="Combat effects (experimental)").ToList()),
            new("Stable",EditSession.StablePrices,session?.Disc.StablePriceBytes.ContainsKey(row.Item.Id)==true?[StablePrices.Field]:[]),
            new("Atelier recipe",EditSession.Recipes,session?.Disc.RecipeBytes.ContainsKey(row.Item.Id)==true?RecipeData.Fields:[]),
            new("Effects",EditSession.Items,ItemEncoder.Fields.Where(f=>f.Group=="Effects").ToList()),
        ],"Effect flags can be combined. Special effect selects one effect with one amount; changing it replaces that selector. Experimental effects need testing in game. A Parry bonus is a % bonus; it doesn't give the skill."));
    }
    private void BeginCharacterEdit(object sender,RoutedEventArgs e)
    {
        if(CharacterGrid.SelectedItem is not CharacterRow row)return;
        OpenEditor(new(View.Characters,row.Character.Id,"Character",CharacterEditorPanel,CharacterFields,EditCharacterButton,
        [
            new("Starting record",EditSession.Characters,CoreCharacterFields.Record.Where(f=>f.Group.Length==0).ToList()),
            new("Horse",EditSession.Characters,CoreCharacterFields.Record.Where(f=>f.Group=="Horse").ToList()),
            new("Growth rates",EditSession.Growths,CoreCharacterFields.Growth.Where(f=>f.Group.Length==0).ToList()),
            new("Weapon levels",EditSession.Characters,CoreCharacterFields.Record.Where(f=>f.Group=="Weapon levels").ToList()),
            new("Weapon growth",EditSession.Growths,CoreCharacterFields.Growth.Where(f=>f.Group=="Weapon growth").ToList()),
            new("Personal skills",EditSession.Characters,CoreCharacterFields.Record.Where(f=>f.Group=="Personal skills").ToList()),
            new("Starting items",EditSession.Characters,CoreCharacterFields.Record.Where(f=>f.Group=="Starting items").ToList()),
            new("Equipped slots (experimental)", EditSession.Characters, CoreCharacterFields.Record.Where(f=>f.Group=="Equipped slots (experimental)").ToList()),
            new("Starting item flags (experimental)", EditSession.Characters, CoreCharacterFields.Record.Where(f=>f.Group=="Starting item flags (experimental)").ToList()),
            new("Learned skills (experimental)", EditSession.Growths, CoreCharacterFields.Growth.Where(f=>f.Group=="Learned skills (experimental)").ToList()),
            new("Bag contents",EditSession.Bags,session?.Disc.BagBytes.TryGetValue(row.Character.Id,out var bag)==true?BagData.EditableFor(BagData.Count(bag.Span)):[]),
            new("Partners",EditSession.Partners,session?.Disc.PartnerBytes.ContainsKey(row.Character.Id)==true?PartnerData.Editable:[]),
            new("Mercenary fee",EditSession.Mercenaries,session?.Disc.MercenaryBytes.ContainsKey(row.Character.Id)==true?MercenaryData.Fields:[]),
            new("Dish tastes",EditSession.Tastes,session?.Disc.TasteBytes.ContainsKey(row.Character.Id)==true?TasteData.Fields.Take(47).ToList():[]),
        ],"Changing class changes base stats, movement and weapon access. Weapon levels above the new class caps are kept. Learned skills, equipped slots and item flags still need testing in game on both discs."));
    }
    private void BeginClassEdit(object sender,RoutedEventArgs e)
    {
        if(ClassGrid.SelectedItem is not ClassRow row)return;
        string warning=row.StartingCharacters.Count>0
            ?$"Changes apply to every unit in this class, including enemies and {string.Join(", ",row.StartingCharacters)}."
            :"Changes apply to every unit in this class, including enemies.";
        OpenEditor(new(View.Classes,row.Class.Id,"Class",ClassEditorPanel,ClassFields,EditClassButton,
        [
            new("Base stats",EditSession.Classes,CoreClassFields.Fields.Where(f=>f.Group.Length==0).ToList()),
            new("Weapon level caps",EditSession.Classes,CoreClassFields.Fields.Where(f=>f.Group=="Weapon level caps").ToList()),
            new("Class growths (experimental)",EditSession.Classes,CoreClassFields.Fields.Where(f=>f.Group=="Class growths (experimental)").ToList()),
            new("Class skills",EditSession.Classes,CoreClassFields.Fields.Where(f=>f.Group=="Class skills").ToList()),
            new("Shield sizes",EditSession.Classes,CoreClassFields.Fields.Where(f=>f.Group=="Shield sizes").ToList()),
        ],warning+" To use a shield size, enable it here and set its weapon level cap above 0. Experimental class growth settings haven't been tested in game yet. Class mount and unit type can't be edited yet."));
    }
    private void BeginMovementEdit(object sender,RoutedEventArgs e)
    {
        if(MovementGrid.SelectedItem is not MovementRow row)return;
        string warning=row.ClassCount==0
            ?"No class uses this movement type yet. Give a class this type on the Classes page to use these costs."
            :$"Changes apply to every unit of these {row.ClassCount} classes, including enemies. Enter costs in movement points, such as 2 or 1.5, or × if the terrain can't be entered.";
        OpenEditor(new(View.Movement,row.Type.Id,"Movement type",MovementEditorPanel,MovementFields,EditMovementButton,
        [
            new("Cost per hex",EditSession.Terrain,TerrainData.Fields.Where(f=>f.Group.Length==0).ToList()),
            new("Walls and doors",EditSession.Terrain,TerrainData.Fields.Where(f=>f.Group=="Blocked").ToList()),
        ],warning));
    }
    private void OpenEditor(EditTarget target)
    {
        if(session is null || loading is not null)return;
        EndEdit();editing=target;editors.Clear();
        var outer=target.Host;outer.Children.Clear();
        var host=outer;
        editorError=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,8)};
        host.Children.Add(editorError);
        if(target.Warning is { } warning)
            host.Children.Add(new Border {Background=ThemePalette.Brush("WarningSurface"),BorderBrush=ThemePalette.Brush("WarningLine"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,10),
                Child=new TextBlock {Text=warning,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=ThemePalette.Brush("WarningInk")}});
        var copyWarning=new StackPanel();host.Children.Add(copyWarning);
        AddCopyWarning(copyWarning,target.Id,target.Sections.Select(s=>s.Table).Distinct().ToArray());
        StackPanel[]? characterPanels = null;
        if(target.Page==View.Characters)
        {
            characterPanels=BuildCharacterEditTabs();
            outer.Children.Add(characterEditTabs!);
        }
        foreach(var section in target.Sections.Where(s=>s.Fields.Count>0))
        {
            if(characterPanels is not null)
            {
                int tab=CharacterEditTab(section);
                host=characterPanels[tab];
                foreach(var field in section.Fields)characterFieldTabs[(section.Table,field.Key)]=tab;
            }
            if(section.Title.Length>0) host.Children.Add(new TextBlock {Text=section.Title,Style=(Style)FindResource("Caption"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,8)});
            if(section.Fields.Count>0 && section.Fields.All(f=>f.IsFlag))
            {
                var flags=new System.Windows.Controls.Primitives.UniformGrid {Columns=section.Fields.Max(f=>f.Label.Length)>16?1:2,Margin=new Thickness(0,0,0,8)};
                foreach(var field in section.Fields)
                {
                    var box=new CheckBox {Content=new TextBlock {Text=field.Label,TextWrapping=TextWrapping.Wrap},VerticalContentAlignment=VerticalAlignment.Top,IsChecked=session.Value(section.Table,target.Id,field.Key)!=0,Margin=new Thickness(0,0,6,6),FontSize=13};
                    System.Windows.Automation.AutomationProperties.SetName(box,$"{section.Title}: {field.Label}");
                    flags.Children.Add(box);editors.Add((section.Table,field,box,new TextBlock()));
                }
                host.Children.Add(flags);
                continue;
            }
            foreach(var field in section.Fields)
            {
                if(field.ItemReference || field.ClassReference)
                {
                    host.Children.Add(new TextBlock {Text=field.Label,Foreground=ThemePalette.Brush("Muted"),FontSize=13,Margin=new Thickness(0,0,0,4)});
                    var options=field.ClassReference?ClassChoices():ItemChoices();
                    int chosen=session.Value(section.Table,target.Id,field.Key);
                    if(!options.Any(c=>c.Value==chosen)) options.Add(new(chosen,field.ClassReference?$"Class 0x{chosen:X2}":$"Item 0x{chosen:X3}"));
                    var picker=new ComboBox {ItemsSource=options,DisplayMemberPath="Text",SelectedValuePath="Value",IsTextSearchEnabled=true,Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,0,0,8)};
                    picker.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                    picker.SelectedValue=session.Value(section.Table,target.Id,field.Key);
                    System.Windows.Automation.AutomationProperties.SetName(picker,$"{section.Title}: {field.Label}");
                    host.Children.Add(WithChoiceSearch(picker, options, field.Label, field.ItemReference));
                    var pickerError=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,-4,0,8),Visibility=Visibility.Collapsed};
                    host.Children.Add(pickerError);editors.Add((section.Table,field,picker,pickerError));
                    if(CopyNote(section.Table,target.Id,field) is { } pickerNote)host.Children.Add(pickerNote);
                    continue;
                }
                var grid=new Grid {Margin=new Thickness(0,0,0,8)};grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(72)});
                grid.Children.Add(new TextBlock {Text=field.Label,Foreground=ThemePalette.Brush("Muted"),FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
                int current=session.Value(section.Table,target.Id,field.Key);
                Control input;
                if(field.Choices is { } choices)
                {
                    var combo=new ComboBox {Padding=new Thickness(6,4,6,4),DisplayMemberPath="Text",SelectedValuePath="Value",
                        ItemsSource=choices.Select((text,i)=>new Choice(field.ChoiceValue(i),text)).Concat(field.ChoiceIndex(current)<0?[new Choice(current,FieldCodec.Format(field,current))]:[]).ToList()};
                    combo.SelectedValue=current;input=combo;
                    if(choices.Any(c=>c.Length>4))
                    {
                        host.Children.Add(new TextBlock {Text=field.Label,Foreground=ThemePalette.Brush("Muted"),FontSize=13,Margin=new Thickness(0,0,0,4)});
                        combo.Margin=new Thickness(0,0,0,8);combo.ToolTip=null;
                        System.Windows.Automation.AutomationProperties.SetName(combo,section.Title.Length>0?$"{section.Title}: {field.Label}":field.Label);
                        host.Children.Add(combo);
                        var wideError=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,-4,0,8),Visibility=Visibility.Collapsed};
                        host.Children.Add(wideError);editors.Add((section.Table,field,combo,wideError));
                        if(CopyNote(section.Table,target.Id,field) is { } wideNote)host.Children.Add(wideNote);
                        continue;
                    }
                }
                else input=new TextBox {Text=FieldCodec.Format(field,current),Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right};
                System.Windows.Automation.AutomationProperties.SetName(input,section.Title.Length>0?$"{section.Title}: {field.Label}":field.Label);
                input.ToolTip=FieldCodec.RangeText(field);
                Grid.SetColumn(input,1);grid.Children.Add(input);host.Children.Add(grid);
                var fieldError=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,-4,0,8),Visibility=Visibility.Collapsed};
                host.Children.Add(fieldError);editors.Add((section.Table,field,input,fieldError));
                if(CopyNote(section.Table,target.Id,field) is { } fieldNote)host.Children.Add(fieldNote);
            }
        }
        StackPanel Buttons(bool primary)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=primary?new Thickness(0,4,0,0):new Thickness(0,0,0,10)};
            var cancel=new Button {Content="Cancel",Style=(Style)FindResource("SmallButton"),IsCancel=primary};cancel.Click+=(_,_)=>{EndEdit();Status.Text="Edit canceled.";};
            var apply=new Button {Content="Apply",Style=(Style)FindResource("SmallButton"),IsDefault=primary,Background=ThemePalette.Brush("ActionFill"),Foreground=ThemePalette.Brush("ActionInk"),BorderBrush=ThemePalette.Brush("ActionFill")};apply.Click+=ApplyEdit;
            row.Children.Add(cancel);row.Children.Add(apply);return row;
        }
        if(characterPanels is not null)
        {
            foreach(var panel in characterPanels.Where(p=>p.Children.Count==0))
                panel.Children.Add(new TextBlock {Text="No fields to edit for this character.",TextWrapping=TextWrapping.Wrap});
        }
        if(characterPanels is null)
        {
            if(editors.Count>12) outer.Children.Insert(1,Buttons(false));
            outer.Children.Add(Buttons(true));
        }
        target.ViewPanel.Visibility=Visibility.Collapsed;outer.Visibility=Visibility.Visible;target.EditButton.Visibility=Visibility.Collapsed;
        if(characterPanels is null && editors.Select(x=>x.Input).OfType<TextBox>().FirstOrDefault() is { } first){first.Focus();first.SelectAll();}
    }
    private void CancelCharacterEdit(object sender, RoutedEventArgs e)
    {
        if (editing?.Page != View.Characters) return;
        EndEdit();
        Status.Text = "Edit canceled.";
    }

    private void ApplyEdit(object sender,RoutedEventArgs e)
    {
        if(session is null || editing is null || editorError is null)return;
        var edits=new List<FieldEdit>();
        editorError.Text="";
        foreach(var row in editors){row.Error.Text="";row.Error.Visibility=Visibility.Collapsed;}
        foreach(var (table,field,input,fieldError) in editors)
        {
            int value;
            if(input is CheckBox box) value=box.IsChecked==true?1:0;
            else if(input is ComboBox combo)
            {
                if(combo.SelectedValue is not int chosen){ShowCharacterField(table,field.Key);fieldError.Text=$"Choose a value for {field.Label}.";fieldError.Visibility=Visibility.Visible;fieldError.BringIntoView();return;}
                value=chosen;
            }
            else if(!FieldCodec.TryParse(field,((TextBox)input).Text,out value,out string error))
            {
                ShowCharacterField(table,field.Key);
                fieldError.Text=error;fieldError.Visibility=Visibility.Visible;
                input.Focus();((TextBox)input).SelectAll();fieldError.BringIntoView();return;
            }
            // An unchanged percentage keeps its stored value, including an odd one.
            if(field.StoredDoubled)value=MindGrowth.Stored(MindGrowth.Percent(value),session.Value(table,editing.Id,field.Key));
            edits.Add(new(table,editing.Id,field.Key,value));
        }
        if(editing.Page==View.Events && edits.Count==1 && ScriptFitProblem(edits[0].Id,edits[0].Value) is { } tooLarge){editorError.Text=tooLarge;editorError.BringIntoView();return;}
        if(editing.Page==View.Events && edits.Count==1 && ScriptValues.Split(edits[0].Id) is var (scriptEvent,place) && session.HasScript(scriptEvent))
        {
            try
            {
                bool changedScript=session.SetScript(scriptEvent,ScriptValues.Apply(session.EventScript(scriptEvent)!,new Dictionary<int,int>{[place]=edits[0].Value}));
                EndEdit();RefreshDocument();
                Status.Text=changedScript?"Number updated. Save the project to keep your changes.":"No values were changed.";
            }
            catch(EditException ex){editorError.Text=ex.Message;editorError.BringIntoView();}
            return;
        }
        try
        {
            bool changed=session.Apply(edits);string noun=editing.Noun;
            EndEdit();RefreshDocument();
            Status.Text=changed?$"{noun} updated. Save the project to keep your changes.":"No values were changed.";
        }
        catch(EditException ex){editorError.Text=ex.Message;editorError.BringIntoView();}
    }
    private void EndEdit()
    {
        if(editing is { } target)
        {
            editing=null;editors.Clear();characterEditTabs=null;characterFieldTabs.Clear();target.Host.Children.Clear();target.Host.Visibility=Visibility.Collapsed;target.ViewPanel.Visibility=Visibility.Visible;
            if(target.Page==View.Maps)MapsPage.RefreshSelectedUnit();
        }
        UpdateEditButtons();
    }
    private void UpdateEditButtons()
    {
        if(EditItemButton is null || EditCharacterButton is null || EditClassButton is null || EditMovementButton is null || EditTerrainButton is null)return;
        bool can=session is not null && editing is null;
        NewItemButton.Visibility=session is not null?Visibility.Visible:Visibility.Collapsed;NewItemButton.IsEnabled=can && loading is null;
        EditItemButton.Visibility=can && ItemGrid.SelectedItem is ItemRow?Visibility.Visible:Visibility.Collapsed;
        EditCharacterButton.Visibility=can && CharacterGrid.SelectedItem is CharacterRow?Visibility.Visible:Visibility.Collapsed;
        EditArmyUnitButton.Visibility=can && ArmyGrid.SelectedItem is ArmyUnitRow?Visibility.Visible:Visibility.Collapsed;
        MapsPage.SetEditAvailability(can);
        EditFurnitureButton.Visibility=can && FurnitureGrid.SelectedItem is FurnitureRow?Visibility.Visible:Visibility.Collapsed;
        EditDishButton.Visibility=can && DishGrid.SelectedItem is DishRow?Visibility.Visible:Visibility.Collapsed;
        EditScriptNumberButton.Visibility=can && ScriptNumberList.SelectedValue is int?Visibility.Visible:Visibility.Collapsed;
        EditClassButton.Visibility=can && ClassGrid.SelectedItem is ClassRow?Visibility.Visible:Visibility.Collapsed;
        EditMovementButton.Visibility=can && MovementGrid.SelectedItem is MovementRow?Visibility.Visible:Visibility.Collapsed;
        EditTerrainButton.Visibility=can && TerrainGrid.SelectedItem is TerrainKindRow?Visibility.Visible:Visibility.Collapsed;
    }
    private void BuildMechanics()
    {
        MechanicsList.Children.Clear();
        MechanicsList.Children.Add(new Border {Background=ThemePalette.Brush("HelpSurface"),CornerRadius=new CornerRadius(5),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,16),
            Child=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=20,
                Text="How the original game works things out. Click a setting to edit it, or open the Formula calculator to compare the original with your project. Technical notes show where each entry comes from."}});
        foreach(var section in Mechanics.All.GroupBy(m=>m.Section))
        {
            MechanicsList.Children.Add(new TextBlock {Text=section.Key,FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,10)});
            foreach(var m in section)
            {
                var card=new StackPanel();
                MechanicsList.Children.Add(new Border {Background=ThemePalette.Brush("Surface"),BorderBrush=ThemePalette.Brush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(18,14,18,14),Margin=new Thickness(0,0,0,10),Child=card});
                var head=new DockPanel();
                var (bg,fg)=m.Status switch
                {
                    MechanicStatus.Confirmed=>(ThemePalette.Brush("SelectedSurface"),ThemePalette.Brush("SelectedInk")),
                    MechanicStatus.Located=>(ThemePalette.Brush("WarningSurface"),ThemePalette.Brush("WarningInk")),
                    _=>(ThemePalette.Brush("InsetSurface"),ThemePalette.Brush("Muted")),
                };
                var chip=new Border {Background=bg,CornerRadius=new CornerRadius(10),Padding=new Thickness(9,2,9,3),VerticalAlignment=VerticalAlignment.Center,
                    Child=new TextBlock {Text=Mechanics.StatusText(m.Status),FontSize=11,Foreground=fg}};
                DockPanel.SetDock(chip,Dock.Right);head.Children.Add(chip);
                head.Children.Add(new TextBlock {Text=m.Name,FontSize=16,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
                card.Children.Add(head);
                card.Children.Add(new TextBlock {Text="Original behavior",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,0)});
                card.Children.Add(new Border {Background=ThemePalette.Brush("InsetSurface"),CornerRadius=new CornerRadius(4),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,8,0,8),
                    Child=new TextBlock {Text=m.Formula,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),FontSize=13}});
                card.Children.Add(new TextBlock {Text=m.Explanation,TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),FontSize=13,LineHeight=20});
                if(m.Changes.Count>0)
                {
                    var links=new WrapPanel {Margin=new Thickness(0,10,0,0)};
                    links.Children.Add(new TextBlock {Text="Edit settings:",FontSize=12,Foreground=ThemePalette.Brush("Muted"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,4)});
                    foreach(var link in m.Changes)
                    {
                        var b=new Button {Content=link.Label,Style=(Style)FindResource("SmallButton"),Margin=new Thickness(0,0,6,4)};
                        if (link.RuleId is int ruleId)
                        {
                            var evidence = MechanicVerification.ForRule(ruleId);
                            b.ToolTip = evidence.Description;
                            System.Windows.Automation.AutomationProperties.SetHelpText(b, evidence.Description);
                        }
                        b.Click+=(_,_)=>
                        {
                            if(primary?.Supported!=true){Notify("Open a supported disc first to edit these values.");return;}
                            if (editing is not null) { Status.Text = "Apply or cancel the current edit first."; return; }
                            if (link.RuleId is int id) { OpenLinkedRule(id); return; }
                            view=link.Page switch { "items"=>View.Items, "characters"=>View.Characters, "classes"=>View.Classes, "movement"=>View.Movement, "terrain"=>View.Terrain, "skills"=>View.Skills, "furniture"=>View.Furniture, "live"=>View.Live, _=>View.Rules };
                            UpdatePage();
                        };
                        if (link.RuleId is int linkedRule && MechanicVerification.ForRule(linkedRule) is var verification)
                        {
                            var group = new StackPanel { Margin = new Thickness(0,0,6,4) };
                            group.Children.Add(b);
                            group.Children.Add(new TextBlock { Text = verification.Description, TextWrapping = TextWrapping.Wrap, MaxWidth = 240, FontSize = 11, Foreground = ThemePalette.Brush("Muted") });
                            links.Children.Add(group);
                        }
                        else links.Children.Add(b);
                    }
                    card.Children.Add(links);
                }
                if(m.NotYetEditable is { } note)
                    card.Children.Add(new TextBlock {Text=note,TextWrapping=TextWrapping.Wrap,FontSize=12,FontStyle=FontStyles.Italic,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,8,0,0)});
                card.Children.Add(new Expander {Header="Technical notes",Margin=new Thickness(0,8,0,0),Content=new TextBlock {Text=m.Source,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,6,0,4)}});
            }
            if(section.Key=="Movement") MechanicsList.Children.Add(TerrainTable());
        }
    }
    private Border TerrainTable()
    {
        var grid=new Grid {Margin=new Thickness(0,4,0,0)};
        string[] head=["Terrain","Avoid %",..Mechanics.TerrainColumns];
        for(int c=0;c<head.Length;c++) grid.ColumnDefinitions.Add(new ColumnDefinition {Width=c==0?new GridLength(118):new GridLength(c==1?58:56)});
        void Cell(int r,int c,string text,bool bold=false,bool muted=false)
        {
            var t=new TextBlock {Text=text,FontSize=12,Padding=new Thickness(4,3,4,3),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,
                Foreground=muted?ThemePalette.Brush("Muted"):ThemePalette.Brush("Ink"),HorizontalAlignment=c>0?HorizontalAlignment.Center:HorizontalAlignment.Left};
            Grid.SetRow(t,r);Grid.SetColumn(t,c);grid.Children.Add(t);
        }
        grid.RowDefinitions.Add(new RowDefinition());
        for(int c=0;c<head.Length;c++) Cell(0,c,head[c],bold:true);
        int row=1;
        foreach(var t in Mechanics.Terrain)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            if(row%2==0){var band=new Border {Background=ThemePalette.Brush("AlternateRow")};Grid.SetRow(band,row);Grid.SetColumnSpan(band,head.Length);grid.Children.Add(band);}
            Cell(row,0,t.Note.Length>0?t.Terrain+" *":t.Terrain);Cell(row,1,t.Avoid.ToString());
            for(int i=0;i<t.Costs.Length;i++) Cell(row,2+i,t.Costs[i]?.ToString()??"×",muted:t.Costs[i] is null);
            row++;
        }
        var stack=new StackPanel();
        stack.Children.Add(new DockPanel {Children={new TextBlock {Text="Terrain costs by movement type",FontSize=16,FontWeight=FontWeights.SemiBold}}});
        stack.Children.Add(new TextBlock {Text="Movement points each hex costs, as published by players; × means the terrain can't be entered. Avoid % is the terrain's avoid bonus. The game's own table matches these costs and can be edited on the Movement page.",
            TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,4,0,8)});
        stack.Children.Add(new ScrollViewer {Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
        foreach(var t in Mechanics.Terrain.Where(t=>t.Note.Length>0))
            stack.Children.Add(new TextBlock {Text=$"* {t.Terrain}: {t.Note}",FontSize=12,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,2,0,0),TextWrapping=TextWrapping.Wrap});
        stack.Children.Add(new TextBlock {Text="Source: gamekouryaku.com, Berwick Saga terrain list",FontSize=11,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,6,0,0)});
        return new Border {Background=ThemePalette.Brush("Surface"),BorderBrush=ThemePalette.Brush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(18,14,18,14),Margin=new Thickness(0,0,0,10),Child=stack};
    }
    private void BuildRules(IReadOnlyList<CharacterRecord> characters,IReadOnlyList<ClassRecord> classes)
    {
        RulesList.Children.Clear();SkillsList.Children.Clear();ruleTargets.Clear();
        SkillsSearchBar.Children.Clear();RulesSearchBar.Children.Clear();
        if(primary is null || !primary.Supported)return;
        BuildSkillBrowser(characters,classes);
        var intro=new Border {Background=ThemePalette.Brush("HelpSurface"),CornerRadius=new CornerRadius(5),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,16),
            Child=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=20,
                Text="Rules change how the game plays for every unit, enemies included. They're written into the game when you export. Try experimental rules on a spare ISO first."}};
        RulesList.Children.Add(intro);
        var formulas=new Button {Content="Formula calculator",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,4,12,4),Margin=new Thickness(0,0,0,16),
            ToolTip="Compare original and project calculations. Editable terms are linked to their rule controls."};
        formulas.Click+=(_,_)=>{ if(session is not null) { var dialog=new FormulaWindow(session){Owner=this}; dialog.ShowDialog(); if(dialog.SelectedRule is int id) OpenLinkedRule(id); } };
        RulesList.Children.Add(formulas);
        var shownGroups=new HashSet<string>();
        foreach(var rule in GameRules.All.Where(r=>r.EditorVisible && r.Section.Length==0))
        {
            if(rule.Group.Length>0){if(shownGroups.Add(rule.Group))BuildRuleGroup(rule.Group,RulesList);continue;}
            var card=new StackPanel();
            var border=new Border {Background=ThemePalette.Brush("Surface"),BorderBrush=ThemePalette.Brush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(18,16,18,16),Margin=new Thickness(0,0,0,12),Child=card};
            RulesList.Children.Add(border);
            ruleTargets[rule.Id]=border;
            if(rule.ExperimentalEditor) card.Children.Add(new TextBlock {Text="Experimental: found in the game's code but not tested in play yet.",TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("WarningInk"),FontSize=12});
            card.Children.Add(new TextBlock {Text=rule.Name,FontSize=17,FontWeight=FontWeights.SemiBold});
            card.Children.Add(new TextBlock {Text=rule.Description,TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),FontSize=13,LineHeight=20,Margin=new Thickness(0,6,0,12)});
            if(session is null || !session.IsRuleAvailable(rule.Id))
            {
                card.Children.Add(new TextBlock {Text="Not available for this disc. Its game code is different here, so this rule is left alone.",TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=ThemePalette.Brush("WarningInk")});
                continue;
            }
            int current=session.Value(EditSession.Rules,rule.Id,rule.Key), original=session.OriginalValue(EditSession.Rules,rule.Id,rule.Key);
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            card.Children.Add(row);
            var error=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),FontSize=12,Margin=new Thickness(0,8,0,0),TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed};
            error.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Text"){Source=error,Converter=new TextVisibility()});
            void Set(int value)
            {
                if(loading is not null)return;
                try
                {
                    if(session.Apply(EditSession.Rules,rule.Id,new Dictionary<string,int>{[rule.Key]=value}))
                    {RefreshDocument();Status.Text=$"{rule.Name} set to {rule.Describe(value)}. Save the project to keep this change.";}
                }
                catch(EditException ex){error.Text=ex.Message;}
            }
            if(rule.Kind==RuleKind.Pair)
            {
                TextBox Box(int v,string name){var b=new TextBox {Width=48,Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right,Text=v.ToString()};System.Windows.Automation.AutomationProperties.SetName(b,name);return b;}
                var first=Box(GameRules.RangeLow(current),rule.PairLabels[0]);var second=Box(GameRules.RangeHigh(current),rule.PairLabels[1]);
                var applyPair=new Button {Content="Apply",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0)};
                int most=GameRules.RangeLow(rule.Max);
                void ApplyPair()
                {
                    if(!int.TryParse(first.Text.Trim(),out int a) || !int.TryParse(second.Text.Trim(),out int b) || a<0 || b<0 || a>most || b>most){error.Text=$"Enter two whole numbers from 0 to {most}.";return;}
                    error.Text="";Set(GameRules.RangeSetting(a,b));
                }
                applyPair.Click+=(_,_)=>ApplyPair();
                first.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyPair();e.Handled=true;}};second.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyPair();e.Handled=true;}};
                TextBlock Label(string t)=>new TextBlock {Text=t,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0),FontSize=12};
                var pairPanel=new WrapPanel();
                pairPanel.Children.Add(Label(rule.PairLabels[0]));pairPanel.Children.Add(first);
                var secondLabel=Label(rule.PairLabels[1]);secondLabel.Margin=new Thickness(12,0,6,0);pairPanel.Children.Add(secondLabel);pairPanel.Children.Add(second);pairPanel.Children.Add(applyPair);
                row.Children.Add(pairPanel);
            }
            else if(rule.Kind==RuleKind.Range)
            {
                TextBox Box(int v,string name){var b=new TextBox {Width=56,Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right,Text=v.ToString()};System.Windows.Automation.AutomationProperties.SetName(b,name);return b;}
                var low=Box(GameRules.RangeLow(current),$"{rule.Name} low");var high=Box(GameRules.RangeHigh(current),$"{rule.Name} high");
                var applyRange=new Button {Content="Apply",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0)};
                void ApplyRange()
                {
                    if(!int.TryParse(low.Text.Trim(),out int a) || !int.TryParse(high.Text.Trim(),out int b) || a<0 || b>99 || a>b){error.Text="Enter two whole numbers from 0 to 99, the first no higher than the second.";return;}
                    error.Text="";Set(GameRules.RangeSetting(a,b));
                }
                applyRange.Click+=(_,_)=>ApplyRange();
                low.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyRange();e.Handled=true;}};high.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyRange();e.Handled=true;}};
                row.Children.Add(low);row.Children.Add(new TextBlock {Text="to",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0)});row.Children.Add(high);row.Children.Add(applyRange);
            }
            else if(rule.Kind==RuleKind.Limit)
            {
                var limit=new TextBox {Width=70,Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right,Text=current.ToString()};
                var applyLimit=new Button {Content="Apply",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0)};
                System.Windows.Automation.AutomationProperties.SetName(limit,rule.Name);
                void ApplyLimit()
                {
                    if(!int.TryParse(limit.Text.Trim(),out int n) || n<rule.Min || n>rule.Max){error.Text=$"Enter a whole number from {rule.Min} to {rule.Max}.";return;}
                    error.Text="";Set(n);
                }
                applyLimit.Click+=(_,_)=>ApplyLimit();
                limit.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyLimit();e.Handled=true;}};
                row.Children.Add(limit);row.Children.Add(applyLimit);
                row.Children.Add(new TextBlock {Text=$"Allowed: {rule.Min} to {rule.Max}",Foreground=ThemePalette.Brush("Muted"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});
            }
            else if(rule.Choices is { } choices)
            {
                var combo=new ComboBox {Width=180,Padding=new Thickness(8,5,8,5),ItemsSource=choices,SelectedIndex=current};
                System.Windows.Automation.AutomationProperties.SetName(combo,rule.Name);
                combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0 && combo.SelectedIndex!=current)Set(combo.SelectedIndex);};
                row.Children.Add(combo);
            }
            else
            {
                var mode=new ComboBox {Width=180,Padding=new Thickness(8,5,8,5),ItemsSource=new[]{"Normal","Fixed amount"},SelectedIndex=current==0?0:1};
                var amount=new TextBox {Width=70,Margin=new Thickness(10,0,0,0),Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right,Text=current==0?"100":current.ToString(),IsEnabled=current!=0};
                var apply=new Button {Content="Apply",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0),IsEnabled=current!=0};
                System.Windows.Automation.AutomationProperties.SetName(mode,rule.Name);System.Windows.Automation.AutomationProperties.SetName(amount,$"{rule.Name} amount");
                void ApplyAmount()
                {
                    if(!int.TryParse(amount.Text.Trim(),out int n) || n<1 || n>rule.Max){error.Text=$"Enter a whole number from 1 to {rule.Max}.";return;}
                    error.Text="";Set(n);
                }
                mode.SelectionChanged+=(_,_)=>
                {
                    bool fixedAmount=mode.SelectedIndex==1;amount.IsEnabled=fixedAmount;apply.IsEnabled=fixedAmount;
                    if(!fixedAmount && current!=0)Set(0); else if(fixedAmount && current==0)ApplyAmount();
                };
                apply.Click+=(_,_)=>ApplyAmount();
                amount.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyAmount();e.Handled=true;}};
                row.Children.Add(mode);row.Children.Add(amount);row.Children.Add(apply);
            }
            card.Children.Add(new TextBlock {Text=rule.DescribeComparison(original,current),TextWrapping=TextWrapping.Wrap,
                FontSize=12,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,8,0,0)});
            card.Children.Add(error);
            if(current!=original)
            {
                var changed=new DockPanel {Margin=new Thickness(0,10,0,0)};
                var restore=new Button {Content="Restore original",Style=(Style)FindResource("SmallButton")};
                restore.Click+=(_,_)=>{if(loading is not null)return;session.Revert(EditSession.Rules,rule.Id);RefreshDocument();Status.Text=$"{rule.Name} restored. Save the project to keep this change.";};
                DockPanel.SetDock(restore,Dock.Right);changed.Children.Add(restore);
                changed.Children.Add(new TextBlock {Text=$"Changed in this project: {rule.Describe(original)} → {rule.Describe(current)}",Foreground=ThemePalette.Brush("Accent"),FontSize=13,VerticalAlignment=VerticalAlignment.Center});
                card.Children.Add(changed);
            }
        }
        var ruleCards=GameRules.All.Where(r=>r.EditorVisible && r.Section.Length==0 && ruleTargets.ContainsKey(r.Id))
            .GroupBy(r=>ruleTargets[r.Id])
            .Select(g=>(Card:(UIElement)g.Key,Text:string.Join(" ",g.Select(r=>$"{r.Name} {r.Short} {r.Group} {r.Description} {(GameRules.GroupDescriptions.TryGetValue(r.Group,out var d)?d:"")}"))))
            .ToList();
        ruleSearchBox=BuildCardSearch(RulesSearchBar,RulesScroll,ruleCards,"Search rules",ruleSearch,value=>ruleSearch=value);
    }
    private TextBox BuildCardSearch(Panel toolbar,ScrollViewer scroll,IReadOnlyList<(UIElement Card,string Text)> cards,string name,string initial,Action<string> store)
    {
        var row=new DockPanel {LastChildFill=true};
        var count=new TextBlock {VerticalAlignment=VerticalAlignment.Center,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(12,0,0,0)};
        DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);
        var clear=new Button {Content="Clear",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0)};
        DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);
        var search=new TextBox {Text=initial,Padding=new Thickness(8,6,8,6),ToolTip=$"{name} (Ctrl+F)"};
        System.Windows.Automation.AutomationProperties.SetName(search,name);
        var hint=new TextBlock {Text=name,IsHitTestVisible=false,Foreground=ThemePalette.Brush("Muted"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(11,0,0,0)};
        var field=new Grid();field.Children.Add(search);field.Children.Add(hint);row.Children.Add(field);toolbar.Children.Add(row);
        void Filter(bool goToTop)
        {
            var query=search.Text.Trim();store(query);
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            clear.IsEnabled=search.Text.Length>0;
            int shown=0;
            foreach(var (card,text) in cards)
            {
                bool match=query.Length==0 || text.Contains(query,StringComparison.OrdinalIgnoreCase);
                card.Visibility=match?Visibility.Visible:Visibility.Collapsed;
                if(match)shown++;
            }
            count.Text=$"{shown} of {cards.Count}";
            if(goToTop)scroll.ScrollToTop();
        }
        search.TextChanged+=(_,_)=>Filter(true);
        clear.Click+=(_,_)=>{search.Clear();search.Focus();};
        Filter(false);
        return search;
    }
    private void OpenLinkedRule(int id)
    {
        if (editing is not null) { Status.Text = "Apply or cancel the current edit first."; return; }
        var rule = GameRules.ById(id);
        if (rule.Section == GameRules.SkillsSection)
        {
            if (!SelectSkillForRule(rule.Group)) { Status.Text = "This rule isn't exposed on this disc."; return; }
            view = View.Skills;
        }
        else
        {
            if (!ruleTargets.ContainsKey(id)) { Status.Text = "This rule isn't exposed on this disc."; return; }
            view = View.Rules;
            lastRuleKey = id.ToString();
            if (ruleSearch.Length > 0) ruleSearchBox?.Clear();
        }
        UpdatePage();
        if (ruleTargets.TryGetValue(id, out var destination)) { UpdateLayout(); destination.BringIntoView(); }
        RememberLocation(CaptureLocation(view));
    }
    private string skillSearch="",ruleSearch="";
    private TextBox? skillSearchBox,ruleSearchBox;
    private readonly Dictionary<int,FrameworkElement> ruleTargets=new();
    private void BuildRuleGroup(string group,Panel target,SkillInfo? info=null,int? onlyRule=null,string holders="")
    {
        var rules=GameRules.All.Where(r=>r.EditorVisible && r.Group==group && (onlyRule is null || r.Id==onlyRule)).ToList();
        var card=new StackPanel();
        var border=new Border {Background=ThemePalette.Brush("Surface"),BorderBrush=ThemePalette.Brush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(18,16,18,16),Margin=new Thickness(0,0,0,12),Child=card};
        target.Children.Add(border);
        if(target==RulesList || target==SkillsList) foreach(var r in rules) ruleTargets[r.Id]=border;
        card.Children.Add(new TextBlock {Text=onlyRule is null?group:"Effect value",FontSize=17,FontWeight=FontWeights.SemiBold});
        if(info is not null)
        {
            card.Children.Add(new TextBlock {Text=info.Kind,Foreground=ThemePalette.Brush("Muted"),FontSize=12,Margin=new Thickness(0,3,0,6)});
            card.Children.Add(new TextBlock {Text=info.Summary,TextWrapping=TextWrapping.Wrap,FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
            var details=new StackPanel {Margin=new Thickness(0,6,0,0)};
            if(info.Details.Length>0) details.Children.Add(new TextBlock {Text=info.Details,TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=20,Margin=new Thickness(0,0,0,6)});
            var technical=new StackPanel {Margin=new Thickness(0,6,0,0)};
            technical.Children.Add(new TextBlock {Text=info.Source,TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),FontSize=12,Margin=new Thickness(0,0,0,8)});
            if (GameTexts.VerifiedSkillExplanation(Array.IndexOf(CharacterDecoder.SkillBits,group),primary?.Edition.Contains("English",StringComparison.OrdinalIgnoreCase)==true) is { } textKey)
            {
                bool observed=SkillTextCatalog.FromPersonalBit(Array.IndexOf(CharacterDecoder.SkillBits,group))?.EnglishRuntimeObserved==true;
                var relatedText=new Button {Content="Description in the game",Style=(Style)FindResource("SmallButton"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8),ToolTip=observed?"Open the skill's description in the game text. Check any changes in game.":"Open the skill's description in the game text. It hasn't been checked on screen yet, so test any changes in game."};
                relatedText.Click+=(_,_)=>ShowRelatedText(textKey);
                details.Children.Add(relatedText);
            }
            if (GameTexts.VerifiedSkillVariant(Array.IndexOf(CharacterDecoder.SkillBits,group),2,primary?.Edition.Contains("English",StringComparison.OrdinalIgnoreCase)==true) is { } variantKey)
            {
                var variantText=new Button {Content="Sinon Stallion description",Style=(Style)FindResource("SmallButton"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8),ToolTip="Every unit riding this horse shares this description. Check changes in game."};
                variantText.Click+=(_,_)=>ShowRelatedText(variantKey);
                details.Children.Add(variantText);
            }
            if(holders.Length>0) card.Children.Add(new TextBlock {Text=holders,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=ThemePalette.Brush("Muted"),Margin=new Thickness(0,0,0,6)});
            var grants = SkillGrantBindings.ForSkill(group);
            if (grants.Count > 0)
            {
                AddText(technical, "Other ways to get this skill (can't be edited here):");
                foreach (var grant in grants)
                    AddText(technical, $"{grant.Source}: {grant.Scope} (code {grant.Code})");
            }
            card.Children.Add(new Expander {Header="Original behavior",Content=details,Margin=new Thickness(0,2,0,8)});
            card.Children.Add(new Expander {Header="Technical notes",Content=technical,Margin=new Thickness(0,2,0,8)});
            if(rules.Count==0)return;
        }
        if(onlyRule is null && GameRules.GroupDescriptions.TryGetValue(group,out var d) && d.Length>0)
            card.Children.Add(new TextBlock {Text=d,TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),FontSize=13,LineHeight=20,Margin=new Thickness(0,6,0,12)});
        if(session is null || rules.All(r=>!session.IsRuleAvailable(r.Id)))
        {
            card.Children.Add(new TextBlock {Text="Not available for this disc. Its game code is different here, so these settings are left alone.",TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=ThemePalette.Brush("WarningInk")});
            return;
        }
        var wrap=new WrapPanel();card.Children.Add(wrap);
        var fieldWidths = new List<(StackPanel Cell, Control Box, double CellWidth, double BoxWidth)>();
        wrap.SizeChanged += (_, _) =>
        {
            if (wrap.ActualWidth <= 12) return;
            double available = wrap.ActualWidth - 12;
            foreach (var field in fieldWidths)
            {
                field.Cell.Width = Math.Min(available, field.CellWidth);
                field.Box.Width = Math.Min(field.Cell.Width, field.BoxWidth);
            }
        };
        var boxes=new List<(GameRule Rule,Control Box,int Current)>();
        foreach(var r in rules)
        {
            if(!session.IsRuleAvailable(r.Id))
            {
                card.Children.Add(new TextBlock {Text=$"{r.Short}: not available for this disc (its game code is different).",TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("WarningInk"),FontSize=12});
                continue;
            }
            int current=session.Value(EditSession.Rules,r.Id,r.Key);
            bool wide=r.Choices?.Any(c=>c.Length>10)==true;
            var cell=new StackPanel {Width=wide?220:174,Margin=new Thickness(0,0,12,12)};
            var label=new TextBlock {Text=r.Short+(r.ExperimentalEditor?" (experimental)":""),FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
            if(r.Swatch.Length>0)
            {
                var dot=new System.Windows.Shapes.Ellipse {Width=10,Height=10,Fill=new SolidColorBrush((Color)ColorConverter.ConvertFromString(r.Swatch)),Stroke=ThemePalette.Brush("Line"),Margin=new Thickness(0,3,6,0),VerticalAlignment=VerticalAlignment.Top};
                var head=new DockPanel();DockPanel.SetDock(dot,Dock.Left);head.Children.Add(dot);head.Children.Add(label);cell.Children.Add(head);
            }
            else cell.Children.Add(label);
            Control box=r.Choices is { } choices
                ?new ComboBox {Width=wide?208:162,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(8,4,8,4),ItemsSource=choices,SelectedIndex=current-r.Min}
                :new TextBox {Width=70,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(6,4,6,4),HorizontalContentAlignment=HorizontalAlignment.Right,Text=current.ToString()};
            System.Windows.Automation.AutomationProperties.SetName(box,r.Name);
            cell.Children.Add(box);
            int original=session.OriginalValue(EditSession.Rules,r.Id,r.Key);
            cell.Children.Add(new TextBlock {Text=r.DescribeComparison(original,current),TextWrapping=TextWrapping.Wrap,
                FontSize=11,Foreground=current==original?ThemePalette.Brush("Muted"):ThemePalette.Brush("Accent"),Margin=new Thickness(0,3,0,0)});
            wrap.Children.Add(cell);boxes.Add((r,box,current));
            fieldWidths.Add((cell, box, cell.Width, box.Width));
        }
        var error=new TextBlock {Foreground=ThemePalette.Brush("ErrorInk"),FontSize=12,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap};
        void ApplyGroup()
        {
            if(loading is not null)return;
            var edits=new List<FieldEdit>();
            foreach(var (r,box,current) in boxes)
            {
                int n;
                if(box is ComboBox combo) {if(combo.SelectedIndex<0){error.Text=$"{r.Short}: select a value.";return;} n=combo.SelectedIndex+r.Min;}
                else if(!int.TryParse(((TextBox)box).Text.Trim(),out n) || n<r.Min || n>r.Max){error.Text=$"{r.Short}: enter a whole number from {r.Min} to {r.Max}.";box.Focus();return;}
                if(n!=current) edits.Add(new(EditSession.Rules,r.Id,r.Key,n));
            }
            error.Text="";
            if(edits.Count==0)return;
            try{if(session.Apply(edits)){RefreshDocument();Status.Text=$"{group} updated. Save the project to keep this change.";}}
            catch(EditException ex){error.Text=ex.Message;}
        }
        foreach(var (_,box,_) in boxes.Where(b=>b.Box is TextBox)) box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyGroup();e.Handled=true;}};
        var buttons=new WrapPanel();
        var apply=new Button {Content="Apply",Style=(Style)FindResource("SmallButton")};apply.Click+=(_,_)=>ApplyGroup();
        buttons.Children.Add(apply);
        var edited=rules.Where(r=>session.IsEdited(EditSession.Rules,r.Id)).ToList();
        if(edited.Count>0)
        {
            var restore=new Button {Content="Restore original",Style=(Style)FindResource("SmallButton"),Margin=new Thickness(8,0,0,0)};
            restore.Click+=(_,_)=>{if(loading is not null)return;session.Revert(edited.Select(r=>(EditSession.Rules,r.Id)).ToArray());RefreshDocument();Status.Text=$"{group} restored. Save the project to keep this change.";};
            buttons.Children.Add(restore);
            buttons.Children.Add(new TextBlock {Text=edited.Count==1?"1 value changed in this project":$"{edited.Count} values changed in this project",Foreground=ThemePalette.Brush("Accent"),FontSize=13,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});
        }
        card.Children.Add(buttons);card.Children.Add(error);
    }
    private void AddChangeList(Panel panel,Func<FieldChange,bool> belongs,Action restore)
    {
        if(session is null)return;
        var changes=session.Changes.Where(belongs).ToList();
        if(changes.Count==0)return;
        AddSection(panel,"Changed in this project");
        foreach(var c in changes)
        {
            var field=session.Table(c.Table).Field(c.Field);
            string label=field.Group switch
            {
                "Weapon levels"=>$"{field.Label} level", "Weapon growth"=>$"{field.Label} growth", "Weapon level caps"=>$"{field.Label} cap",
                "Personal skills" or "Class skills"=>field.Label, "Starting items"=>$"Starting item {field.Label.ToLowerInvariant()}", _=>field.Label
            };
            AddPair(panel,label,field.IsFlag?DescribeValue(field,c.Value):$"{DescribeValue(field,c.Original)} → {DescribeValue(field,c.Value)}");
        }
        var button=new Button {Content="Restore original values",Style=(Style)FindResource("SmallButton"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,0)};
        button.Click+=(_,_)=>{if(loading is not null)return;restore();RefreshDocument();Status.Text="Original values restored.";};
        panel.Children.Add(button);
    }
    private async void OnDrop(object sender,DragEventArgs e)
    {
        if(loading is not null || e.Data.GetData(DataFormats.FileDrop) is not string[] paths)return;
        if(paths.Length is <1 or >2 || paths.Any(p=>!Path.GetExtension(p).Equals(".iso",StringComparison.OrdinalIgnoreCase))) {Notify("Drop one ISO to open it, or two ISOs to compare them.");return;}
        if(!ConfirmDiscard())return;
        if(await LoadDisc(paths[0],false) && paths.Length==2 && primary?.Supported==true) await LoadDisc(paths[1],true);
    }
    private void OnKeyDown(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape && loading is not null){loading.Cancel();e.Handled=true;}
        if(e.Key==Key.F1 && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;ShowHelp(this,new());return;}
        if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;
        bool shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0, typing=Keyboard.FocusedElement is TextBox;
        if(e.Key==Key.S && session is not null){e.Handled=true;SaveProjectFile(shift);return;}
        if(!typing && (e.Key==Key.Y || (e.Key==Key.Z && shift))){e.Handled=true;RedoEdit(this,new());return;}
        if(!typing && e.Key==Key.Z){e.Handled=true;UndoEdit(this,new());return;}
        if(e.Key==Key.N && session is not null && editing is null && view==View.Items){e.Handled=true;NewItem(this,new());return;}
        if(e.Key==Key.E && session is not null && editing is null)
        {
            e.Handled=true;
            if(view==View.Items)BeginEdit(this,new());else if(view==View.Characters)BeginCharacterEdit(this,new());else if(view==View.Armies)BeginArmyUnitEdit(this,new());else if(view==View.Furniture)BeginFurnitureEdit(this,new());else if(view==View.Maps)MapsPage.BeginUnitEdit();else if(view==View.Dishes)BeginDishEdit(this,new());else if(view==View.Events)BeginScriptNumberEdit(this,new());else if(view==View.Classes)BeginClassEdit(this,new());else if(view==View.Movement)BeginMovementEdit(this,new());else if(view==View.Terrain)BeginTerrainEdit(this,new());
            return;
        }
        if(e.Key==Key.B && shift){e.Handled=true;OpenBulkEdit(this,new());return;}
        if(e.Key==Key.P && shift){e.Handled=true;OpenIsoPatches(this,new());return;}
        if(e.Key==Key.O){e.Handled=true;if((Keyboard.Modifiers&ModifierKeys.Shift)!=0)OpenComparison(this,new());else OpenPrimary(this,new());}
        if(e.Key==Key.F && shift && primary?.Supported==true){e.Handled=true;ShowRecordSearch(this,new());return;}
        if(e.Key==Key.F && primary?.Supported==true)
        {
            if(view is not (View.Characters or View.Classes or View.Armies or View.Skills or View.Rules))view=View.Items;
            UpdatePage();var box=view switch { View.Characters=>CharacterSearch, View.Classes=>ClassSearch, View.Armies=>ArmySearch, View.Skills=>skillSearchBox, View.Rules=>ruleSearchBox, _=>Search };box?.Focus();box?.SelectAll();e.Handled=true;
        }
    }
    private void ShowHelp(object sender,RoutedEventArgs e)
    {
        var content=new StackPanel {Margin=new Thickness(28)};
        content.Children.Add(new TextBlock {Text="Berwick Workshop",FontFamily=new FontFamily("Georgia"),FontSize=26,Margin=new Thickness(0,0,0,18)});
        foreach(var (title,text) in new[]{
            ("Opening a disc","Open an uncompressed ISO of the Japanese retail release or the English v2.3 translation. The whole disc is checked before anything is shown. Modified copies of those discs open too and are marked as modified. Other images can be looked at, but their game data isn't loaded."),
            ("Browsing items","Search by name, ID, or hex ID like 0x022. Names come from the English translation on both discs. Show unused adds placeholder entries.\n\nBase prices and durability grades are what's on the disc; shop prices and remaining durability can differ in play. Horses also show their stable price."),
            ("Characters","Each recruitable character's starting record:\n• level, stat bonuses on top of the class base, growths and weapon growth\n• weapon levels, personal skills and skills learned on level up\n• starting items with their durability or uses, and bag contents\n• partners and bonds, and mercenary fees\n\nClass skills belong to the class, so they're on the Classes page. Mind growth shows the percentage the game actually uses; the disc stores twice that."),
            ("Armies","Every unit in the game's armies: enemies, bosses, guests and story scene units (3,042 units in 275 armies). Named units shows only units with their own name, like bosses and leaders. When an event shows which battle uses an army, the army is named after it, for example Army 371 (Quest 6: Cruel Brothers), and you can search by mission or quest title.\n\nEach unit has a class, level, stat bonuses, weapon levels, personal skills, horse HP, up to seven items, and drops.\n\nIf you give a unit a mounted class, also set Horse HP and Horse max HP above 0, or its horse is lost on the first hit. The change review warns you if they're 0. Each army is stored twice on the disc, and both copies are changed together."),
            ("Text","Names, skill text, quest titles and summaries, chapter and town text, status words, mission and quest descriptions, event items, guide messages and dialogue.\n\nSearch or pick a kind, select a text and type the new wording. In longer texts a new line is a new line in the game, and codes in braces have to stay where they are. If the game's font is missing a character you typed, you're told before anything changes.\n\nApply keeps the change in the project; Restore original puts the disc's text back. Renamed items and dishes show up on the other pages too."),
            ("Shops","What each shop sells: the 13 shops at the base, named by their goods, and the 11 shops on battle maps, named by their battle. An item is always for sale, sold from stock that refills over time, or a special purchase that starts an event.\n\nPick a shop and an item, then:\n• Change item sells something else in its place (a stocked item keeps the old item's stock)\n• Add item adds an item that's always for sale\n• Remove item takes it out\n\nRestore this shop puts the disc's version back. Shop changes go into the shop's script, so they're saved in the project and written to every copy on export.\n\nThe Stable lists every horse it sells and its price, then what's offered each chapter: how many of each, when the Spry and Tough Horses arrive, the chances of the Strong Horse and of one rare horse, and the total. On the Kingfisher Pavilion, Any unit can order lets the server take orders for anyone in your army."),
            ("Furniture","The pieces the furniture shop sells, their prices (1 to 99,999), and what each one does while it's on display in Reese's room. The bonuses go to Reese only. You can edit supported effect values here, or under Furniture in Reese's room on the Rules page; experimental ones need testing in game.\n\nThese prices come from the shop's own script and are separate from item prices. On export the price is also written into the shop's list of pieces, in the original order. Related events can be opened directly, or found by searching for the furniture flags."),
            ("Classes","Base stats, Move, movement type, shield sizes, experience value, class skills and weapon level caps for every class. Starting classes shows only the classes recruitable characters start in. Mounted and on foot forms are separate classes. A character's base stats on the Characters page are the class base plus their own bonus."),
            ("Skills","Search by skill name, description or who starts with it, then pick a skill to change its settings.\n\nOriginal behavior explains how the skill works in the unmodified game, and Technical notes say where that comes from. To give skills to units, use Characters or Classes.\n\nTest experimental settings in game. A higher activation chance doesn't always change what happens."),
            ("Appearance and navigation","Appearance sets the theme, default text size and table density. Drag the divider between a list and its details to set the width you like.\n\n• Find a record (Ctrl+Shift+F) searches across the editors, plus bookmarks and recent records.\n• Back and Forward move through the pages and records you've looked at.\n• Ctrl+F searches the current page."),
            ("Maps","Viewing: pick a battle in the list and hover over a hex to see its position and terrain. Map art shows the artwork and starting water; turn it off to see just the terrain colors. Size changes the scale. Numbered markers show command spots like gates, chests, villages and seize points. Unused maps are at the end of the list.\n\nUnits and reinforcements: Units shows starting positions (red for enemies, green for other armies, gold edges for leaders and bosses, blue for your deployment). Arrivals shows reinforcements from the scripts: a number is the arrival turn, a plus means repeated arrivals, and no number means an event brings them in. Hover over a marker for the unit and its arrival conditions.\n\nDeployment: turn on Edit deployment and click hexes to add or remove starting spaces, and set how many units can deploy in the details panel. Hexes past that limit are dashed, since the game uses the first ones in the order they were added.\n\nMoving units: turn on Move units, pick a unit, then its new hex. Restore original position puts it back, or removes a position the project added. Units with no starting position can't be added this way. To inspect a unit, select it on the map, right click a hex or use Every unit; Edit opens its record. For reinforcements you can change the arrival hex and first turn."),
            ("Battle animations","Assignments: each class has battle animation sets, and each character can have its own colors. The game looks for rows made for the unit itself first, then rows for anyone in the class. Within each, it prefers a row for the exact item held, then the weapon type, then any weapon. Colors work the same way, with rows for the player, enemy and allied sides in between.\n\nPreview: pick a set, motion and colors to watch the animation at game speed. Motion names come from the game files; m0_0 is the standing pose. Sets no class uses are at the end of the list, with all their palettes.\n\nChanging an assignment: choose Change next to a row to pick another set or palette, such as an unused set or another character's colors. It goes into the project and the exported disc. A battle freezes if a class plays a motion its set doesn't have, so you're only offered sets that have every motion the row's own set has. For example, a Spear Knight given the mounted winged set froze after riding in, but on foot with a winged set that has all his motions, the fight played through. Battle animations don't change map sprites.\n\nMap sprites: each class has a map sprite, plus a second one for units holding a shield. Change gives the class another class's map sprite, copied whole with its frame count and size. Spear Knights on foot given the Wyvern Knight's sprite showed it after dismounting.\n\nExporting art: Export opens a window for transparent PNG frames, sprite sheets or both, for the current motion or the whole set. Canvas options:\n• Expanded canvas keeps art that goes past the old canvas\n• Crop to the whole motion uses one crop for every frame of a motion\n• Legacy 288 by 288 matches older exports, but can clip larger art\n\nEach motion gets a JSON file with frame order, durations in ticks of 1/60 second, crop offsets and sheet rectangles. JSON version 2 also records the canvas origin: original coordinates are the canvas origin plus the crop offset plus the pixel's position in the frame. Exports use the real pixels and the chosen colors, whatever the preview zoom. Motions with no frames to show are skipped and counted.\n\nEffect layers: Effect layers with metadata exports the effect art as separate, untransformed PNGs in the effect palette, with the rest in JSON: hidden records, duration counters, links to the next record, offsets, scales, flips and blend settings. All motions in this set includes effect motions that are linked separately. Keyframe and header bytes are kept as they are. Timing, branches and transforms aren't simulated, so the effect PNGs won't match what the game draws.\n\nCompatibility: sets 008, 021 (the winged rider), 023, 092, 103 and 120 have no map sprite of their own, so a class given one needs another class's map sprite. Changing a color row works in game: Adel given palette 6 fought in Leon's colors."),
            ("Events","Finding an event: type its number and press Enter, or search for text or a command name like SetEventFlag or GUnitCalcMercenaryCost. Events include story scenes, battles and base events.\n\nEditing values: select a number in the list on the right and choose Edit. Values can be turns, hexes, units, items or gold. Changes go into the project and into every copy of the event on export. For shop prices, use the shop's own page.\n\nEditing commands: on the Lines tab you can add, duplicate, remove or reorder commands within their block. Add after takes numbers, quoted text and local values like v0. Only argument counts the original scripts use are supported. Removing an if or while removes the lines inside it too. Restore the event's lines brings back the original.\n\nEditing the whole script: choose Edit text, indent with four spaces per level, follow the syntax shown and choose Apply text. Errors name the line and move the cursor there.\n\nLimits: bigger scripts can push later files along in their archive, and an archive that outgrows its space can move to unused disc space. Events also stored with the base data have little room to grow. Test the exported ISO after editing commands."),
            ("Terrain","Each terrain has an avoid bonus for the unit standing on it, a change to recovery while resting, and a flag that stops flying units from ending their move there (houses and other buildings have it). A flyer can only stop where its movement type can enter too, so check the Movement page as well."),
            ("Movement","Every class has a movement type, and each type has a cost for each of 64 kinds of terrain. A unit can keep moving as long as the total cost stays within its Move. Edit a type to change its costs; tenths like 1.5 work, and × means the terrain can't be entered. To change where a class can go, give it another movement type on the Classes page. The game doesn't store terrain names, so they're named after the published terrain they match."),
            ("Live game","Connecting: turn on PINE in PCSX2 (Settings, Advanced, slot 28011), start the same edition as the disc you opened, and choose Connect. Workshop only connects to PCSX2 on this computer, and only when you ask.\n\nTesting units: pick a unit on the current map, change its class, level, current HP, stat bonuses, weapon levels, personal skills or items, and choose Apply to the game. Try this project's rules puts your project's rule changes into the running game.\n\nTesting another battle: at the base, pick a battle under Next sortie loads and choose Send sorties there. Then start a mission or quest to load that battle with its units and events. Battle titles are in English on both discs. Use each sortie's own battle puts the normal destinations back.\n\nUndoing: Undo all changes restores everything Workshop changed, and loading a save state restores the game too. Live edits don't touch the ISO, memory card or save state files, but saving in the game can keep the changes."),
            ("Comparing discs","Open a second ISO with Compare ISO. Items are matched by ID, even ones that share a name. The comparison covers item, character and class fields, not text, art, scripts or the rest of the game. Effects that haven't been identified are shown as numbers."),
            ("Editing","Select an item, character or class and choose Edit.\n\n• Items: Might, accuracy, weight, range, critical, level, base price, durability grade and pool, bonuses while equipped, resistances, special effect and effects, and the stable price for horses.\n• Characters: class, level, stat bonuses, growths, growth bracket, weapon levels and growth, personal skills, eight starting item slots, bag contents, partners, and mercenary fees. Randomize items gives every character random starting items of the same type.\n• Armies: class, level, bonuses, weapon levels, skills, items and drops of any enemy, boss or guest.\n• Classes: base stats, Move, movement type, experience value, weapon level caps, shield sizes and class skills.\n• Furniture: shop price and supported effect values. Nine effects can be moved between nine pieces (experimental).\n\nApply updates the lists right away and marks the entry as edited. Undo and Redo step through your changes, and Restore original values puts an entry back the way the disc has it."),
            ("Editing classes","Every unit in a class shares it, enemies included, so changing a class changes all of them. The editor lists the recruitable characters who start in it. To change just one character, edit their bonuses or personal skills instead."),
            ("Randomizer","Randomizes starting items, character stats and growths, or weapon levels. Choose Set up next to one; its window explains each setting.\n\nPreview lists every change by character, and nothing happens until you choose Apply to project, which adds it all as one undo step. The same seed and settings always give the same result. Horses are never handed out as ordinary items.\n\nSave new profile keeps the settings in a file for later without touching the project. Profiles from older versions load as they were saved."),
            ("Promotions","Shows the requirements, related quests and promoted class for the 16 promotions found in the original events.\n\nYou can change the required level and weapon levels where supported, and the promoted class when the character's promotion event allows it. Changes go into the project and can be undone.\n\nPromotion changes haven't been tested through a full playthrough. Test on a spare ISO first."),
            ("Mechanics","The original formulas for damage, hit and avoid, shields, critical hits, growth, experience and movement. Each entry says how well it's confirmed and links to its settings. Technical notes show where the formula comes from."),
            ("Game rules","Rules change combat, training and growth.\n\n• Parry and shield blocks can use their normal chance, always succeed, or never succeed.\n• Shield guard can keep part of the shield's Might on a failed block.\n• Weapon and shield training, training from failed attempts, critical damage, experience and stat limits can all be adjusted.\n\nRules apply to every unit, enemies included, and are written into the game on export. Experimental settings are marked. If a disc's game code doesn't match a supported version, the rule is left alone."),
            ("New items","New item turns one of the disc's unused item slots into a new item. It starts as a full copy of an item you pick, including properties the editor doesn't show, and you can then edit it and give it to characters as a starting item. The name you give it is saved in the project; to change the name shown in the game, edit it on the Text page. Remove new item frees the slot again."),
            ("Growth bracket","Stats grow toward their start value plus growth rate times levels gained, and the bracket keeps them close to that:\n• Loose: HP, Strength and Mind stay within 3, Defense and Agility within 2\n• Tight: every stat stays within 1\n• None: stats can drift (only Daoud and Lynette use it)\n\nA stat too far ahead can't go up, and one too far behind always does. Both bands can be changed on the Rules page."),
            ("Projects","Your edits live in a project file, not in your disc image. Save project writes a small .bwproj file listing only what you changed. A project only opens with the disc it was made for, and only if that disc still has the values the project expects."),
            ("Bulk edit","Bulk edit (Ctrl+Shift+B) changes many records at once: items, characters' level, stat bonuses and weapon levels, or their growths and weapon growth.\n\n1. Choose records by name or number, or by item group or type, and list any to leave out.\n2. Add steps that run in order on the value as shown, like Set to, Add, Multiply by or Keep between, and choose how results between two values are rounded.\n3. Preview lists every record and field with its original, current and new value, and why anything is blocked or left out.\n4. Apply works only on a current preview with nothing blocked, and makes it all one undo step.\n\nSpare records, broken weapon placeholders, personal weapons and items whose range differs from the rest of their group are left out of type and group selections unless you name them or include them on purpose.\n\nRecipes and selections can be saved and loaded. They store record numbers and field names, so they work on either disc. A recipe for fields or groups that have changed since it was saved is refused."),
            ("ISO patches","ISO patches (Ctrl+Shift+P) makes a small patch from two disc images or from your project, and applies one patch or several in order. A patch holds only the differences, so you can share it without sharing a disc image. Say which original disc it needs.\n\n• Compatible (the default) adds no extra compression.\n• Compact adds LZMA compression. It needs a patcher that supports it, and isn't always smaller.\n\nEach patch Workshop makes gets a manifest next to it, recording the original image, the patch and the result by SHA-256. A patch from elsewhere can be applied on its own without one, but applying several in order needs a manifest for each, so every step is checked before the next. A manifest shows a file is the one described, not who made it.\n\nPatches are made and applied by xdelta3 3.2.2 from the tools folder, which needs the Microsoft Visual C++ Redistributable (x64). Your original images and existing files are never changed or replaced, and a failed or cancelled run leaves no new file."),
            ("Exporting a disc","Export disc writes a new ISO with your changes, ready for PCSX2. The original image is checked against the fingerprint taken when you opened it, then copied; it's never changed. Both copies of each changed table are updated, and the changed bytes are read back from the new file before it's kept. You need enough free space for a full copy of the disc. Cancel stops the export and deletes the unfinished file."),
            ("Modified discs","A disc that isn't an exact original release, like an exported disc or someone else's mod, shows as a modified disc if its game code and data layout match a supported edition. You can browse, compare and edit it, but values are read as they are on that disc, so they may differ from the original release."),
            ("Keeping your files safe","Berwick Workshop never changes your ISO files, memory cards, save states or emulator settings, and never goes online. The Live game page only connects to PCSX2 on this computer, and only when you choose Connect."),
            ("License","Copyright © 2026 Berwick Workshop contributors. Berwick Workshop is free software: you can redistribute it and change it under the terms of the GNU General Public License, version 3 or any later version. It comes with no warranty. Licenses.txt, next to the program, has the license, the credit for the included reference data, and the terms for the included Microsoft .NET components."),
            ("Keyboard shortcuts","• Ctrl+O: open a disc\n• Ctrl+Shift+O: choose a comparison disc\n• Ctrl+F: search the current list\n• Ctrl+Shift+F: find a record\n• Ctrl+E: edit the selected item, character, class or movement type\n• Ctrl+N: new item\n• Ctrl+Z and Ctrl+Y: undo and redo\n• Ctrl+S: save the project; Ctrl+Shift+S: save it under a new name\n• Ctrl+Shift+P: ISO patches\n• Ctrl+Shift+B: Bulk edit\n• Escape: cancel a disc check\n• F1: this help\n• Alt and the underlined letter of a page name opens that page, like Alt+Z for the Randomizer")})
        {
            content.Children.Add(new TextBlock {Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,5)});
            content.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Foreground=ThemePalette.Brush("Muted"),LineHeight=21});
        }
        var help=new Window {Title="Help",Owner=this,Width=600,Height=710,MinHeight=420,MinWidth=460,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var close=new Button {Content="Close",HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,22,0,0),IsCancel=true};
        close.Click+=(_,_)=>help.Close();content.Children.Add(close);
        help.Content=new ScrollViewer {Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};help.ShowDialog();
    }
}

internal sealed class TextVisibility : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
