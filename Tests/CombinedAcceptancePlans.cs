using Berwick.Core;

/// <summary>Reproducible settings for manual acceptance; a successful export is not gameplay acceptance.</summary>
internal static class CombinedAcceptancePlans
{
    internal static IReadOnlyList<(int Id, int Value)> Vanilla { get; } = Array.Empty<(int, int)>();
    internal static IReadOnlyList<(int Id, int Value)> OutcomeOnly { get; } = Array.AsReadOnly(new (int, int)[]
        { (268, 20), (269, 25), (270, 40), (271, 35), (272, 60), (273, 0) });
    internal static IReadOnlyList<(int Id, int Value)> Combined { get; } = Array.AsReadOnly(new (int, int)[]
        { (10, 4), (267, 2), (257, 9), (246, 20), (268, 20), (269, 25), (270, 40), (271, 35), (272, 60), (273, 0) });

    internal static int CreateAndCheck(string image, string folder)
    {
        var disc = Inspector.Inspect(image);
        if (!disc.IsVerifiedOriginal) throw new EditException("Select a hash-verified original disc.");
        Directory.CreateDirectory(folder);
        var edition = disc.Edition.Contains("English", StringComparison.OrdinalIgnoreCase) ? "EN" : "JP";
        void Save(string name, IReadOnlyList<(int Id, int Value)> edits)
        {
            var session = new EditSession(disc);
            session.Apply(edits.Select(e => new FieldEdit(EditSession.Rules, e.Id, GameRules.ById(e.Id).Key, e.Value)).ToList());
            var reopened = EditSession.FromJson(disc, session.ToJson());
            foreach (var e in edits)
                if (reopened.Value(EditSession.Rules, e.Id, GameRules.ById(e.Id).Key) != e.Value)
                    throw new EditException($"Rule {e.Id} failed project readback.");
            session.Save(Path.Combine(folder, $"{name}-{edition}.bwproj"));
        }
        Save("Vanilla-Control", Vanilla);
        Save("Outcome-Terms-Only", OutcomeOnly);
        Save("Combined-Mechanics", Combined);
        FoodControlFixtures.Create(disc, folder, edition);
        var combined = new EditSession(disc);
        combined.Apply(Combined.Select(e => new FieldEdit(EditSession.Rules, e.Id, GameRules.ById(e.Id).Key, e.Value)).ToList());
        var patches = Exporter.PatchesFor(combined, disc);
        string output = Path.Combine(folder, "acceptance-" + Guid.NewGuid().ToString("N") + ".iso");
        try
        {
            var exported = Exporter.Export(disc.Path, disc.Sha256, output, patches);
            var back = Inspector.Inspect(output);
            if (!back.Supported || !back.IsModified || back.Sha256 != exported.Sha256)
                throw new EditException("Combined image readback failed.");
            var check = new EditSession(back);
            foreach (var e in Combined)
                if (check.Value(EditSession.Rules, e.Id, GameRules.ById(e.Id).Key) != e.Value)
                    throw new EditException($"Combined image did not preserve rule {e.Id}.");
            if (Inspector.Inspect(image).Sha256 != disc.Sha256) throw new EditException("Original disc changed.");
            Console.WriteLine($"PASS {edition}: {Combined.Count} combined settings, {patches.Count} patches, original {disc.Sha256}, exported {back.Sha256}. Gameplay NOT RUN.");
            return 0;
        }
        finally { if (File.Exists(output)) File.Delete(output); }
    }
}
