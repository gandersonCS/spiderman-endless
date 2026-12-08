using System;
using System.Collections.Generic;

namespace SpiderManEndless.Simulation;

/// <summary>
/// One chapter of the campaign: a stage, its boss, and how far you have to get before he shows up
/// </summary>
/// <param name="Number">1 to 7, the order they're played in</param>
/// <param name="Title">Short title for the book and the HUD ("New York vs The Rhino")</param>
/// <param name="Stage">The chapter's stage, where the boss fight is</param>
/// <param name="Boss">Who you fight at the end of it</param>
/// <param name="StartStage">The stage the chapter starts in. If it isn't <paramref name="Stage"/>, he runs
/// <see cref="Campaign.LeadInMeters"/> there first, then the normal transition takes him into the chapter's stage</param>
/// <param name="BossAtMeters">The boss comes in once he's run this far (counted from the start of the chapter)</param>
/// <param name="DifficultyBonus">Added to the difficulty all chapter long, so later chapters are harder from the start</param>
/// <param name="SpeedMetersOffset">The city's cruising speed is worked out as if he'd run this much further already</param>
/// <param name="StoryBrand">How much of the city is branded with the dark spider by now, 0 (none) to 1 (everywhere)</param>
/// <param name="Description">Peter's own words at this point in the story (shown in the book)</param>
/// <param name="Objective">What to do, for the book and the HUD</param>
public sealed record CampaignChapter(
    int Number, string Title, StageId Stage, BossId Boss, StageId StartStage, double BossAtMeters,
    float DifficultyBonus, double SpeedMetersOffset, float StoryBrand, string Description, string Objective)
{
    /// <summary>True if the chapter starts somewhere else and moves into its own stage partway in</summary>
    public bool HasLeadIn => StartStage != Stage;
}

/// <summary>
/// The campaign: the Sinister Six one at a time, then the one who hired them. Each chapter is a
/// short run that always ends in its boss, so the whole story can be finished in one sitting.
/// Beating a chapter's boss unlocks the next chapter (see the game's save file).
/// </summary>
public static class Campaign
{
    /// <summary>In a chapter that starts in a different stage, he runs this far there before the transition</summary>
    public const double LeadInMeters = 220;

    /// <summary>The first chapter's opening stretch, with the tutorial boards (later chapters get going sooner)</summary>
    public const double FirstChapterGraceMeters = 300;

    /// <summary>Later chapters: nothing spawns for this long at the start, then it's straight into it</summary>
    public const double ChapterGraceMeters = 90;

    public static readonly IReadOnlyList<CampaignChapter> Chapters = new[]
    {
        new CampaignChapter(1, "New York vs The Rhino", StageId.NewYork, BossId.Rhino, StageId.NewYork,
            BossAtMeters: 500, DifficultyBonus: 0f, SpeedMetersOffset: 0, StoryBrand: 0f,
            "The police are after me and I don't know why. Now the Rhino's loose too. Just another day in New York.",
            "Survive 500 meters and defeat the Rhino"),

        new CampaignChapter(2, "The Subway vs The Sandman", StageId.Subway, BossId.Sandman, StageId.NewYork,
            BossAtMeters: 700, DifficultyBonus: 0.06f, SpeedMetersOffset: 600, StoryBrand: 0f,
            "Okay, this is bigger than I thought. The Vigilante Task Force is everywhere. I'll lose them in the subway and figure out what's going on.",
            "Survive 700 meters and defeat the Sandman"),

        new CampaignChapter(3, "Oscorp vs The Green Goblin", StageId.Oscorp, BossId.GreenGoblin, StageId.NewYork,
            BossAtMeters: 800, DifficultyBonus: 0.12f, SpeedMetersOffset: 1200, StoryBrand: 0.2f,
            "Got some info out of Marko. Pumpkin bombs, task-force guns: all of it is high tech. I never got that Oscorp internship, but I can still give myself a tour of the lab.",
            "Survive 800 meters and defeat the Green Goblin"),

        new CampaignChapter(4, "The Grid vs Electro", StageId.Grid, BossId.Electro, StageId.NewYork,
            BossAtMeters: 1000, DifficultyBonus: 0.18f, SpeedMetersOffset: 1800, StoryBrand: 0.35f,
            "Oscorp's logs show huge power draws, and the surges trace back to the power plant. Time to see who's flipping the switches.",
            "Survive 1000 meters and defeat Electro"),

        new CampaignChapter(5, "VenomWorld vs Venom", StageId.VenomWorld, BossId.Venom, StageId.NewYork,
            BossAtMeters: 1200, DifficultyBonus: 0.26f, SpeedMetersOffset: 2400, StoryBrand: 0.5f,
            "The power's going three places: the task force, a set of interdimensional portals, and somewhere I can't trace yet. Let's see where this first portal goes.",
            "Survive 1200 meters and defeat Venom"),

        new CampaignChapter(6, "Under the Bay vs Doc Ock", StageId.Underwater, BossId.DocOck, StageId.Subway,
            BossAtMeters: 1400, DifficultyBonus: 0.34f, SpeedMetersOffset: 3000, StoryBrand: 0.7f,
            "Brock talked. I knew Doc Ock had to be behind this. He's hiding in a base under the bay. Great, wet AND gross.",
            "Survive 1400 meters and defeat Doctor Octopus"),

        new CampaignChapter(7, "Nueva York 2099 vs ???", StageId.Future, BossId.FinalBoss, StageId.Underwater,
            BossAtMeters: 1800, DifficultyBonus: 0.25f, SpeedMetersOffset: 3600, StoryBrand: 1f,
            "Ock wasn't behind this. Someone stronger was. Someone who knows me better than anyone. It was all misdirection to keep me under fire, and now the city's under attack. The answer's in the future. Great.",
            "Survive 1800 meters and defeat ???"),
    };

    /// <summary>How many chapters there are</summary>
    public static int Count => Chapters.Count;

    /// <summary>The chapter with this number (1 to <see cref="Count"/>)</summary>
    public static CampaignChapter Chapter(int number)
    {
        if (number < 1 || number > Count)
            throw new ArgumentOutOfRangeException(nameof(number), number, "There's no chapter with that number.");
        return Chapters[number - 1];
    }

    /// <summary>The chapter whose boss this is, or null</summary>
    public static CampaignChapter ForBoss(BossId boss)
    {
        foreach (var chapter in Chapters)
        {
            if (chapter.Boss == boss)
                return chapter;
        }
        return null;
    }

    /// <summary>
    /// How branded the city is outside the campaign (in a normal run), from how far the player has
    /// got in the story: as branded as the next chapter they'd play
    /// </summary>
    public static float StoryBrandAfter(int chaptersCleared)
    {
        if (chaptersCleared <= 0)
            return 0f;
        return Chapter(Math.Min(Count, chaptersCleared + 1)).StoryBrand;
    }
}
