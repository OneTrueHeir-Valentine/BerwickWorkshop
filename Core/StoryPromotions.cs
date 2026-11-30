namespace Berwick.Core;

// English v2.3 event routes that do not enter through the ordinary promotion check (236).
// Keep these separate from the level, threshold and quest-window writers.
internal static class StoryPromotions
{
    internal static IReadOnlyList<PromotionPath> Paths { get; } = Array.AsReadOnly(new PromotionPath[]
    {
        new(129, "Faye", 85, 404, 0, null, null, 902, null,
            [new("Story checks", "Event 403 checks Faye and Faramir, flag 330 and Faye's favor (at least 6). Event 404 checks Faramir, quest 15, flags 330 and 331, and a later campaign turn.")],
            ["Event 902 recruits Faye and changes her to Swordmaster. It then runs a town battle and ceremony, and clears flag 331."],
            ["The quest dispatch and any earlier level or recruitment requirements still need checking."], [129])
        {
            StoryPromotion = true,
            StoryEvents = [new(403, "Earlier story check"), new(404, "Story check"), new(902, "Recruitment and promotion"), new(57, "Permanent recruitment"), new(188, "Class change"), new(904, "Town battle"), new(1482, "Ceremony")]
        },
        new(130, "Czene", 92, 356, 10, null, null, 1095, null,
            [new("Story checks", "Event 356 requires Czene in the main team at level 10 or higher, a campaign turn after status value 27, flag 284 clear and flag 285 set."),
             new("Earlier events", "Events 353 to 355 check earlier story flags, quest 31 and level 5.")],
            ["Event 1095 changes Czene to Grassrunner, gives horse 528, removes skill 68, calls scene setup 2289 and clears flag 285."],
            ["The quest dispatch, campaign window and horse ownership after saving need checking."], [130])
        {
            StoryPromotion = true,
            StoryEvents = [new(353, "Earlier story check"), new(354, "Earlier story check"), new(355, "Level 5 story check"), new(356, "Level 10 story check"), new(1094, "Sets status value 27"), new(1095, "Promotion and horse"), new(188, "Class change"), new(2290, "Ceremony")]
        },
        new(135, "Saphira", 233, 3118, 0, null, null, 3118, null,
            [new("Battle requirement", "Event 3118 runs the transformation when battle variable 0 equals 4. Rescue events increment the variable.")],
            ["Event 3118 changes Saphira to Apostle through event 189, sets flags 2951 and 2952, adds skills 35 and 22, and adds 10 HP."],
            ["The full rescue conditions and persistence after battle still need checking."], [135])
        {
            StoryPromotion = true,
            StoryEvents = [new(3090, "Battle setup"), new(3108, "Rescue event"), new(3110, "Rescue event"), new(3112, "Rescue event"), new(3114, "Rescue event"), new(3116, "Rescue event"), new(3125, "Battle event"), new(3118, "Transformation"), new(189, "Battle class change"), new(3093, "Battle outcome")]
        }
    });

    internal static IReadOnlyList<OtherClassChange> OtherChanges(IReadOnlyList<OtherClassChange> original) =>
        Array.AsReadOnly(new[]
        {
            original[0],
            new OtherClassChange("Leon", "ChangeUnitClass (event 419)", "Temporary game setup",
                "Event 418 creates a game, calls event 419, opens the town, then destroys the game. Event 419 can change Leon to class 28.",
                "Confirm the purpose of this setup before exposing edits.")
        });
}
