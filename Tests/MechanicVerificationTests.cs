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
            var historical = MechanicVerification.ForRule(1);
            Check(historical.Classification == VerificationClassification.StaticallyVerified && historical.PriorGameplayReported && !historical.CombinedGameplayVerified, "Historical game confirmation must remain separate from combined gameplay acceptance.");
            Check(historical.Description.Contains("Earlier in-game confirmation reported") && historical.Description.Contains("Combined gameplay verification pending"), "Visible text must distinguish reported prior gameplay from combined acceptance.");
            Check(MechanicVerification.ForRule(142).Classification == VerificationClassification.Experimental, "Experimental controls must retain their classification.");
            Check(MechanicVerification.ForRule(1162).Classification == VerificationClassification.StaticallyVerified, "Reviewed promotion windows must retain static classification.");
            Check(GameRules.All.All(r => MechanicVerification.ForRule(r.Id).Classification != VerificationClassification.Unreviewed), "Each registered rule needs an explicitly reviewed classification.");
            var unreviewed = MechanicVerification.ForRule(9999);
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
        test("Reviewed rule classifications cover Mechanics links without exposing hidden rules", () =>
        {
            var linked = Mechanics.All.SelectMany(m => m.Changes).Where(link => link.RuleId.HasValue).Select(link => link.RuleId!.Value).Distinct().ToArray();
            Check(linked.Length == 80, "Mechanics rule-link coverage changed; review the catalogue.");
            Check(linked.All(id => MechanicVerification.ForRule(id).Classification != VerificationClassification.Unreviewed), "A Mechanics-linked rule lacks a reviewed classification.");
            int[] hidden = [160,161,178,188,198,200,210,220,232,233,234,242];
            foreach (int id in hidden)
            {
                Check(!GameRules.ById(id).EditorVisible, $"Hidden rule {id} became visible.");
                Check(MechanicVerification.ForRule(id).Classification == VerificationClassification.Experimental, $"Hidden rule {id} lost its conservative classification.");
            }
            Check(GameRules.All.All(rule => !MechanicVerification.ForRule(rule.Id).CombinedGameplayVerified), "No combined candidate gameplay acceptance has been recorded.");
        });
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
