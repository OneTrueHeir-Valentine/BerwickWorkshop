using System.Buffers.Binary;
using System.Text;
using Berwick.Core;

// Private data-only loader probe. It does not install a hook or change skill eligibility.
internal static class NativeExtensionProbe
{
    private const int Offset = 112, Length = 16;
    private const string OriginalPageHash = "88120da1ae35f45378dba6b82c3356a1b048332166a267e817098ef51cc98f84";
    private const string RegionHash = "91d1f0730e4e5abcdc1a8e5c66c28ae96a8263555b63acf75a602a9e2b50c89e";
    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("BW-PROBE-0000001");
    private static byte[] Read(string path, long at, int length)
    {
        using var s = File.OpenRead(path); s.Position = at; var b = new byte[length]; s.ReadExactly(b); return b;
    }
    private static byte[] Word(uint value)
    {
        var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, value); return b;
    }
    private static ExtensionAllocation Allocate(byte[] jp, byte[] en)
    {
        if (NativeExtensionLayout.Hash(jp) != OriginalPageHash || NativeExtensionLayout.Hash(en) != OriginalPageHash)
            throw new EditException("The original reserved pages differ from the reviewed evidence.");
        var a = NativeExtensionLayout.Plan(jp, en, [new(Offset, Length, RegionHash)], [new("loader-probe", Length, 16)]).Single();
        if (a.Offset != Offset || a.Length != Marker.Length) throw new EditException("Unexpected loader probe allocation.");
        return a;
    }
    public static int Run(string japanese, string english, string edition, string folder, bool callable = false)
    {
        var jp = Inspector.Inspect(japanese); var en = Inspector.Inspect(english);
        if (!jp.IsVerifiedOriginal || !en.IsVerifiedOriginal || jp.ExecutableFile is null || en.ExecutableFile is null ||
            jp.Sha256 != "77a280686e34d26053ce03873eb6cd0f7fd9730c0b4d4e104f6eb63ac5bd7320" ||
            en.Sha256 != "d7355857377114af3c7734f43250eea2a01cef755531aff04df0a4ccff215111")
            throw new EditException("Both exact original editions are required.");
        byte[] jpPage = Read(jp.Path, jp.ExecutableFile.Offset + GameRules.ReservedFile, GameRules.ReservedLength);
        byte[] enPage = Read(en.Path, en.ExecutableFile.Offset + GameRules.ReservedFile, GameRules.ReservedLength);
        var allocation = Allocate(jpPage, enPage);
        var disc = edition switch { "JP" => jp, "EN" => en, _ => throw new EditException("Select JP or EN.") };
        var exe = disc.ExecutableFile!;
        byte[] original = jpPage.AsSpan(Offset, Length).ToArray();
        // Callable probe replaces the accepted marker with a transparent trampoline.
        // The original instruction is move v0,s0; the next word is its original NOP.
        const uint hook = 0x00177FF0, continuation = 0x00177FF8;
        static uint Jump(uint target) => 0x08000000u | ((target >> 2) & 0x03FFFFFFu);
        byte[] code = callable ? new uint[] { 0x0200102Du, Jump(continuation), 0u, 0u }.SelectMany(Word).ToArray() : Marker;
        var markerPatch = new DiscPatch(exe.Offset + allocation.FileOffset, code, original);
        DiscPatch? hookPatch = null;
        if (callable)
        {
            foreach (var originalDisc in new[] { jp, en })
            {
                var file = originalDisc.ExecutableFile!;
                if (!Read(originalDisc.Path, file.Offset + GameRules.FileOf(hook), 8).AsSpan().SequenceEqual(new uint[] { 0x0200102Du, 0u }.SelectMany(Word).ToArray()))
                    throw new EditException("Original Parry return instructions do not match the trace.");
            }
            hookPatch = new DiscPatch(exe.Offset + GameRules.FileOf(hook), Word(Jump(allocation.Address)), Word(0x0200102Du));
        }
        // Use the same shared sites as the released shield rule. No second header encoder.
        var guard = GameRules.ById(10);
        var offsets = Enumerable.Range(0, 8).Select(i => 0x74L + 4L * i).Append(GameRules.FileOf(0x00126114)).ToHashSet();
        var observed = guard.Sites.Where(s => offsets.Contains(s.FileOffset)).ToDictionary(s => s.FileOffset,
            s => BinaryPrimitives.ReadUInt32LittleEndian(Read(disc.Path, exe.Offset + s.FileOffset, 4)));
        if (observed.Count != 9) throw new EditException("Shared activation sites are incomplete.");
        var activation = NativeExtensionActivation.Plan(observed, [], ["loader-probe"]);
        var activationPatches = activation.Select(w => new DiscPatch(exe.Offset + w.FileOffset, Word(w.Replacement), Word(w.Expected))).ToArray();
        var session = new EditSession(disc);
        session.Apply(EditSession.Rules, guard.Id, new Dictionary<string, int> { [guard.Key] = 4 });
        var shield = Exporter.PatchesFor(session, disc).ToList();
        foreach (var p in activationPatches)
            if (!shield.Any(s => s.Offset == p.Offset && s.Bytes.AsSpan().SequenceEqual(p.Bytes) && s.Expected is not null && s.Expected.AsSpan().SequenceEqual(p.Expected!)))
                throw new EditException("Existing shield activation disagrees with the shared planner.");
        var sharedWrites = new List<NativePatchWrite>();
        foreach (var patch in activationPatches)
        {
            var fromShield = shield.Single(s => s.Offset == patch.Offset && s.Bytes.AsSpan().SequenceEqual(patch.Bytes));
            sharedWrites.Add(new("Shield guard", patch.Offset - exe.Offset, fromShield.Expected!, fromShield.Bytes, "shared-loader"));
            sharedWrites.Add(new("Callable probe", patch.Offset - exe.Offset, patch.Expected!, patch.Bytes, "shared-loader"));
        }
        if (NativePatchConflicts.Find(sharedWrites).FirstOrDefault() is { } overlap)
            throw new EditException(overlap);
        if (NativeExtensionActivation.Plan(activation.Aggregate(new Dictionary<long,uint>(observed), (m,w)=>{m[w.FileOffset]=w.Replacement; return m;}), ["shield"], ["shield","loader-probe"]).Count != 0)
            throw new EditException("Coexistence would alter shared activation.");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "original-probe-region.dat"), original);
        var report = new List<string> { $"Edition: {edition}; original SHA256: {disc.Sha256}", $"Probe VA 0x{allocation.Address:X8}; ELF offset 0x{allocation.FileOffset:X}; original region SHA256 {RegionHash}", callable ? "Transparent Parry return trampoline; 16 original debug bytes backed up. No new skill or changed calculation." : "16 bytes of nonloaded debug data replaced only in test copies. No executable hook; no gameplay function." };
        void Export(string name, IEnumerable<DiscPatch> list)
        {
            var patches = callable ? list.Append(markerPatch).Append(hookPatch!).ToArray() : list.Append(markerPatch).ToArray();
            var path = Path.Combine(folder, name+".iso");
            var r = Exporter.Export(disc.Path, disc.Sha256, path, patches);
            if (!Read(path, markerPatch.Offset, Length).AsSpan().SequenceEqual(code)) throw new EditException("Probe readback differs.");
            foreach (var p in patches)
                if (!Read(path,p.Offset,p.Bytes.Length).AsSpan().SequenceEqual(p.Bytes)) throw new EditException("Export readback differs.");
            report.Add($"{name}: {r.PatchCount} patches; SHA256 {r.Sha256}; readback passed; runtime not tested.");
            Console.WriteLine(report[^1]);
        }
        Export(callable ? "Callable-Only" : "Probe-Only", activationPatches);
        Export(callable ? "Shield-And-Callable" : "Shield-And-Probe", shield);
        if (Inspector.Inspect(disc.Path).Sha256 != disc.Sha256) throw new EditException("Original image changed.");
        File.WriteAllLines(Path.Combine(folder,"probe-report.txt"), report);
        return 0;
    }
}
