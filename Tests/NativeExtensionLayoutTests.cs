using Berwick.Core;

internal static class NativeExtensionLayoutTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Native extension plan preserves existing shield reservations and refuses unreviewed space", () =>
        {
            var existing = NativeExtensionLayout.ExistingWordOffsets();
            Check(Enumerable.Range(0,28).All(i => existing.Contains(i*4)), "Existing shield display footprint was lost.");
            var page = new byte[GameRules.ReservedLength];
            Reject(() => NativeExtensionLayout.Plan(page,page,[],[new("grant",32)]));
            Reject(() => NativeExtensionLayout.Plan(page,page,[Region(page,0,112)],[new("grant",4)]));
            Reject(() => NativeExtensionLayout.Plan(page,page,[new(4090,16,"invalid")],[]));
        });
        test("Native extension planning is deterministic, aligned, bounded and edition guarded", () =>
        {
            var jp = new byte[GameRules.ReservedLength]; var en = (byte[])jp.Clone();
            // Past Knock Away's menu command code, which ends at offset 0x88C.
            var reviewed = Region(jp,0x900,80);
            ExtensionRequest[] requests = [new("table",16,16),new("routine",32,16)];
            var a = NativeExtensionLayout.Plan(jp,en,[reviewed],requests);
            var b = NativeExtensionLayout.Plan(jp,en,[reviewed],requests.Reverse());
            Check(a.SequenceEqual(b) && a[0].Offset==0x900 && a[1].Offset==0x920, "Unstable or overlapping allocation.");
            Check(a[0].Address==GameRules.ReservedAddress+0x900 && a[0].FileOffset==GameRules.ReservedFile+0x900,"Address mapping differs.");
            Reject(() => NativeExtensionLayout.Plan(jp,en,[reviewed],[new("too-large",81)]));
            Reject(() => NativeExtensionLayout.Plan(jp,en,[reviewed],[new("duplicate",4),new("duplicate",4)]));
            Reject(() => NativeExtensionLayout.Plan(jp,en,[reviewed,Region(jp,0x904,8)],[]));
            en[0x904]=1; Reject(() => NativeExtensionLayout.Plan(jp,en,[reviewed],requests));
        });
    }
    private static ExtensionRegion Region(byte[] page,int offset,int length) => new(offset,length,NativeExtensionLayout.Hash(page.AsSpan(offset,length)));
    private static void Check(bool ok,string text) { if (!ok) throw new Exception(text); }
    private static void Reject(Action action) { try { action(); } catch (EditException) { return; } throw new Exception("Unsafe allocation accepted."); }
}
