using Berwick.Core;

internal static class CombinedAcceptanceTests
{
    internal static void Run(Action<string, Action> test) => test("Combined acceptance plan retains separate vanilla and experimental controls", () =>
    {
        var combined = CombinedAcceptancePlans.Combined;
        Check(CombinedAcceptancePlans.Vanilla.Count == 0, "Vanilla control must not edit rules.");
        Check(combined.Select(x => x.Id).Distinct().Count() == combined.Count, "Duplicate combined rule.");
        foreach (int id in new[] { 10, 267, 257, 246, 268, 269, 270, 271, 272, 273 })
            Check(combined.Any(x => x.Id == id), $"Combined acceptance is missing rule {id}.");
        Check(CombinedAcceptancePlans.OutcomeOnly.Select(x => x.Id).SequenceEqual(new[] { 268, 269, 270, 271, 272, 273 }), "Outcome control must isolate the six outcome rules.");
        foreach (var (id, value) in combined)
        {
            var rule = GameRules.ById(id);
            Check(rule.Decode(rule.Encode(value)) == value, $"Acceptance setting for rule {id} is not supported.");
        }
    });
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
