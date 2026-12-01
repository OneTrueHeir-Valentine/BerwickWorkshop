namespace Berwick.Core;

public enum MechanicStatus
{
    /// <summary>From published notes; not found in the game's code yet.</summary>
    Published,
    /// <summary>Found in the game's code; not tested in game yet.</summary>
    Located,
    /// <summary>Checked in a running game.</summary>
    Confirmed,
}

/// <summary>A place in the editor where part of a mechanic can be changed.</summary>
public sealed record MechanicLink(string Label, string Page, int? RuleId = null);

public sealed record Mechanic(string Section, string Name, string Formula, string Explanation, MechanicStatus Status, string Source,
    IReadOnlyList<MechanicLink> Changes, string? NotYetEditable = null);

/// <summary>How the game's mechanics work, where that comes from, and where to change them.</summary>
public static class Mechanics
{
    private const string Wiki = "EmblemWiki, Berwick Saga Calculations";
    private const string Items = "items", Characters = "characters", Classes = "classes", Movement = "movement", TerrainPage = "terrain", SkillsPage = "skills", Rules = "rules", Furniture = "furniture", Live = "live";

    public static IReadOnlyList<Mechanic> All { get; } = Array.AsReadOnly(new Mechanic[]
    {
        // Damage
        new("Damage", "Physical attack", "Strength + weapon Might",
            "Knives add a random amount from 0 up to Strength instead of all of it. Crossbows and ballistae ignore Strength and use weapon Might alone. The stat it uses can be changed on the Rules page.",
            MechanicStatus.Confirmed, "Game code (attack 0x0017BEE0, stat call 0x0017C00C), tested in game",
            [new("Weapon Might", Items), new("Strength bonus", Characters), new("Class Strength", Classes), new("Attack stat", Rules, 95)]),
        new("Damage", "Magic attack", "Mind + spell Might", "Magic uses Mind in place of Strength.",
            MechanicStatus.Confirmed, "Game code (magic attack stat call 0x0017BFA4), tested in game",
            [new("Spell Might", Items), new("Mind bonus", Characters), new("Class Mind", Classes), new("Magic attack stat", Rules, 96)]),
        new("Damage", "Physical defense", "Defense + defense bonuses; a successful shield block also takes the shield's Might off the hit",
            "A shield helps only on a successful block, so damage taken by a shielded unit swings between two values from hit to hit. The Shield guard rule can make part of the Might count on failed blocks too.",
            MechanicStatus.Confirmed, "Game code, tested in game",
            [new("Shield Might", Items), new("Defense bonus", Characters), new("Class Defense", Classes), new("Shield block rule", Rules, 9), new("Shield guard rule", Rules, 10), new("Defense stat", Rules, 97)]),
        new("Damage", "Magic defense", "Mind + elemental resistance bonus", "Shields don't help against magic. Mag on the status screen is the Mind stat, not magic defense; magic defense shows as Def in a forecast against a magic attack. The stat it uses can be changed on the Rules page.",
            MechanicStatus.Confirmed, "Game code (0x0017B690), tested in game", [new("Mind bonus", Characters), new("Class Mind", Classes), new("Magic defense stat", Rules, 98)]),
        new("Damage", "Damage dealt", "Attack minus defense minus block reduction (never below 0), plus magic attack minus magic defense for weapons that deal both",
            "The block reduction is the shield's Might on a successful block. Axe Guard (the weapon's Might, at a chance of weapon level + 25) or the Shieldaxe (10, at a 33% chance) can take its place; only one applies. Knives and some weapon effects ignore Defense completely, and certain weapons ignore it against armored units. Whether a hit that doesn't get past defense deals 0 or 1 can be changed on the Rules page.",
            MechanicStatus.Confirmed, "Game code (damage routine at 0x0022A2D0, minimum at 0x0022AEC4), tested in game", [new("Minimum damage", Rules, 107)]),

        // Hit and avoid
        new("Hit and avoid", "Accuracy", "Weapon accuracy + weapon level + bonuses",
            "The Accuracy shown on the Items page is the weapon's precision times 10. Weapon level is the character's level in that weapon type.",
            MechanicStatus.Confirmed, "Game code (0x00179620), tested in game", [new("Weapon accuracy", Items), new("Weapon levels", Characters), new("Hit adds", Rules, 103)]),
        new("Hit and avoid", "Attack speed", "Agility minus (weapon weight + shield weight minus Strength / 2), with the penalty never below 0",
            "Heavy equipment slows a unit unless its Strength can carry it. Both stats and the share of Strength can be changed on the Rules page.",
            MechanicStatus.Confirmed, "Game code (0x0017C330), tested in game", [new("Item weight", Items), new("Agility and Strength", Characters), new("Attack speed stat", Rules, 99), new("Carrying stat", Rules, 100), new("Weight share", Rules, 101)]),
        new("Hit and avoid", "Avoid", "Attack speed × 2 + terrain bonus (terrain counts twice at range 2 or more)",
            "Agility is the main source of avoid, which makes it the stat that most changes how often a unit is hit.",
            MechanicStatus.Confirmed, "Game code (0x00179D30), tested in game", [new("Attack speed in avoid", Rules, 52), new("Terrain avoid", TerrainPage), new("Agility bonus", Characters)]),
        new("Hit and avoid", "Hit rate", "Weapon accuracy + weapon level + item, food and skill bonuses, minus the target's avoid",
            "The weapon level is the unit's level in the weapon's type, at most the class's limit; Reese's 78 hit with a Rapier is its 70 accuracy plus sword level 8. Against units with a matching Bane skill or Miracle, hit chances are reduced on a curve rather than by a flat amount. What hit adds can be changed on the Rules page.",
            MechanicStatus.Confirmed, "Game code (hit 0x00179620, weapon level 0x0017AD70), tested in game", [new("Hit adds", Rules, 103)]),
        new("Hit and avoid", "Random rolls", "A random number from 0 to 99 compared against the rate",
            "Hit, shield block, critical and skill chances all use the random number routine at 0x0013A740.",
            MechanicStatus.Located, "Old cheat codes and the game's code", [],
            "It uses a single roll, not the averaged rolls some other tactics games use."),

        // Shields
        new("Shields", "Shield block chance", "Shield accuracy + shield level + skill bonuses",
            "This works like weapon accuracy, using the shield's own accuracy and the unit's level with that shield size. A shield only counts when it isn't broken and the class can use that size.",
            MechanicStatus.Located, "Game code (0x00177C70)", [new("Shield accuracy", Items), new("Shield levels", Characters), new("Shield sizes", Classes), new("Shieldfaire bonus", SkillsPage, 48), new("Shield block mode", Rules, 9), new("Shield proficiency contribution", Rules, 252), new("Shield accuracy contribution", Rules, 253)], "Shield accuracy can be scaled, and either part can be left out. Other multipliers for the shield level aren't supported yet."),
        new("Shields", "Shield block", "Rolled when a hit would do damage: a random 0 to 99 below the block chance blocks, and the shield's Might comes off the hit",
            "Knives and a few weapon effects slip past shields even when the Shield block rule is Always. Shield guard adds part of the Might to Defense on a failed block roll, but not when a successful roll is later canceled. Attacks that ignore Defense, including knives, ignore this bonus too.",
            MechanicStatus.Confirmed, "Game code, tested in game", [new("Shield block rule", Rules, 9), new("Shield guard rule", Rules, 10)]),
        new("Shields", "Shield training", "After a block roll: 1 or 2 training rolls (2 below level 10), plus 1 more if the block succeeded; each passes when random below growth × 10 and random below 190 minus 3 × level, and adds 0.4 of a level",
            "Shield levels rise only from attacks that trigger a block roll, so a unit with Vantage that kills its attacker first, or one too sturdy to be hurt, gets no shield training. The Vantage rule can give such a unit one training roll per battle. At level 20 and above a failed block trains nothing. A unit with no shield growth never trains. The gain stops at the class's shield level cap.",
            MechanicStatus.Confirmed, "Game code (0x001716D0, granted at 0x00228070), tested in game", [new("Shield training rule", Rules, 11), new("Failed attempts rule", Rules, 14), new("Vantage rule", Rules, 15), new("Weapon growth", Characters)]),
        new("Shields", "Parry", "With the Parry skill: a chance based on weapon level cancels the hit completely",
            "Parry uses the unit's weapon, not its shield. A parry can wear out the weapon.",
            MechanicStatus.Confirmed, "Game code, tested in game", [new("Parry rule", Rules, 1)]),

        new("Shields", "Furniture shield block bonus", "Shield block chance + furniture bonus, when it applies",
            "The assigned furniture can give Reese a shield block bonus once the usual story conditions are met. The bonus and which piece gives it can be changed separately.",
            MechanicStatus.Located, "Game code", [new("Bonus amount", Rules, 246), new("Furniture assignment", Rules, 257)]),

        // Critical hits and injuries
        new("Critical hits and injuries", "Critical rate", "Weapon critical + (weapon level minus 50, never below 0) + bonuses",
            "Weapon level only adds critical chance above 50, so critical hits come mostly from the weapon itself until a unit masters it.",
            MechanicStatus.Confirmed, "Game code (critical 0x00179250, weapon level part 0x0017A1F0), tested in game", [new("Weapon critical", Items), new("Weapon levels", Characters), new("Critical adds", Rules, 104)]),
        new("Critical hits and injuries", "Critical damage", "Normal damage + a random 10 to 20", "Critical hits add a flat random amount rather than multiplying damage.",
            MechanicStatus.Confirmed, "Game code (0x0022AEE8), tested in game", [new("Critical bonus rule", Rules, 13)]),
        new("Critical hits and injuries", "Injury rate", "9 for knives, 3 for other weapons, plus weapon, skill and food bonuses",
            "Injured units fight at a penalty and can be crippled by further damage.",
            MechanicStatus.Confirmed, "Game code (0x002289C0; base 0x00228A1C, knife bonus 0x00228A28)", [new("Base chance", Rules, 156), new("Knife bonus", Rules, 157), new("Flourish injury bonus", SkillsPage, 152), new("Conditional item bonus (experimental)", Rules, 268)]),
        new("Critical hits and injuries", "Outcome after a fight", "HP lost, branch deductions, conditional scaling and protection checks, capped at 0 to 100",
            "The experimental settings change the numbers, not the conditions that pick a branch. The full outcome, and how Luck affects it, still need testing in game. This is separate from the first injury roll.",
            MechanicStatus.Located, "Game code (0x0022CCC0 to 0x0022D008)", [new("Special-state deduction", Rules, 269), new("Unhalved branch deduction", Rules, 270), new("Ordinary deduction A", Rules, 271), new("Ordinary deduction B", Rules, 272), new("Conditional scaling", Rules, 273)]),
        new("Critical hits and injuries", "Equipment failure", "5% per rank above the unit's level (Expert counts the rank 7 lower, never below 1)",
            "A weapon above the unit's level can fail when used. It's a separate roll from hit, and the forecast doesn't show it.",
            MechanicStatus.Confirmed, "Game code (0x0017C880); the multiplier was tested in game", [new("Weapon level requirement", Items), new("Character level", Characters), new("Failure chance per level", Rules, 231), new("Expert rank reduction", SkillsPage, 175)]),

        new("Prices", "Mercenary fee", "Base fee + level × fee per level (Volo 200 + 150 per level, Faramir 1,200 + 50 per level)",
            "Eighteen characters can be hired as mercenaries. When both values are 0 the game picks a random fee instead (Saphira). Some hires cost half; the game marks this for each mercenary.",
            MechanicStatus.Confirmed, "Game code (fee table at 0x0042D450, fee 0x00170480), tested in game", [new("Mercenary fee", Characters)]),

        new("Prices", "Furniture prices", "Art: \"Hope\" 14,500, Bird Statue 17,000, Big Rug 19,000, Art: \"Revival\" 22,000, Sword Mount 23,000, Porcelain Vase 25,000, Deer Mount 26,000, Coat of Arms 27,500, Coffers 30,000, Luxury Bed 32,000, Treasure Chest 36,000, Maiden Statue 42,000, Tapestry 45,000",
            "The furniture shop asks an event script for each piece's price, the same way the stable does for horses. The shop charges the price set here, and the export also writes it into the shop's list of pieces, which keeps the order of the original prices.",
            MechanicStatus.Confirmed, "Event script 727 (stored in several copies on each disc), tested in game", [new("Furniture prices", Furniture)]),

        // Partners
        new("Partners", "Partner bonus", "For each partner within 2 hexes: hit + bond ÷ 10; critical + (total of those amounts) ÷ 5",
            "Sixteen characters have up to four partners, each with a bond value (Ward and Reese 40, Lynette and Reese 100). The partner has to be on the map and able to act. The game reloads each character's partners from this table whenever units are loaded, so edits also reach existing saves.",
            MechanicStatus.Confirmed, "Game code (partner table at 0x00173C80, hit 0x001B7F70, critical 0x001B79D0), tested in game", [new("Partners", Characters)]),

        // Growth
        new("Growth", "Stat growth", "Expected stat = starting stat + growth rate × levels gained; the actual stat stays within the bracket around it",
            "Growth isn't purely random: each level the game keeps a stat near its expected value. The band sets how far it may drift: Loose 3 for HP, Strength and Mind and 2 for Defense and Agility, Tight 1, None unlimited (only Daoud and Lynette).",
            MechanicStatus.Located, "Published growth model; brackets at 0x00223870 and 0x00223880",
            [new("Growth rates and bracket", Characters), new("Loose band", Rules, 236), new("Tight band", Rules, 237)], "Band changes are experimental, and the full level up still needs testing in game."),
        new("Growth", "Weapon training", "After an attack: 1 or 2 training rolls (2 below level 10), plus 1 more on a hit; each passes when random below growth × 10 and random below 190 minus 3 × level, and adds 0.1 of a level",
            "Same routine as shield training with a smaller step. At level 20 and above a miss trains nothing. The gain stops at the class's weapon level cap.",
            MechanicStatus.Confirmed, "Game code (0x001716D0, granted at 0x00229FB0), tested in game", [new("Weapon training rule", Rules, 12), new("Failed attempts rule", Rules, 14), new("Weapon growth", Characters)]),
        new("Growth", "Empty level ups", "If no stat rises, the game rolls again for a weapon level; if every weapon level is capped, Luck goes up by 1",
            "The Luck gain can be edited (experimental). The weapon level step before it still needs testing in game.", MechanicStatus.Located, "Published notes; Luck gain at 0x00223D60", [new("Luck gained (experimental)", Rules, 235)], "The order of these steps, and the weapon training part, aren't fully worked out yet."),
        new("Growth", "Stat bonus limits", "HP bonus up to 50; Strength, Agility, Defense and Mind bonuses up to 15; Luck up to 20",
            "Bonuses are what a character has above the class base. Each limit is written twice in the program, once where a gain is measured and once where it is stored; level ups use the second, and the limit rules change both. Strength, Agility, Defense and Mind can't go above 15 because the game stores them in a small field.",
            MechanicStatus.Confirmed, "Game code, checked in game",
            [new("HP bonus limit", Rules, 3), new("Strength bonus limit", Rules, 4), new("Agility bonus limit", Rules, 5),
             new("Luck limit", Rules, 6), new("Defense bonus limit", Rules, 7), new("Mind bonus limit", Rules, 8)]),

        // Skills
        new("Skills", "Iaido and Knock Away", "Half the weapon level + 40 (Iaido, sword attacks) or + 30 (Knock Away), rolled against 0 to 99",
            "A unit with a high weapon level activates these skills on almost every attack.",
            MechanicStatus.Confirmed, "Game code (0x00229E40, 0x0022788C), tested in game", [new("Iaido base chance", SkillsPage, 40), new("Knock Away base chance", SkillsPage, 41), new("Iaido counter trigger", SkillsPage, 203), new("Iaido counter Hit", SkillsPage, 147), new("Iaido counter Critical", SkillsPage, 148)]),
        new("Skills", "Bane skills", "Attacker's hit rate, at most 33%",
            "Spearbane, Swordbane, Axebane, Arrowbane and Magicbane each answer one kind of weapon, so a defender facing an accurate attacker gets the full 33%.",
            MechanicStatus.Confirmed, "Game code (0x0022753C to 0x002277C0), tested in game", [new("Bane skill chances", SkillsPage, 42)]),
        new("Skills", "Parry chance", "(Weapon level + 10) ÷ 2, plus the equipped weapon's Parry bonus",
            "A parry cancels the hit completely. The game also adds item effect 112 after the base chance; when that applies is still experimental.",
            MechanicStatus.Located, "Base formula tested in game; item bonus at 0x00177FE8", [new("Parry bonus before halving", SkillsPage, 50), new("Weapon level before halving", SkillsPage, 267), new("Item Parry bonus", Items), new("Parry rule", Rules, 1)]),
        new("Skills", "Active skill bonuses", "Aim +33 hit, Focus Chant +30 hit, Desperation +22 hit and no defense, Throw +10 hit, Deadeye -15 hit, Sunder +25 critical, Pulverize doubles attack",
            "These apply only to the attack the skill is used for.",
            MechanicStatus.Located, "Game code (battle setup 0x0022C060 to 0x0022C1B4, equipment window 0x00389C68); Aim, Deadeye, Sunder and Desperation tested in game",
            [new("Aim hit bonus", SkillsPage, 55), new("Deadeye hit change", SkillsPage, 56), new("Sunder critical bonus", SkillsPage, 53), new("Desperation hit bonus", SkillsPage, 54), new("Focus Chant hit", SkillsPage, 137), new("Focus Chant attack", SkillsPage, 168), new("Throw hit", SkillsPage, 138), new("Pulverize attack", SkillsPage, 166)]),
        new("Skills", "Commands after moving", "Aim, Deadeye, Sunder, Pulverize, Evasion and others only before moving; Astra, Double-Shot, Guard and others before or after; Throw, Mercy, Desperation and others after moving unless the weapon rules it out",
            "Each command skill has its own check in the command menu, so each can be changed on its own.",
            MechanicStatus.Confirmed, "Game code (command menu 0x0038B400 to 0x0038CB00), tested in game", [new("Aim after moving", SkillsPage, 60)]),
        new("Skills", "Command waits", "After use: Astra, Focus Chant and One-Two wait 6 turns, Silence 10, Triple-Shot and Evasion 4, Double-Shot, Imbue and Flourish 3",
            "The wait goes down by one on each of the unit's turns, and the command is back at zero.",
            MechanicStatus.Confirmed, "Game code (0x001C34A0, countdown 0x001B6F10), tested in game", [new("Evasion wait", SkillsPage, 90)]),
        new("Skills", "Maim", "Activation: (weapon level + 10) ÷ 2; up to 5 activations per map",
            "You can edit the base activation chance, how much the weapon level adds, and the use limit. Maim changes the cripple calculation; it doesn't guarantee a cripple. Against a healthy target the base chance is the percent of current HP lost minus 50; against an injured target there seems to be no deduction. Exact rounding still needs testing, and the full cripple calculation can't be edited as one formula.", MechanicStatus.Located,
            "Game code (0x00226194 and 0x001C3914), published formulas and Japanese players' testing. Some activation and limit settings were tested in game; the full outcome hasn't been.", [new("Maim uses", SkillsPage, 145), new("Maim base chance", SkillsPage, 146), new("Weapon level contribution", SkillsPage, 264)]),
        new("Skills", "Mug and Mug+", "Unit level ÷ 10 + 3 + item steal bonuses",
            "The two skills have separate base chances. Mug+ shares the steal count with Steal and Robbery. The level part can be edited (experimental). Range, and which items can be taken, can't be edited yet.", MechanicStatus.Located,
            "Game code (0x00227B48 and 0x0022DE44)", [new("Mug base", SkillsPage, 140), new("Mug+ base and count", SkillsPage, 141), new("Mug level contribution", SkillsPage, 254), new("Mug+ level contribution", SkillsPage, 255), new("Shared steal count", SkillsPage, 142)]),
        new("Skills", "Steal count", "3 steals per map (2 with Mug+), shared by Steal, Robbery and Mug+",
            "Each steal uses one; when none are left the command disappears for that map.",
            MechanicStatus.Confirmed, "Game code (count set at 0x001C3850, lowered at 0x001DF1BC), tested in game", [new("Steal limit", SkillsPage, 94), new("Steal count", SkillsPage, 142), new("Robbery count", SkillsPage, 143), new("Mug+ count", SkillsPage, 144)]),
        new("Skills", "Swimmer", "Water costs the same movement as plain ground, mounted or on foot",
            "The same movement costs are used by your units and by enemies.",
            MechanicStatus.Confirmed, "Game code (movement cost builder 0x001BA870), tested in game", [new("Swimmer while mounted", SkillsPage, 93)]),
        new("Skills", "Pursuit", "An extra attack when attack speed beats the enemy's by 5 or more",
            "Without Pursuit a unit never attacks twice in one fight.",
            MechanicStatus.Confirmed, "Game code (0x00225450), tested in game", [new("Pursuit speed lead", SkillsPage, 47)]),
        new("Skills", "Shieldfaire and Paragon", "Shieldfaire: block chance + 18. Paragon: experience + 20%",
            "Both are plain bonuses on top of the normal formula.",
            MechanicStatus.Confirmed, "Game code (0x00177E44, 0x00173DAC), tested in game", [new("Shieldfaire block bonus", SkillsPage, 48), new("Paragon experience bonus", SkillsPage, 49)]),
        // Prices
        new("Prices", "Stable prices", "Thin Horse 1,000, Plain 2,500, Spry 5,000, Tough 8,000, Strong 15,000, Ish's Stallion 15,000, Sinon Stallion 12,000, Liga Destrier 18,000, Liga Courser 20,000, Morach 24,000, Ish's Courser 10,000",
            "The stable doesn't use a horse's base price. An event script returns the price, and the stable menu, the shopkeeper's line and the payment all use it.",
            MechanicStatus.Confirmed, "Event script 602 (three copies on each disc), tested in game", [new("Stable price (horse items)", Items)]),
        // Experience
        new("Experience", "Experience from a defeat", "Enemy class experience value + level difference bonus (-40 at 8 or more levels below up to +15 at 7 or more above), +20% with the experience skill, then kept between 0 and 100",
            "Only defeating an enemy gives battle experience. The level difference bonus, the highest amount and the class experience values are all editable.",
            MechanicStatus.Confirmed, "Game code (0x00174050, table at 0x00429F10), tested in game", [new("Class experience value", Classes), new("Experience formula", Rules, 20)]),
        new("Experience", "Experience from a staff", "Staff level + 6 + random 0 to 3, minus unit level ÷ 5, at least 0, then the skill bonus",
            "A higher level healer gains less from the same staff.",
            MechanicStatus.Confirmed, "Game code (0x00224340), tested in game", [new("Staff experience", Rules, 37)]),
        new("Experience", "Experience after a fight", "Added to the unit after each fight, at most up to the next level (100)",
            "The Experience after a fight rule can replace the game's amount with a fixed one.",
            MechanicStatus.Confirmed, "Game code, checked in game", [new("Experience after a fight rule", Rules, 2)]),
        new("Experience", "Level limit", "Level 30; experience stops at level 30 and can't pass 100 at level 29",
            "Three numbers in the program work together to stop growth at level 30.",
            MechanicStatus.Located, "Game code", [], "Needs a test in game before it can be offered."),

        // Movement
        new("Movement", "Movement range", "A unit can enter a hex if the cost so far plus that hex's terrain cost is at most its Move",
            "Each hex costs points by its terrain and by the class's movement type. Costs are kept in tenths of a point, so 1.5 works. Mounted and dismounted forms are separate classes with their own Move and movement type.",
            MechanicStatus.Confirmed, "Terrain cost table in the game data, tested in game", [new("Class Move", Classes), new("Terrain costs", Movement)]),
        new("Movement", "Movement type", "Class record: one of 14 movement types, as the game names them: Cav, LtCav, Fly, Knt, Armor, Inf, Thief, Comm, Spec, Snowy, Cler+, LtInf, Cler and EX (unused)",
            "Every class points to one row of the terrain cost table. Changing it changes where the class can go: a class given Fly crosses water and cliffs. The mount state (on foot, mounted, flying) is stored separately and always agrees with the type on the original discs.",
            MechanicStatus.Confirmed, "Class records and terrain table on the disc, tested in game", [new("Class movement type", Classes), new("Terrain costs", Movement)]),
        new("Movement", "Mounting", "Mount and Dismount are commands in the unit's menu",
            "Mounted and dismounted forms are separate classes. Mount is offered when the unit has a horse, its class has a mounted form and the terrain under it allows riding; Dismount works the other way. A rider's class, Move and movement type change with the form.",
            MechanicStatus.Confirmed, "Game code (menu checks 0x001BA1C0 and 0x001BA020, class pairs 0x0017DD00), tested in game", [new("Horse on the Live game page", Live), new("Class Move and movement type", Classes)]),
        new("Movement", "Horse HP", "Max horse HP = the horse item's durability pool × 10",
            "Each unit keeps its horse's HP with its own record. The 16 horses are items 0x205 to 0x214, from Thin Horse upward; giving a horse sets its HP to its max.",
            MechanicStatus.Confirmed, "Game code (0x0016DFD0), tested in game", [new("Horse durability pool", Items), new("Horse on the Live game page", Live)]),
        new("Movement", "Horses at the start of a battle", "A unit that can ride gets a Thin Horse at full HP; a unit that can't ride, or is marked dismounted, has no horse",
            "The horse stored with each character on the disc (Sinon Stallion for every starting character) is replaced when units are prepared, so it isn't offered for editing.",
            MechanicStatus.Located, "Game code (0x00172C70 gives item 0x205; the unit preparation clears the horse otherwise)", [new("Horse on the Live game page", Live), new("Default horse assignment", Rules, 265)], "The default horse can be changed (experimental). Giving horses to individual units, and how the game handles it, still need testing."),
    });

    /// <summary>Published terrain costs (gamekouryaku.com terrain list). Null means the terrain cannot be entered.</summary>
    public static readonly string[] TerrainColumns = ["Cav", "LtCav", "Fly", "Knt", "Armor", "Inf", "LtInf", "Thief", "Cler", "Comm", "Spec"];

    public sealed record TerrainCost(string Terrain, int Avoid, int?[] Costs, string Note = "");

    public static IReadOnlyList<TerrainCost> Terrain { get; } = Array.AsReadOnly(new TerrainCost[]
    {
        new("Road", 1, [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]),
        new("Plains", 2, [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2]),
        new("Grass", 3, [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2]),
        new("Thicket", 3, [2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2]),
        new("Bridge", 0, [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]),
        new("Floor", 0, [null, null, null, 1, 1, 1, 1, 1, 1, 1, 1]),
        new("Gate", 0, [1, 1, null, 1, 1, 1, 1, 1, 1, 1, 1], "Break it or use Locktouch"),
        new("Wilds", 5, [3, 2, 1, 2, 2, 2, 1, 1, 2, 2, null]),
        new("Sand", 0, [4, 3, 1, 3, null, 2, 1, 1, 1, 2, null]),
        new("Shoal", 0, [4, 3, 1, 3, null, 2, 1, 1, 2, 2, null]),
        new("Swamp", 0, [4, 3, 1, 2, null, 2, 2, 1, 2, 2, null], "Recovery while resting minus 20%"),
        new("Snowy Road", 0, [2, 2, 1, 2, 2, 2, 2, 2, 2, 2, 2]),
        new("Snowy Plains", 0, [2, 2, 1, 2, 2, 2, 2, 2, 2, 2, 2]),
        new("Forest", 9, [4, 3, 1, 2, 2, 2, 2, 1, 2, 3, 2]),
        new("Snowy Woods", 10, [7, 6, 1, 4, 4, 4, 3, 2, 3, 3, 2]),
        new("Mountains", 8, [6, 4, 1, 4, null, 3, 2, 2, 3, 3, 2]),
        new("Cliff", 0, [null, null, 1, 4, null, 3, 2, 2, 3, 3, null], "Avoid 0 without Climber"),
        new("Cave", 6, [2, 2, 1, 2, 2, 2, 2, 2, 2, 2, null]),
        new("Cave Interior", 2, [null, null, null, 1, 1, 1, 1, 1, 1, 1, null]),
        new("House", 5, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null], "Search finds items"),
        new("Shop", 5, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null]),
        new("Church", 5, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null], "Waiting restores HP each turn"),
        new("Beacon", 6, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null], "Unit vision +3"),
        new("Guard Tower", 6, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null], "Operates the drawbridge"),
        new("Manor", 7, [null, null, 1, 2, 2, 2, 2, 2, 2, 2, null]),
        new("Temple", 8, [2, 2, 1, 2, 2, 2, 2, 2, 2, 2, 2]),
        new("Castle", 10, [2, 2, 1, 2, 2, 2, 2, 2, 2, 2, 2]),
        new("Throne", 10, [null, null, null, 2, 2, 2, 2, 2, 2, 2, null]),
        new("Drawbridge", 0, [null, null, 1, null, null, null, null, null, null, null, null], "Lowered from a guard tower"),
        new("Jungle", 0, [null, null, 1, null, null, null, null, null, null, null, null]),
        new("Peak", 0, [null, null, 1, null, null, null, null, null, null, null, null]),
        new("River", 12, [null, null, 1, null, null, null, null, null, null, null, null], "Swimmer lets a unit cross"),
        new("Water", 15, [null, null, 1, null, null, null, null, null, null, null, null]),
        new("Wall", 0, [null, null, null, null, null, null, null, null, null, null, null]),
        new("Door", 0, [null, null, null, null, null, null, null, null, null, null, null], "Break it or use Locktouch"),
    });

    public static string StatusText(MechanicStatus status) => status switch
    {
        MechanicStatus.Confirmed => "Confirmed in game",
        MechanicStatus.Located => "Found in game code",
        _ => "From published notes, not found in code yet",
    };
}
