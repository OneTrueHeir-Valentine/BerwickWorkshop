namespace Berwick.Core;

public sealed record FormulaRecordSide(CharacterRecord Unit, ClassRecord? Class, ItemRecord Item,
    int? ProficiencyTenths, int? Cap, CharacterRecord? Opponent, ClassRecord? OpponentClass)
{
    // The calculator uses this approximation, not a claim of exact native permission or fractional rounding.
    public int CappedLevel() => ProficiencyTenths is int value && Cap is int cap && cap > 0
        ? Math.Min(value, cap * 10) : throw new EditException("The weapon or shield level and positive class cap are required for this estimate. Use manual inputs for other cases.");
}
public sealed record FormulaRecordPair(FormulaRecordSide Original, FormulaRecordSide Project);

/// <summary>Resolve the selected identities on both sides; keep runtime inputs separate from record data.</summary>
public static class FormulaRecordContext
{
    public static FormulaRecordPair Read(EditSession session, int unitId, int itemId, int? opponentId = null)
    {
        FormulaRecordSide Side(bool original)
        {
            CharacterRecord Character(int id) => original ? session.Disc.Characters.Single(c => c.Id == id) : session.EditedCharacter(id);
            ClassRecord? Class(CharacterRecord c) => session.Disc.Classes.Any(k => k.Id == c.ClassId)
                ? original ? session.Disc.Classes.Single(k => k.Id == c.ClassId) : session.EditedClass(c.ClassId) : null;
            var unit = Character(unitId); var kind = Class(unit);
            var item = original ? session.Disc.Items.Single(i => i.Id == itemId) : session.EditedItem(itemId);
            if (item.IsUnused) throw new EditException("The selected item has no comparable occupied record on both sides. Use manual inputs for a newly created item.");
            string? key = item.Category is "Small shield" or "Medium shield" or "Large shield"
                ? CharacterFields.Key(item.Category, "Level") : WeaponFamilies.LevelFor(item.Category);
            int? level = key is null ? null : original ? session.OriginalValue(EditSession.Characters, unitId, key) : session.Value(EditSession.Characters, unitId, key);
            string? capKey = key is null ? null : key[..^5] + "Cap";
            int? cap = capKey is null || kind is null ? null : original ? session.OriginalValue(EditSession.Classes,kind.Id,capKey) : session.Value(EditSession.Classes,kind.Id,capKey);
            var opponent = opponentId is int id ? Character(id) : null;
            return new(unit,kind,item,level,cap,opponent,opponent is null ? null : Class(opponent));
        }
        return new(Side(true), Side(false));
    }

    public static FormulaResult Compare(FormulaResult originalInputs, FormulaResult projectInputs) =>
        new(originalInputs.Original, projectInputs.Current, originalInputs.OriginalSteps, projectInputs.CurrentSteps);
}
