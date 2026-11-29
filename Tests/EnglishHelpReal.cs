using Berwick.Core;

public static class EnglishHelpReal
{
    public static int Run(string path)
    {
        var disc = Inspector.Inspect(path);
        if (!disc.IsVerifiedOriginal || !disc.Edition.Contains("English", StringComparison.OrdinalIgnoreCase)) throw new Exception("Use the verified English original.");
        var session = new EditSession(disc);
        int rapier = session.TextId(EnglishItemHelp.ArchivePath + ":item042");
        int empty = session.TextId(EnglishItemHelp.ArchivePath + ":item023");
        void Check(bool result, string name) { if (!result) throw new Exception(name); }
        Check(session.OriginalText(rapier) == "+12 Crit\nIgnores shields.", "original");
        Check(session.OriginalText(empty) == "", "empty original");
        session.SetText(rapier, "Workshop text test.");
        session.SetText(empty, "New help.");
        session.Undo(); Check(session.Text(empty) == "", "undo");
        session.SetText(empty, "New help."); session.SetText(rapier, "");
        var reopened = EditSession.FromJson(disc, session.ToJson());
        Check(reopened.Text(rapier) == "" && reopened.Text(empty) == "New help.", "project reopen");
        reopened.Revert(EditSession.Texts, rapier);
        Check(reopened.Text(rapier) == "+12 Crit\nIgnores shields.", "restore");
        reopened.SetText(rapier, "Workshop text test.");
        var patches = Exporter.PatchesFor(reopened, disc);
        Check(PatchChecks.Analyze(patches, new FileInfo(path).Length).Count == 0, "patch conflicts");
        Console.WriteLine($"PASS English item help: save, reopen, empty, clear, undo, restore and validated plan ({patches.Count} ranges)");
        return 0;
    }
}
