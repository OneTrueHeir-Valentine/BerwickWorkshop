using Berwick.Core;

internal static class ExportMismatchTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Export lists every change whose original bytes aren't on the disc, before writing", () =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "berwick-mismatch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string source = Path.Combine(folder, "source.iso"), destination = Path.Combine(folder, "result.iso");
            try
            {
                File.WriteAllBytes(source, Enumerable.Range(0, 64).Select(i => (byte)i).ToArray());
                DiscPatch[] patches =
                [
                    new(4, [40], [4]) { Source = new("Character Garrett, Strength, first copy", EditSession.Characters, 3) },
                    new(10, [99, 98], [10, 12]) { Source = new("Character Garrett, Strength, second copy", EditSession.Characters, 3) },
                    new(20, [1], [7]) { Source = new("Item Short Sword, Might", EditSession.Items, 1) },
                    new(30, [1], [7]),
                    new(40, [1], [7]) { Source = new("Archive 12 (event 412 script)") },
                ];
                string message = "";
                try { Exporter.Export(source, "unused", destination, patches); }
                catch (EditException ex) { message = ex.Message; }
                Check(!File.Exists(destination) && Directory.GetFiles(folder, "*.partial").Length == 0, "A file was written for a refused export.");
                Check(message.StartsWith("4 changes expect values the disc doesn't have"), $"Unexpected message: {message}");
                Check(message.Contains("Character Garrett, Strength, second copy: Workshop expected 12 (0x0C) on the disc, but found 11 (0x0B)."), $"The second copy isn't named: {message}");
                Check(message.Contains("...and 1 more."), "The count of further problems is missing.");
                Check(!message.Contains("first copy"), "A matching change was reported.");
                string log = Exporter.MismatchLogPath(destination);
                Check(message.Contains(log) && File.Exists(log), "The problem list wasn't saved where the message says.");
                var lines = File.ReadAllLines(log);
                Check(Path.GetFileName(log) == "Export problems.txt", "The problem list has an unexpected name.");
                Check(lines.Contains($"Exporting to: {destination}"), "The problem list doesn't name the export.");
                Check(lines.Count(l => l.Contains("expected ") && l.Contains("found ")) == 4, "The problem list doesn't hold every problem.");
                Check(lines.Any(l => l.StartsWith("Change at disc offset 0x1E:") && l.Contains("expected 07, found 1E")), "An unlabelled change isn't listed by offset.");
                Check(lines.Any(l => l.StartsWith("Archive 12 (event 412 script):")), "An archive change isn't named.");
                // A second refused export keeps the first list and writes a numbered one.
                try { Exporter.Export(source, "unused", destination, patches); } catch (EditException) { }
                Check(File.Exists(Path.Combine(folder, "Export problems (2).txt")) && File.ReadAllLines(log).SequenceEqual(lines), "An earlier problem list was overwritten.");
            }
            finally { Directory.Delete(folder, true); }
        });
        test("Mismatch check reports the differing bytes of long changes and leaves the stream at the start", () =>
        {
            using var stream = new MemoryStream(new byte[100]);
            var expected = new byte[40]; expected[5] = 1; expected[6] = 2;
            var found = PatchChecks.Mismatches(stream, [new(50, new byte[40], expected), new(0, [1], [0])]);
            Check(found.Count == 1 && found[0].Offset == 55 && found[0].Expected.SequenceEqual(new byte[] { 1, 2 }) && found[0].Found.SequenceEqual(new byte[] { 0, 0 }), "The differing run is wrong.");
            Check(stream.Position == 0, "The stream wasn't rewound.");
            Check(PatchChecks.Mismatches(stream, [new(0, [1])]).Count == 0, "A change without an original value was checked.");
        });
    }

    internal static void RunDiscs(Action<string, Action> test, InspectionResult jp, InspectionResult en)
    {
        foreach (var disc in new[] { jp, en })
            test($"{disc.Edition}: planned changes name their record, field and copy", () =>
            {
                var session = new EditSession(disc);
                var table = session.Table(EditSession.Characters);
                int id = table.Records.Keys.First();
                // A whole-byte field that shares its byte with no other field.
                var field = table.Fields.First(f => f.Bit == 0 && f.Width == 8 && session.Value(EditSession.Characters, id, f.Key) < f.Max
                    && table.Fields.Count(g => g.Offset <= f.Offset && g.Offset + (g.Bit + g.Width + 7) / 8 > f.Offset) == 1);
                session.Apply(EditSession.Characters, id, new Dictionary<string, int> { [field.Key] = session.Value(EditSession.Characters, id, field.Key) + 1 });
                var patches = Exporter.PatchesFor(session, disc);
                string record = $"Character {session.RecordName(EditSession.Characters, id)}, {field.Label}";
                Check(patches.Count == 2 && patches.All(p => p.Source is { Table: EditSession.Characters } s && s.Id == id), "The character's patches aren't tied to it.");
                Check(patches[0].Source!.Text == $"{record}, first copy" && patches[1].Source!.Text == $"{record}, second copy", $"Unexpected labels: {patches[0].Source!.Text} / {patches[1].Source!.Text}");
                using var stream = new FileStream(disc.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                Check(PatchChecks.Mismatches(stream, patches).Count == 0, "The original disc doesn't match its own values.");
                // A disc whose second copy holds something else is reported by that copy.
                var other = patches[1] with { Expected = [(byte)(patches[1].Expected![0] ^ 0xFF)] };
                var found = PatchChecks.Mismatches(stream, [patches[0], other]);
                Check(found.Count == 1 && found[0].Describe().StartsWith($"{record}, second copy: Workshop expected"), "The differing copy isn't named.");
            });
        foreach (var disc in new[] { jp, en })
            test($"{disc.Edition}: an original disc has no differing table copies", () =>
            {
                var session = new EditSession(disc);
                Check(TableCopies.Find(session).Count == 0, "An original release reported differing copies.");
            });
        test($"{en.Edition}: a differing copy is described with names, not numbers", () =>
        {
            var session = new EditSession(en);
            var table = session.Table(EditSession.Characters);
            var field = table.Fields.Single(f => f.Key == "class");
            var item = table.Fields.First(f => f.ItemReference);
            int sword = en.Items.First(i => !i.IsUnused).Id;
            Check(TableCopies.Describe(session, new(EditSession.Characters, 83, field, 1, 3)) == "Class: first copy Lord (mounted), second copy Knight Lord (mounted), which the game reads",
                "The class names aren't shown, or the copy the game reads isn't named.");
            var move = session.Table(EditSession.Classes).Field("move");
            Check(TableCopies.Describe(session, new(EditSession.Classes, 1, move, 7, 9)) == "Move: first copy 7, which the game reads, second copy 9", "Base data doesn't name the first copy as read.");
            Check(TableCopies.Show(session, item, 0) == "Empty" && TableCopies.Show(session, item, sword) == session.RecordName(EditSession.Items, sword), "Item names aren't shown.");
        });
        test($"{en.Edition}: table copy choices undo, count, save and refuse a disc whose copies match", () =>
        {
            var session = new EditSession(en);
            var field = session.Table(EditSession.Characters).Field("class");
            int read = session.Value(EditSession.Characters, 83, "class");
            // Starting records show the second copy, which the game reads; here the first copy (not read) holds another class.
            Check(TableCopies.GameCopy(EditSession.Characters) == 1 && TableCopies.GameCopy(EditSession.Bags) == 1 && TableCopies.GameCopy(EditSession.Classes) == 0, "Unexpected copy the game reads.");
            var difference = new CopyDifference(EditSession.Characters, 83, field, read + 2, read);
            Check(session.AgreeCopies([difference], useSecond: false), "The choice wasn't recorded.");
            Check(session.Value(EditSession.Characters, 83, "class") == read + 2 && session.ChangeCount == 2
                && session.CopyAgreements(EditSession.Characters, 83)["class"] == read + 2, "Using the first copy didn't set the value and the choice.");
            Check(ChangeManifest.Build(session).Any(c => c.Key == "class#copies" && c.Kind == "Copies" && c.Field.Contains("first copy, not read by the game")), "The review doesn't list the choice.");
            session.Undo();
            Check(session.ChangeCount == 0 && session.Value(EditSession.Characters, 83, "class") == read, "Undo left the choice.");
            session.Redo();
            Check(session.ChangeCount == 2, "Redo lost the choice.");
            Check(session.ClearCopyAgreements([difference]) && session.ChangeCount == 0 && session.Value(EditSession.Characters, 83, "class") == read, "Undoing the choice left a change.");
            Check(session.KeepGameCopies([difference]) && session.ChangeCount == 1 && session.Value(EditSession.Characters, 83, "class") == read, "Keeping what the game reads changed the value.");
            // On the original disc the copies match, so writing the value the game reads to both changes nothing.
            Check(Exporter.PatchesFor(session, en).Count == 0, "A choice on matching copies wrote something.");
            string json = session.ToJson();
            Check(json.Contains("\"copyAgreements\"") && json.Contains("\"formatVersion\": 6"), "The choice isn't saved as format 6.");
            string message = "";
            try { EditSession.FromJson(en, json); } catch (EditException ex) { message = ex.Message; }
            Check(message.Contains("aren't what the project expects"), $"A project whose copies no longer differ was accepted: {message}");
        });
        test($"{en.Edition}: rule and archive changes are named", () =>
        {
            var session = new EditSession(en);
            session.Apply(EditSession.Rules, GameRules.KnockAwayCommandId, new Dictionary<string, int> { ["knockAwayCommand"] = 1 });
            var patches = Exporter.PatchesFor(session, en);
            Check(patches.All(p => p.Source is not null), "A change has no description.");
            Check(patches.Any(p => p.Source!.Text.StartsWith("Knock Away use, game program instruction at 0x")), "Rule instructions aren't named.");
            Check(patches.Any(p => p.Source!.Text.StartsWith("Archive ") && p.Source.Text.Contains("(Knock Away menu label)")), "The menu label archive isn't named.");
        });
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
