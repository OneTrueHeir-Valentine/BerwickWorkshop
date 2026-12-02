namespace Berwick.Core;

public static partial class GameRules
{
    // Knock Away use (rule 274). Menu command adds entry 243 to the action menu of units with Knock Away, and only that
    // attack can set the skill off. The code goes in the reserved page:
    // Menu, hooked at 0x0038B61C after the normal attack entry: adds entry 243 when the unit has the skill. Its label is
    //   file 243 in smenui.ar, added on export.
    // Select, 0x0038D120: picking 243 notes the unit at 0x00571300 (unit, picked flag, last command), then carries on as Attack.
    // Reset, 0x0038AED4: clears the note each time the action menu opens, so backing out forgets it.
    // Bind, 0x003882C4 and 0x003883D8: when the attack is queued, moves the note into the table at 0x005715F0
    //   (32 rows of queue entry, entry ID and unit), one row per queued attack.
    // Gate, 0x0022788C: after the game's own roll says Knock Away goes off, keeps it only when a row matches this
    //   attack's queue entry and attacker. Enemy AI doesn't pick entry 243 yet, so enemies never have a row.
    // Complete, Rewrite and Unlink, 0x001F234C, 0x001F23A0 and 0x001F240C: clear the row when the queue finishes,
    //   changes or drops its entry.
    // Each routine saves the registers it uses. The base chance is rule 41. Both discs have the same bytes at every site.
    public const int KnockAwayCommandId = 274;
    public const string KnockAwayMenuKey = "243";
    // "Knock Away" in the English menu font (16-bit glyph numbers; 4 is a space).
    private static readonly byte[] KnockAwayEnglishLabel = [11, 0, 40, 0, 41, 0, 29, 0, 37, 0, 4, 0, 0, 0, 49, 0, 27, 0, 51, 0];

    private static readonly (uint Address, int Count)[] KnockHooks =
        [(0x001F234C, 2), (0x001F23A0, 2), (0x001F240C, 1), (0x0022788C, 1), (0x003882C4, 1), (0x003883D8, 1), (0x0038AED4, 1), (0x0038B61C, 1), (0x0038D120, 2)];

    private static IEnumerable<(uint Address, uint[] Original, uint[] Command)> KnockRegions() =>
    [
        (0x00571070, KnockMenuOriginal, KnockMenuCommand),
        (0x00571170, KnockSelectOriginal, KnockSelectCommand),
        (0x00571280, KnockResetOriginal, KnockResetCommand),
        (0x00571300, KnockMarkerOriginal, KnockMarkerCommand),
        (0x00571320, KnockGateOriginal, KnockGateCommand),
        (0x005714C0, KnockBindOriginal, KnockBindCommand),
        (0x005715F0, KnockTableOriginal, KnockTableCommand),
        (0x00571770, KnockCompleteOriginal, KnockCompleteCommand),
        (0x005717D0, KnockRewriteOriginal, KnockRewriteCommand),
        (0x00571830, KnockUnlinkOriginal, KnockUnlinkCommand),
    ];

    // Words of every site except the shared loader words, for one setting, in site order.
    private static uint[] KnockWords(int setting) =>
        [.. setting == 0 ? KnockHookOriginal : KnockHookCommand, .. KnockRegions().SelectMany(r => setting == 0 ? r.Original : r.Command)];

    private static IReadOnlyList<RuleSite> KnockAwayCommandSites()
    {
        var sites = new List<RuleSite>();
        foreach (var (address, count) in KnockHooks)
            for (int i = 0; i < count; i++) sites.Add(KnockSite(address + (uint)i * 4, sites.Count));
        foreach (var (address, original, _) in KnockRegions())
            for (int i = 0; i < original.Length; i++) sites.Add(KnockSite(address + (uint)i * 4, sites.Count));
        sites.AddRange(ReservedPageSites(s => s != 0));
        return sites;
    }

    // The hooks jump into the reserved page, so none of the words can go into a running game.
    private static RuleSite KnockSite(uint address, int index) => new(address, s => KnockWords(s)[index], w => null) { Live = false };

    // The loader words are shared with Shield guard, which also uses the page, so with Automatic they may be in either state.
    private static int? KnockAwayCommandDecode(IReadOnlyList<uint> words)
    {
        int own = KnockHookOriginal.Length + KnockRegions().Sum(r => r.Original.Length);
        if (words.Count != own + 9) return null;
        var loader = words.Skip(own).ToArray();
        bool loaded = loader.SequenceEqual([HeapStartReserved, .. SegmentReserved]);
        bool unloaded = loader.SequenceEqual([HeapStartOriginal, .. SegmentOriginal]);
        if (words.Take(own).SequenceEqual(KnockWords(1))) return loaded ? 1 : null;
        if (words.Take(own).SequenceEqual(KnockWords(0))) return loaded || unloaded ? 0 : null;
        return null;
    }

    private static GameRule KnockAwayCommand() => new(KnockAwayCommandId, "knockAwayCommand", "Knock Away use", "",
        RuleKind.Choice, 0, 1, 0, ["Automatic", "Menu command"], KnockAwayCommandSites(), confirmed: false, decode: KnockAwayCommandDecode)
        { Group = "Knock Away", Short = "Use", Section = SkillsSection };

    /// <summary>Adds the Knock Away menu label to every copy of smenui.ar. English discs only.</summary>
    public static IReadOnlyList<(int Top, Func<byte[], byte[]> Edit)> KnockAwayMenuEdits(GameArchives archives, bool english)
    {
        if (!english) throw new EditException("Knock Away as a menu command needs the English disc for now. The Japanese menu label isn't done yet.");
        return FurnitureList.Locate(archives).Select(top => (top, (Func<byte[], byte[]>)(data =>
        {
            var entry = Tarc.Parse(data).Single(e => e.Name.Equals(FurnitureList.ArchiveName, StringComparison.OrdinalIgnoreCase));
            var menu = Tarc.Extract(data, entry);
            var labelled = AddKnockAwayLabel(menu);
            return ReferenceEquals(labelled, menu) ? data : ArchiveEditing.ReplaceOrRepack(data, FurnitureList.ArchiveName, labelled);
        }))).ToList();
    }

    /// <summary>smenui.ar with the English Knock Away label as file 243, or the same array when it's already there.</summary>
    public static byte[] AddKnockAwayLabel(byte[] menu)
    {
        if (Tarc.Parse(menu).FirstOrDefault(e => e.Name == KnockAwayMenuKey) is { } existing)
        {
            // A disc exported earlier with this setting already has the label.
            if (Tarc.Extract(menu, existing).AsSpan().SequenceEqual(KnockAwayEnglishLabel)) return menu;
            throw new EditException("This disc's action menu already uses the slot Knock Away needs, so it can't be added as a menu command.");
        }
        return ArchiveEditing.AddNumbered(menu, KnockAwayMenuKey, KnockAwayEnglishLabel);
    }

    // Original words at the hooks, in the order of KnockHooks.
    private static readonly uint[] KnockHookOriginal = [0x2463FFFFu, 0xAE630008u, 0xACE3000Cu, 0x00000000u, 0x03E00008u, 0x0C05F428u, 0x0C07C95Cu, 0x0C07C95Cu, 0x0C08C6D0u, 0x0C08C6F0u, 0x24020286u, 0x12020556u];
    private static readonly uint[] KnockHookCommand =
    [
        0x0815C5DCu, // 001F234C: j 0x571770
        0x2463FFFFu, // 001F2350: addiu v1,v1,-1
        0x0815C5F4u, // 001F23A0: j 0x5717d0
        0xACE3000Cu, // 001F23A4: sw v1,12(a3)
        0x0815C60Cu, // 001F240C: j 0x571830
        0x0C15C4C8u, // 0022788C: jal 0x571320
        0x0C15C530u, // 003882C4: jal 0x5714c0
        0x0C15C530u, // 003883D8: jal 0x5714c0
        0x0C15C4A0u, // 0038AED4: jal 0x571280
        0x0C15C41Cu, // 0038B61C: jal 0x571070
        0x0815C45Cu, // 0038D120: j 0x571170
        0x00000000u, // 0038D124: nop
    ];

    // The unused debug bytes each piece of new code replaces (the same on both discs).
    private static readonly uint[] KnockMenuOriginal =
    [
        0x0000001Du, 0x0012000Cu, 0x000008CDu, 0x00090055u, 0x00050023u, 0x00000701u, 0x54003800u, 0x00000400u,
        0x00000400u, 0x00000400u, 0x00007000u, 0x12001100u, 0x000A8500u, 0x30011100u, 0x2100101Fu, 0x10205801u,
        0xEA010600u, 0x36000002u, 0x00000201u, 0x4D025800u, 0x494D2057u, 0x43205350u, 0x6D6F4320u, 0x656C6970u,
        0x00380072u, 0x755C3A43u, 0x73726573u, 0x626F735Cu, 0x6F775C61u, 0x475C6B72u, 0x444E4152u, 0x47454953u,
        0x45545F45u, 0x705C5453u, 0x78743273u, 0x5C62696Cu, 0x66745C66u, 0x632E7A6Cu, 0x00003300u, 0x12001400u,
        0x000A8100u, 0x30011100u, 0x2100101Fu, 0x10205801u, 0x14005500u, 0x04230300u, 0x00005E00u, 0x6C003800u,
        0x6553677Au, 0x68637261u, 0x0078614Du, 0x00000023u, 0x00120005u, 0x0000099Fu, 0x00030063u, 0x23000301u,
        0x01000500u, 0x00000002u, 0x53700038u, 0x18006372u, 0x0B000000u,
    ];
    private static readonly uint[] KnockSelectOriginal =
    [
        0x58012100u, 0x25001020u, 0x0C000000u, 0xDC001200u, 0x83000009u, 0x01000500u, 0x000003C1u, 0x00050023u,
        0x00000601u, 0x70003800u, 0x00636944u, 0x0000001Du, 0x0012000Cu, 0x000009F9u, 0x00080055u, 0x00050023u,
        0x00000501u, 0x69003800u, 0x00001D00u, 0x12000C00u, 0x000A1600u, 0x09005500u, 0x05002300u, 0x000D0100u,
        0x00380000u, 0x0020006Eu, 0x000C0000u, 0x0A360012u, 0x00550000u, 0x00230009u,
    ];
    private static readonly uint[] KnockResetOriginal =
    [
        0x4152475Cu, 0x4953444Eu, 0x5F454745u, 0x54534554u, 0x3273705Cu, 0x696C7874u, 0x5C735C62u, 0x616D7374u,
        0x632E6E69u, 0x00002F00u, 0x12000C00u, 0x000B1400u,
    ];
    private static readonly uint[] KnockMarkerOriginal =
    [
        0x00720000u, 0x000040AFu, 0x00050023u, 0x4C15C003u,
    ];
    private static readonly uint[] KnockGateOriginal =
    [
        0x0B7C0012u, 0x00720000u, 0x00003E20u, 0x00050023u, 0x4C14F003u, 0x67003800u, 0x005F6443u, 0x00000028u,
        0x00120007u, 0x00000BA4u, 0x00080055u, 0x00050023u, 0x4B469803u, 0x67003800u, 0x64316843u, 0x6553616Du,
        0x005F616Du, 0x0000002Cu, 0x00120007u, 0x00000BD0u, 0x00050083u, 0x00213E01u, 0x05002300u, 0x46DC0300u,
        0x0038004Bu, 0x6F6C4770u, 0x486C6162u, 0x00706165u, 0x0000002Bu, 0x00120007u, 0x00000BFBu, 0x00080055u,
        0x00050023u, 0x4B469403u, 0x67003800u, 0x616D6553u, 0x4C726F66u, 0x64536269u, 0x26005F72u, 0x07000000u,
        0x21001200u, 0x7200000Cu, 0x001D8300u, 0x05002300u, 0x36C00300u, 0x00380050u, 0x79537874u, 0x6D657473u,
        0x00002700u, 0x12000700u, 0x000C4800u, 0x81007200u, 0x23000022u, 0x03000500u, 0x004C1580u, 0x694D0038u,
        0x61426964u, 0x005F6B6Eu, 0x0000002Bu, 0x00120007u, 0x00000C73u, 0x22810072u, 0x00230000u, 0x40030005u,
        0x38004C15u, 0x64694D00u, 0x6E614269u, 0x7274436Bu, 0x2B005F6Cu, 0x07000000u, 0x9E001200u, 0x5500000Cu,
        0x23000800u, 0x03000500u, 0x004B4690u, 0x53670038u, 0x66616D65u, 0x7453726Fu, 0x504F4964u, 0x0022005Fu,
        0x00070000u, 0x0CC00012u, 0x00630000u, 0x14010003u, 0x05002300u, 0xC2F00300u, 0x0038004Bu, 0x0070675Fu,
        0x00000025u, 0x00120007u, 0x00000CE5u, 0x33170072u, 0x00230000u, 0x60030005u, 0x38001020u, 0x57737400u,
        0x5F657661u, 0x00002800u, 0x12000700u, 0x000D0D00u, 0x09007200u, 0x23000016u,
    ];
    private static readonly uint[] KnockBindOriginal =
    [
        0x61770038u, 0x74536576u, 0x5F6B6361u, 0x00002D00u, 0x12000700u, 0x000D3A00u, 0xC5007200u, 0x23000055u,
        0x03000500u, 0x004BECF0u, 0x6F730038u, 0x43646E75u, 0x536C7274u, 0x6B636174u, 0x0029005Fu, 0x00070000u,
        0x0D630012u, 0x00720000u, 0x0000323Bu, 0x00050023u, 0x10745003u, 0x74003800u, 0x73615473u, 0x7274436Bu,
        0x29005F6Cu, 0x07000000u, 0x8C001200u, 0x7200000Du, 0x0053EC00u, 0x05002300u, 0x00F00300u, 0x0038004Cu,
        0x6E756F73u, 0x61745364u, 0x005F6B63u, 0x00000025u, 0x00120007u, 0x00000DB1u, 0x30DA0072u, 0x00230000u,
        0x80030005u, 0x3800105Eu, 0x54737400u, 0x5F6B7361u, 0x00002900u, 0x12000700u, 0x000DDA00u, 0x2F007200u,
        0x23000018u, 0x03000500u, 0x004BC3B0u, 0x6F4C0038u, 0x416C6163u, 0x636F6C6Cu, 0x002E005Fu, 0x00070000u,
        0x0E080012u, 0x00830000u, 0xF4010005u, 0x23000019u, 0x03000500u, 0x004B4688u, 0x4C700038u, 0x6C61636Fu,
        0x74746F42u, 0x005F6D6Fu, 0x0000002Bu, 0x00120007u, 0x00000E33u, 0x00050083u, 0x0019F401u, 0x05002300u,
        0x468C0300u, 0x0038004Bu,
    ];
    private static readonly uint[] KnockTableOriginal =
    [
        0x1B005F70u, 0x13000000u, 0x56001200u, 0xB6000011u, 0x00005000u, 0x40003800u, 0x6E6F6E61u, 0x00240030u,
        0x000D0000u, 0x0E720012u, 0x00550000u, 0x00230008u, 0x00040006u, 0x07000000u, 0x68630038u, 0x656E6E61u,
        0x0025006Cu, 0x000D0000u, 0x0E970012u, 0x00550000u, 0x00230008u, 0x04040006u, 0x07000000u, 0x64690038u,
        0x65726854u, 0x23006461u, 0x0D000000u, 0xBA001200u, 0x5500000Eu, 0x23000800u, 0x04000600u, 0x00000008u,
        0x69003807u, 0x6D655364u, 0x002B0061u, 0x000D0000u, 0x0EE50012u, 0x00550000u, 0x00230008u, 0x0C040006u,
        0x07000000u, 0x61570038u, 0x75426576u, 0x72656666u, 0x657A6953u, 0x00002E00u, 0x12000D00u, 0x000F1300u,
        0x08005500u, 0x06002300u, 0x00100400u, 0x38070000u, 0x706F6900u, 0x65766157u, 0x66667542u, 0x64417265u,
        0x2A007264u, 0x0D000000u, 0x3D001200u, 0x8300000Fu, 0x01000500u, 0x00002BFAu, 0x00060023u, 0x00001404u,
        0x00380700u, 0x6E695268u, 0x66754267u, 0x00002700u, 0x12000D00u, 0x000F6400u, 0x08005500u, 0x06002300u,
        0x00180400u, 0x38070000u, 0x6E697200u, 0x66664F67u, 0x00746573u, 0x00000026u, 0x0012000Du, 0x00000F8Au,
        0x00080055u, 0x00060023u, 0x00001C04u, 0x00380700u, 0x6D61536Eu, 0x6E696C70u, 0x00260067u, 0x000D0000u,
        0x0FB00012u, 0x00550000u, 0x00230008u, 0x20040006u, 0x07000000u, 0x576E0038u, 0x53657661u, 0x00657A69u,
    ];
    private static readonly uint[] KnockCompleteOriginal =
    [
        0x0000002Au, 0x0012000Du, 0x00000FDAu, 0x00080055u, 0x00060023u, 0x00002404u, 0x00380700u, 0x6172546Eu,
        0x6566736Eu, 0x7A695372u, 0x00240065u, 0x000D0000u, 0x0FFE0012u, 0x00550000u, 0x00230008u, 0x28040006u,
        0x07000000u, 0x53620038u, 0x65726574u, 0x0029006Fu, 0x000D0000u, 0x10270012u, 0x00550000u, 0x00230008u,
    ];
    private static readonly uint[] KnockRewriteOriginal =
    [
        0x2C040006u, 0x07000000u, 0x54620038u, 0x736E6172u, 0x45726566u, 0x2300646Eu, 0x0D000000u, 0x4A001200u,
        0x55000010u, 0x23000800u, 0x04000600u, 0x00000030u, 0x62003807u, 0x73756150u, 0x00230065u, 0x000D0000u,
        0x106D0012u, 0x00550000u, 0x00230008u, 0x34040006u, 0x07000000u, 0x52620038u, 0x79646165u,
    ];
    private static readonly uint[] KnockUnlinkOriginal =
    [
        0x12000D00u, 0x00108F00u, 0x08005500u, 0x06002300u, 0x00380400u, 0x38070000u, 0x6C506200u, 0x27007961u,
        0x0D000000u, 0xB6001200u, 0x55000010u, 0x23000800u, 0x04000600u, 0x0000003Cu, 0x62003807u, 0x6D726554u,
        0x74616E69u, 0x00270065u, 0x000D0000u, 0x10DD0012u, 0x00550000u, 0x00230008u, 0x40040006u,
    ];

    private static readonly uint[] KnockMenuCommand =
    [
        0x27BDFED0u, // 00571070: addiu sp,sp,-304
        0x7FBF0000u, // 00571074: sq ra,0(sp)
        0x0C08C6F0u, // 00571078: jal 0x231bc0
        0x00000000u, // 0057107C: nop
        0x7FA10010u, // 00571080: sq at,16(sp)
        0x7FA20020u, // 00571084: sq v0,32(sp)
        0x7FA30030u, // 00571088: sq v1,48(sp)
        0x7FA40040u, // 0057108C: sq a0,64(sp)
        0x7FA50050u, // 00571090: sq a1,80(sp)
        0x7FA60060u, // 00571094: sq a2,96(sp)
        0x7FA70070u, // 00571098: sq a3,112(sp)
        0x7FA80080u, // 0057109C: sq t0,128(sp)
        0x7FA90090u, // 005710A0: sq t1,144(sp)
        0x7FAA00A0u, // 005710A4: sq t2,160(sp)
        0x7FAB00B0u, // 005710A8: sq t3,176(sp)
        0x7FAC00C0u, // 005710AC: sq t4,192(sp)
        0x7FAD00D0u, // 005710B0: sq t5,208(sp)
        0x7FAE00E0u, // 005710B4: sq t6,224(sp)
        0x7FAF00F0u, // 005710B8: sq t7,240(sp)
        0x7FB80100u, // 005710BC: sq t8,256(sp)
        0x7FB90110u, // 005710C0: sq t9,272(sp)
        0x00000810u, // 005710C4: mfhi at
        0xFFA10120u, // 005710C8: sd at,288(sp)
        0x00000812u, // 005710CC: mflo at
        0xFFA10128u, // 005710D0: sd at,296(sp)
        0x0260202Du, // 005710D4: daddu a0,s3,zero
        0x3C058010u, // 005710D8: lui a1,0x8010
        0x0C05F428u, // 005710DC: jal 0x17d0a0
        0x00000000u, // 005710E0: nop
        0x10400007u, // 005710E4: beq v0,zero,0x571104
        0x00000000u, // 005710E8: nop
        0x0280202Du, // 005710EC: daddu a0,s4,zero
        0x240500F3u, // 005710F0: addiu a1,zero,243
        0x3C060039u, // 005710F4: lui a2,0x39
        0x24C6EBC0u, // 005710F8: addiu a2,a2,-5184
        0x0C08C6F0u, // 005710FC: jal 0x231bc0
        0x00000000u, // 00571100: nop
        0xDFA10120u, // 00571104: ld at,288(sp)
        0x00200011u, // 00571108: mthi at
        0xDFA10128u, // 0057110C: ld at,296(sp)
        0x00200013u, // 00571110: mtlo at
        0x7BA10010u, // 00571114: lq at,16(sp)
        0x7BA20020u, // 00571118: lq v0,32(sp)
        0x7BA30030u, // 0057111C: lq v1,48(sp)
        0x7BA40040u, // 00571120: lq a0,64(sp)
        0x7BA50050u, // 00571124: lq a1,80(sp)
        0x7BA60060u, // 00571128: lq a2,96(sp)
        0x7BA70070u, // 0057112C: lq a3,112(sp)
        0x7BA80080u, // 00571130: lq t0,128(sp)
        0x7BA90090u, // 00571134: lq t1,144(sp)
        0x7BAA00A0u, // 00571138: lq t2,160(sp)
        0x7BAB00B0u, // 0057113C: lq t3,176(sp)
        0x7BAC00C0u, // 00571140: lq t4,192(sp)
        0x7BAD00D0u, // 00571144: lq t5,208(sp)
        0x7BAE00E0u, // 00571148: lq t6,224(sp)
        0x7BAF00F0u, // 0057114C: lq t7,240(sp)
        0x7BB80100u, // 00571150: lq t8,256(sp)
        0x7BB90110u, // 00571154: lq t9,272(sp)
        0x7BBF0000u, // 00571158: lq ra,0(sp)
        0x03E00008u, // 0057115C: jr ra
        0x27BD0130u, // 00571160: addiu sp,sp,304
    ];
    private static readonly uint[] KnockSelectCommand =
    [
        0x27BDFFE0u, // 00571170: addiu sp,sp,-32
        0x7FA30000u, // 00571174: sq v1,0(sp)
        0x7FA80010u, // 00571178: sq t0,16(sp)
        0x3C030057u, // 0057117C: lui v1,0x57
        0xAC701308u, // 00571180: sw s0,4872(v1)
        0xAC601300u, // 00571184: sw zero,4864(v1)
        0xAC601304u, // 00571188: sw zero,4868(v1)
        0x240800F3u, // 0057118C: addiu t0,zero,243
        0x16080004u, // 00571190: bne s0,t0,0x5711a4
        0x00000000u, // 00571194: nop
        0xAC721300u, // 00571198: sw s2,4864(v1)
        0x24080001u, // 0057119C: addiu t0,zero,1
        0xAC681304u, // 005711A0: sw t0,4868(v1)
        0x7BA80010u, // 005711A4: lq t0,16(sp)
        0x7BA30000u, // 005711A8: lq v1,0(sp)
        0x27BD0020u, // 005711AC: addiu sp,sp,32
        0x240200F3u, // 005711B0: addiu v0,zero,243
        0x12020007u, // 005711B4: beq s0,v0,0x5711d4
        0x00000000u, // 005711B8: nop
        0x24020286u, // 005711BC: addiu v0,zero,646
        0x12020006u, // 005711C0: beq s0,v0,0x5711dc
        0x00000000u, // 005711C4: nop
        0x24020288u, // 005711C8: addiu v0,zero,648
        0x080E344Bu, // 005711CC: j 0x38d12c
        0x00000000u, // 005711D0: nop
        0x080E3632u, // 005711D4: j 0x38d8c8
        0x24020275u, // 005711D8: addiu v0,zero,629
        0x24020288u, // 005711DC: addiu v0,zero,648
        0x080E39A0u, // 005711E0: j 0x38e680
        0x00000000u, // 005711E4: nop
    ];
    private static readonly uint[] KnockResetCommand =
    [
        0x27BDFFE0u, // 00571280: addiu sp,sp,-32
        0x7FBF0000u, // 00571284: sq ra,0(sp)
        0x7FA30010u, // 00571288: sq v1,16(sp)
        0x3C030057u, // 0057128C: lui v1,0x57
        0xAC601300u, // 00571290: sw zero,4864(v1)
        0xAC601304u, // 00571294: sw zero,4868(v1)
        0x7BA30010u, // 00571298: lq v1,16(sp)
        0x0C08C6D0u, // 0057129C: jal 0x231b40
        0x00000000u, // 005712A0: nop
        0x7BBF0000u, // 005712A4: lq ra,0(sp)
        0x03E00008u, // 005712A8: jr ra
        0x27BD0020u, // 005712AC: addiu sp,sp,32
    ];
    private static readonly uint[] KnockMarkerCommand = new uint[4];
    private static readonly uint[] KnockGateCommand =
    [
        0x27BDFF60u, // 00571320: addiu sp,sp,-160
        0x7FBF0000u, // 00571324: sq ra,0(sp)
        0x0C05F428u, // 00571328: jal 0x17d0a0
        0x00000000u, // 0057132C: nop
        0x7FA30010u, // 00571330: sq v1,16(sp)
        0x7FA80020u, // 00571334: sq t0,32(sp)
        0x7FA90030u, // 00571338: sq t1,48(sp)
        0x7FAA0040u, // 0057133C: sq t2,64(sp)
        0x7FAB0050u, // 00571340: sq t3,80(sp)
        0x7FAC0060u, // 00571344: sq t4,96(sp)
        0x7FAD0070u, // 00571348: sq t5,112(sp)
        0x7FAE0080u, // 0057134C: sq t6,128(sp)
        0x7FAF0090u, // 00571350: sq t7,144(sp)
        0x1040004Cu, // 00571354: beq v0,zero,0x571488
        0x00000000u, // 00571358: nop
        0x12800049u, // 0057135C: beq s4,zero,0x571484
        0x00000000u, // 00571360: nop
        0x8E6C0004u, // 00571364: lw t4,4(s3)
        0x318D0003u, // 00571368: andi t5,t4,0x3
        0x15A00045u, // 0057136C: bne t5,zero,0x571484
        0x00000000u, // 00571370: nop
        0x3C030010u, // 00571374: lui v1,0x10
        0x0183682Bu, // 00571378: sltu t5,t4,v1
        0x15A00041u, // 0057137C: bne t5,zero,0x571484
        0x00000000u, // 00571380: nop
        0x3C0301FFu, // 00571384: lui v1,0x1ff
        0x3463F000u, // 00571388: ori v1,v1,0xf000
        0x0183682Bu, // 0057138C: sltu t5,t4,v1
        0x11A0003Cu, // 00571390: beq t5,zero,0x571484
        0x00000000u, // 00571394: nop
        0x8D8E0054u, // 00571398: lw t6,84(t4)
        0x11C00039u, // 0057139C: beq t6,zero,0x571484
        0x00000000u, // 005713A0: nop
        0x3C080057u, // 005713A4: lui t0,0x57
        0x350815F0u, // 005713A8: ori t0,t0,0x15f0
        0x24090020u, // 005713AC: addiu t1,zero,32
        0x0000782Du, // 005713B0: daddu t7,zero,zero
        0x8D0D0008u, // 005713B4: lw t5,8(t0)
        0x15AC0029u, // 005713B8: bne t5,t4,0x571460
        0x00000000u, // 005713BC: nop
        0x8D0A0000u, // 005713C0: lw t2,0(t0)
        0x314D0003u, // 005713C4: andi t5,t2,0x3
        0x15A00025u, // 005713C8: bne t5,zero,0x571460
        0x00000000u, // 005713CC: nop
        0x3C030010u, // 005713D0: lui v1,0x10
        0x0143682Bu, // 005713D4: sltu t5,t2,v1
        0x15A00021u, // 005713D8: bne t5,zero,0x571460
        0x00000000u, // 005713DC: nop
        0x3C0301FFu, // 005713E0: lui v1,0x1ff
        0x3463F000u, // 005713E4: ori v1,v1,0xf000
        0x0143682Bu, // 005713E8: sltu t5,t2,v1
        0x11A0001Cu, // 005713EC: beq t5,zero,0x571460
        0x00000000u, // 005713F0: nop
        0x8D0B0004u, // 005713F4: lw t3,4(t0)
        0x11600019u, // 005713F8: beq t3,zero,0x571460
        0x00000000u, // 005713FC: nop
        0x8D4D0008u, // 00571400: lw t5,8(t2)
        0x156D0016u, // 00571404: bne t3,t5,0x571460
        0x00000000u, // 00571408: nop
        0x8D4D000Cu, // 0057140C: lw t5,12(t2)
        0x2403011Cu, // 00571410: addiu v1,zero,284
        0x11A30004u, // 00571414: beq t5,v1,0x571428
        0x00000000u, // 00571418: nop
        0x2403011Du, // 0057141C: addiu v1,zero,285
        0x15A3000Fu, // 00571420: bne t5,v1,0x571460
        0x00000000u, // 00571424: nop
        0x8D4D0014u, // 00571428: lw t5,20(t2)
        0x24030003u, // 0057142C: addiu v1,zero,3
        0x15A3000Bu, // 00571430: bne t5,v1,0x571460
        0x00000000u, // 00571434: nop
        0x8D4D0074u, // 00571438: lw t5,116(t2)
        0x15B40008u, // 0057143C: bne t5,s4,0x571460
        0x00000000u, // 00571440: nop
        0x8D4D0020u, // 00571444: lw t5,32(t2)
        0x15AE0005u, // 00571448: bne t5,t6,0x571460
        0x00000000u, // 0057144C: nop
        0x25EF0001u, // 00571450: addiu t7,t7,1
        0x24030002u, // 00571454: addiu v1,zero,2
        0x11E3000Au, // 00571458: beq t7,v1,0x571484
        0x00000000u, // 0057145C: nop
        0x2508000Cu, // 00571460: addiu t0,t0,12
        0x2529FFFFu, // 00571464: addiu t1,t1,-1
        0x1520FFD2u, // 00571468: bne t1,zero,0x5713b4
        0x00000000u, // 0057146C: nop
        0x24030001u, // 00571470: addiu v1,zero,1
        0x15E30003u, // 00571474: bne t7,v1,0x571484
        0x00000000u, // 00571478: nop
        0x10000002u, // 0057147C: beq zero,zero,0x571488
        0x00000000u, // 00571480: nop
        0x0000102Du, // 00571484: daddu v0,zero,zero
        0x7BAF0090u, // 00571488: lq t7,144(sp)
        0x7BAE0080u, // 0057148C: lq t6,128(sp)
        0x7BAD0070u, // 00571490: lq t5,112(sp)
        0x7BAC0060u, // 00571494: lq t4,96(sp)
        0x7BAB0050u, // 00571498: lq t3,80(sp)
        0x7BAA0040u, // 0057149C: lq t2,64(sp)
        0x7BA90030u, // 005714A0: lq t1,48(sp)
        0x7BA80020u, // 005714A4: lq t0,32(sp)
        0x7BA30010u, // 005714A8: lq v1,16(sp)
        0x7BBF0000u, // 005714AC: lq ra,0(sp)
        0x03E00008u, // 005714B0: jr ra
        0x27BD00A0u, // 005714B4: addiu sp,sp,160
    ];
    private static readonly uint[] KnockBindCommand =
    [
        0x27BDFF70u, // 005714C0: addiu sp,sp,-144
        0x7FBF0000u, // 005714C4: sq ra,0(sp)
        0x0C07C95Cu, // 005714C8: jal 0x1f2570
        0x00000000u, // 005714CC: nop
        0x7FA80010u, // 005714D0: sq t0,16(sp)
        0x7FA90020u, // 005714D4: sq t1,32(sp)
        0x7FAA0030u, // 005714D8: sq t2,48(sp)
        0x7FAB0040u, // 005714DC: sq t3,64(sp)
        0x7FAC0050u, // 005714E0: sq t4,80(sp)
        0x7FAD0060u, // 005714E4: sq t5,96(sp)
        0x7FAE0070u, // 005714E8: sq t6,112(sp)
        0x7FAF0080u, // 005714EC: sq t7,128(sp)
        0x3C0C0057u, // 005714F0: lui t4,0x57
        0x8D8E1300u, // 005714F4: lw t6,4864(t4)
        0x8D8F1304u, // 005714F8: lw t7,4868(t4)
        0xAD801304u, // 005714FC: sw zero,4868(t4)
        0xAD801300u, // 00571500: sw zero,4864(t4)
        0x240D0001u, // 00571504: addiu t5,zero,1
        0x11ED0002u, // 00571508: beq t7,t5,0x571514
        0x00000000u, // 0057150C: nop
        0x0000702Du, // 00571510: daddu t6,zero,zero
        0x304A0003u, // 00571514: andi t2,v0,0x3
        0x15400028u, // 00571518: bne t2,zero,0x5715bc
        0x00000000u, // 0057151C: nop
        0x3C0D0010u, // 00571520: lui t5,0x10
        0x004D502Bu, // 00571524: sltu t2,v0,t5
        0x15400024u, // 00571528: bne t2,zero,0x5715bc
        0x00000000u, // 0057152C: nop
        0x3C0D01FFu, // 00571530: lui t5,0x1ff
        0x35ADF000u, // 00571534: ori t5,t5,0xf000
        0x004D502Bu, // 00571538: sltu t2,v0,t5
        0x1140001Fu, // 0057153C: beq t2,zero,0x5715bc
        0x00000000u, // 00571540: nop
        0x3C080057u, // 00571544: lui t0,0x57
        0x350815F0u, // 00571548: ori t0,t0,0x15f0
        0x24090020u, // 0057154C: addiu t1,zero,32
        0x0000582Du, // 00571550: daddu t3,zero,zero
        0x8D0A0000u, // 00571554: lw t2,0(t0)
        0x15420005u, // 00571558: bne t2,v0,0x571570
        0x00000000u, // 0057155C: nop
        0xAD000000u, // 00571560: sw zero,0(t0)
        0xAD000004u, // 00571564: sw zero,4(t0)
        0xAD000008u, // 00571568: sw zero,8(t0)
        0x0000502Du, // 0057156C: daddu t2,zero,zero
        0x15400004u, // 00571570: bne t2,zero,0x571584
        0x00000000u, // 00571574: nop
        0x15600002u, // 00571578: bne t3,zero,0x571584
        0x00000000u, // 0057157C: nop
        0x0100582Du, // 00571580: daddu t3,t0,zero
        0x2508000Cu, // 00571584: addiu t0,t0,12
        0x2529FFFFu, // 00571588: addiu t1,t1,-1
        0x1520FFF1u, // 0057158C: bne t1,zero,0x571554
        0x00000000u, // 00571590: nop
        0x11C00009u, // 00571594: beq t6,zero,0x5715bc
        0x00000000u, // 00571598: nop
        0x11600007u, // 0057159C: beq t3,zero,0x5715bc
        0x00000000u, // 005715A0: nop
        0x8C4A0008u, // 005715A4: lw t2,8(v0)
        0x11400004u, // 005715A8: beq t2,zero,0x5715bc
        0x00000000u, // 005715AC: nop
        0xAD6A0004u, // 005715B0: sw t2,4(t3)
        0xAD6E0008u, // 005715B4: sw t6,8(t3)
        0xAD620000u, // 005715B8: sw v0,0(t3)
        0x7BAF0080u, // 005715BC: lq t7,128(sp)
        0x7BAE0070u, // 005715C0: lq t6,112(sp)
        0x7BAD0060u, // 005715C4: lq t5,96(sp)
        0x7BAC0050u, // 005715C8: lq t4,80(sp)
        0x7BAB0040u, // 005715CC: lq t3,64(sp)
        0x7BAA0030u, // 005715D0: lq t2,48(sp)
        0x7BA90020u, // 005715D4: lq t1,32(sp)
        0x7BA80010u, // 005715D8: lq t0,16(sp)
        0x7BBF0000u, // 005715DC: lq ra,0(sp)
        0x03E00008u, // 005715E0: jr ra
        0x27BD0090u, // 005715E4: addiu sp,sp,144
    ];
    private static readonly uint[] KnockTableCommand = new uint[96];
    private static readonly uint[] KnockCompleteCommand =
    [
        0xAE630008u, // 00571770: sw v1,8(s3)
        0x27BDFFD0u, // 00571774: addiu sp,sp,-48
        0x7FA80000u, // 00571778: sq t0,0(sp)
        0x7FA90010u, // 0057177C: sq t1,16(sp)
        0x7FAA0020u, // 00571780: sq t2,32(sp)
        0x3C080057u, // 00571784: lui t0,0x57
        0x350815F0u, // 00571788: ori t0,t0,0x15f0
        0x24090020u, // 0057178C: addiu t1,zero,32
        0x8D0A0000u, // 00571790: lw t2,0(t0)
        0x15510004u, // 00571794: bne t2,s1,0x5717a8
        0x00000000u, // 00571798: nop
        0xAD000000u, // 0057179C: sw zero,0(t0)
        0xAD000004u, // 005717A0: sw zero,4(t0)
        0xAD000008u, // 005717A4: sw zero,8(t0)
        0x2508000Cu, // 005717A8: addiu t0,t0,12
        0x2529FFFFu, // 005717AC: addiu t1,t1,-1
        0x1520FFF7u, // 005717B0: bne t1,zero,0x571790
        0x00000000u, // 005717B4: nop
        0x7BAA0020u, // 005717B8: lq t2,32(sp)
        0x7BA90010u, // 005717BC: lq t1,16(sp)
        0x7BA80000u, // 005717C0: lq t0,0(sp)
        0x27BD0030u, // 005717C4: addiu sp,sp,48
        0x0807C8D5u, // 005717C8: j 0x1f2354
        0x00000000u, // 005717CC: nop
    ];
    private static readonly uint[] KnockRewriteCommand =
    [
        0x27BDFFD0u, // 005717D0: addiu sp,sp,-48
        0x7FA80000u, // 005717D4: sq t0,0(sp)
        0x7FA90010u, // 005717D8: sq t1,16(sp)
        0x7FAA0020u, // 005717DC: sq t2,32(sp)
        0x3C080057u, // 005717E0: lui t0,0x57
        0x350815F0u, // 005717E4: ori t0,t0,0x15f0
        0x24090020u, // 005717E8: addiu t1,zero,32
        0x8D0A0000u, // 005717EC: lw t2,0(t0)
        0x15470004u, // 005717F0: bne t2,a3,0x571804
        0x00000000u, // 005717F4: nop
        0xAD000000u, // 005717F8: sw zero,0(t0)
        0xAD000004u, // 005717FC: sw zero,4(t0)
        0xAD000008u, // 00571800: sw zero,8(t0)
        0x2508000Cu, // 00571804: addiu t0,t0,12
        0x2529FFFFu, // 00571808: addiu t1,t1,-1
        0x1520FFF7u, // 0057180C: bne t1,zero,0x5717ec
        0x00000000u, // 00571810: nop
        0x7BAA0020u, // 00571814: lq t2,32(sp)
        0x7BA90010u, // 00571818: lq t1,16(sp)
        0x7BA80000u, // 0057181C: lq t0,0(sp)
        0x27BD0030u, // 00571820: addiu sp,sp,48
        0x0807C8EAu, // 00571824: j 0x1f23a8
        0x00000000u, // 00571828: nop
    ];
    private static readonly uint[] KnockUnlinkCommand =
    [
        0x27BDFFD0u, // 00571830: addiu sp,sp,-48
        0x7FA80000u, // 00571834: sq t0,0(sp)
        0x7FA90010u, // 00571838: sq t1,16(sp)
        0x7FAA0020u, // 0057183C: sq t2,32(sp)
        0x3C080057u, // 00571840: lui t0,0x57
        0x350815F0u, // 00571844: ori t0,t0,0x15f0
        0x24090020u, // 00571848: addiu t1,zero,32
        0x8D0A0000u, // 0057184C: lw t2,0(t0)
        0x15450004u, // 00571850: bne t2,a1,0x571864
        0x00000000u, // 00571854: nop
        0xAD000000u, // 00571858: sw zero,0(t0)
        0xAD000004u, // 0057185C: sw zero,4(t0)
        0xAD000008u, // 00571860: sw zero,8(t0)
        0x2508000Cu, // 00571864: addiu t0,t0,12
        0x2529FFFFu, // 00571868: addiu t1,t1,-1
        0x1520FFF7u, // 0057186C: bne t1,zero,0x57184c
        0x00000000u, // 00571870: nop
        0x7BAA0020u, // 00571874: lq t2,32(sp)
        0x7BA90010u, // 00571878: lq t1,16(sp)
        0x7BA80000u, // 0057187C: lq t0,0(sp)
        0x27BD0030u, // 00571880: addiu sp,sp,48
        0x03E00008u, // 00571884: jr ra
        0x00000000u, // 00571888: nop
    ];
}
