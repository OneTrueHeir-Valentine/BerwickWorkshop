using System.Globalization;

namespace Berwick.Core;

/// <summary>A field whose value differs between the two copies of its table on the disc.</summary>
public sealed record CopyDifference(string Table, int Id, TableField Field, int First, int Second);

/// <summary>
/// The game keeps its main tables twice in DATA3.DAT, each copy a whole duplicate file:
///  - basedata.ar (items, growths, classes, terrain costs and effects, partners): the first copy is nested in archive 14,
///    the second is archive 553.
///  - ud001.ar, whose team.dat holds the characters' starting records and bags: the first copy is nested in archive 546,
///    the second is archive 547.
/// Checked in game (English v2.3, title screen and the first battle of a new game): the game loads basedata.ar from archive 14
/// and ud001.ar from archive 547, and didn't load the other two. Workshop shows the copy the game reads and writes changes to
/// both, so on a disc where an earlier edit changed only one copy, those fields can't be exported until the copies agree.
/// </summary>
public static class TableCopies
{
    /// <summary>The copy the game reads: 1 (the second) for starting records and bags, 0 (the first) for everything else.</summary>
    public static int GameCopy(string table) => table is EditSession.Characters or EditSession.Bags ? 1 : 0;

    /// <summary>The value in the copy the game doesn't read.</summary>
    public static int Other(CopyDifference d) => GameCopy(d.Table) == 0 ? d.Second : d.First;

    /// <summary>The value in the copy the game reads.</summary>
    public static int Game(CopyDifference d) => GameCopy(d.Table) == 0 ? d.First : d.Second;

    public static IReadOnlyList<string> Tables { get; } =
        [EditSession.Items, EditSession.Characters, EditSession.Growths, EditSession.Classes, EditSession.Terrain, EditSession.TerrainKinds, EditSession.Partners, EditSession.Bags];

    /// <summary>Every field that differs between the two copies on the disc. Both copies are read from the disc, because some
    /// records Workshop shows aren't the disc's bytes alone (a bag's empty slots read as zero, while the disc holds whatever follows it).</summary>
    public static IReadOnlyList<CopyDifference> Find(EditSession session)
    {
        var disc = session.Disc;
        var found = new List<CopyDifference>();
        if (disc.Profile is null) return found;
        using var stream = new FileStream(disc.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        foreach (string table in Tables)
        {
            var edit = session.Table(table);
            foreach (var (id, record) in edit.Records.OrderBy(r => r.Key))
            {
                IReadOnlyList<(IsoEntry File, long Offset)> locations;
                try { locations = Exporter.RecordLocations(disc, table, id); }
                catch (EditException) { continue; }
                if (locations.Count < 2 || locations.Any(l => l.Offset < 0 || l.Offset + record.Length > l.File.Length)) continue;
                byte[] Read((IsoEntry File, long Offset) location)
                {
                    var bytes = new byte[record.Length];
                    stream.Position = location.File.Offset + location.Offset;
                    stream.ReadExactly(bytes);
                    return bytes;
                }
                byte[] first = Read(locations[0]), second = Read(locations[1]);
                if (first.AsSpan().SequenceEqual(second)) continue;
                foreach (var field in edit.Fields)
                {
                    if (field.Offset + (field.Bit + field.Width + 7) / 8 > second.Length) continue;
                    int a = FieldCodec.Read(first, field), b = FieldCodec.Read(second, field);
                    if (a != b) found.Add(new(table, id, field, a, b));
                }
            }
        }
        return found.AsReadOnly();
    }

    /// <summary>The chosen differences plus any other difference in the same record that shares a byte with one of them, since
    /// writing a field writes its whole bytes.</summary>
    public static IReadOnlyList<CopyDifference> WithSharedBytes(IReadOnlyList<CopyDifference> all, IEnumerable<CopyDifference> chosen)
    {
        static (int Start, int End) Span(TableField f) => (f.Offset, f.Offset + (f.Bit + f.Width + 7) / 8);
        var result = chosen.ToList();
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var d in all)
                if (!result.Contains(d) && result.Any(r => r.Table == d.Table && r.Id == d.Id && Span(r.Field).Start < Span(d.Field).End && Span(d.Field).Start < Span(r.Field).End))
                { result.Add(d); grew = true; }
        }
        return result.AsReadOnly();
    }

    /// <summary>A value as the editor shows it: class and item names for references, otherwise the field's own format.</summary>
    public static string Show(EditSession session, TableField field, int value)
    {
        if (field.ClassReference) return session.RecordName(EditSession.Classes, value) ?? $"Class 0x{value:X2}";
        if (field.ItemReference) return value == 0 ? "Empty" : session.RecordName(EditSession.Items, value) ?? $"Item 0x{value:X3}";
        return FieldCodec.Format(field, value);
    }

    /// <summary>"Class: first copy Lord (mounted), second copy Knight Lord (mounted), which the game reads".</summary>
    public static string Describe(EditSession session, CopyDifference difference) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{difference.Field.Label}: first copy {Show(session, difference.Field, difference.First)}{(GameCopy(difference.Table) == 0 ? ", which the game reads" : "")}, " +
            $"second copy {Show(session, difference.Field, difference.Second)}{(GameCopy(difference.Table) == 1 ? ", which the game reads" : "")}");
}
