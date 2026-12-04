using System.Buffers.Binary;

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

    // Read the actual source loader once, and derive ownership from all recognized rules,
    // not only the rules edited in this project. Legacy shield layouts need no page.
    public static IReadOnlyList<ExtensionActivationWord> PlanForRules(InspectionResult disc, EditSession session)
    {
        var observed = new Dictionary<long, uint>();
        var current = new List<string>();
        var requested = new List<string>();
        foreach (var rule in GameRules.All.Where(r => r.Sites.Any(GameRules.IsSharedLoaderSite)))
        {
            if (!disc.RuleWords.ContainsKey(rule.Id))
            {
                if (disc.ObservedRuleWords is null && disc.IsVerifiedOriginal) continue;
                throw new EditException($"Cannot determine whether {rule.Name} needs the shared executable loader.");
            }
            var raw = disc.OriginalRuleBytes(rule.Id);
            if (rule.Decode(raw.Span) is not int setting || session.OriginalValue(EditSession.Rules, rule.Id, rule.Key) != setting)
                throw new EditException($"The original instructions for {rule.Name} aren't recognized.");
            var encoded = rule.Encode(setting);
            var original = rule.Original;
            bool sameOwnWords = true, usesPage = false;
            for (int i = 0; i < rule.Sites.Count; i++)
            {
                var site = rule.Sites[i];
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(raw.Span.Slice(i * 4, 4));
                if (GameRules.IsSharedLoaderSite(site))
                {
                    if (observed.TryGetValue(site.FileOffset, out uint earlier) && earlier != word)
                        throw new EditException("The rules disagree on the original executable loader.");
                    observed[site.FileOffset] = word;
                    usesPage |= encoded[i] != original[i];
                }
                else if (encoded[i] != word) sameOwnWords = false;
            }
            bool ownsPage = usesPage && sameOwnWords;
            if (ownsPage) current.Add(rule.Name);
            if (!session.IsEdited(EditSession.Rules, rule.Id))
            {
                if (ownsPage) requested.Add(rule.Name);
                continue;
            }
            var target = rule.Encode(session.Value(EditSession.Rules, rule.Id, rule.Key));
            if (Enumerable.Range(0, rule.Sites.Count).Any(i => GameRules.IsSharedLoaderSite(rule.Sites[i]) && target[i] != original[i]))
                requested.Add(rule.Name);
        }
        return Plan(observed, current, requested);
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
