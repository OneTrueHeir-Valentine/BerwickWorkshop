using Berwick.Core;
public static class EnglishHelpTests
{
 public static void Run(Action<string,Action> test)
 {
  test("English help matches original Rapier bytes",()=>{var b=Convert.FromBase64String("SgA0ADUAUAACACsAIgAtAACDCAAgACcAKAArAB4ALABQACwAIQAiAB4AJQAdACwAPgA=");if(!EnglishItemHelp.TryDecode(b,out var s)||s!="+12 Crit\nIgnores shields."||!EnglishItemHelp.Encode(s).SequenceEqual(b))throw new Exception("Rapier roundtrip failed");});
  test("English help authoring and empty descriptions",()=>{if(EnglishItemHelp.Encode("").Length!=0||!EnglishItemHelp.TryDecode([],out var e)||e!="")throw new Exception("empty failed");var b=EnglishItemHelp.Encode("Workshop text test.");if(Convert.ToBase64String(b)!="FgAoACsAJAAsACEAKAApAFAALQAeADEALQBQAC0AHgAsAC0APgA=")throw new Exception("authored bytes differ");});
  test("English help rejects unsafe controls and characters",()=>{if(EnglishItemHelp.TryDecode([0x01,0x80,0x41,0],out _))throw new Exception("unknown control accepted");try{EnglishItemHelp.Encode("bad Ω");throw new Exception("unsupported accepted");}catch(EditException){}});
 }
}
