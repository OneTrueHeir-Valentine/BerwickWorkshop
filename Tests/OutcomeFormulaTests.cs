using Berwick.Core;

internal static class OutcomeFormulaTests
{
    private static readonly (int Id, uint Address, uint Word)[] Original = [
        (268, 0x00228AB8, 0x26100021), (269, 0x0022CDC4, 0x2402001E),
        (270, 0x0022CE0C, 0x2610FFCE), (271, 0x0022CE18, 0x24040032),
        (272, 0x0022CE1C, 0x2403004B), (273, 0x0022CEE8, 0x00108040)
    ];
    private static readonly int[] Pilot = [20, 25, 40, 35, 60, 0];

    internal static void Run(Action<string, Action> test) => test("Post-combat terms retain original words and independent bounded settings", () =>
    {
        foreach (var (id, address, word) in Original)
        {
            var rule = GameRules.ById(id);
            Check(rule.ExperimentalEditor && !rule.Confirmed && rule.Sites.Count == 1);
            Check(rule.Sites[0].Address == address && rule.Original[0] == word);
            Check(GameRules.All.Count(r => r.Sites.Any(s => s.FileOffset == rule.Sites[0].FileOffset)) == 1);
            for (int v = rule.Min; v <= rule.Max; v++) Check(rule.Decode(rule.Encode(v)) == v);
            Check(rule.Decode(new uint[] { 0xDEADBEEF }) == null);
        }
        Check(GameRules.ById(270).Encode(40)[0] == 0x2610FFD8u);
        Check(GameRules.ById(273).Encode(0)[0] == 0x00108000u);
        Check(GameRules.ById(273).Encode(2)[0] == 0x00108080u);
    });

    internal static int RealCheck(string image, string folder)
    {
        string? exported = null;
        try
        {
            var disc = Inspector.Inspect(image);
            if (!disc.Supported || disc.IsModified || disc.DifferentTableRecords != 0)
                throw new InvalidOperationException("Select a supported original image.");
            Directory.CreateDirectory(folder);
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace < disc.Size + 64L * 1024 * 1024)
                throw new IOException("Not enough space for the temporary exported image.");
            var session = new EditSession(disc);
            var edits = Original.Select((x, i) => new FieldEdit(EditSession.Rules, x.Id, GameRules.ById(x.Id).Key, Pilot[i])).ToList();
            foreach (var (id, _, _) in Original) Check(session.IsRuleAvailable(id));
            session.Apply(edits);
            var reopened = EditSession.FromJson(disc, session.ToJson());
            var patches = Exporter.PatchesFor(session, disc);
            var again = Exporter.PatchesFor(reopened, disc);
            Check(patches.Count == again.Count && patches.Zip(again).All(p => p.First.Offset == p.Second.Offset && p.First.Bytes.AsSpan().SequenceEqual(p.Second.Bytes)));
            exported = Path.Combine(folder, $"outcome-{Guid.NewGuid():N}.iso");
            var result = Exporter.Export(disc.Path, disc.Sha256, exported, patches);
            var back = Inspector.Inspect(exported);
            Check(back.Supported && back.IsModified && back.Sha256 == result.Sha256 && back.DifferentTableRecords == 0);
            var verify = new EditSession(back);
            foreach (var e in edits) Check(verify.Value(e.Table, e.Id, e.Field) == e.Value);
            Check(Inspector.Inspect(image).Sha256 == disc.Sha256);
            var edition = disc.Edition.Contains("English", StringComparison.OrdinalIgnoreCase) ? "EN" : "JP";
            session.Save(Path.Combine(folder, $"Outcome-Terms-Storage-Check-{edition}.bwproj"));
            Console.WriteLine($"PASS {edition}: {edits.Count} settings; {patches.Count} patches; original SHA256 {disc.Sha256}; export SHA256 {back.Sha256}.");
            Console.WriteLine("Storage and readback verified; runtime eligibility and outcomes not tested.");
            FoodControlFixtures.Create(disc, folder, edition);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (exported != null && File.Exists(exported)) File.Delete(exported); }
    }

    private static void Check(bool ok) { if (!ok) throw new InvalidOperationException("Outcome term verification failed."); }
}
