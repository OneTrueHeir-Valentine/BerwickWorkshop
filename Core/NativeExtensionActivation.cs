namespace Berwick.Core;

/// <summary>A planned shared activation word, relative to the executable file, not the ISO.</summary>
public readonly record struct ExtensionActivationWord(long FileOffset, uint Expected, uint Replacement);

/// <summary>Plans the one shared segment and heap transition. Does not authorize page bytes or emit an export.</summary>
public static class NativeExtensionActivation
{
    public static IReadOnlyList<ExtensionActivationWord> Plan(IReadOnlyDictionary<long, uint> observed,
        IEnumerable<string> currentOwners, IEnumerable<string> requestedOwners)
    {
        bool current = Active(currentOwners), requested = Active(requestedOwners);
        var changes = new List<ExtensionActivationWord>();
        foreach (var site in GameRules.ReservedPageSites(s => s != 0))
        {
            uint expected = site.Encode(current ? 1 : 0), replacement = site.Encode(requested ? 1 : 0);
            if (!observed.TryGetValue(site.FileOffset, out uint actual) || actual != expected)
                throw new EditException($"Shared activation state differs at executable offset 0x{site.FileOffset:X}.");
            if (expected != replacement) changes.Add(new(site.FileOffset, expected, replacement));
        }
        return changes.AsReadOnly();
    }

    private static bool Active(IEnumerable<string> owners)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (string owner in owners)
            if (string.IsNullOrWhiteSpace(owner) || !unique.Add(owner))
                throw new EditException("Invalid or duplicate shared activation owner.");
        return unique.Count != 0;
    }
}
