using Berwick.Core;

internal static class RecordResearchTests
{
    public static void Run(Action<string, Action> Test)
    {
        Test("Starting skill inspection separates personal, class, equipment and learned sources without writing",()=>{
            var session=new EditSession(BulkEditTests.Fixture());
            session.Apply(EditSession.Characters,1,new Dictionary<string,int>{{"skill43",1},{"item6",5}});
            session.Apply(EditSession.Classes,1,new Dictionary<string,int>{{"skill43",1}});
            session.Apply(EditSession.Items,5,new Dictionary<string,int>{{"effect47",1}});
            int changes=session.ChangeCount;
            var report=SkillSourceInspection.Read(session,1);
            Equal(3,report.Rows.Count(r=>r.Skill=="Parry"));
            Equal(true,report.Rows.Any(r=>r.Source.StartsWith("Equipment slot 6",StringComparison.Ordinal)&&r.Evidence.Contains("Carried")));
            Equal(changes,session.ChangeCount);
        });
        Test("Skill source inspection reads edited meal and learned thresholds without asserting live acquisition",()=>{
            var disc=BulkEditTests.Fixture() with {
                DishBytes=new Dictionary<int,ReadOnlyMemory<byte>>{{1,new byte[DishData.RowLength]}},
                TasteBytes=new Dictionary<int,ReadOnlyMemory<byte>>{{1,new byte[TasteData.RowLength]}}
            };
            var session=new EditSession(disc);
            session.Apply(EditSession.Dishes,1,new Dictionary<string,int>{{"effect00",29},{"amount00",1}});
            session.Apply(EditSession.Growths,1,new Dictionary<string,int>{{"learned1Skill",Array.IndexOf(CharacterDecoder.LearnedSkillIds,"Counter")},{"learned1Level",5}});
            var report=SkillSourceInspection.Read(session,1,1);
            Equal(true,report.Rows.Any(r=>r.Skill=="Counter"&&r.Source.StartsWith("Food:")&&r.Evidence.Contains("Conditional")));
            Equal(true,report.Rows.Any(r=>r.Skill=="Counter"&&r.Source=="Learned at level 5"&&r.Evidence.Contains("not proved")));
            Equal(false,SkillSourceInspection.Read(session,1).Rows.Any(r=>r.Source.StartsWith("Food:")));
        });
        Test("Record formula context resolves original and edited item and proficiency independently",()=>{
            var session=new EditSession(BulkEditTests.Fixture());
            session.Apply(EditSession.Characters,1,new Dictionary<string,int>{{"bowLevel",50}});
            session.Apply(EditSession.Items,1,new Dictionary<string,int>{{"accuracy",80}});
            session.Apply(EditSession.Classes,1,new Dictionary<string,int>{{"bowCap",3}});
            var pair=FormulaRecordContext.Read(session,1,1,2);
            Equal(70,pair.Original.Item.Accuracy);Equal(80,pair.Project.Item.Accuracy);
            Equal<int?>(20,pair.Original.ProficiencyTenths);Equal<int?>(50,pair.Project.ProficiencyTenths);
            Equal(30,pair.Project.CappedLevel());Equal(2,pair.Project.Opponent!.Id);
            Throws<EditException>(()=>pair.Original.CappedLevel());
            var result=FormulaRecordContext.Compare(new(70,71,"disc","wrong"),new(80,81,"wrong","project"));
            Equal<int?>(70,result.Original);Equal<int?>(81,result.Current);
        });
    }

    private static void Equal<T>(T expected, T actual, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual} (line {line})");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
