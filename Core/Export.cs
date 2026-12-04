using System.Security.Cryptography;

namespace Berwick.Core;

/// <summary>What a disc patch is for, in words, and the record it belongs to when there is one.</summary>
public sealed record PatchSource(string Text, string Table = "", int? Id = null);

public sealed record DiscPatch(long Offset, byte[] Bytes, byte[]? Expected = null)
{
    public PatchSource? Source { get; init; }
}
public sealed record ExportResult(string Path, long Size, string Sha256, int PatchCount, int ChangedBytes);

public static class Exporter
{
    private const int BufferSize = 4 * 1024 * 1024;
    private const long SpaceMargin = 64L * 1024 * 1024;

    /// <summary>Where a record lives on the disc: the file that holds it and its offset inside that file, once for each copy.</summary>
    public static IReadOnlyList<(IsoEntry File, long Offset)> RecordLocations(InspectionResult disc, string table, int id)
    {
        if (disc.Profile is not { } p) throw new EditException("Only a verified disc can be exported.");
        var data = disc.Files.Single(e => e.Name.Equals("DATA3.DAT", StringComparison.OrdinalIgnoreCase));
        long[] inData = table switch
        {
            EditSession.Items => [p.ItemTable + (id - 1) * 56L, p.SecondItemTable + (id - 1) * 56L],
            EditSession.Characters => disc.CharacterOffsets.TryGetValue(id, out int offset)
                ? [p.UnitTable + offset, p.SecondUnitTable + offset] : throw new EditException($"Character 0x{id:X3} isn't on this disc."),
            EditSession.Growths => [p.GrowthTable + (id - 1) * (long)CharacterDecoder.GrowthLength, p.SecondGrowthTable + (id - 1) * (long)CharacterDecoder.GrowthLength],
            EditSession.Classes => [p.ClassTable + (id - 1) * (long)ClassDecoder.RecordLength, p.SecondClassTable + (id - 1) * (long)ClassDecoder.RecordLength],
            EditSession.Terrain => [p.TerrainTable + TerrainData.HeaderLength + id * (long)TerrainData.RowLength, p.SecondTerrainTable + TerrainData.HeaderLength + id * (long)TerrainData.RowLength],
            EditSession.TerrainKinds => [p.TerrainTable + TerrainKindData.OffsetFromCosts + TerrainKindData.HeaderLength + id * (long)TerrainKindData.RowLength,
                p.SecondTerrainTable + TerrainKindData.OffsetFromCosts + TerrainKindData.HeaderLength + id * (long)TerrainKindData.RowLength],
            EditSession.Partners => disc.PartnerRows.TryGetValue(id, out int row)
                ? [p.PartnerTable + row * (long)PartnerData.RowLength, p.SecondPartnerTable + row * (long)PartnerData.RowLength] : throw new EditException($"Character 0x{id:X3} has no partner row on this disc."),
            EditSession.Bags => disc.CharacterOffsets.TryGetValue(id, out int bagAt) && disc.BagBytes.ContainsKey(id)
                ? [p.UnitTable + bagAt + BagData.OffsetFromRecord, p.SecondUnitTable + bagAt + BagData.OffsetFromRecord] : throw new EditException($"Character 0x{id:X3} has no starting bag on this disc."),
            EditSession.AnimationSets or EditSession.AnimationPalettes => disc.AnimationRowOffsets.TryGetValue(id, out long row)
                ? [row] : throw new EditException("This project changes a battle animation row that isn't on this disc."),
            EditSession.Rules or EditSession.Mercenaries or EditSession.Recipes or EditSession.Dishes or EditSession.Tastes or EditSession.Deployments or EditSession.Placements or EditSession.ArmyUnits or EditSession.MapSprites => [],
            _ => throw new EditException("This project contains changes this version can't export."),
        };
        if (table == EditSession.Rules) throw new EditException("Rules are written instruction by instruction; use PatchesFor.");
        if (table == EditSession.Recipes)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            return disc.RecipeRows.TryGetValue(id, out int recipeRow)
                ? [(exe, RecipeData.FileOffset + recipeRow * (long)RecipeData.RowLength)] : throw new EditException($"Item 0x{id:X3} has no Atelier recipe on this disc.");
        }
        if (table == EditSession.Dishes)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            return disc.DishRows.TryGetValue(id, out int dishRow)
                ? [(exe, DishData.FileOffset + dishRow * (long)DishData.RowLength)] : throw new EditException($"Dish {id} isn't on this disc.");
        }
        if (table == EditSession.Tastes)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            return disc.TasteRows.TryGetValue(id, out int tasteRow)
                ? [(exe, TasteData.FileOffset + tasteRow * (long)TasteData.RowLength)] : throw new EditException($"Character 0x{id:X3} has no tastes on this disc.");
        }
        if (table == EditSession.MapSprites)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            return id >= 1 && id <= MapSpriteData.Classes && disc.MapSpriteBytes.ContainsKey(id)
                ? [(exe, MapSpriteData.FileOffset + (id - 1) * (long)MapSpriteData.RowLength)] : throw new EditException($"Class {id} has no map sprite row on this disc.");
        }
        if (table == EditSession.Mercenaries)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            return disc.MercenaryRows.TryGetValue(id, out int row)
                ? [(exe, MercenaryData.FileOffset + row * (long)MercenaryData.RowLength)] : throw new EditException($"Character 0x{id:X3} isn't a mercenary on this disc.");
        }
        return inData.Select(o => (data, o)).ToList();
    }

    /// <summary>Byte patches for every edited record: only the bytes that differ, written to both copies of each table.</summary>
    public static IReadOnlyList<DiscPatch> PatchesFor(EditSession session, InspectionResult disc)
    {
        if (!string.Equals(session.Disc.Sha256, disc.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new EditException("This project belongs to a different disc image. Open its original disc before exporting.");
        var patches = new List<DiscPatch>();
        var nativeWrites = new List<NativePatchWrite>();
        var stable = new Dictionary<int, int>();
        var furniture = new Dictionary<int, int>();
        var scripts = new Dictionary<int, Dictionary<int, int>>();
        var replaced = new Dictionary<int, byte[]>();
        var deployments = new Dictionary<int, byte[]>();
        var placements = new Dictionary<int, byte[]>();
        var changedTexts = session.ChangedTexts;
        bool sharedLoaderEdited = false;
        bool knockAwayMenu = false;
        foreach (var (table, id) in session.EditedRecords)
        {
            if (table == EditSession.Scripts)
            {
                replaced[id] = session.EventScript(id)!;
                continue;
            }
            if (table == EditSession.ScriptValues)
            {
                var (eventNumber, index) = ScriptValues.Split(id);
                (scripts.TryGetValue(eventNumber, out var numbers) ? numbers : scripts[eventNumber] = [])[index] = session.Value(table, id, ScriptValues.Field.Key);
                continue;
            }
            if (table == EditSession.Deployments)
            {
                deployments[id] = session.EditedBytes(table, id);
                continue;
            }
            if (table == EditSession.Texts) continue;
            if (table == EditSession.Placements)
            {
                placements[id] = session.EditedBytes(table, id);
                continue;
            }
            if (table == EditSession.StablePrices)
            {
                stable[id] = session.Value(table, id, StablePrices.Field.Key);
                continue;
            }
            if (table == EditSession.FurniturePrices)
            {
                furniture[id] = session.Value(table, id, FurniturePrices.Table.Field.Key);
                continue;
            }
            var original = session.Table(table).Records[id].Span;
            var edited = session.EditedBytes(table, id);
            if (table == EditSession.Rules)
            {
                // Each instruction of a rule lives at its own address in the game program.
                var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
                var rule = GameRules.ById(id);
                original = disc.OriginalRuleBytes(id).Span;
                sharedLoaderEdited |= rule.Sites.Any(GameRules.IsSharedLoaderSite);
                var ruleWrites = new List<NativePatchWrite>();
                for (int i = 0; i < rule.Sites.Count; i++)
                {
                    if (GameRules.IsSharedLoaderSite(rule.Sites[i])) continue;
                    if (edited.AsSpan(i * 4, 4).SequenceEqual(original.Slice(i * 4, 4))) continue;
                    long at = rule.Sites[i].FileOffset;
                    if (at < 0 || at + 4 > exe.Length) throw new InvalidDataException("The game program is incomplete.");
                    var replacement = edited.AsSpan(i * 4, 4).ToArray();
                    var expected = original.Slice(i * 4, 4).ToArray();
                    var nativeWrite = new NativePatchWrite(rule.Name, at, expected, replacement);
                    ruleWrites.Add(nativeWrite);
                    nativeWrites.Add(nativeWrite);
                    patches.Add(new DiscPatch(exe.Offset + at, replacement, expected)
                        { Source = new($"{rule.Name}, game program instruction at 0x{rule.Sites[i].Address:X8}", table, id) });
                }
                var target = rule.Decode(edited) ?? throw new EditException($"The requested instructions for {rule.Name} aren't recognized.");
                if (NativeRulePatchPlan.Check(rule, original, target, ruleWrites, includeSharedLoader: false).FirstOrDefault() is { } incomplete)
                    throw new EditException(incomplete);
                if (id == GameRules.KnockAwayCommandId && target == 1) knockAwayMenu = true;
                continue;
            }
            var runs = new List<(int Start, int Length)>();
            if (table == EditSession.ArmyUnits)
            {
                // Army units are presented in the starting record layout; each changed byte goes back to its place in every copy of the army file.
                var unit = disc.Armies.SelectMany(a => a.Units).FirstOrDefault(u => u.Key == id) ?? throw new EditException("This project changes a unit that isn't on this disc.");
                var army = disc.Armies.First(a => a.Id == unit.Army);
                for (int i = 0; i < edited.Length; i++)
                {
                    if (edited[i] == original[i]) continue;
                    if (i >= ArmyData.StatsLength && i < ArmyData.ItemListAt || i >= ArmyData.ItemListAt + ArmyData.ItemListLength)
                        throw new InvalidDataException("An army unit change falls outside the unit's data.");
                    int at = ArmyData.RealOffset(unit, i);
                    for (int c = 0; c < army.Locations.Count; c++)
                        patches.Add(new(army.Locations[c] + at, [edited[i]], [original[i]])
                            { Source = new($"{RecordLabel(session, table, id)}, {FieldNames(session, table, i, 1)}{CopyText(c, army.Locations.Count)}", table, id) });
                }
                continue;
            }
            var locations = RecordLocations(disc, table, id);
            string record = RecordLabel(session, table, id);
            var agreed = session.CopyAgreements(table, id);
            for (int c = 0; c < locations.Count; c++)
            {
                var (file, location) = locations[c];
                if (location < 0 || location + edited.Length > file.Length) throw new InvalidDataException("The game data is incomplete.");
                // What this copy holds: the record's bytes (from the copy the game reads), except in the other copy where the project
                // chose to make differing copies agree. There that copy's own bytes are expected, so they're overwritten on purpose and nowhere else.
                var expected = original.ToArray();
                if (locations.Count > 1 && c != TableCopies.GameCopy(table) && agreed.Count > 0)
                {
                    var held = new byte[edited.Length];
                    using (var stream = new FileStream(disc.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        stream.Position = file.Offset + location;
                        stream.ReadExactly(held);
                    }
                    foreach (var field in session.Table(table).Fields.Where(f => agreed.ContainsKey(f.Key)))
                        for (int b = field.Offset; b < field.Offset + (field.Bit + field.Width + 7) / 8 && b < held.Length; b++) expected[b] = held[b];
                }
                runs.Clear();
                for (int i = 0; i < edited.Length; i++)
                {
                    if (edited[i] == expected[i]) continue;
                    int start = i;
                    while (i < edited.Length && edited[i] != expected[i]) i++;
                    runs.Add((start, i - start));
                }
                foreach (var (start, length) in runs)
                    patches.Add(new(file.Offset + location + start, edited.AsSpan(start, length).ToArray(), expected.AsSpan(start, length).ToArray())
                        { Source = new($"{record}, {FieldNames(session, table, start, length)}{CopyText(c, locations.Count)}", table, id) });
            }
        }
        if (sharedLoaderEdited)
        {
            var exe = disc.ExecutableFile ?? throw new EditException("The game program wasn't found on this disc.");
            foreach (var word in NativeExtensionActivation.PlanForRules(disc, session))
            {
                if (word.FileOffset < 0 || word.FileOffset + 4 > exe.Length)
                    throw new InvalidDataException("The game program is incomplete.");
                var expected = new byte[4]; var replacement = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(expected, word.Expected);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(replacement, word.Replacement);
                nativeWrites.Add(new NativePatchWrite("Shared executable loader", word.FileOffset, expected, replacement));
                patches.Add(new DiscPatch(exe.Offset + word.FileOffset, replacement, expected)
                    { Source = new("Shared executable loader", EditSession.Rules) });
            }
        }
        if (NativePatchConflicts.Find(nativeWrites).FirstOrDefault() is { } nativeConflict)
            throw new EditException(nativeConflict);
        if (stable.Count > 0 || furniture.Count > 0 || scripts.Count > 0 || replaced.Count > 0 || deployments.Count > 0 || placements.Count > 0 || changedTexts.Count > 0 || knockAwayMenu)
        {
            // Stable and furniture prices live in compressed event scripts, each stored several times and partly in the same
            // archives; every copy is rewritten in place, one archive at a time.
            using var stream = new FileStream(disc.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var archives = new GameArchives(new IsoImage(stream));
            var events = new List<(ScriptPrices, IReadOnlyList<StableCopy>, byte[])>();
            var other = new List<(int Top, Func<byte[], byte[]> Edit)>();
            // What each archive edit is for, so a problem can name it.
            var uses = new Dictionary<int, SortedSet<string>>();
            void Use(int top, string what) { if (!uses.TryGetValue(top, out var set)) uses[top] = set = new(StringComparer.Ordinal); set.Add(what); }
            void Add(IEnumerable<(int Top, Func<byte[], byte[]> Edit)> edits, string what) { foreach (var e in edits) { other.Add(e); Use(e.Top, what); } }
            foreach (var (table, prices) in new[] { (StablePrices.Table, stable), (FurniturePrices.Table, furniture) })
            {
                if (prices.Count == 0 && !scripts.ContainsKey(table.EventNumber)) continue;
                var (original, decoded, copies) = table.Load(archives);
                var written = prices.Count > 0 ? table.Write(decoded, prices) : decoded;
                // Numbers changed in the same event on the Events page are written on top of the prices.
                if (scripts.Remove(table.EventNumber, out var numbers)) written = ScriptValues.Apply(written, numbers);
                events.Add((table, copies, written));
                foreach (var copy in copies) Use(copy.Top, $"{(table == StablePrices.Table ? "stable prices" : "furniture prices")} in event {table.EventNumber}");
                // The furniture shop's list writes each price into its own text, so the list is changed too.
                if (table == FurniturePrices.Table) Add(FurnitureList.Edits(archives, original, prices), "furniture shop list");
            }
            // Other events edited on the Events page: every copy rewritten (moving files after it when it grew).
            foreach (var (eventNumber, numbers) in scripts.OrderBy(s => s.Key))
            {
                var (decoded, copies) = EventCopies.Load(archives, eventNumber);
                var edited = ScriptValues.Apply(decoded, numbers);
                foreach (var copy in copies) Add([(copy.Top, top => EventCopies.Replace(top, eventNumber, copy, edited))], $"numbers in event {eventNumber}");
            }
            foreach (var (eventNumber, edited) in replaced.OrderBy(s => s.Key))
            {
                var (_, copies) = EventCopies.Load(archives, eventNumber);
                foreach (var copy in copies) Add([(copy.Top, top => EventCopies.Replace(top, eventNumber, copy, edited))], $"event {eventNumber} script");
            }
            // Deployment hexes and army placements: the map file in the battle's archive is rewritten with its new slots.
            foreach (int top in deployments.Keys.Union(placements.Keys).Order())
                Add([(top, archive =>
                {
                    var entry = Tarc.Parse(archive).FirstOrDefault(e => e.Name == "map") ?? throw new EditException($"Map archive {top} has no map file.");
                    var map = Tarc.Extract(archive, entry);
                    if (deployments.TryGetValue(top, out var hexes)) map = Deployment.Write(map, hexes);
                    if (placements.TryGetValue(top, out var slots)) map = Placement.Write(map, slots);
                    return ArchiveEditing.ReplaceOrRepack(archive, "map", map);
                })], deployments.ContainsKey(top) && placements.ContainsKey(top) ? "deployment hexes and army placements" : deployments.ContainsKey(top) ? "deployment hexes" : "army placements");
            // Game texts: every copy of sysfont.ar gets the changed entries.
            if (changedTexts.Count > 0) Add(GameTexts.Edits(archives, changedTexts), "game texts");
            // Knock Away as a menu command: its menu entry needs a label in smenui.ar.
            if (knockAwayMenu) Add(GameRules.KnockAwayMenuEdits(archives, disc.Profile?.Name == "English v2.3"), "Knock Away menu label");
            patches.AddRange(ScriptPrices.Combined(archives, events, other, ArchiveEditing.FixedTops(archives, disc.Profile),
                uses.ToDictionary(u => u.Key, u => string.Join(", ", u.Value))));
        }
        return patches.AsReadOnly();
    }

    // "Character Garrett", "Character Garrett (growths)": the table is named when its noun alone could mean another table.
    private static string RecordLabel(EditSession session, string table, int id)
    {
        string noun = session.Table(table).Noun;
        string name = session.RecordName(table, id) ?? $"number {id}";
        string label = $"{char.ToUpperInvariant(noun[0])}{noun[1..]} {name}";
        return table.Equals(noun + "s", StringComparison.OrdinalIgnoreCase) || table.Equals(noun.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) ? label : $"{label} ({table})";
    }

    // The fields stored in bytes start to start + length - 1 of a record.
    private static string FieldNames(EditSession session, string table, int start, int length)
    {
        var names = session.Table(table).Fields
            .Where(f => f.Offset < start + length && f.Offset + (f.Bit + f.Width + 7) / 8 > start)
            .Select(f => f.Label).Distinct().ToList();
        return names.Count > 0 ? string.Join(", ", names) : length == 1 ? $"byte {start}" : $"bytes {start} to {start + length - 1}";
    }

    private static string CopyText(int copy, int count) => count < 2 ? "" : count == 2 ? (copy == 0 ? ", first copy" : ", second copy") : $", copy {copy + 1} of {count}";

    /// <summary>The message for changes whose original bytes aren't what the source disc holds, naming the first few.</summary>
    public static string MismatchMessage(IReadOnlyList<PatchMismatch> mismatches, string? log)
    {
        var text = new System.Text.StringBuilder();
        text.Append(mismatches.Count == 1
            ? "One change expects a value the disc doesn't have, so the export stopped to keep the disc's data as it is."
            : $"{mismatches.Count} changes expect values the disc doesn't have, so the export stopped to keep the disc's data as it is.");
        text.Append("\n");
        foreach (var m in mismatches.Take(3)) text.Append($"\n{m.Describe()}");
        if (mismatches.Count > 3) text.Append($"\n...and {mismatches.Count - 3} more.");
        text.Append("\n\nThis can happen when the disc was edited before, by another tool or an older version, and only one of the game's copies of that data was changed. ");
        text.Append("Start from the original disc, or undo the changes listed here.");
        if (log is not null) text.Append($"\n\nThe full list is saved in {log}");
        return text.ToString();
    }

    /// <summary>Writes every mismatch to a new text file at path, or a numbered name beside it. Returns the file written, or null.</summary>
    public static string? WriteMismatchLog(string path, string source, string target, IReadOnlyList<PatchMismatch> mismatches)
    {
        var lines = new List<string>
        {
            "Berwick Workshop export problems",
            $"Disc: {source}",
            $"Exporting to: {target}",
            $"Written: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            "",
            "Each change below expects the disc to hold the original value Workshop read, but the disc holds something else there.",
            "Offsets are from the start of the disc image. Values are in hexadecimal.",
            "",
        };
        foreach (var m in mismatches) lines.Add($"{m.Describe()} (disc offset 0x{m.Offset:X}: expected {Convert.ToHexString(m.Expected)}, found {Convert.ToHexString(m.Found)})");
        string folder = Path.GetDirectoryName(path)!, stem = Path.GetFileNameWithoutExtension(path), extension = Path.GetExtension(path);
        for (int n = 1; n <= 99; n++)
        {
            string candidate = n == 1 ? path : Path.Combine(folder, $"{stem} ({n}){extension}");
            try
            {
                using var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false));
                foreach (var line in lines) writer.WriteLine(line);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate)) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
        return null;
    }

    /// <summary>Where the problem list for an export to destination goes: "Export problems.txt" in the same folder (numbered when taken).</summary>
    public static string MismatchLogPath(string destination) => Path.Combine(Path.GetDirectoryName(destination)!, "Export problems.txt");

    public static ExportResult Export(string sourcePath, string expectedSha256, string destinationPath, IReadOnlyList<DiscPatch> patches,
        IProgress<InspectionProgress>? progress = null, CancellationToken cancellation = default, string? problemLog = null, string? problemTarget = null)
    {
        string source = Path.GetFullPath(sourcePath), destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new EditException("Choose a new file name. The original disc image is never overwritten.");
        if (File.Exists(destination))
            throw new EditException("Choose a new file name. Existing disc images are never overwritten.");
        if (patches.Count == 0) throw new EditException("The project has no changes to export.");

        var ordered = patches.OrderBy(p => p.Offset).ToList();
        long sourceLength = new FileInfo(source).Length;
        if (PatchChecks.Analyze(ordered, sourceLength).FirstOrDefault() is { } problem)
            throw new EditException(problem.Message);
        string? folder = Path.GetDirectoryName(destination);
        if (folder is null || !Directory.Exists(folder)) throw new EditException("The destination folder doesn't exist.");
        var drive = new DriveInfo(Path.GetPathRoot(destination)!);
        if (drive.IsReady && drive.AvailableFreeSpace < sourceLength + SpaceMargin)
            throw new EditException($"There isn't enough free space on {drive.Name.TrimEnd('\\')}. Exporting needs about {(sourceLength + SpaceMargin) / (1024.0 * 1024 * 1024):0.0} GB.");

        // Every change's original bytes are checked before anything is written, so all problems are found at once.
        using (var check = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var mismatches = PatchChecks.Mismatches(check, ordered);
            if (mismatches.Count > 0)
            {
                string? log = WriteMismatchLog(problemLog ?? MismatchLogPath(destination), source, problemTarget ?? destination, mismatches);
                throw new EditException(MismatchMessage(mismatches, log));
            }
        }

        string partial = destination + $".{Guid.NewGuid():N}.partial";
        bool ownsPartial = false;
        int changed = 0;
        string outputHash;
        try
        {
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan))
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.SequentialScan))
            {
                ownsPartial = true;
                using var sourceHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using var exportHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[BufferSize];
                long position = 0;
                int next = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    sourceHash.AppendData(buffer, 0, read);
                    long end = position + read;
                    while (next < ordered.Count && ordered[next].Offset + ordered[next].Bytes.Length <= position) next++;
                    for (int i = next; i < ordered.Count && ordered[i].Offset < end; i++)
                    {
                        var p = ordered[i];
                        long from = Math.Max(p.Offset, position), to = Math.Min(p.Offset + p.Bytes.Length, end);
                        for (long at = from; at < to; at++)
                        {
                            if (p.Expected is { } expected && buffer[at - position] != expected[at - p.Offset])
                                throw new EditException(MismatchMessage([new(p, at, [expected[at - p.Offset]], [buffer[at - position]])], null));
                            byte value = p.Bytes[at - p.Offset];
                            if (buffer[at - position] != value) changed++;
                            buffer[at - position] = value;
                        }
                    }
                    exportHash.AppendData(buffer, 0, read);
                    output.Write(buffer, 0, read);
                    position = end;
                    progress?.Report(new((double)position / sourceLength, "Exporting disc"));
                }
                if (position != sourceLength) throw new IOException("The disc image couldn't be read completely.");
                string hash = Convert.ToHexString(sourceHash.GetHashAndReset()).ToLowerInvariant();
                if (!string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new EditException("The original disc image has changed since it was opened. Open it again before exporting.");
                outputHash = Convert.ToHexString(exportHash.GetHashAndReset()).ToLowerInvariant();
                output.Flush(true);
            }

            progress?.Report(new(1, "Checking exported disc"));
            using (var check = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (check.Length != sourceLength) throw new IOException("The exported disc has the wrong size.");
                foreach (var p in ordered)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var back = new byte[p.Bytes.Length];
                    check.Position = p.Offset;
                    check.ReadExactly(back);
                    if (!back.AsSpan().SequenceEqual(p.Bytes)) throw new IOException("The exported disc failed its check after writing.");
                }
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(partial, destination, overwrite: false);
        }
        catch
        {
            if (ownsPartial)
                try { File.Delete(partial); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
        return new(destination, sourceLength, outputHash, ordered.Count, changed);
    }
}
