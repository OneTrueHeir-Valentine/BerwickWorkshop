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
            var unreviewed = MechanicVerification.ForRule(1);
            Check(unreviewed.Classification == VerificationClassification.Unreviewed && unreviewed.Description.Contains("Verification not reviewed") && !unreviewed.CombinedGameplayVerified, "Unreviewed controls must not imply acceptance.");
            var conditional = MechanicVerification.ForRule(273);
            Check(conditional.Classification == VerificationClassification.Experimental && !conditional.CombinedGameplayVerified, "Unresolved conditional scaling must remain experimental.");
            var parry = MechanicVerification.ForRule(267);
            Check(parry.Classification == VerificationClassification.GameplayVerified && parry.ExportTested, "Prior Parry gameplay and export evidence must be preserved.");
            Check(!parry.CombinedGameplayVerified, "Prior Parry gameplay must not imply combined acceptance.");
            var furnitureAmount = MechanicVerification.ForRule(246);
            Check(furnitureAmount.Classification == VerificationClassification.GameplayVerified && furnitureAmount.ExportTested && !furnitureAmount.CombinedGameplayVerified, "The tested furniture bonus amount must preserve prior acceptance, with combined gameplay pending.");
            var furniture = MechanicVerification.ForRule(257);
            Check(furniture.Classification == VerificationClassification.GameplayVerified && furniture.ExportTested, "Prior furniture reassignment acceptance must be preserved.");
            Check(!furniture.CombinedGameplayVerified && furniture.Description.Contains("selected settings"), "Prior acceptance must identify its limited scope and preserve combined pending.");
            var furnitureMechanic = Mechanics.All.SingleOrDefault(m => m.Name == "Furniture shield block bonus");
            Check(furnitureMechanic is not null && furnitureMechanic.Changes.Any(link => link.RuleId == 257), "Furniture reassignment verification must be reachable from Mechanics.");
        });
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
