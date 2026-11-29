using System.Security.Cryptography;

namespace Berwick.Core;

/// <summary>A reviewed original-byte region, not permission to overwrite arbitrary padding.</summary>
public sealed record ExtensionRegion(int Offset, int Length, string OriginalSha256);
public sealed record ExtensionRequest(string Owner, int Bytes, int Alignment = 4);
public sealed record ExtensionAllocation(string Owner, int Offset, int Length)
{
    public uint Address => GameRules.ReservedAddress + (uint)Offset;
    public long FileOffset => GameRules.ReservedFile + Offset;
}

/// <summary>Deterministic, fail-closed planning for the existing reserved page. Does not write the ELF or activate the page.</summary>
public static class NativeExtensionLayout
{
    public static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Derive reservations from the existing rules, including the shield display routines.
    // The header and heap instructions remain shared activation sites outside this allocation space.
    public static IReadOnlyList<int> ExistingWordOffsets() => GameRules.All.SelectMany(r => r.Sites)
        .Where(s => s.FileOffset >= GameRules.ReservedFile && s.FileOffset < GameRules.ReservedFile + GameRules.ReservedLength)
        .Select(s => checked((int)(s.FileOffset - GameRules.ReservedFile))).Distinct().Order().ToArray();

    public static IReadOnlyList<ExtensionAllocation> Plan(byte[] japanesePage, byte[] englishPage,
        IEnumerable<ExtensionRegion> reviewedRegions, IEnumerable<ExtensionRequest> requests)
    {
        if (japanesePage.Length != GameRules.ReservedLength || englishPage.Length != GameRules.ReservedLength)
            throw new EditException("Both original reserved pages are required.");
        var allowed = new bool[GameRules.ReservedLength];
        var occupied = new bool[allowed.Length];
        foreach (int offset in ExistingWordOffsets())
        {
            if (offset < 0 || offset > occupied.Length - 4) throw new EditException("An existing rule crosses the reserved page boundary.");
            Array.Fill(occupied, true, offset, 4);
        }
        foreach (var region in reviewedRegions.OrderBy(r => r.Offset))
        {
            if (region.Offset < 0 || region.Length <= 0 || region.Offset > allowed.Length - region.Length)
                throw new EditException("Reviewed region falls outside the reserved page.");
            var jp = japanesePage.AsSpan(region.Offset, region.Length);
            var en = englishPage.AsSpan(region.Offset, region.Length);
            if (!jp.SequenceEqual(en) || !string.Equals(Hash(jp), region.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                throw new EditException("Original-byte evidence does not match both editions.");
            for (int i = region.Offset; i < region.Offset + region.Length; i++)
            {
                if (occupied[i] || allowed[i]) throw new EditException("Reviewed region overlaps an existing reservation or another region.");
                allowed[i] = true;
            }
        }
        var result = new List<ExtensionAllocation>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var request in requests.OrderBy(r => r.Owner, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(request.Owner) || !names.Add(request.Owner) || request.Bytes <= 0 || request.Bytes > allowed.Length
                || request.Alignment < 4 || request.Alignment > allowed.Length || (request.Alignment & (request.Alignment - 1)) != 0)
                throw new EditException("Invalid or duplicate extension allocation request.");
            int start = -1;
            for (int offset = 0; offset <= allowed.Length - request.Bytes; offset += request.Alignment)
            {
                bool fits = true;
                for (int i = offset; i < offset + request.Bytes; i++) if (!allowed[i] || occupied[i]) { fits = false; break; }
                if (fits) { start = offset; break; }
            }
            if (start < 0) throw new EditException($"No reviewed space for {request.Owner} ({request.Bytes} bytes).");
            Array.Fill(occupied, true, start, request.Bytes);
            result.Add(new(request.Owner, start, request.Bytes));
        }
        return result.AsReadOnly();
    }
}
