using System.Reflection;
using Berwick.Core;

internal static class RuleInventoryTests
{
    internal static void Run(Action<string, Action> test) => test("Independent historical rule inventory detects identifier, default, range and interface drift", () =>
    {
        using var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Berwick.Tests.RuleInventory")
            ?? throw new InvalidOperationException("Independent rule inventory is missing.");
        using var reader = new StreamReader(input);
        var expected = new Dictionary<int, (string Key, int Default, int Min, int Max, string Availability)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;
            var cells = line.Split('\t');
            if (cells.Length != 6) throw new InvalidOperationException("Malformed independent rule inventory.");
            int id = int.Parse(cells[0]);
            if (!expected.TryAdd(id, (cells[1], int.Parse(cells[2]), int.Parse(cells[3]), int.Parse(cells[4]), cells[5])))
                throw new InvalidOperationException($"Duplicate expected rule ID {id}.");
        }
        var actual = GameRules.All.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.ToArray());
        foreach (var (id, spec) in expected)
        {
            Check(actual.TryGetValue(id, out var matches), $"Expected rule {id} is missing.");
            Check(matches!.Length == 1, $"Rule {id} is duplicated.");
            var rule = matches[0];
            Check(rule.Key == spec.Key && rule.Default == spec.Default && rule.Min == spec.Min && rule.Max == spec.Max, $"Rule {id} changed its key, default or supported bounds.");
            var availability = rule.Confirmed ? "Confirmed" : rule.EditorVisible ? "Experimental" : "Hidden";
            Check(availability == spec.Availability, $"Rule {id} changed its interface availability.");
            Check(rule.Decode(rule.Encode(rule.Default)) == rule.Default, $"Rule {id} cannot round-trip its original default.");
            // These are independent domains: the two named numeric pairs are unordered;
            // the two random ranges and campaign windows are ordered inclusive ranges.
            bool range = id is 13 or 168 || id >= 1000;
            bool pair = id is 236 or 237;
            Check((rule.Kind == RuleKind.Range) == range && (rule.Kind == RuleKind.Pair) == pair, $"Rule {id} changed its setting domain.");
            for (int value = spec.Min; value <= spec.Max; value++)
            {
                int low = value >> 8, high = value & 255, limit = spec.Max & 255;
                bool valid = range ? low <= limit && high <= limit && low <= high : pair ? low <= limit && high <= limit : true;
                try
                {
                    var words = rule.Encode(value);
                    Check(valid, $"Rule {id} accepted invalid setting {value}.");
                    Check(rule.Decode(words) == value, $"Rule {id} failed to decode supported setting {value}.");
                }
                catch (EditException)
                {
                    Check(!valid, $"Rule {id} rejected supported setting {value}.");
                }
            }
            bool rejectedBelow = false, rejectedAbove = false;
            try { rule.Encode(spec.Min - 1); } catch (EditException) { rejectedBelow = true; }
            try { rule.Encode(spec.Max + 1); } catch (EditException) { rejectedAbove = true; }
            Check(rejectedBelow && rejectedAbove, $"Rule {id} accepted an out-of-range boundary.");
            Check(rule.Decode(Enumerable.Repeat(0xDEADBEEFu, rule.Sites.Count).ToArray()) is null, $"Rule {id} decoded unrecognized instructions.");
        }
        foreach (var id in actual.Keys) Check(expected.ContainsKey(id), $"Unexpected rule {id}; review and update the inventory.");
    });
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
