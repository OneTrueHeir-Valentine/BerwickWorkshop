namespace Berwick.Core;

public sealed record ReviewIssue(string Severity, string Code, string Message, string Table = "", int? Id = null);
public sealed record FileChange(string File, long Offset, int Length, string Original, string Current, string Change = "");

/// <summary>A change whose original bytes differ from the disc at Offset (the first byte that differs).</summary>
public sealed record PatchMismatch(DiscPatch Patch, long Offset, byte[] Expected, byte[] Found)
{
    public string Describe() =>
        $"{Patch.Source?.Text ?? $"Change at disc offset 0x{Patch.Offset:X}"}: Workshop expected {Show(Expected)} on the disc, but found {Show(Found)}.";
    private static string Show(byte[] bytes) => bytes.Length == 1 ? $"{bytes[0]} (0x{bytes[0]:X2})"
        : bytes.Length <= 16 ? Convert.ToHexString(bytes) : $"{Convert.ToHexString(bytes, 0, 16)}... ({bytes.Length} bytes)";
}

public sealed record ProjectReview(IReadOnlyList<ChangeEntry> Changes, IReadOnlyList<ReviewIssue> Issues,
    IReadOnlyList<DiscPatch> Patches, IReadOnlyList<FileChange> Files)
{
    public bool CanExport => Issues.All(i => i.Severity != "Error");

    public static ProjectReview Build(EditSession session)
    {
        var manifest = ChangeManifest.Inspect(session);
        var changes = manifest.Changes;
        var issues = DependencyChecks.Analyze(session).ToList();
        issues.AddRange(manifest.Warnings);
        int untested = changes.Count(c => c.File != "Project only" && c.Evidence?.Experimental == true);
        if (untested > 0)
            issues.Add(new("Warning", "research-provenance",
                $"{untested} changes are experimental or untested. Check them in game; this review doesn't prove they work on either disc."));
        IReadOnlyList<DiscPatch> patches = [];
        try
        {
            patches = Exporter.PatchesFor(session, session.Disc);
            var problems = PatchChecks.Analyze(patches, session.Disc.Size);
            issues.AddRange(problems);
            if (problems.Count == 0 && File.Exists(session.Disc.Path))
            {
                using var disc = new FileStream(session.Disc.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                foreach (var m in PatchChecks.Mismatches(disc, patches))
                    issues.Add(new("Error", "patch-original-differs", m.Describe() + " Export would stop here.", m.Patch.Source?.Table ?? "", m.Patch.Source?.Id));
            }
        }
        catch (Exception ex) when (ex is EditException or IOException or UnauthorizedAccessException)
        {
            issues.Add(new("Error", "export-plan", ex.Message));
        }
        var files = patches.Select(p => new FileChange(
            session.Disc.Files.FirstOrDefault(f => p.Offset >= f.Offset && p.Offset - f.Offset <= f.Length && p.Bytes.LongLength <= f.Length - (p.Offset - f.Offset))?.Name ?? "Disc directory or padding",
            p.Offset, p.Bytes.Length, p.Expected is null ? "Not supplied" : Convert.ToHexString(p.Expected), Convert.ToHexString(p.Bytes), p.Source?.Text ?? "")).ToList();
        return new(changes, issues.AsReadOnly(), patches, files.AsReadOnly());
    }
}

public static class PatchChecks
{
    /// <summary>Changes whose original bytes aren't what the source holds, in disc order. The source's position is left at 0.</summary>
    public static IReadOnlyList<PatchMismatch> Mismatches(Stream source, IEnumerable<DiscPatch> patches)
    {
        var found = new List<PatchMismatch>();
        foreach (var patch in patches.OrderBy(p => p.Offset))
        {
            if (patch.Expected is not { } expected || patch.Offset < 0 || patch.Offset + expected.LongLength > source.Length) continue;
            var disc = new byte[expected.Length];
            source.Position = patch.Offset;
            source.ReadExactly(disc);
            int first = Enumerable.Range(0, disc.Length).FirstOrDefault(i => disc[i] != expected[i], -1);
            if (first < 0) continue;
            int end = first;
            while (end < disc.Length && disc[end] != expected[end]) end++;
            found.Add(new(patch, patch.Offset + first, expected[first..end], disc[first..end]));
        }
        source.Position = 0;
        return found.AsReadOnly();
    }

    public static IReadOnlyList<ReviewIssue> Analyze(IEnumerable<DiscPatch> patches, long sourceLength)
    {
        var issues = new List<ReviewIssue>();
        long end = 0;
        foreach (var patch in patches.OrderBy(p => p.Offset))
        {
            if (patch.Expected is { } expected && expected.Length != patch.Bytes.Length)
                issues.Add(new("Error", "patch-original", $"The change at 0x{patch.Offset:X} has an incomplete original value."));
            if (patch.Offset < 0 || patch.Bytes.Length == 0 || patch.Offset > sourceLength || patch.Bytes.LongLength > sourceLength - patch.Offset)
            {
                issues.Add(new("Error", "patch-bounds", $"The change at 0x{patch.Offset:X} falls outside the disc image."));
                continue;
            }
            if (patch.Offset < end)
                issues.Add(new("Error", "patch-overlap", $"Two changes overlap at disc offset 0x{patch.Offset:X}."));
            end = Math.Max(end, patch.Offset + patch.Bytes.Length);
        }
        return issues.AsReadOnly();
    }
}
