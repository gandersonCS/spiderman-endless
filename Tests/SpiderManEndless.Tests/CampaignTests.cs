using System;
using System.Collections.Generic;
using System.Linq;
using CIS580.Simulation;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

public class CampaignTests
{
    /// <summary>
    /// Runs a chapter's stages out to <paramref name="meters"/>: the boss comes in where he's
    /// scheduled and is beaten <paramref name="fightMeters"/> later. Returns the stages it went through
    /// and where the boss came in
    /// </summary>
    private static (List<StageId> Stages, double BossAt) Play(StageDirector stages, double meters, double fightMeters = 300)
    {
        var events = new EventQueue<GameEvent>();
        var seen = new List<StageId> { stages.Current.Stage };
        double bossAt = double.NaN;
        for (double m = 0; m <= meters; m += 0.5)
        {
            stages.Update(m, events, 0);
            if (stages.Current.Stage != seen[^1])
                seen.Add(stages.Current.Stage);
            if (stages.StageBoss != null && double.IsNaN(bossAt))
                bossAt = stages.BossFightMeters;
            if (!double.IsNaN(bossAt) && m >= bossAt && !stages.BossFightActive && !stages.ChapterBossBeaten)
                stages.BossFightStarted();
            if (stages.BossFightActive && m >= bossAt + fightMeters)
                stages.EndBossFight(m);
        }
        return (seen, bossAt);
    }

    [Fact]
    public void TheCampaign_IsTheSinisterSixInOrder_ThenTheFinalBoss()
    {
        Assert.Equal(7, Campaign.Count);
        Assert.Equal(Bosses.SinisterSix.Append(BossId.FinalBoss), Campaign.Chapters.Select(c => c.Boss));
        Assert.Equal(Enumerable.Range(1, 7), Campaign.Chapters.Select(c => c.Number));
        // each chapter's boss is the one whose stage it is
        Assert.All(Campaign.Chapters, c => Assert.Equal(c.Boss, Bosses.ForStage(c.Stage)));
    }

    [Fact]
    public void EveryChapter_StartsWhereItShould_EndsUpInItsStage_AndItsBossAlwaysComesAtTheObjective()
    {
        foreach (var chapter in Campaign.Chapters)
        {
            for (ulong seed = 1; seed <= 5; seed++)
            {
                var stages = new StageDirector(new DeterministicRandom(seed), chapter);
                Assert.Equal(chapter.StartStage, stages.Current.Stage);

                var (seen, bossAt) = Play(stages, chapter.BossAtMeters + 1200);

                // the start stage, then (after the lead-in) the chapter's own, and nowhere else
                var expected = chapter.HasLeadIn ? new[] { chapter.StartStage, chapter.Stage } : new[] { chapter.Stage };
                Assert.Equal(expected, seen);
                Assert.Equal(chapter.BossAtMeters, bossAt, 3);
                Assert.True(stages.ChapterBossBeaten);
                Assert.True(double.IsPositiveInfinity(stages.NextBoundaryMeters));
            }
        }
    }

    [Fact]
    public void LeadIns_ChangeStage_AtTheLeadInDistance()
    {
        foreach (var chapter in Campaign.Chapters.Where(c => c.HasLeadIn))
        {
            var stages = new StageDirector(new DeterministicRandom(7), chapter);
            Assert.Equal(Campaign.LeadInMeters, stages.NextBoundaryMeters);
            Assert.Equal(chapter.Stage, stages.NextStage);
            // the boss is seen in the background before the change, like in a normal run
            Assert.Equal(chapter.Boss, stages.NextStageBoss);
        }
    }

    [Fact]
    public void LaterChapters_AreHarder_AndFaster()
    {
        for (int i = 1; i < Campaign.Count; i++)
        {
            var before = Campaign.Chapters[i - 1];
            var after = Campaign.Chapters[i];
            Assert.True(after.SpeedMetersOffset > before.SpeedMetersOffset);
            Assert.True(after.BossAtMeters > before.BossAtMeters);
            Assert.True(after.StoryBrand >= before.StoryBrand);
        }

        // the bosses get tougher too: 3 hits for the Rhino, more for Doc Ock
        float Difficulty(CampaignChapter c) => new StageDirector(new DeterministicRandom(1), c).DifficultyAt(c.BossAtMeters);
        Assert.Equal(3, Bosses.HitsFor(Difficulty(Campaign.Chapter(1))));
        Assert.True(Bosses.HitsFor(Difficulty(Campaign.Chapter(6))) > 3);
    }

    [Fact]
    public void TheCampaign_FitsInAnHour()
    {
        // the running alone, at the slowest cruising speed: well under 20 minutes
        double seconds = Campaign.Chapters.Sum(c => c.BossAtMeters * RooftopTrack.UnitsPerMeter / RooftopTrack.BaseSpeed);
        Assert.True(seconds < 20 * 60, $"{seconds / 60:0.0} minutes of running");
    }

    [Fact]
    public void AChapterSession_StartsInItsStage_WithItsSpeed()
    {
        foreach (var chapter in Campaign.Chapters)
        {
            var session = new GameSession(42, chapter);
            Assert.Same(chapter, session.World.Chapter);
            Assert.Equal(chapter.StartStage, session.World.Stages.Current.Stage);
            Assert.Equal(RooftopTrack.CruiseSpeedAt(chapter.SpeedMetersOffset), session.World.Track.CruiseSpeed, 3);
        }
    }

    [Fact]
    public void NormalRuns_AreUnchanged()
    {
        var stages = new StageDirector(new DeterministicRandom(3));
        Assert.Null(stages.Chapter);
        Assert.Equal(0, stages.SpeedMetersOffset);
        Assert.False(stages.ChapterBossBeaten);
    }

    [Fact]
    public void TheCityIsBrandedMore_TheFurtherThePlayerHasGot()
    {
        Assert.Equal(0f, Campaign.StoryBrandAfter(0));
        float last = 0;
        for (int cleared = 1; cleared <= Campaign.Count; cleared++)
        {
            float brand = Campaign.StoryBrandAfter(cleared);
            Assert.True(brand >= last);
            last = brand;
        }
        Assert.Equal(1f, Campaign.StoryBrandAfter(Campaign.Count));
    }
}
