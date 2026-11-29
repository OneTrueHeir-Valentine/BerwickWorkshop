using Berwick.Core;
using System.Text.Json;
public static class HelpArchiveRoundtrip
{
 public static int Run(string jpJson, string enJson, string jpDisc, string enDisc)
 {
  foreach(var (json,disc) in new[]{(jpJson,jpDisc),(enJson,enDisc)})
  {
   using var document=JsonDocument.Parse(File.ReadAllBytes(json));
   var archive=document.RootElement.GetProperty("archives").EnumerateArray().Single(x=>x.GetProperty("name").GetString()=="helpmsg.ar");int count=0;
   foreach(var entry in archive.GetProperty("entries").EnumerateArray())
   {
    var raw=entry.GetProperty("raw");if(raw.ValueKind==JsonValueKind.Null)continue;
    var bytes=Convert.FromBase64String(raw.GetString()!);
    if(!HelpEntryWords.Write(HelpEntryWords.Read(bytes)).SequenceEqual(bytes))throw new Exception("Round trip mismatch: "+entry.GetProperty("Name").GetString());count++;
   }
   if(count!=1457)throw new Exception($"Unexpected count {count}");
   byte[] Resource(string name) => Convert.FromBase64String(archive.GetProperty("entries").EnumerateArray().Single(x=>x.GetProperty("Name").GetString()==name).GetProperty("raw").GetString()!);
   var metadata=HelpFontMetadata.Parse(Resource("fontinfo.dat"),Resource("fontsize.dat"));
   if(metadata.GlyphWidth!=18 || metadata.GlyphHeight!=20 || metadata.GlyphCount!=793 || metadata.WidthBytes.Count!=800)throw new Exception("Unexpected original font metadata");
   var records=new TextRecords(disc, disc==enDisc);
   if(records.HelpStatus!=HelpArchiveStatus.Available)throw new Exception("Help archive not available");
   if(records.IdOf("it001")!=244)throw new Exception("Existing text record ordering changed");
   var one=records.IdOf(HelpEntryWords.ItemKey(1)) ?? throw new Exception("Missing item001");var empty=records.IdOf(HelpEntryWords.ItemKey(23)) ?? throw new Exception("Missing item023");
   if(records.FontOf(records.Texts[one]) is not null || records.FontOf(records.Texts[empty]) is not null)throw new Exception("Read-only entry unexpectedly editable");
   if(records.Texts[one].Bytes.Length==0 || records.Texts[empty].Bytes.Length!=0)throw new Exception("Wrong original empty state");
   if(records.IdOf("it001")==one)throw new Exception("Unqualified name collision");
   var session=new EditSession(Inspector.Inspect(disc));
   int sessionId=session.TextId(HelpEntryWords.ItemKey(1));
   try { session.SetText(sessionId,"test"); throw new Exception("Read-only help unexpectedly accepted an edit"); }
   catch(EditException) { }
   if(session.ChangeCount!=0)throw new Exception("Rejected edit changed the session");
   Console.WriteLine($"PASS {Path.GetFileName(disc)}: {count} source entries lossless; indexed help read-only and qualified");
  }
  return 0;
 }
}
