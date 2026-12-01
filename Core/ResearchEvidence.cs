namespace Berwick.Core;

/// <summary>How well a field's meaning is known, separate from whether it's safe to write.</summary>
public enum EvidenceLevel { Verified, SourceObserved, Inferred, Unresolved, Conflicting }

/// <summary>Whether writing the field is safe, separate from testing in game.</summary>
public enum EvidenceBinding { Bound, ExperimentalBound, Unbound, Conflicting }

/// <summary>Whether it's been tested in game. Parsing and fixture tests don't show how the game behaves.</summary>
public enum EvidenceAcceptance { Untested, EnglishObserved, JapaneseObserved, BothObserved, Failed }

/// <summary>
/// Where a change's knowledge comes from, kept in projects and manifests. Experimental changes never become Verified automatically.
/// </summary>
public sealed record ChangeEvidence(
    EvidenceLevel Interpretation,
    EvidenceBinding Binding,
    EvidenceAcceptance Gameplay,
    string Basis)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Interpretation switch
    {
        EvidenceLevel.Verified => "Verified (source)",
        EvidenceLevel.SourceObserved => "Source observed (unverified behavior)",
        EvidenceLevel.Inferred => "Inferred (unverified)",
        EvidenceLevel.Unresolved => "Unresolved (unverified)",
        _ => "Conflicting evidence"
    };
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MayWrite => Binding is EvidenceBinding.Bound or EvidenceBinding.ExperimentalBound
        && Interpretation != EvidenceLevel.Conflicting;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Experimental => Interpretation != EvidenceLevel.Verified
        || Binding != EvidenceBinding.Bound
        || Gameplay is not (EvidenceAcceptance.EnglishObserved or EvidenceAcceptance.JapaneseObserved or EvidenceAcceptance.BothObserved);

    /// <summary>Default for an edit: seen in the data, not tested in game.</summary>
    public static ChangeEvidence ForEdit(string table, string kind) =>
        new(EvidenceLevel.SourceObserved,
            table is EditSession.Scripts or EditSession.ScriptValues
                ? EvidenceBinding.ExperimentalBound : EvidenceBinding.Bound,
            EvidenceAcceptance.Untested,
            kind == "Promotion"
                ? "Source-bound promotion field; this project's changed value hasn't been accepted in both games."
                : "Project change mapped to a source record; edited behavior isn't game-accepted.");
}

public sealed record ProjectEvidence(string Table, int Id, string Key, ChangeEvidence Status);

/// <summary>Research catalogue inclusion and filtering. Unknown entries are shown by default.</summary>
public static class EvidenceVisibility
{
    public static IEnumerable<T> Filter<T>(IEnumerable<T> rows, Func<T, EvidenceLevel> status, bool verifiedOnly) =>
        verifiedOnly ? rows.Where(r => status(r) == EvidenceLevel.Verified) : rows;
}
