using Berwick.Core;

internal static class TemporarySkillAssignmentTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Research grant model preserves independent sources and separates numerical stacking", () =>
        {
            var state = new TemporarySkillAssignments();
            var food = new TemporarySkillSource(TemporarySkillSourceKind.Food, 1, 0);
            var weapon = new TemporarySkillSource(TemporarySkillSourceKind.Equipment, 2, 0);
            var duplicate = weapon with { Instance = 1 };
            var innate = new HashSet<int> { 5 };
            state.Replace(food, [new(food, 5), new(food, 6, 3)]);
            state.Replace(weapon, [new(weapon, 6, 10)]);
            state.Replace(duplicate, [new(duplicate, 6, 10)]);
            Check(state.HasSkill(6, innate) && state.Bonus(6, SkillBonusStacking.Add, 100) == 23, "Additive stacking incorrect.");
            Check(state.Bonus(6, SkillBonusStacking.Highest, 100) == 10 && state.Bonus(6, SkillBonusStacking.Unique, 100) == 13, "Other stacking policies incorrect.");
            state.Remove(weapon); Check(state.HasSkill(6, innate), "Removal erased another source.");
            state.Remove(duplicate); state.Remove(food);
            Check(state.HasSkill(5, innate) && !state.HasSkill(6, innate), "Innate or expired skill incorrect.");
        });
    }
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
