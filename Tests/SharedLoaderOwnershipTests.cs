using Berwick.Core;
using System.Buffers.Binary;

internal static class SharedLoaderOwnershipTests
{
    private static readonly GameRule Shield = GameRules.ById(10);
    private static readonly GameRule Knock = GameRules.ById(GameRules.KnockAwayCommandId);
    private static readonly GameRule[] Rules = [Shield, Knock];
    private static bool Loader(long offset) => (offset >= 0x74 && offset < 0x94) || offset == 0x26214;
    private static Dictionary<long, uint> LoaderWords(bool active)
    {
        var words = Shield.Encode(active ? 4 : 0);
        return Shield.Sites.Select((s, i) => (s.FileOffset, Word: words[i]))
            .Where(w => Loader(w.FileOffset)).ToDictionary(w => w.FileOffset, w => w.Word);
    }
    private static InspectionResult Source(int mask)
    {
        var loader = LoaderWords(mask != 0);
        var normalized = new Dictionary<int, ReadOnlyMemory<byte>>();
        var observed = new Dictionary<int, ReadOnlyMemory<byte>>();
        foreach (var rule in Rules)
        {
            int setting = rule.Id == Shield.Id ? ((mask & 1) != 0 ? 4 : 0) : ((mask & 2) != 0 ? 1 : 0);
            var raw = rule.EncodeBytes(setting);
            for (int i = 0; i < rule.Sites.Count; i++)
                if (loader.TryGetValue(rule.Sites[i].FileOffset, out uint word))
                    BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(i * 4, 4), word);
            Require(rule.Decode(raw) == setting, "Fixture failed to decode.");
            normalized[rule.Id] = rule.EncodeBytes(setting);
            observed[rule.Id] = raw;
        }
        var fixture = ChangeReviewTests.Fixture();
        return fixture with { Profile = fixture.Profile! with { Name = "English v2.3" }, IsModified = mask != 0,
            RuleWords = normalized, ObservedRuleWords = observed };
    }
    private static EditSession Target(InspectionResult source, int mask, bool reverse = false)
    {
        var session = new EditSession(source);
        foreach (var rule in reverse ? Rules.Reverse() : Rules)
        {
            int setting = rule.Id == Shield.Id ? ((mask & 1) != 0 ? 4 : 0) : ((mask & 2) != 0 ? 1 : 0);
            if (session.Value(EditSession.Rules, rule.Id, rule.Key) != setting)
                session.Apply(EditSession.Rules, rule.Id, new Dictionary<string,int> { [rule.Key] = setting });
        }
        return session;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    internal static void Run(Action<string, Action> test)
    {
        test("Shared loader follows all owner transitions independently of edit order", () =>
        {
            for (int from = 0; from < 4; from++)
            for (int to = 0; to < 4; to++)
            {
                var source = Source(from);
                var a = NativeExtensionActivation.PlanForRules(source, Target(source, to));
                var b = NativeExtensionActivation.PlanForRules(source, Target(source, to, true));
                Require(a.SequenceEqual(b), $"Edit order changed {from}->{to}.");
                var before = LoaderWords(from != 0);
                var after = LoaderWords(to != 0);
                Require(a.Count == before.Count(kv => after[kv.Key] != kv.Value), $"Wrong write count {from}->{to}.");
                foreach (var word in a)
                {
                    Require(before[word.FileOffset] == word.Expected && after[word.FileOffset] == word.Replacement, "Wrong source or target word.");
                    before[word.FileOffset] = word.Replacement;
                }
                Require(before.All(kv => after[kv.Key] == kv.Value), $"Wrong final loader {from}->{to}.");
            }
        });
        test("Exporter preserves shared loader and verifies actual source words", () =>
        {
            // Activating Knock Away itself also needs a real menu archive. That is covered by disc integration, not this fixture.
            foreach (var (from, to) in new[] { (3,2), (2,3), (3,1), (1,0), (0,1), (3,0), (2,1), (2,0) })
            {
                var source = Source(from);
                var exe = source.ExecutableFile!;
                var actual = new Dictionary<long, uint>();
                foreach (var rule in Rules)
                {
                    var raw = source.OriginalRuleBytes(rule.Id);
                    for (int i = 0; i < rule.Sites.Count; i++)
                        actual[rule.Sites[i].FileOffset] = BinaryPrimitives.ReadUInt32LittleEndian(raw.Span.Slice(i*4,4));
                }
                var patches = Exporter.PatchesFor(Target(source, to), source);
                var used = new HashSet<long>();
                foreach (var patch in patches)
                {
                    long offset = patch.Offset - exe.Offset;
                    Require(used.Add(offset), "Duplicate executable write.");
                    Require(patch.Expected is { Length: 4 } && patch.Bytes.Length == 4 && actual.ContainsKey(offset), "Unexpected executable write.");
                    Require(BinaryPrimitives.ReadUInt32LittleEndian(patch.Expected!) == actual[offset], $"Incorrect expected word at {offset:X}.");
                    actual[offset] = BinaryPrimitives.ReadUInt32LittleEndian(patch.Bytes);
                }
                Require(LoaderWords(to != 0).All(kv => actual[kv.Key] == kv.Value), $"Wrong exported loader {from}->{to}.");
                foreach (var rule in Rules)
                {
                    int setting = rule.Id == Shield.Id ? ((to & 1) != 0 ? 4 : 0) : ((to & 2) != 0 ? 1 : 0);
                    Require(rule.Decode(rule.Sites.Select(s => actual[s.FileOffset]).ToArray()) == setting, "Export did not decode to the selected rule.");
                }
            }
        });
        test("Combined native rules normalize from the unchanged executable", () =>
        {
            var source = Source(3);
            var executable = new byte[4 * 1024 * 1024];
            foreach (var rule in Rules)
            {
                var raw = source.OriginalRuleBytes(rule.Id);
                for (int i = 0; i < rule.Sites.Count; i++)
                    raw.Span.Slice(i*4,4).CopyTo(executable.AsSpan((int)rule.Sites[i].FileOffset,4));
            }
            var normalized = GameRules.Normalize(executable);
            foreach (var rule in Rules)
                Require(GameRules.WordsAt(normalized, rule).SequenceEqual(rule.Original), $"Normalization left instructions for {rule.Name}.");
        });
        test("Shared loader planning refuses missing or inconsistent source ownership", () =>
        {
            var source = Source(3);
            var raw = source.ObservedRuleWords!.ToDictionary(kv => kv.Key, kv => kv.Value);
            raw.Remove(Knock.Id);
            void Reject(InspectionResult bad, string reason)
            {
                try { _ = NativeExtensionActivation.PlanForRules(bad, Target(bad, 2)); }
                catch (EditException) { return; }
                throw new InvalidOperationException(reason);
            }
            Reject(source with { ObservedRuleWords = raw }, "Missing source instructions were accepted.");
            raw[Knock.Id] = Knock.EncodeBytes(0);
            Reject(source with { ObservedRuleWords = raw }, "Inconsistent rule state was accepted.");
            var broken = source.OriginalRuleBytes(Knock.Id).ToArray();
            int i = Enumerable.Range(0, Knock.Sites.Count).First(n => Knock.Sites[n].FileOffset == 0x84);
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(i * 4, 4), 0x2000);
            raw[Knock.Id] = broken;
            Reject(source with { ObservedRuleWords = raw }, "Unknown loader words were accepted.");
        });
    }
}
