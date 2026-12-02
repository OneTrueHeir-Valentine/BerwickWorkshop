namespace Berwick.Core;

/// <summary>Whether a change to a setting has been tested, separate from what's known about the original formula.</summary>
public enum VerificationClassification { Unreviewed, Experimental, StaticallyVerified, GameplayVerified }

public sealed record MechanicVerificationStatus(
    VerificationClassification Classification, bool ExportTested, bool CombinedGameplayVerified, bool PriorGameplayReported = false)
{
    public string Label => Classification switch
    {
        VerificationClassification.Experimental => "Experimental",
        VerificationClassification.StaticallyVerified => "Checked in the game's code",
        VerificationClassification.GameplayVerified => "Tested in game in an earlier build (some settings)",
        _ => "Not checked"
    };

    public string Description => (ExportTested ? Label + " · Export tested" : Label) +
        (PriorGameplayReported && Classification != VerificationClassification.GameplayVerified
            ? ". Reported as working in game earlier; which settings wasn't recorded" : "") +
        (CombinedGameplayVerified ? ". Tested together in game." : ". Not tested together in game yet.");
}

public static class MechanicVerification
{
    // Classify edited settings separately from research on the original formula and from build results.
    public static MechanicVerificationStatus ForRule(int id) => id switch
    {
        10 or 246 or 257 => new(VerificationClassification.GameplayVerified, true, false, true),
        268 => new(VerificationClassification.StaticallyVerified, true, false),
        >= 269 and <= 272 => new(VerificationClassification.StaticallyVerified, true, false),
        267 => new(VerificationClassification.GameplayVerified, true, false, true),
        273 => new(VerificationClassification.Experimental, true, false),
        274 => new(VerificationClassification.Experimental, true, false),
        _ when MechanicVerificationCatalogue.HistoricalConfirmed.Contains(id) => new(VerificationClassification.StaticallyVerified, false, false, true),
        _ when MechanicVerificationCatalogue.Experimental.Contains(id) => new(VerificationClassification.Experimental, false, false),
        _ when MechanicVerificationCatalogue.PromotionWindows.Contains(id) => new(VerificationClassification.StaticallyVerified, false, false),
        _ => new(VerificationClassification.Unreviewed, false, false)
    };
}
