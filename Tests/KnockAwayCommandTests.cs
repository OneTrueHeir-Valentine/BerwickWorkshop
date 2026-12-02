using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Berwick.Core;

internal static class KnockAwayCommandTests
{
    // SHA-256 of the 461 words at Knock Away's hooks and routines, as tested in game.
    private const string TestedWords = "58640127b459fb0c7f865962ec9555957274714a22a19bb568fb114b03fda72c";

    internal static void Run(Action<string, Action> test)
    {
        test("Knock Away use writes the tested code and leaves Automatic as the original game", () =>
        {
            var rule = GameRules.ById(GameRules.KnockAwayCommandId);
            Check(rule.Kind == RuleKind.Choice && rule.Default == 0 && rule.Max == 1 && rule.Group == "Knock Away", "Unexpected rule shape.");
            Check(rule.Sites.All(s => !s.Live), "A running game can't take the menu command, so no word may go in live.");
            var command = rule.Encode(1);
            var original = rule.Encode(0);
            int own = command.Length - 9;
            Check(own == 461, $"Expected 461 own words, got {own}.");
            var bytes = new byte[own * 4];
            for (int i = 0; i < own; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), command[i]);
            Check(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() == TestedWords, "The menu command words differ from the tested ones.");
            uint[] loaded = [0x24421800u, 1, 0x3B5000, 0x571000, 0x571000, 0x1000, 0x1000, 7, 0x80];
            Check(command.Skip(own).SequenceEqual(loaded), "Menu command must load the reserved page.");
            Check(!original.Skip(own).SequenceEqual(loaded), "Automatic must leave the page unloaded.");
            Check(rule.Decode(original) == 0 && rule.Decode(command) == 1, "Both settings must read back.");
            Check(rule.Decode([.. original.Take(own), .. loaded]) == 0, "Automatic with the page loaded by Shield guard must still read back.");
            Check(rule.Decode([.. command.Take(own), .. original.Skip(own)]) is null, "The menu command without the page loaded isn't a known state.");
            Check(rule.Sites.All(s => s.Address != 0x002278B8), "The base chance (rule 41) must stay a separate rule.");
        });
        test("Knock Away use shares only the page loader with Shield guard", () =>
        {
            var knock = GameRules.ById(GameRules.KnockAwayCommandId);
            var mine = knock.Sites.Select(s => s.FileOffset).ToHashSet();
            var loader = knock.Sites.Where(s => s.File is not null || s.Address == 0x00126114).Select(s => s.FileOffset).ToHashSet();
            Check(loader.Count == 9, "Expected the 9 loader words.");
            foreach (var other in GameRules.All.Where(r => r.Id != knock.Id))
                foreach (var site in other.Sites.Where(s => mine.Contains(s.FileOffset)))
                    Check(other.Id == 10 && loader.Contains(site.FileOffset), $"Rule {other.Id} also writes executable offset 0x{site.FileOffset:X}.");
            var guard = GameRules.ById(10);
            var off = guard.Encode(0);
            var loaded = knock.Encode(1).Skip(knock.Sites.Count - 9).ToArray();
            Check(guard.Decode([.. off.Take(off.Length - 9), .. loaded]) == 0, "Shield guard off must still read back when the menu command loaded the page.");
            var a = new NativePatchWrite("Shield guard", 0x74, [1, 0, 0, 0], [2, 0, 0, 0], NativePatchConflicts.SharedLoader);
            var b = new NativePatchWrite("Knock Away use", 0x74, [1, 0, 0, 0], [2, 0, 0, 0], NativePatchConflicts.SharedLoader);
            Check(NativePatchConflicts.Find([a, b]).Count == 0, "Matching loader writes must coexist.");
            Check(NativePatchConflicts.Find([a, b with { Replacement = [3, 0, 0, 0] }]).Count == 1, "Different loader writes must conflict.");
            Check(NativePatchConflicts.Find([a, b with { Offset = 0x100, }, a with { Offset = 0x100 }]).Count == 1, "Sharing only covers the loader words.");
        });
        test("Knock Away menu label goes in once as file 243, English only", () =>
        {
            var menu = Archive(("91", [1, 0, 2, 0]), ("242", [3, 0]));
            var labelled = GameRules.AddKnockAwayLabel(menu);
            var entries = Tarc.Parse(labelled);
            Check(entries.Count == 3 && entries[2].Name == GameRules.KnockAwayMenuKey, "The label must be added as file 243.");
            var glyphs = Tarc.Extract(labelled, entries[2]);
            var text = Enumerable.Range(0, glyphs.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(glyphs.AsSpan(i * 2))).ToArray();
            Check(text.SequenceEqual(new ushort[] { 11, 40, 41, 29, 37, 4, 0, 49, 27, 51 }), "The label must spell Knock Away in the English menu font.");
            Check(Tarc.Extract(labelled, entries[0]).SequenceEqual(new byte[] { 1, 0, 2, 0 }) && Tarc.Extract(labelled, entries[1]).SequenceEqual(new byte[] { 3, 0 }), "Other menu files must stay the same.");
            Check(ReferenceEquals(GameRules.AddKnockAwayLabel(labelled), labelled), "A disc that already has the label must be left alone.");
            var other = Archive(("91", [1, 0]), ("243", [9, 0]));
            Throws(() => GameRules.AddKnockAwayLabel(other));
            Throws(() => GameRules.KnockAwayMenuEdits(null!, english: false));
        });
    }

    // A small uncompressed TARC: header, one 12-byte row per file (offset × 2, size, name hash), data, then names.
    private static byte[] Archive(params (string Name, byte[] Data)[] files)
    {
        int at = 16 + files.Length * 12;
        var offsets = new int[files.Length];
        for (int i = 0; i < files.Length; i++) { offsets[i] = at; at = (at + files[i].Data.Length + 4) & ~3; }
        var names = files.SelectMany(f => Encoding.ASCII.GetBytes(f.Name + "\0")).ToArray();
        var archive = new byte[at + names.Length];
        Encoding.ASCII.GetBytes("TARC").CopyTo(archive, 0);
        BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(4), files.Length);
        BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(8), at);
        for (int i = 0; i < files.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(16 + i * 12), (uint)offsets[i] * 2);
            BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(20 + i * 12), files[i].Data.Length);
            uint hash = 0;
            foreach (byte c in Encoding.ASCII.GetBytes(files[i].Name)) hash = (hash << 8) | c;
            BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(24 + i * 12), hash);
            files[i].Data.CopyTo(archive, offsets[i]);
        }
        names.CopyTo(archive, at);
        return archive;
    }

    private static void Throws(Action action)
    {
        try { action(); } catch (EditException) { return; }
        throw new InvalidOperationException("Expected the edit to be refused.");
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
