namespace Berwick.Core;

public static partial class GameRules
{
    public const string OutcomeThresholdGroup = "Post-combat outcome threshold";
    private static IEnumerable<GameRule> OutcomeFormulaRules()
    {
        // Identical instructions observed in both original executables. Keep branch
        // conditions and the final protection/roll machinery unchanged.
        yield return OutcomeTerm(268, "injuryEffect77Bonus", "Effect 77 injury bonus", InjuryGroup,
            "Added when the existing effect-77 check succeeds during the initial injury roll. The native eligibility check is unchanged.",
            0x00228AB8, 0x26100000u, 33, false);
        yield return OutcomeTerm(269, "outcomeStateDeduction", "Special-state deduction", OutcomeThresholdGroup,
            "Deduction used by the special state path. The existing conditional selection between zero and this amount is retained.",
            0x0022CDC4, 0x24020000u, 30, false);
        yield return OutcomeTerm(270, "outcomeUnhalvedDeduction", "Unhalved branch deduction", OutcomeThresholdGroup,
            "Deduction on the branch reached by Vulnerable or the alternate battle-state check. This branch does not halve the result.",
            0x0022CE0C, 0x26100000u, 50, true);
        yield return OutcomeTerm(271, "outcomeDeduction50", "Ordinary branch A deduction", OutcomeThresholdGroup,
            "The original 50-point operand in the ordinary threshold selection. The game still selects the branch and halves its result.",
            0x0022CE18, 0x24040000u, 50, false);
        yield return OutcomeTerm(272, "outcomeDeduction75", "Ordinary branch B deduction", OutcomeThresholdGroup,
            "The original 75-point operand in the ordinary threshold selection. The game still selects the branch and halves its result.",
            0x0022CE1C, 0x24030000u, 75, false);
        yield return new GameRule(273, "outcomeConditionalScaling", "Conditional outcome scaling",
            "Scales the accumulated threshold when the existing battle-state bit 0x00200000 is set. This does not change the state test or the final 0–100 clamp. The exact source of that state is still under investigation.",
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
