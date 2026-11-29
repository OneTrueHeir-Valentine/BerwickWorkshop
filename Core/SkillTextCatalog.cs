namespace Berwick.Core;

/// <summary>A native personal-skill bit and its candidate text resources. Runtime observation is edition-specific.</summary>
public sealed record SkillTextAssociation(int PersonalBit, int ResourceId, string Name, string QualifiedBase,
    IReadOnlyList<string> Variants, bool EnglishRuntimeObserved, bool SkillListSpecialCase,
    IReadOnlyList<int>? SharedWithPersonalBits = null)
{
    public bool SkillListStaticallyVerified => !SkillListSpecialCase;
    public IReadOnlyList<string> EnglishObservedVariants => ResourceId == 61 ? ["sysfont.ar:skill061_exp02"] : [];
    // Existing projects use unqualified keys for sysfont.ar; keep that format for compatibility.
    public string ProjectKey => QualifiedBase["sysfont.ar:".Length..];
}

public static class SkillTextCatalog
{
    private static readonly HashSet<int> SkippedSkillListIndices = [23, 44, 70, 83, 84, 88];
    public static SkillTextAssociation? FromPersonalBit(int bit)
    {
        if (bit < 0 || bit >= CharacterDecoder.SkillBits.Length || CharacterDecoder.SkillBits[bit].Length == 0) return null;
        int compact = CharacterDecoder.SkillBits.Take(bit).Count(name => name.Length != 0);
        int id = compact + 1;
        var variants = id == 61 ? Enumerable.Range(1, 7).Select(i => $"sysfont.ar:skill061_exp{i:D2}").ToArray() : [];
        return new(bit,id,CharacterDecoder.SkillBits[bit],$"sysfont.ar:skill{id:D3}_exp",variants,id is 2 or 9 or 41 or 44 or 67,SkippedSkillListIndices.Contains(compact) || id == 61);
    }
}
