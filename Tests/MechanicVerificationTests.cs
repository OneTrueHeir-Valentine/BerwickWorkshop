using Berwick.Core;

internal static class MechanicVerificationTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Rule verification separates prior gameplay, export, and combined acceptance", () =>
        {
            var shield = MechanicVerification.ForRule(10);
            Check(shield.Classification == VerificationClassification.GameplayVerified, "Prior shield gameplay evidence missing.");
            Check(!shield.CombinedGameplayVerified, "Prior evidence must not imply combined acceptance.");
            var injury = MechanicVerification.ForRule(268);
            Check(injury.Classification == VerificationClassification.StaticallyVerified && injury.ExportTested, "Injury source and export evidence missing.");
            Check(!injury.CombinedGameplayVerified, "Export must not imply gameplay acceptance.");
            var conditional = MechanicVerification.ForRule(273);
            Check(conditional.Classification == VerificationClassification.Experimental && !conditional.CombinedGameplayVerified, "Unresolved conditional scaling must remain experimental.");
            Check(MechanicVerification.ForRule(267).Classification == VerificationClassification.Experimental, "Untested Parry scaling must remain experimental.");
        });
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
