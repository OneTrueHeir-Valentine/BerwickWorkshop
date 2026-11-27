namespace Berwick.Core;

/// <summary>Research reference model only. These assignments are not a native storage format and must not be exported.</summary>
public enum TemporarySkillSourceKind { Food, Equipment, Furniture }
public readonly record struct TemporarySkillSource(TemporarySkillSourceKind Kind, int RecordId, int Instance);
public enum SkillBonusStacking { Add, Highest, Unique }
public sealed record TemporarySkillAssignment(TemporarySkillSource Source, int SkillPosition, int Bonus = 0);

public sealed class TemporarySkillAssignments
{
    private readonly Dictionary<TemporarySkillSource, TemporarySkillAssignment[]> active = new();

    // Source instance identifies the active dish/taste, equipment slot, or furniture/recipient in the caller's scope.
    // Replace is atomic; a grant from another source or an innate skill is never mutated.
    public void Replace(TemporarySkillSource source, IEnumerable<TemporarySkillAssignment> assignments)
    {
        if (!Enum.IsDefined(source.Kind) || source.RecordId < 0 || source.Instance < 0)
            throw new ArgumentOutOfRangeException(nameof(source));
        var values = assignments.ToArray();
        foreach (var grant in values)
        {
            if (grant.Source != source || grant.Bonus < 0) throw new ArgumentException("Invalid source or bonus.");
            _ = SkillGrantBindings.QueryMaskForEnumerationIndex(grant.SkillPosition);
        }
        if (values.Select(x => x.SkillPosition).Distinct().Count() != values.Length)
            throw new ArgumentException("A source cannot grant the same skill twice.");
        if (values.Length == 0) active.Remove(source); else active[source] = values;
    }

    public void Remove(TemporarySkillSource source) => active.Remove(source);
    public IReadOnlyList<TemporarySkillAssignment> Sources(int skillPosition) => active.Values.SelectMany(v => v)
        .Where(v => v.SkillPosition == skillPosition).OrderBy(v => v.Source.Kind).ThenBy(v => v.Source.RecordId).ThenBy(v => v.Source.Instance).ToArray();

    public bool HasSkill(int skillPosition, IReadOnlySet<int> innate) => innate.Contains(skillPosition) || Sources(skillPosition).Count != 0;

    // Numeric bonuses are opt-in and separate from boolean skill eligibility. Unique means one record per source kind and ID.
    public int Bonus(int skillPosition, SkillBonusStacking mode, int maximum)
    {
        if (maximum < 0) throw new ArgumentOutOfRangeException(nameof(maximum));
        var sources = Sources(skillPosition);
        long total = mode switch
        {
            SkillBonusStacking.Add => sources.Sum(s => (long)s.Bonus),
            SkillBonusStacking.Highest => sources.Select(s => s.Bonus).DefaultIfEmpty(0).Max(),
            SkillBonusStacking.Unique => sources.GroupBy(s => (s.Source.Kind, s.Source.RecordId)).Sum(g => (long)g.Max(s => s.Bonus)),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        return (int)Math.Min(total, maximum);
    }
}
