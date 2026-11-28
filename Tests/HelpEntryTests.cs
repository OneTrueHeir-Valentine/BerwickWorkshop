using Berwick.Core;
public static class HelpEntryTests
{
 public static void Run(Action<string,Action> test)
 {
  test("Help entries preserve words and trailing byte",()=>{byte[] data=[0x34,0x12,0x03,0x95,0xff,0xff,0x7a];var tokens=HelpEntryWords.Read(data);if(!HelpEntryWords.Write(tokens).SequenceEqual(data))throw new Exception("round trip differs");});
  test("Empty help remains empty",()=>{if(HelpEntryWords.Write(HelpEntryWords.Read([])).Length!=0)throw new Exception("not empty");});
  test("Invalid help token is rejected",()=>{try{HelpEntryWords.Write([new(1,2)]);throw new Exception("accepted invalid token");}catch(ArgumentException){}});
  test("Tail only allowed at end",()=>{try{HelpEntryWords.Write([new(null,1),new(2,null)]);throw new Exception("accepted misplaced tail");}catch(ArgumentException){}});
  test("Help font metadata retains dimensions and widths",()=>{var info=HelpFontMetadata.Parse([18,0,20,0,3,0,0,0],[15,14,13,0]);if(info.GlyphWidth!=18 || info.GlyphHeight!=20 || info.GlyphCount!=3 || info.WidthBytes[1]!=14)throw new Exception("wrong font metadata");});
  test("Short help font widths are rejected",()=>{try{HelpFontMetadata.Parse([18,0,20,0,3,0,0,0],[15]);throw new Exception("accepted short widths");}catch(InvalidDataException){}});
  test("Missing help archive differs from malformed archive",()=>{
   var missing=HelpArchiveInspection.Read(null,_=>throw new Exception("must not read"));
   var damaged=HelpArchiveInspection.Read(1,_=>[1,2,3]);
   if(missing.Status!=HelpArchiveStatus.Missing || damaged.Status!=HelpArchiveStatus.Unreadable)throw new Exception("wrong archive status");
  });
  test("Help keys are archive-qualified",()=>{if(HelpEntryWords.ItemKey(23)!="msg/helpmsg.ar:item023")throw new Exception("wrong key");});
  test("Help labels distinguish empty and encoded",()=>{if(HelpEntryWords.Status([])!="Empty description" || HelpEntryWords.Status([0,0])!="Encoded description; glyphs and controls unresolved")throw new Exception("wrong status");});
 }
}
