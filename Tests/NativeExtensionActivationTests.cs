using Berwick.Core;

internal static class NativeExtensionActivationTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Shared native activation retains the page until the last owner leaves", () =>
        {
            var guard = GameRules.ById(10);
            var offsets = new HashSet<long>(Enumerable.Range(0,8).Select(i => 0x74L + 4L*i)) { GameRules.FileOf(0x00126114) };
            var original = Words(0); var active = Words(1);
            Dictionary<long,uint> Words(int setting) => guard.Sites.Select((s,i) => (Site:s,Word:guard.Encode(setting)[i]))
                .Where(x=>offsets.Contains(x.Site.FileOffset)).ToDictionary(x=>x.Site.FileOffset,x=>x.Word);
            Check(original.Count==9 && active.Count==9);
            var start = NativeExtensionActivation.Plan(original,[],["food"]);
            Check(start.Count>0 && start.All(w=>original[w.FileOffset]==w.Expected && active[w.FileOffset]==w.Replacement));
            Check(start.Count==original.Count(kv=>active[kv.Key]!=kv.Value));
            Check(NativeExtensionActivation.Plan(active,["shield"],["shield","food"]).Count==0);
            Check(NativeExtensionActivation.Plan(active,["shield","food"],["food"]).Count==0);
            Check(NativeExtensionActivation.Plan(active,["food"],["shield"]).Count==0);
            var stop = NativeExtensionActivation.Plan(active,["food"],[]);
            Check(stop.SequenceEqual(start.Select(w=>new ExtensionActivationWord(w.FileOffset,w.Replacement,w.Expected))));
            Check(NativeExtensionActivation.Plan(original,[],[]).Count==0);
            Reject(()=>NativeExtensionActivation.Plan(active,[],["food"]));
            Reject(()=>NativeExtensionActivation.Plan(original,[],["food","food"]));
            original.Remove(0x74); Reject(()=>NativeExtensionActivation.Plan(original,[],["food"]));
            active[0x74]=0; Reject(()=>NativeExtensionActivation.Plan(active,["food"],[]));
        });
    }
    private static void Check(bool ok) { if(!ok) throw new Exception("Shared activation plan differs."); }
    private static void Reject(Action action) { try { action(); } catch(EditException) { return; } throw new Exception("Unsafe activation state accepted."); }
}
