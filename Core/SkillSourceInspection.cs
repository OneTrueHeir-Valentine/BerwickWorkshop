namespace Berwick.Core;

/// <summary>A source of a skill in the selected project scenario, not a live eligibility result.</summary>
public sealed record SkillSourceRow(string Skill, string Source, string Evidence);
public sealed record SkillSourceReport(IReadOnlyList<SkillSourceRow> Rows, IReadOnlyList<string> Notes);

public static class SkillSourceInspection
{
    /// <summary>Read starting records and optional meal/furniture assumptions without altering the project.</summary>
    public static SkillSourceReport Read(EditSession session, int characterId, int? dishId = null, bool assumeMiracleFurniture = false)
    {
        var unit = session.EditedCharacter(characterId);
        var rows = new List<SkillSourceRow>();
        var notes = new List<string>();
        foreach (string skill in unit.Skills) rows.Add(new(skill, "Personal", "Stored in starting record"));
        if (session.Disc.ClassBytes.ContainsKey(unit.ClassId) && session.Disc.Classes.Any(c => c.Id == unit.ClassId))
        {
            var kind = session.EditedClass(unit.ClassId);
            foreach (string skill in kind.Skills) rows.Add(new(skill, $"Class: {kind.Name}", "Stored in class record"));
        }
        else notes.Add("The starting class is not in the class catalogue; its skill sources are not known here.");
        foreach (var learned in unit.Learned)
            rows.Add(new(learned.Skill, $"Learned at level {learned.Level}", unit.Level >= learned.Level
                ? "Starting level meets threshold; acquisition not proved" : "Future level threshold"));
        int mainhand = session.Value(EditSession.Characters, characterId, "mainhandSlot");
        int offhand = session.Value(EditSession.Characters, characterId, "offhandSlot");
        for (int slot = 1; slot <= CharacterFields.ItemSlots; slot++)
        {
            int item = session.Value(EditSession.Characters, characterId, $"item{slot}");
            if (item == 0) continue;
            if (!session.Disc.ItemBytes.ContainsKey(item) || !session.Disc.Items.Any(i => i.Id == item))
            {
                notes.Add($"Slot {slot}: item {item} is not in the item catalogue.");
                continue;
            }
            string selection = slot == mainhand || slot == offhand ? "Starting selector points at this slot; runtime eligibility unverified" : "Carried, not selected; activation unverified";
            foreach (var grant in SkillGrantBindings.All.Where(g => g.Source == "Equipment flag"))
                if (session.Value(EditSession.Items, item, $"effect{grant.Code}") != 0)
                    rows.Add(new(grant.Skill, $"Equipment slot {slot}: {session.EditedItem(item).DisplayName}", selection));
        }
        if (dishId is int dish)
        {
            if (!session.Disc.DishBytes.ContainsKey(dish) || !session.Disc.TasteBytes.ContainsKey(characterId))
                notes.Add("Meal or character taste record unavailable; no meal grants inferred.");
            else
            {
                int taste = session.Value(EditSession.Tastes, characterId, TasteData.Key(dish));
                if (taste < 0 || taste >= DishData.Sets) notes.Add("Unknown taste code; no meal grants inferred.");
                else foreach (var (code, _) in DishData.Effects(session.EditedBytes(EditSession.Dishes, dish), taste))
                    if (SkillGrantBindings.Food(code) is { } grant)
                        rows.Add(new(grant.Skill, $"Food: {DishData.Name(dish)} ({DishData.SetNames[taste]}, effect {code})", "Conditional on selected meal and active food effect"));
            }
        }
        if (characterId == 83)
        {
            string piece = session.IsRuleAvailable(258) ? GameRules.ById(258).Describe(session.Value(EditSession.Rules, 258, GameRules.ById(258).Key)) : "Maiden Statue (original assignment; current rule unavailable)";
            rows.Add(new("Miracle", $"Furniture: {piece}", assumeMiracleFurniture
                ? "Assumed display/activation conditions; Reese-specific behavior" : "Potential source; display conditions not supplied"));
        }
        notes.Add("Starting data and selected scenario only. Learned acquisition, equipment eligibility, food expiry, event flags and live battle state can differ. Duplicate source rows are intentional, not extra commands or charges.");
        return new(rows.OrderBy(r => r.Skill, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Source, StringComparer.Ordinal).ToArray(), notes.ToArray());
    }
}
