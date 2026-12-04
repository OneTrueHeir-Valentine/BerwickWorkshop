namespace Berwick.Core;

/// <summary>Checks that a rule's writes add up to one complete, known setting.</summary>
public static class NativeRulePatchPlan
{
    public static IReadOnlyList<string> Check(GameRule rule, ReadOnlySpan<byte> original, int setting, IReadOnlyList<NativePatchWrite> writes, bool includeSharedLoader = true)
    {
        if (original.Length != rule.Length) throw new EditException($"The original instructions for {rule.Name} are incomplete.");
        var desired = rule.EncodeBytes(setting);
        var issues = new List<string>();
        if (rule.Decode(original) is null)
            issues.Add($"The original instructions for {rule.Name} aren't recognized; choose a supported source before exporting.");
        var expectedOffsets = new HashSet<long>();
        for (int i = 0; i < rule.Sites.Count; i++)
        {
            if (!includeSharedLoader && GameRules.IsSharedLoaderSite(rule.Sites[i])) continue;
            long offset = rule.Sites[i].FileOffset;
            var before = original.Slice(i * 4, 4);
            var after = desired.AsSpan(i * 4, 4);
            if (before.SequenceEqual(after)) continue;
            expectedOffsets.Add(offset);
            var matching = writes.Where(w => w.Offset == offset).ToArray();
            if (matching.Length != 1)
            {
                issues.Add($"{rule.Name} needs one matching companion instruction at executable offset 0x{offset:X}; the patch plan is incomplete or duplicated.");
                continue;
            }
            var write = matching[0];
            if (write.Owner != rule.Name || !write.Original.AsSpan().SequenceEqual(before) || !write.Replacement.AsSpan().SequenceEqual(after))
                issues.Add($"{rule.Name} has incompatible original or selected-setting bytes at executable offset 0x{offset:X}.");
        }
        foreach (var write in writes)
            if (!expectedOffsets.Contains(write.Offset))
                issues.Add($"{rule.Name} has an unexpected instruction write at executable offset 0x{write.Offset:X}.");
        return issues.AsReadOnly();
    }
}
