using System.Globalization;
using System.Reflection;
using Berwick.Core;

internal static class NativeSiteInventoryTests
{
    internal static void Run(Action<string, Action> test) => test("Historical native site inventory detects unexpected owners and original instructions", () =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Berwick.Tests.NativeSiteInventory")
            ?? throw new InvalidOperationException("Native site inventory is missing.");
        using var reader = new StreamReader(stream);
        var expected = new Dictionary<(int Id, uint Address), uint>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;
            var c = line.Split('\t');
            if (c.Length != 3) throw new InvalidOperationException("Malformed native inventory.");
            var key = (int.Parse(c[0]), uint.Parse(c[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            if (!expected.TryAdd(key, uint.Parse(c[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture)))
                throw new InvalidOperationException($"Duplicated site {key} in native inventory.");
        }
        var actual = new Dictionary<(int Id, uint Address), uint>();
        foreach (var rule in GameRules.All)
            for (var i = 0; i < rule.Sites.Count; i++)
            {
                var site = rule.Sites[i];
                if (!actual.TryAdd((rule.Id, site.Address), rule.Original[i])) throw new InvalidOperationException($"Duplicate site in {rule.Name}.");
                long expectedOffset = site.Address < 0x100000 ? site.Address : site.Address >= 0x00571000 && site.Address < 0x00572000 ? 0x3B5000L + site.Address - 0x00571000 : site.Address - 0xFFF00L;
                if (site.FileOffset != expectedOffset) throw new InvalidOperationException($"Unexpected executable offset for rule {rule.Id}, address 0x{site.Address:X}.");
            }
        foreach (var (site, original) in expected)
            if (!actual.TryGetValue(site, out var word) || word != original)
                throw new InvalidOperationException($"Missing or changed native site: rule {site.Id}, address 0x{site.Address:X}.");
        foreach (var site in actual.Keys)
            if (!expected.ContainsKey(site)) throw new InvalidOperationException($"Unexpected native site: rule {site.Id}, address 0x{site.Address:X}.");
    });
}
