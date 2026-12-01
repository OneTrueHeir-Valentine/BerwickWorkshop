namespace Berwick.Core;

public static partial class GameRules
{
    public const string OutcomeThresholdGroup = "Post-combat outcome threshold";
    private static IEnumerable<GameRule> OutcomeFormulaRules()
    {
        // Identical instructions observed in both original executables. Keep branch
        // conditions and the final protection/roll machinery unchanged.
        yield return OutcomeTerm(268, "injuryEffect77Bonus", "Effect 77 injury bonus", InjuryGroup,
            "Added when the effect 77 check passes during the first injury roll.",
            0x00228AB8, 0x26100000u, 33, false);
        yield return OutcomeTerm(269, "outcomeStateDeduction", "Special-state deduction", OutcomeThresholdGroup,
            "Deduction on the special state path. The game still picks between 0 and this amount.",
            0x0022CDC4, 0x24020000u, 30, false);
        yield return OutcomeTerm(270, "outcomeUnhalvedDeduction", "Unhalved branch deduction", OutcomeThresholdGroup,
            "Deduction on the branch reached through Vulnerable or the other battle state check. This branch isn't halved.",
            0x0022CE0C, 0x26100000u, 50, true);
        yield return OutcomeTerm(271, "outcomeDeduction50", "Ordinary branch A deduction", OutcomeThresholdGroup,
            "The 50 point value in the normal threshold choice. The game still picks the branch and halves the result.",
            0x0022CE18, 0x24040000u, 50, false);
        yield return OutcomeTerm(272, "outcomeDeduction75", "Ordinary branch B deduction", OutcomeThresholdGroup,
            "The 75 point value in the normal threshold choice. The game still picks the branch and halves the result.",
            0x0022CE1C, 0x24030000u, 75, false);
        yield return new GameRule(273, "outcomeConditionalScaling", "Conditional outcome scaling",
            "Multiplies the total when battle state bit 0x00200000 is set. The state check and the 0 to 100 cap don't change. Where that state comes from isn't known yet.",
            RuleKind.Choice, 0, 3, 1, ["Unchanged", "Double (normal)", "Quadruple", "Zero"],
            [new RuleSite(0x0022CEE8, n => n switch { 0 => 0x00108000u, 1 => 0x00108040u, 2 => 0x00108080u, _ => 0x0000802Du },
                w => w switch { 0x00108000u => 0, 0x00108040u => 1, 0x00108080u => 2, 0x0000802Du => 3, _ => null })], false)
        { Group = OutcomeThresholdGroup, Short = "Conditional scaling" };
    }

    private static GameRule OutcomeTerm(int id, string key, string name, string group, string description,
        uint address, uint upper, int normal, bool negative) => new(id, key, name, description,
            RuleKind.Limit, 0, 100, normal, null,
            [new RuleSite(address, n => upper | (ushort)(negative ? -n : n),
                w => negative ? Negative(w, upper, 100) : Imm(w, upper, 100))], false)
        { Group = group, Short = name };
}
