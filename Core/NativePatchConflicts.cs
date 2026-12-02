namespace Berwick.Core;

/// <summary>A write to the game program: its range, the original bytes it expects, and who owns it.</summary>
public sealed record NativePatchWrite(string Owner, long Offset, byte[] Original, byte[] Replacement, string? SharedActivation = null);

/// <summary>Ranges may only overlap when they're declared shared and write the same bytes.</summary>
public static class NativePatchConflicts
{
    /// <summary>Marks the words that load the reserved page (program header and heap start), which several rules may write.</summary>
    public const string SharedLoader = "shared-loader";
    // The owners that put code in the reserved page and so may share its loader words.
    private static readonly HashSet<string> LoaderOwners = new(StringComparer.Ordinal) { "Shield guard", "Knock Away use", "Callable probe" };

    public static IReadOnlyList<string> Find(IEnumerable<NativePatchWrite> writes)
    {
        var ordered = writes.OrderBy(w => w.Offset).ToArray();
        var issues = new List<string>();
        foreach (var w in ordered)
            if (string.IsNullOrWhiteSpace(w.Owner) || w.Offset < 0 || w.Original.Length == 0 || w.Original.Length != w.Replacement.Length || w.Offset > long.MaxValue - w.Original.Length)
                throw new EditException("A native patch has an invalid owner, range or original value.");
        for (int i = 0; i < ordered.Length; i++)
        for (int j = i + 1; j < ordered.Length && ordered[j].Offset < ordered[i].Offset + ordered[i].Original.Length; j++)
        {
            var a = ordered[i]; var b = ordered[j];
            long start = Math.Max(a.Offset, b.Offset), end = Math.Min(a.Offset + a.Original.Length, b.Offset + b.Original.Length);
            int length = checked((int)(end - start)), ai = checked((int)(start - a.Offset)), bi = checked((int)(start - b.Offset));
            bool knownRange = start >= 0x74 && end <= 0x94 || start >= 0x26214 && end <= 0x26218;
            bool declared = a.Owner != b.Owner && LoaderOwners.Contains(a.Owner) && LoaderOwners.Contains(b.Owner) && knownRange && a.SharedActivation == SharedLoader && b.SharedActivation == SharedLoader;
            bool equal = a.Original.AsSpan(ai, length).SequenceEqual(b.Original.AsSpan(bi, length)) &&
                a.Replacement.AsSpan(ai, length).SequenceEqual(b.Replacement.AsSpan(bi, length));
            if (!declared || !equal)
                issues.Add($"{a.Owner} and {b.Owner} conflict at executable offset 0x{start:X}; their overlapping instructions aren't a matching declared shared activation.");
        }
        return issues.AsReadOnly();
    }
}
