using Berwick.Core;

internal static class CombatRecordEstimateTests
{
    public static void Run(Action<string,Action> test)
    {
        test("Record attack and speed estimates use the existing native stat selectors",()=>{
            var disc=BulkEditTests.Fixture();var words=new Dictionary<int,ReadOnlyMemory<byte>>(disc.RuleWords);
            foreach(int id in new[]{9,10,95,96,97,98,99,100,101}){var r=GameRules.ById(id);words[id]=r.EncodeBytes(r.Default);}
            var session=new EditSession(disc with { RuleWords=words });
            var pair=FormulaRecordContext.Read(session,1,5);var s=pair.Project with {Item=pair.Project.Item with {Type=1,Might=12,Weight=8}};
            int? Eval(string key,bool original,FormulaRecordSide side,int? p,int? c,int? x)=>CombatRecordEstimates.Evaluate(session,key,original,side,null,p,c,x).Value;
            Check(Eval("physical",true,s,10,null,2)==24);
            var attack=GameRules.ById(95);session.Apply(EditSession.Rules,95,new Dictionary<string,int>{{attack.Key,3}});
            var changed=CombatRecordEstimates.Evaluate(session,"physical",false,s with{Item=s.Item with{Might=15}},null,7,null,2);
            Check(changed.Value==24 && changed.Steps.Contains("Mind 7"));
            var crossbow=s with{Item=s.Item with{Type=9}};Check(Eval("physical",true,crossbow,null,null,2)==14);
            var knife=s with{Item=s.Item with{Type=0}};Check(Eval("physical",true,knife,null,null,null)==null);
            var spell=s with{Item=s.Item with{Type=11}};Check(Eval("magic",true,spell,7,null,1)==20);
            Check(Eval("speed",true,s,12,8,0)==8);
            var share=GameRules.ById(101);session.Apply(EditSession.Rules,101,new Dictionary<string,int>{{share.Key,0}});
            Check(Eval("speed",false,s,12,8,0)==12 && Eval("speed",true,s,12,8,0)==8);
            var shield=s.Item with {Type=18,Might=5};
            Check(shield.Category is "Small shield" or "Medium shield" or "Large shield");
            int? Defense(bool original,int state)=>CombatRecordEstimates.Evaluate(session,"physical-defense",original,s,shield,7,null,2,state).Value;
            Check(Defense(true,0)==9 && Defense(true,1)==9 && Defense(true,2)==14);
            var guard=GameRules.ById(10);session.Apply(EditSession.Rules,10,new Dictionary<string,int>{{guard.Key,4}});
            Check(Defense(false,1)==10 && Defense(false,2)==14 && Defense(false,0)==9);
            Check(CombatRecordEstimates.Evaluate(session,"physical-defense",false,s,shield with { Might=0 },7,null,2,1).Value==9);
            Check(CombatRecordEstimates.Evaluate(session,"physical-defense",false,s,shield with { Might=2 },7,null,2,1).Value==10);
            Check(Eval("magic-defense",true,s,6,null,3)==9);
            try{Eval("physical",true,s,null,null,0);}catch(EditException){return;}throw new Exception("Missing effective stat accepted.");
        });
    }
    private static void Check(bool ok){if(!ok)throw new Exception("Combat record estimate differs.");}
}
