using System.Buffers.Binary;
using System.Text;
using Berwick.Core;

internal static class NumberedArchiveTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Adding a numbered menu entry keeps existing archive data", () =>
        {
            var archive = new byte[60];
            Encoding.ASCII.GetBytes("TARC").CopyTo(archive, 0);
            void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(at), value);
            Put(4, 2); Put(8, 48); Put(16, 40 * 2); Put(20, 3); Put(28, 44 * 2); Put(32, 3);
            new byte[] { 1, 2, 3 }.CopyTo(archive, 40);
            new byte[] { 4, 5, 6 }.CopyTo(archive, 44);
            Encoding.ASCII.GetBytes("a.dat\0b.dat\0").CopyTo(archive, 48);
            var original = archive.ToArray();
            byte[] label = [11, 0, 40, 0, 41, 0];
            var edited = ArchiveEditing.AddNumbered(archive, "243", label);
            var entries = Tarc.Parse(edited);
            Equal(3, entries.Count);
            Equal("243", entries[2].Name);
            Equal(true, Tarc.Extract(edited, entries[0]).SequenceEqual(new byte[] { 1, 2, 3 }));
            Equal(true, Tarc.Extract(edited, entries[1]).SequenceEqual(new byte[] { 4, 5, 6 }));
            Equal(true, Tarc.Extract(edited, entries[2]).SequenceEqual(label));
            Equal(0x323433u, BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(16 + 2 * 12 + 8)));
            Equal(true, archive.SequenceEqual(original));
            Throws<EditException>(() => ArchiveEditing.AddNumbered(edited, "243", label));
            Throws<EditException>(() => ArchiveEditing.AddNumbered(archive, "024", label));
            Throws<EditException>(() => ArchiveEditing.AddNumbered(archive, "long", label));
            Throws<EditException>(() => ArchiveEditing.AddNumbered(archive.Concat(new byte[] { 1 }).ToArray(), "243", label));
            var collision = archive.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(collision.AsSpan(24), 0x323433u);
            Throws<EditException>(() => ArchiveEditing.AddNumbered(collision, "243", label));
            var nonzeroPadding = archive.ToArray();
            nonzeroPadding[43] = 1;
            Throws<EditException>(() => ArchiveEditing.AddNumbered(nonzeroPadding, "243", label));
        });
        test("Adding a numbered entry keeps compressed files unchanged", () =>
        {
            byte[] plain = Encoding.ASCII.GetBytes("A compressed menu entry");
            byte[] compressed = BerwickLz.Compress(plain);
            int names = (28 + compressed.Length + 4) & ~3;
            var archive = new byte[names + 6];
            Encoding.ASCII.GetBytes("TARC").CopyTo(archive, 0);
            BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(4), 1);
            BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(8), names);
            BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(16), 28 * 2 + 1);
            BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(20), compressed.Length);
            compressed.CopyTo(archive, 28);
            Encoding.ASCII.GetBytes("entry\0").CopyTo(archive, names);
            var edited = ArchiveEditing.AddNumbered(archive, "243", [1, 2]);
            var entries = Tarc.Parse(edited);
            Equal(true, entries[0].Compressed);
            Equal(true, edited.AsSpan(entries[0].Offset, entries[0].Size).SequenceEqual(compressed));
            Equal(true, Tarc.Extract(edited, entries[0]).SequenceEqual(plain));
            Equal(true, Tarc.Extract(edited, entries[1]).SequenceEqual(new byte[] { 1, 2 }));
        });
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
