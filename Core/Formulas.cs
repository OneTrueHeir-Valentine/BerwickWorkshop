namespace Berwick.Core;

/// <summary>Formula term classification used by the calculator.</summary>
public enum FormulaTermKind
{
    /// <summary>Input from the combat context (unit, equipment, target or terrain).</summary>
    Input,
    /// <summary>Fixed by the game; not editable here.</summary>
    Fixed,
    /// <summary>Term controlled by an exposed game rule.</summary>
    Editable,
    /// <summary>Derived value.</summary>
    Derived,
    /// <summary>Conditional term.</summary>
    Conditional,
    /// <summary>Bound or rounding operation.</summary>
    Limit,
    /// <summary>Unresolved term; the calculator must state any assumption.</summary>
    Unknown,
}

/// <summary>Formula term with units and an optional editable rule reference.</summary>
public sealed record FormulaTerm(string Name, FormulaTermKind Kind, string Unit, string Explanation, int? RuleId = null);

/// <summary>Formula definition with evidence and its associated Mechanics entry.</summary>
public sealed record Formula(string Key, string Name, string Expression, IReadOnlyList<FormulaTerm> Terms, IReadOnlyList<string> Limits,
    string Evidence, string Mechanic);

/// <summary>Original and project results with calculation steps.</summary>
public sealed record FormulaResult(int? Original, int? Current, string OriginalSteps, string CurrentSteps)
{
    public bool Changed => Original != Current;
}

/// <summary>Inputs for a hit rate. Accuracy is as the Items page shows it (precision times 10); weapon level is in stored tenths.</summary>
public sealed record HitInputs(int WeaponAccuracy, int WeaponLevelTenths, int OtherHitBonus, int TargetAttackSpeed, int TargetTerrainAvoid,
    int TargetOtherAvoid, bool Ranged);

/// <summary>Inputs for an equipment failure chance: the item's rank and the level it is compared with.</summary>
public sealed record FailureInputs(int ItemRank, int Level);

/// <summary>Inputs for a shield block chance. Shield level is in stored tenths.</summary>
public sealed record BlockInputs(int ShieldAccuracy, int ShieldLevelTenths, bool Shieldfaire, bool Eligible = true);

/// <summary>Read-only formula catalog backed by the same project rules as the Rules page.</summary>
public static partial class Formulas
{
    public const int HitAddsRule = 103, AvoidSpeedRule = 52, FailureRule = 231, ShieldBlockRule = 9, ShieldfaireRule = 48, ShieldProficiencyTerm = 252, ShieldAccuracyTerm = 253;

    public static IReadOnlyList<Formula> All { get; } =
    [
        new("hit", "Hit rate", "Weapon accuracy + weapon level + other hit bonuses, minus target's avoid",
        [
            new("Weapon accuracy", FormulaTermKind.Input, "%", "As the Items page shows it: the weapon's precision times 10."),
            new("Weapon level", FormulaTermKind.Input, "weapon levels", "The unit's level in the weapon's type, at most the class's limit. A level of 0 still attacks."),
            new("Hit adds", FormulaTermKind.Editable, "", "What the game adds to accuracy. The game adds the weapon level; the rule can add a stat or nothing.", HitAddsRule),
            new("Whole levels only", FormulaTermKind.Unknown, "", "Levels are stored in tenths. The calculator drops the tenths (8.7 counts as 8); the game's exact rounding isn't confirmed."),
            new("Other hit bonuses", FormulaTermKind.Input, "%", "Items, food, supports and skills, entered together."),
            new("Target's avoid", FormulaTermKind.Derived, "%", "Attack speed × the avoid multiplier + terrain avoid (counted twice at range 2 or more) + other avoid."),
            new("Avoid multiplier", FormulaTermKind.Editable, "times", "How many times attack speed counts in avoid. Default: times 2.", AvoidSpeedRule),
            new("Terrain at range", FormulaTermKind.Conditional, "", "Terrain avoid counts twice when the attack comes from 2 or more hexes away."),
        ],
        ["Skills such as Bane, Miracle, Deadeye and Aim change the result in ways this calculator leaves out.",
         "It's not confirmed whether the game caps this at 0 to 100, so the calculator shows the raw value."],
        "Game code (hit 0x00179620, weapon level 0x0017AD70, avoid 0x00179D30), tested in game. A weapon level of 0 still attacks, with very low accuracy.",
        "Hit rate"),
        new("failure", "Equipment failure", "(Item rank minus level) × chance per level, when the rank is above the level",
        [
            new("Item rank", FormulaTermKind.Input, "ranks", "The item's rank."),
            new("Level", FormulaTermKind.Input, "levels", "The level the rank is compared with. Which level the game uses here isn't confirmed yet."),
            new("Chance per level", FormulaTermKind.Editable, "percentage points per level", "The game uses 5.", FailureRule),
            new("Only above the level", FormulaTermKind.Limit, "", "No chance when the rank is at or below the level."),
            new("Advanced, Expert and Limited", FormulaTermKind.Conditional, "", "Skills that change the rank before it is compared; see the Expert and Limited rules. Not included in the calculator."),
        ],
        ["It's not confirmed whether the chance is capped at 100, so the calculator shows the raw value.",
         "The game's routine at 0x0017C880 multiplies the difference, so whole numbers never need rounding."],
        "Game code (0x0017C880; the ×5 is at 0x0017C8D8 and 0x0017C8E0 on both discs). Published as 5% per rank above the unit's level.",
        "Equipment failure"),
        new("parry", "Parry chance", "(Scaled weapon level + global bonus) ÷ 2 + equipped weapon bonus",
        [
            new("Weapon level", FormulaTermKind.Input, "whole levels", "Enter the weapon level the calculation uses, as a whole number."),
            new("Weapon level scaling", FormulaTermKind.Editable, "", "Full, half, double or none, before the bonus is added.", 267),
            new("Global bonus", FormulaTermKind.Editable, "before halving", "Default: 10.", 50),
            new("Weapon bonus", FormulaTermKind.Input, "%", "Item effect 112 adds an amount (it can be negative) after halving. Changing it is experimental."),
            new("Parry mode", FormulaTermKind.Editable, "", "Normal, Always or Never, when the attack can be parried at all.", 1),
        ],
        ["Only for a normal Parry attempt. Whether the item effect gives Parry without the skill isn't confirmed.", "The calculator shows the raw number, not a capped percentage."],
        "Game code (0x00177F50, item bonus at 0x00177FE8); normal Parry tested in game.", "Parry chance"),
        new("maim", "Maim activation", "Base activation chance + weapon level bonus",
        [
            new("Weapon level", FormulaTermKind.Input, "whole levels", "Enter the weapon level, rounded down to a whole number."),
            new("Weapon level contribution", FormulaTermKind.Editable, "", "How much the weapon level adds to the activation chance.", 264),
            new("Base chance", FormulaTermKind.Editable, "%", "Default: 5%.", 146),
            new("Uses per map", FormulaTermKind.Editable, "uses", "Maim can't activate once the unit runs out of uses.", 145),
        ],
        ["This calculates the chance of Maim activating, not the chance of crippling the target.", "Tick the box only if Maim can activate and the unit has uses left."],
        "Game code (0x00226198). Other weapon level settings are experimental.", "Maim"),
        new("block", "Shield block chance", "Shield accuracy (scaled) + shield level (if included) + skill bonuses; a roll of 0 to 99 below it blocks",
        [
            new("Shield accuracy", FormulaTermKind.Input, "%", "As the Items page shows it."),
            new("Accuracy contribution", FormulaTermKind.Editable, "", "Scales the accuracy part on its own. Experimental.", ShieldAccuracyTerm),
            new("Shield level contribution", FormulaTermKind.Editable, "", "Include or leave out the shield level. Experimental.", ShieldProficiencyTerm),
            new("Shield level", FormulaTermKind.Input, "levels", "The unit's level with that shield size. A shield counts only when it is not broken and the class can use the size."),
            new("Whole levels only", FormulaTermKind.Unknown, "", "Levels are stored in tenths. The calculator drops the tenths; the game's exact rounding isn't confirmed."),
            new("Shieldfaire", FormulaTermKind.Editable, "%", "Added with the Shieldfaire skill. Default: 18.", ShieldfaireRule),
            new("Shield block mode", FormulaTermKind.Editable, "", "Normal rolls against the chance. Always and Never fix the result, but only when a block roll would happen.", ShieldBlockRule),
        ],
        ["Small and medium shields share their animations in tested classes; large shields use different ones. Size permission, level and cap are separate."],
        "Game code (0x00177C70); block roll tested in game.",
        "Shield block chance"),
        .. CombatRecordEstimates.Catalogue,
    ];

    public static Formula ByKey(string key) => All.FirstOrDefault(f => f.Key == key) ?? throw new EditException($"There is no formula called \"{key}\".");

    private static int Rule(EditSession session, int id, bool original)
    {
        var rule = GameRules.ById(id);
        if (!session.IsRuleAvailable(id)) throw new EditException($"The game code for {rule.Name} is different on this disc, so it can't be calculated.");
        return original ? session.OriginalValue(EditSession.Rules, id, rule.Key) : session.Value(EditSession.Rules, id, rule.Key);
    }

    private static void RequireRange(int value, int min, int max, string name)
    {
        if (value < min || value > max) throw new EditException($"{name} must be between {min} and {max}.");
    }

    /// <summary>Hit rate for the original disc and the project. Unsupported stat contributions have no numeric result.</summary>
    public static FormulaResult Hit(EditSession session, HitInputs inputs)
    {
        RequireRange(inputs.WeaponAccuracy, 0, 127, "Weapon accuracy");
        RequireRange(inputs.WeaponLevelTenths, 0, 1023, "Weapon level in tenths");
        RequireRange(inputs.TargetAttackSpeed, 0, int.MaxValue, "Target attack speed");
        (int? Value, string Steps) One(bool original)
        {
            int adds = Rule(session, HitAddsRule, original);
            int multiplier = Rule(session, AvoidSpeedRule, original) switch { 0 => 1, 1 => 2, _ => 4 };
            int level = inputs.WeaponLevelTenths / 10;
            string addsName = GameRules.ById(HitAddsRule).Describe(adds);
            if (adds != 0 && addsName != "Nothing")
                return (null, $"Hit adds is set to {addsName}. The calculator doesn't work out what that stat adds.");
            int added = adds == 0 ? level : 0;
            int terrain = checked(inputs.Ranged ? inputs.TargetTerrainAvoid * 2 : inputs.TargetTerrainAvoid);
            int avoid = checked(inputs.TargetAttackSpeed * multiplier + terrain + inputs.TargetOtherAvoid);
            int hit = checked(inputs.WeaponAccuracy + added + inputs.OtherHitBonus - avoid);
            string addsText = adds == 0 ? $"weapon level {level}" : "0 (Nothing)";
            return (hit, $"{inputs.WeaponAccuracy} + {addsText} + {inputs.OtherHitBonus} - ({inputs.TargetAttackSpeed} × {multiplier} + {terrain} + {inputs.TargetOtherAvoid}) = {hit}");
        }
        var a = One(true); var b = One(false);
        return new(a.Value, b.Value, a.Steps, b.Steps);
    }

    /// <summary>Equipment failure chance for the original disc and the project.</summary>
    public static FormulaResult Failure(EditSession session, FailureInputs inputs)
    {
        RequireRange(inputs.ItemRank, 0, 63, "Item rank");
        RequireRange(inputs.Level, 0, 63, "Comparison level");
        (int Value, string Steps) One(bool original)
        {
            string per = GameRules.ById(FailureRule).Describe(Rule(session, FailureRule, original));
            int perLevel = per == "Never" ? 0 : int.Parse(per.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);
            int above = Math.Max(0, inputs.ItemRank - inputs.Level);
            int chance = checked(above * perLevel);
            return (chance, $"max(0, {inputs.ItemRank} - {inputs.Level}) × {perLevel} = {chance}");
        }
        var a = One(true); var b = One(false);
        return new(a.Value, b.Value, a.Steps, b.Steps);
    }

    /// <summary>Shield block chance for the original disc and the project; Always and Never show as 100 and 0.</summary>
    public static FormulaResult Block(EditSession session, BlockInputs inputs)
    {
        RequireRange(inputs.ShieldAccuracy, 0, 127, "Shield accuracy");
        RequireRange(inputs.ShieldLevelTenths, 0, 1023, "Shield level in tenths");
        if (!inputs.Eligible) return new(0, 0, "No block roll for this attack.", "No block roll for this attack.");
        (int Value, string Steps) One(bool original)
        {
            int mode = Rule(session, ShieldBlockRule, original);
            int bonus = inputs.Shieldfaire ? Rule(session, ShieldfaireRule, original) : 0;
            if (mode == 1) return (100, "Shield block is set to Always");
            if (mode == 2) return (0, "Shield block is set to Never");
            int accuracy = Rule(session, ShieldAccuracyTerm, original) switch
            {
                0 => inputs.ShieldAccuracy, 1 => 0, 2 => inputs.ShieldAccuracy / 2,
                3 => inputs.ShieldAccuracy / 4, 4 => checked(inputs.ShieldAccuracy * 2),
                _ => throw new EditException("Unknown shield accuracy setting.")
            };
            int level = Rule(session, ShieldProficiencyTerm, original) == 0 ? inputs.ShieldLevelTenths / 10 : 0;
            int chance = checked(accuracy + level + bonus);
            return (chance, $"accuracy contribution {accuracy} + shield level contribution {level} + {bonus} = {chance}");
        }
        var a = One(true); var b = One(false);
        return new(a.Value, b.Value, a.Steps, b.Steps);
    }
}
