namespace Berwick.Core;

/// <summary>Verification of an editable change, distinct from evidence about the original formula.</summary>
public enum VerificationClassification { Unreviewed, Experimental, StaticallyVerified, GameplayVerified }

public sealed record MechanicVerificationStatus(
    VerificationClassification Classification, bool ExportTested, bool CombinedGameplayVerified, bool PriorGameplayReported = false)
{
    public string Label => Classification switch
    {
        VerificationClassification.Experimental => "Experimental",
        VerificationClassification.StaticallyVerified => "Statically verified",
        VerificationClassification.GameplayVerified => "Gameplay verified in an earlier candidate (selected settings)",
        _ => "Verification not reviewed"
    };

    public string Description => (ExportTested ? Label + " · Export tested" : Label) +
        (PriorGameplayReported && Classification != VerificationClassification.GameplayVerified
            ? ". Earlier in-game confirmation reported; specific settings not documented." : "") +
        (CombinedGameplayVerified ? ". Combined gameplay verified." : ". Combined gameplay verification pending.");
}

public static class MechanicVerification
{
    // Each entry is deliberately assigned from the specific evidence available for that edit.
    // Evidence for an original formula or a successful build does not promote its edited settings.
    public static MechanicVerificationStatus ForRule(int id) => id switch
    {
        10 or 246 or 257 => new(VerificationClassification.GameplayVerified, true, false, true),
        268 => new(VerificationClassification.StaticallyVerified, true, false),
        >= 269 and <= 272 => new(VerificationClassification.StaticallyVerified, true, false),
        267 => new(VerificationClassification.GameplayVerified, true, false, true),
        273 => new(VerificationClassification.Experimental, true, false),
        _ when MechanicVerificationCatalogue.HistoricalConfirmed.Contains(id) => new(VerificationClassification.StaticallyVerified, false, false, true),
        _ when MechanicVerificationCatalogue.Experimental.Contains(id) => new(VerificationClassification.Experimental, false, false),
        _ when MechanicVerificationCatalogue.PromotionWindows.Contains(id) => new(VerificationClassification.StaticallyVerified, false, false),
        _ => new(VerificationClassification.Unreviewed, false, false)
    };
}
