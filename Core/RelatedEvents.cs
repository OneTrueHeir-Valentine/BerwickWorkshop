namespace Berwick.Core;

public enum RelatedRecord { Character, Item, Class }
public sealed record RelatedEvent(int Event, string Reason);
public sealed record RelatedRecordReference(RelatedRecord Record, int Id, string Reason);

/// <summary>Literal typed references only. A matching untyped number is not a record reference.</summary>
public static class RelatedEvents
{
    public static IReadOnlyList<RelatedEvent> Discover(RelatedRecord record, int id, ScriptDependencyIndex index)
    {
        if (!Enum.IsDefined(record)) throw new ArgumentOutOfRangeException(nameof(record));
        return index.Sites.Select(site => (Site: site, Reference: Reference(site)))
            .Where(x => x.Reference is { } r && r.Record == record && r.Id == id)
            .GroupBy(x => x.Site.Event).OrderBy(group => group.Key)
            .Select(group => new RelatedEvent(group.Key, string.Join("; ", group.Select(x =>
                x.Site.Opcode is Shops.AddItem or Shops.AddItemSpecial or Shops.AddItemStock
                    ? "Literal shop item reference" : "Literal typed record reference").Distinct()) +
                (group.Any(x => x.Site.Conditional) ? " (includes conditional references)" : ""))).ToArray();
    }

    private static RelatedRecordReference? Reference(ScriptDependencySite site)
    {
        RelatedRecord? record = site.Opcode switch
        {
            0x1E => RelatedRecord.Character, 0x1F => RelatedRecord.Class, 0x20 => RelatedRecord.Item,
            Shops.AddItem or Shops.AddItemSpecial or Shops.AddItemStock => RelatedRecord.Item,
            _ => null
        };
        if (record is null) return null;
        var arg = site.Arguments.FirstOrDefault(a => a.Argument == 1 && a.SourceNumber && a.SourceType == "literal");
        if (arg?.Value is not int id) return null;
        string reason = site.Opcode is Shops.AddItem or Shops.AddItemSpecial or Shops.AddItemStock
            ? "Literal shop item reference" : "Literal typed record reference";
        if (site.Conditional) reason += " (conditional)";
        return new(record.Value, id, reason);
    }

    public static IReadOnlyList<RelatedRecordReference> RecordsInEvent(int number, ScriptDependencyIndex index) =>
        index.InEvent(number).Select(Reference).OfType<RelatedRecordReference>()
            .GroupBy(r => (r.Record, r.Id)).OrderBy(g => g.Key.Record).ThenBy(g => g.Key.Id)
            .Select(g => new RelatedRecordReference(g.Key.Record, g.Key.Id, string.Join("; ", g.Select(r => r.Reason).Distinct())))
            .ToArray();

    /// <summary>Call only for a verified original promotion route. Edited scripts may have changed the relationship.</summary>
    public static IReadOnlyList<RelatedEvent> Promotion(PromotionPath path)
    {
        var result = new List<RelatedEvent>();
        void Add(int? number, string reason) { if (number is int n) result.Add(new(n, reason)); }
        Add(path.CallerEvent, "Original eligibility caller");
        Add(path.CheckEvent, "Original quest check");
        Add(path.ApplicationEvent, "Original application");
        Add(path.TownRoot, "Original town entry");
        if (NativePromotionRoutes.ForUnit(path.UnitId) is { } native)
        {
            Add(native.CheckEvent, "Native quest check");
            Add(native.ApplicationEvent, "Native application");
            Add(native.IntroEvent, "Quest introduction (not the application pointer)");
            Add(native.ConversionEvent, "Conversion request");
            foreach (int n in native.SceneEvents) Add(n, "Ceremony branch");
            foreach (int n in native.RelatedItemEvents) Add(n, "Item or horse event");
        }
        return result.GroupBy(r => r.Event).Select(g => new RelatedEvent(g.Key, string.Join("; ", g.Select(r => r.Reason).Distinct()))).ToArray();
    }
}
