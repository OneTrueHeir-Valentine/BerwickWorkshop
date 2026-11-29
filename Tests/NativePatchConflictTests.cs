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
            var unrelated = probe with { Owner = "Unrelated feature" };
            Check(NativePatchConflicts.Find([shield, unrelated]).Count == 1, "Unknown owners cannot claim shared activation.");
            var badGroup = probe with { SharedActivation = "invented" };
            var badShield = shield with { SharedActivation = "invented" };
            Check(NativePatchConflicts.Find([badShield, badGroup]).Count == 1, "Unregistered shared activation must fail.");
            var outsideA = shield with { Offset = 0x100 };
            var outsideB = probe with { Offset = 0x102 };
            Check(NativePatchConflicts.Find([outsideA, outsideB]).Count == 1, "Shared activation cannot authorize other ranges.");
            var disjoint = probe with { Offset = 0x78, SharedActivation = null };
            Check(NativePatchConflicts.Find([shield, disjoint]).Count == 0, "Adjacent byte ranges are not overlaps.");
        });
        test("Exporter rejects unrecognized native source before planning", () =>
        {
            var rule = GameRules.ById(10);
            var goodWords = rule.EncodeBytes(0);
            var goodDisc = ChangeReviewTests.Fixture() with { RuleWords = new Dictionary<int, ReadOnlyMemory<byte>> { [10] = goodWords } };
            var good = new EditSession(goodDisc);
            good.Apply(EditSession.Rules, 10, new Dictionary<string, int> { [rule.Key] = 4 });
            Check(Exporter.PatchesFor(good, goodDisc).Count > 0, "A complete recognized guard plan must remain exportable.");
            var badWords = (byte[])goodWords.Clone(); badWords[0] ^= 0x80;
            var badDisc = goodDisc with { RuleWords = new Dictionary<int, ReadOnlyMemory<byte>> { [10] = badWords } };
            var bad = new EditSession(badDisc);
            bad.Apply(EditSession.Rules, 10, new Dictionary<string, int> { [rule.Key] = 4 });
            try { Exporter.PatchesFor(bad, badDisc); }
            catch (EditException ex) when (ex.Message.Contains("not recognized")) { return; }
            throw new InvalidOperationException("Exporter accepted an unrecognized native source.");
        });
        test("Native rule plan requires all matching companion writes", () =>
        {
            var rule = GameRules.ById(10);
            var original = rule.EncodeBytes(0);
            var target = rule.EncodeBytes(4);
            var alternate = rule.EncodeBytes(5);
            var writes = new List<NativePatchWrite>();
            for (int i = 0; i < rule.Sites.Count; i++)
            {
                var before = original.AsSpan(i * 4, 4).ToArray();
                var after = target.AsSpan(i * 4, 4).ToArray();
                if (!before.AsSpan().SequenceEqual(after)) writes.Add(new(rule.Name, rule.Sites[i].FileOffset, before, after));
            }
            Check(NativeRulePatchPlan.Check(rule, original, 4, writes).Count == 0, "A complete guard plan should pass.");
            Check(NativeRulePatchPlan.Check(rule, original, 0, []).Count == 0, "Vanilla must require no writes.");
            var duplicated = writes.Append(writes[0]).ToArray();
            Check(NativeRulePatchPlan.Check(rule, original, 4, duplicated).Count > 0, "Duplicate companion writes must be refused.");
            var extra = writes.Append(new NativePatchWrite(rule.Name, 0x70000, [0, 0, 0, 0], [1, 0, 0, 0])).ToArray();
            Check(NativeRulePatchPlan.Check(rule, original, 4, extra).Count > 0, "Unowned instruction writes must be refused.");
            var withoutLoader = writes.Where(w => w.Offset != 0x78).ToArray();
            Check(NativeRulePatchPlan.Check(rule, original, 4, withoutLoader).Any(s => s.Contains("0x78")), "Missing loader companion must name its location.");
            int different = Enumerable.Range(0, rule.Sites.Count).First(i => !target.AsSpan(i * 4, 4).SequenceEqual(alternate.AsSpan(i * 4, 4)) && writes.Any(w => w.Offset == rule.Sites[i].FileOffset));
            var mixed = writes.Select(w => w.Offset == rule.Sites[different].FileOffset ? w with { Replacement = alternate.AsSpan(different * 4, 4).ToArray() } : w).ToArray();
            Check(NativeRulePatchPlan.Check(rule, original, 4, mixed).Count > 0, "Mixed mutually exclusive settings must be refused.");
            var badSource = (byte[])original.Clone(); badSource[0] ^= 0x80;
            Check(NativeRulePatchPlan.Check(rule, badSource, 4, writes).Count > 0, "Unrecognized activation source must be refused.");
            Reject(() => NativeRulePatchPlan.Check(rule, original, 99, writes));
            Reject(() => NativeRulePatchPlan.Check(rule, original[..4], 4, writes));
            // Previously supported shield layouts must still be recognized and migrated as a complete plan.
            var selected = rule.Encode(4); var legacy = rule.Original.ToArray();
            Array.Copy(selected, legacy, 42);
            uint[] oldCalls = [0x0C08B998u, 0x0C08B9A2u, 0x0C08B9ACu, 0x0C08B9ACu];
            for (int i = 0; i < oldCalls.Length; i++) legacy[42 + i] = oldCalls[i];
            Array.Copy(selected, 74, legacy, 46, 28);
            var legacyBytes = legacy.SelectMany(BitConverter.GetBytes).ToArray();
            Check(rule.Decode(legacy) == 4, "Legacy shield source must remain recognized.");
            var next = rule.EncodeBytes(5); var migration = new List<NativePatchWrite>();
            for (int i = 0; i < rule.Sites.Count; i++)
            {
                var before = legacyBytes.AsSpan(i * 4, 4).ToArray();
                var after = next.AsSpan(i * 4, 4).ToArray();
                if (!before.AsSpan().SequenceEqual(after)) migration.Add(new(rule.Name, rule.Sites[i].FileOffset, before, after));
            }
            Check(NativeRulePatchPlan.Check(rule, legacyBytes, 5, migration).Count == 0, "A complete legacy-layout migration must remain supported.");
        });
    }
    private static void Reject(Action action) { try { action(); } catch (EditException) { return; } throw new InvalidOperationException("Invalid plan was accepted."); }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
