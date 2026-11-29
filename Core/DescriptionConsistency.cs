namespace Berwick.Core;

/// <summary>A reminder to review wording, not a claim that the description is inaccurate.</summary>
public static class DescriptionConsistency
{
    private static readonly HashSet<string> ItemFields = new(StringComparer.Ordinal)
        { "might", "accuracy", "critical", "minRange", "maxRange", "effectKind", "effectAmount" };
    public static bool ItemPropertiesChanged(int itemId, IEnumerable<FieldChange> changes) =>
        changes.Any(c => c.Table == EditSession.Items && c.Id == itemId && c.Original != c.Value && ItemFields.Contains(c.Field));
}
