namespace Berwick.Core;

/// <summary>Record-based estimates for existing native stat choices. Effective combat inputs are explicit, not inferred.</summary>
public static class CombatRecordEstimates
{
    public static bool Supports(string key) => key is "physical" or "magic" or "speed" or "physical-defense" or "magic-defense";
    public static IReadOnlyList<Formula> Catalogue { get; } =
    [
        new("physical", "Physical attack", "Weapon Might + selected effective stat + other attack contribution",
            [new("Attack stat", FormulaTermKind.Editable,"","Existing native stat selection.",95),
             new("Weapon Might",FormulaTermKind.Input,"","From the selected item."),
             new("Ammunition and other attack contributions",FormulaTermKind.Input,"","Enter separately for each scenario.")],
            ["Crossbows and ballistae omit the stat term. Knives use a separate random stat calculation and are not estimated here.","This is a single physical attack component, not damage, critical damage, skill effects or a forecast."],
            "Existing native attack stat binding 0x0017C00C and Mechanics physical attack entry.","Physical attack"),
        new("magic", "Magic attack", "Spell Might + selected effective stat + other attack contribution",
            [new("Attack stat", FormulaTermKind.Editable,"","Existing native stat selection.",96),
             new("Spell Might",FormulaTermKind.Input,"","From the selected spell."),
             new("Other magic attack contribution",FormulaTermKind.Input,"","Enter separately for each scenario.")],
            ["Only attacking spells are estimated; mixed elemental weapons, healing, defense and skill effects are not resolved."],
            "Existing native magic attack stat binding 0x0017BFA4 and Mechanics magic attack entry.","Magic attack"),
        new("speed", "Attack speed", "Selected effective speed stat − max(0, weapon weight + shield weight + adjustment − carrying share)",
            [new("Speed stat",FormulaTermKind.Editable,"","Existing native stat selection.",99),
             new("Carrying stat",FormulaTermKind.Editable,"","Existing native stat selection.",100),
             new("Carrying share",FormulaTermKind.Editable,"","All, half, quarter or eighth.",101),
             new("Equipment weight",FormulaTermKind.Input,"","From the selected weapon and optional shield; enter other weight adjustments explicitly.")],
            ["The calculator uses nonnegative whole effective stats and rounds the carrying contribution down. The displayed result is before any unresolved final speed bounds or battle-specific effects."],
            "Existing native speed and carrying bindings 0x0017C514, 0x0017C4E0, 0x0017C4EC/0x0017C4F4; Mechanics attack speed entry.","Attack speed"),
        new("physical-defense", "Physical defense", "Effective defense stat + other defense + conditional shield protection",
            [new("Defense stat",FormulaTermKind.Editable,"","Existing native defense stat selection.",97),
             new("Shield guard",FormulaTermKind.Editable,"","Portion of usable shield Might on a failed block.",10),
             new("Shield block",FormulaTermKind.Editable,"","Normal, Always or Never for eligible block attempts.",9),
             new("Other defense",FormulaTermKind.Input,"","Enter contributions not already included in the effective stat.")],
            ["Supply defense after Guard, Desperation and other nonshield adjustments. A successful block adds full Might in total, not Might plus guard. Ineligible or ignored shields add nothing. This is not a damage forecast; attacks ignoring defense require separate handling."],
            "Existing defense stat binding 0x0017B9F8/0x0017BB48 and shield guard rule.","Physical defense"),
        new("magic-defense", "Magic defense", "Effective magic defense stat + elemental and other defense bonuses",
            [new("Defense stat",FormulaTermKind.Editable,"","Existing native magic defense stat selection.",98),
             new("Resistance and other bonuses",FormulaTermKind.Input,"","Enter contributions not already included in the effective stat.")],
            ["For an ordinary magic damage component. Shields do not reduce that component. Mixed damage, immunity and resistance effects are not inferred."],
            "Existing magic defense stat binding 0x0017B6C0 and Mechanics magic defense entry.","Magic defense")
    ];
    public static int Setting(EditSession session,int id,bool original)
    {
        if(!session.IsRuleAvailable(id)) throw new EditException("The selected rule is not recognized on this disc.");
        var r=GameRules.ById(id);return original?session.OriginalValue(EditSession.Rules,id,r.Key):session.Value(EditSession.Rules,id,r.Key);
    }
    public static int? StartingStat(FormulaRecordSide side,int index) => side.Class is not { } c ? null : index switch
    {
        0=>c.Strength+side.Unit.StrengthBonus,1=>c.Agility+side.Unit.AgilityBonus,2=>c.Defense+side.Unit.DefenseBonus,
        3=>c.Mind+side.Unit.MindBonus,4=>c.Hp+side.Unit.HpBonus,_=>throw new EditException("Unknown stat choice.")
    };
    public static (int? Value,string Steps) Evaluate(EditSession session,string key,bool original,FormulaRecordSide side,ItemRecord? shield,
        int? effectivePrimary,int? effectiveCarry,int? adjustment, int shieldOutcome = 0)
    {
        static int Required(int? n,string label) => n is >=0 and <=1023 ? n.Value : throw new EditException($"Enter {label} between 0 and 1023.");
        if(!Supports(key)) throw new EditException("Unknown combat formula.");
        if(key is "physical-defense" or "magic-defense")
        {
            bool magical=key=="magic-defense";
            int stat=Setting(session,magical?98:97,original);
            int effective=Required(effectivePrimary,GameRules.StatNames[stat]);
            if(adjustment is not int bonus || bonus is < -1023 or > 1023) throw new EditException("Enter other defense bonuses explicitly, including zero if none.");
            int protection=0;
            if(!magical)
            {
                if(shieldOutcome is <0 or >2) throw new EditException("Select a shield outcome.");
                if(shieldOutcome!=0)
                {
                    if(shield is null || shield.IsUnused || shield.Category is not ("Small shield" or "Medium shield" or "Large shield")) throw new EditException("Select a usable shield for the stated block outcome.");
                    int mode=Setting(session,9,original);
                    if((mode==1 && shieldOutcome==1)||(mode==2 && shieldOutcome==2)) throw new EditException("The selected block outcome conflicts with the rule for an eligible roll.");
                    int might=shield.Might,guard=Setting(session,10,original);
                    protection=shieldOutcome==2?might:guard switch {0=>0,1=>might/4,2=>might/2,3=>might,4=>might==0?0:Math.Max(1,might/4),5=>might==0?0:Math.Max(1,might/2),_=>throw new EditException("Unknown shield guard setting.")};
                }
            }
            int defense=checked(effective+bonus+protection);
            return (defense,$"{GameRules.StatNames[stat]} {effective} + other {bonus} + shield {protection} = {defense}");
        }
        string type=side.Item.Category;
        bool spell=type is "Fire" or "Thunder" or "Wind" or "Holy" or "Dark";
        if(key=="magic" && !spell || key=="physical" && (spell || WeaponFamilies.LevelFor(type) is null || WeaponFamilies.IsSupport(type)))
            throw new EditException("Choose an appropriate attacking weapon or spell in both records.");
        if(key=="physical" && type=="Knife") return (null,"Knife attack has a separate random stat calculation; no numeric estimate.");
        if(adjustment is not int extra || extra is < -1023 or > 1023) throw new EditException("Enter the explicit additional contribution or weight adjustment (−1023 to 1023, including zero).");
        if(key!="speed")
        {
            bool omit=key=="physical" && (type is "Crossbow" or "Ballista");
            int stat=Setting(session,key=="physical"?95:96,original);
            int add=omit?0:Required(effectivePrimary,GameRules.StatNames[stat]);
            int result=checked(side.Item.Might+add+extra);
            return (result,$"Might {side.Item.Might} + {(omit?"0 (stat omitted)":GameRules.StatNames[stat]+" "+add)} + other {extra} = {result}");
        }
        if(WeaponFamilies.LevelFor(type) is null) throw new EditException("Choose a weapon or staff for attack speed.");
        if(shield is not null && (shield.IsUnused || shield.Category is not ("Small shield" or "Medium shield" or "Large shield"))) throw new EditException("The selected shield must be a shield in both records.");
        int speed=Setting(session,99,original),carry=Setting(session,100,original),share=Setting(session,101,original);
        int primary=Required(effectivePrimary,GameRules.StatNames[speed]),carrying=Required(effectiveCarry,GameRules.StatNames[carry]);
        int weight=checked(side.Item.Weight+(shield?.Weight??0)+extra);
        if(weight<0) throw new EditException("Total equipment weight cannot be negative.");
        int carried=carrying>>share,penalty=Math.Max(0,weight-carried),value=primary-penalty;
        return (value,$"{GameRules.StatNames[speed]} {primary} − max(0, {side.Item.Weight} + {shield?.Weight??0} + {extra} − floor({GameRules.StatNames[carry]} {carrying} / {1<<share})) = {value}");
    }
}
