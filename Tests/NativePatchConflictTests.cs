using Berwick.Core;

internal static class NativePatchConflictTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Native patch overlap requires matching declared sharing", () =>
        {
            var shield = new NativePatchWrite("Shield guard", 0x74, [1, 2, 3, 4], [5, 6, 7, 8], "shared-loader");
            var probe = new NativePatchWrite("Callable probe", 0x76, [3, 4], [7, 8], "shared-loader");
            Check(NativePatchConflicts.Find([shield, probe]).Count == 0, "Declared matching shared bytes should coexist.");
            var wrong = probe with { Replacement = [9, 8] };
            Check(NativePatchConflicts.Find([shield, wrong]).Single().Contains("Callable probe"), "Conflicting shared bytes must identify the owner.");
            var undeclared = probe with { SharedActivation = null };
            Check(NativePatchConflicts.Find([shield, undeclared]).Count == 1, "Identical but undeclared overlap must fail.");
            var disjoint = probe with { Offset = 0x78, SharedActivation = null };
            Check(NativePatchConflicts.Find([shield, disjoint]).Count == 0, "Adjacent byte ranges are not overlaps.");
        });
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
