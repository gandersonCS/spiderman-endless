using System.Linq;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

public class BossTests
{
    [Fact]
    public void EveryStageButTheFuture_HasItsOwnBoss()
    {
        var bosses = Bosses.SinisterSix.Select(b => Bosses.InfoFor(b).Stage).ToList();
        Assert.Equal(6, bosses.Distinct().Count());
        Assert.Null(Bosses.ForStage(StageId.Future));
        foreach (var boss in Bosses.SinisterSix)
            Assert.Equal(boss, Bosses.ForStage(Bosses.InfoFor(boss).Stage));
    }

    [Theory]
    [InlineData(0f, 3)]
    [InlineData(0.29f, 3)]
    [InlineData(0.3f, 6)]
    [InlineData(0.5f, 9)]
    [InlineData(0.7f, 12)]
    [InlineData(1f, 12)]
    public void Health_ScalesFromThreeToTwelveHits(float difficulty, int hits)
        => Assert.Equal(hits, Bosses.HitsFor(difficulty));

    [Fact]
    public void ATwoPhaseBoss_ChangesForHisLastThirdOfHealth()
    {
        // 3 hits: phase 2 once he has 1 left
        Assert.Equal(new[] { 1, 1, 2, 2 }, Enumerable.Range(0, 4).Select(h => Bosses.PhaseFor(2, 3, h)));
        // 12 hits: phase 2 once he has 4 left
        Assert.Equal(1, Bosses.PhaseFor(2, 12, 7));
        Assert.Equal(2, Bosses.PhaseFor(2, 12, 8));
    }

    [Fact]
    public void AThreePhaseBoss_ChangesEveryThird()
    {
        Assert.Equal(new[] { 1, 2, 3, 3 }, Enumerable.Range(0, 4).Select(h => Bosses.PhaseFor(3, 3, h)));
        Assert.Equal(new[] { 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 3 },
            Enumerable.Range(0, 13).Select(h => Bosses.PhaseFor(3, 12, h)));
    }

    [Fact]
    public void TheChance_ClimbsEachStageWithoutABoss_AndResetsAfterOne()
    {
        float chance = Bosses.StartChance;
        Assert.Equal(0.14f, chance, 3);
        chance = Bosses.NextChance(chance, bossCame: false);
        Assert.Equal(0.22f, chance, 3);
        for (int i = 0; i < 20; i++)
            chance = Bosses.NextChance(chance, bossCame: false);
        Assert.Equal(Bosses.MaxChance, chance, 3);
        Assert.Equal(Bosses.StartChance, Bosses.NextChance(chance, bossCame: true), 3);
    }

    [Fact]
    public void TheFinalBoss_AlwaysTakesEighteenHits()
        => Assert.Equal(18, Bosses.FinalBossHits);
}
