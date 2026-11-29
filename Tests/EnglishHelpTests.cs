using Berwick.Core;
public static class EnglishHelpTests
{
 public static void Run(Action<string,Action> test)
 {
  test("English help matches original Rapier bytes",()=>{var b=Convert.FromBase64String("SgA0ADUAUAACACsAIgAtAACDCAAgACcAKAArAB4ALABQACwAIQAiAB4AJQAdACwAPgA=");if(!EnglishItemHelp.TryDecode(b,out var s)||s!="+12 Crit\nIgnores shields."||!EnglishItemHelp.Encode(s).SequenceEqual(b))throw new Exception("Rapier roundtrip failed");});
  test("English help authoring and empty descriptions",()=>{if(EnglishItemHelp.Encode("").Length!=0||!EnglishItemHelp.TryDecode([],out var e)||e!="")throw new Exception("empty failed");var b=EnglishItemHelp.Encode("Workshop text test.");if(Convert.ToBase64String(b)!="FgAoACsAJAAsACEAKAApAFAALQAeADEALQBQAC0AHgAsAC0APgA=")throw new Exception("authored bytes differ");});
  test("English help rejects unsafe controls and characters",()=>{if(EnglishItemHelp.TryDecode([0x01,0x80,0x41,0],out _))throw new Exception("unknown control accepted");try{EnglishItemHelp.Encode("bad Ω");throw new Exception("unsupported accepted");}catch(EditException){}});
  test("Text font rejects editing originals with unmapped or ambiguous glyphs",()=>{var font=TextFont.FromGlyphTable([0x60,0x82,0x60,0x82,0,0],false);if(!font.CanEditLosslessly([0,0],false))throw new Exception("known glyph rejected");if(font.CanEditLosslessly([1,0],false)||font.CanEditLosslessly([2,0],false)||font.CanEditLosslessly([0],false))throw new Exception("lossy original accepted");});
  test("Text controls remain unchanged while line breaks can change",()=>{byte[] source=[0,0,1,0x84,5,0];if(!TextFont.ControlsPreserved(source,[0,0,1,0x84,5,0,0,0x83]))throw new Exception("valid edit rejected");if(TextFont.ControlsPreserved(source,[0,0])||TextFont.ControlsPreserved(source,[0,0,1,0x84,6,0])||TextFont.ControlsPreserved(source,[0,0,1,0x84])||TextFont.ControlsPreserved(source,[0,0,0,0x83,1,0x84,5,0]))throw new Exception("changed control accepted");});
  test("Only verified skill explanation links are offered",()=>{if(GameTexts.VerifiedSkillExplanation("Adept",true)!="skill009_exp"||GameTexts.VerifiedSkillExplanation("Parry",true)!=null||GameTexts.VerifiedSkillExplanation("Adept",false)!=null)throw new Exception("unverified link offered");});
 }
}
