using Berwick.Core;

public static class GameTextRealTests
{
    public static void Run(Action<string,Action> Test, InspectionResult jp, InspectionResult en)
    {
        void Equal<T>(T expected,T actual) { if (!EqualityComparer<T>.Default.Equals(expected,actual)) throw new Exception($"Expected {expected}, got {actual}"); }
        void Throws<T>(Action action) where T:Exception { try { action(); } catch(T) { return; } throw new Exception($"Expected {typeof(T).Name}"); }
    Test("Game texts read, encode back, edit, save and export on both discs",()=>{
        foreach(var disc in new[]{jp,en})
        {
            using var stream=new FileStream(disc.Path,FileMode.Open,FileAccess.Read,FileShare.Read);
            var archives=new GameArchives(new IsoImage(stream));
            var loaded=GameTexts.Load(archives,disc==en);
            Equal(4164,loaded.Texts.Count(t=>t.Archive.Nested));
            Equal(true,loaded.Texts.Count(t=>t.Archive.Kind=="Dialogue")>5000);
            Equal(true,loaded.Texts.Any(t=>t.Archive.Path=="msg/mission.ar") && loaded.Texts.Any(t=>t.Archive.Path=="msg/evitem.ar") && loaded.Texts.Any(t=>t.Archive.Path=="msg/guidemsg.ar"));
            int different=0;
            foreach(var t in loaded.Texts)
            {
                if (!loaded.Fonts.TryGetValue(t.Archive.Path, out var font))
                {
                    if (t.Archive.Path == EnglishItemHelp.ArchivePath)
                    {
                        if (EnglishItemHelp.TryDecode(t.Bytes, out var help)) Equal(true, EnglishItemHelp.Encode(help).AsSpan().SequenceEqual(t.Bytes));
                    }
                    else Equal(true, HelpEntryWords.Write(HelpEntryWords.Read(t.Bytes)).AsSpan().SequenceEqual(t.Bytes));
                    continue;
                }
                string text=font.Decode(t.Bytes);
                if(text.Contains('\uFFFD'))continue;
                if(font.Decode(font.Encode(text,t.Archive.Codes))!=text)different++;
            }
            Equal(0,different);
            var s=new EditSession(disc);
            int dagger=s.TextId("it001");
            Equal(disc==en?"Dagger":"ダガー",s.Text(dagger));
            Throws<EditException>(()=>s.SetText(dagger,"Dagger \u03A9"));
            Throws<EditException>(()=>s.SetText(dagger,"Dag\nger"));
            string renamed=disc==en?"Long Dagger of Testing":"ダガーダガー";
            Equal(true,s.SetText(dagger,renamed));Equal(renamed,s.Text(dagger));
            int line=s.TextId("msg/evm0050.ar:101");
            string original=s.Text(line);
            Equal(true,original.StartsWith("{84:2}",StringComparison.Ordinal));
            string spoken=original+"\n";
            Equal(true,s.SetText(line,spoken));Equal(spoken,s.Text(line));
            Equal(true,s.ToJson().Contains("\"formatVersion\": 4"));
            var back=EditSession.FromJson(disc,s.ToJson());Equal(renamed,back.Text(back.TextId("it001")));Equal(spoken,back.Text(back.TextId("msg/evm0050.ar:101")));
            s.Undo();Equal(original,s.Text(line));s.Redo();
            foreach(var (top,edit) in GameTexts.Edits(archives,s.ChangedTexts))
            {
                var data=edit(archives.Top(top));
                if(Tarc.Parse(data).Any(e=>e.Name=="sysfont.ar"))
                {
                    var archive=Tarc.Extract(data,Tarc.Parse(data).Single(e=>e.Name=="sysfont.ar"));
                    Equal(renamed,loaded.Fonts["sysfont.ar"].Decode(Tarc.Extract(archive,Tarc.Parse(archive).Single(e=>e.Name=="it001"))));
                }
                else Equal(spoken,loaded.Fonts["msg/evm0050.ar"].Decode(Tarc.Extract(data,Tarc.Parse(data).Single(e=>e.Name=="101"))));
            }
            Equal(true,Exporter.PatchesFor(s,disc).Count>0);
        }
    });
    }
}
