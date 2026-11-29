namespace Berwick.Core;

/// <summary>Evidence for a source field's meaning, independent of write safety.</summary>
public enum EvidenceLevel { Verified, SourceObserved, Inferred, Unresolved, Conflicting }

/// <summary>Write safety, independent of gameplay acceptance.</summary>
public enum EvidenceBinding { Bound, ExperimentalBound, Unbound, Conflicting }

/// <summary>Gameplay verification status; parsing and fixture tests do not establish runtime behavior.</summary>
public enum EvidenceAcceptance { Untested, EnglishObserved, JapaneseObserved, BothObserved, Failed }

/// <summary>
/// Change provenance retained in projects and manifests. Experimental changes must not be promoted to
/// Verified automatically.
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

    /// <summary>Default edit evidence: source-observed, not gameplay-verified.</summary>
    public static ChangeEvidence ForEdit(string table, string kind) =>
        new(EvidenceLevel.SourceObserved,
            table is EditSession.Scripts or EditSession.ScriptValues
                ? EvidenceBinding.ExperimentalBound : EvidenceBinding.Bound,
            EvidenceAcceptance.Untested,
            kind == "Promotion"
                ? "Source-bound promotion field; this project's changed value has not been accepted in both games."
                : "Project change mapped to a source record; edited behavior is not game-accepted.");
}

public sealed record ProjectEvidence(string Table, int Id, string Key, ChangeEvidence Status);

/// <summary>Research catalogue inclusion and filtering. Unknown entries are shown by default.</summary>
public static class EvidenceVisibility
{
    public static IEnumerable<T> Filter<T>(IEnumerable<T> rows, Func<T, EvidenceLevel> status, bool verifiedOnly) =>
        verifiedOnly ? rows.Where(r => status(r) == EvidenceLevel.Verified) : rows;
}
