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
        Assert.Equal(0.40f, chance, 3);
        chance = Bosses.NextChance(chance, bossCame: false);
        Assert.Equal(0.48f, chance, 3);
        for (int i = 0; i < 20; i++)
            chance = Bosses.NextChance(chance, bossCame: false);
        Assert.Equal(Bosses.MaxChance, chance, 3);
        Assert.Equal(Bosses.StartChance, Bosses.NextChance(chance, bossCame: true), 3);
    }

    [Fact]
    public void TheFinalBoss_AlwaysTakesEighteenHits()
        => Assert.Equal(18, Bosses.FinalBossHits);
}

public class BossFightTests
{
    private static readonly CIS580.Simulation.PlayerId Player = new(1);
    private const float Dt = 1f / 60f;

    private sealed class Driver
    {
        public readonly GameSession Session = new(4242);
        private long _tick;
        private CIS580.Simulation.PlayerCommand _previous;

        public Driver() => Session.AddPlayer(Player);

        public World World => Session.World;

        public System.Collections.Generic.List<GameEvent> Tick(bool jump = false, bool attack = false)
        {
            var actions = CIS580.Simulation.ActionSet.Empty;
            if (jump)
                actions = actions.With(GameAction.Jump);
            if (attack)
                actions = actions.With(GameAction.Attack);
            var command = new CIS580.Simulation.PlayerCommand { Actions = actions };
            Session.Tick(new CIS580.Simulation.TickContext(_tick++, Dt,
                new[] { new CIS580.Simulation.PlayerInput(Player, command, _previous) }));
            _previous = command;
            var events = Session.Events.Pending.ToList();
            Session.Events.Clear();
            return events;
        }

        /// <summary>Brings a boss in and waits until he's fighting (not doing anything yet)</summary>
        public BossFight StartBoss(BossId id)
        {
            Session.RequestBoss(id);
            for (int i = 0; i < 600 && World.Boss?.Mode != BossMode.Fighting; i++)
                Tick();
            var boss = World.Boss;
            Assert.NotNull(boss);
            boss.HoldMoves = true;
            return boss;
        }
    }

    [Fact]
    public void TheLastHit_StartsAFinisher_WhereEveryPressIsAHit_ForComboAndEssence()
    {
        var driver = new Driver();
        var boss = driver.StartBoss(BossId.Rhino);
        // one hit left, and he comes up to be hit
        typeof(BossFight).GetProperty(nameof(BossFight.HitsTaken))!.SetValue(boss, boss.MaxHits - 1);
        boss.ForcedMove = BossMove.Approach;
        boss.HoldMoves = false;
        for (int i = 0; i < 300 && !boss.IsOpen; i++)
            driver.Tick();
        Assert.True(boss.IsOpen);
        boss.ForcedMove = null;

        var events = new System.Collections.Generic.List<GameEvent>();
        for (int i = 0; i < 60 && !boss.InFinisher; i++)
            events.AddRange(driver.Tick(attack: i % 4 == 0));
        Assert.True(boss.InFinisher);
        Assert.Contains(events, e => e is BossFinisherStarted);
        Assert.DoesNotContain(events, e => e is BossDefeated);

        // mash: every press (after the leap up) is a hit, until time's up
        int essenceBefore = driver.World.Essence.CollectedThisRun;
        events.Clear();
        for (int i = 0; i < 60 * 6 && !events.Any(e => e is BossDefeated); i++)
            events.AddRange(driver.Tick(attack: i % 4 == 0));
        var hits = events.OfType<BossFinisherHit>().ToList();
        Assert.True(hits.Count >= 40, $"only {hits.Count} finisher hits");
        Assert.True(hits[^1].Combo > hits[0].Combo);
        var defeated = events.OfType<BossDefeated>().Single();
        Assert.NotEqual(RunnerState.Dead, driver.World.Runner.State);
        // none of it during the hits: it's all paid once he's down, counted in a bit at a time
        // (a stray orb off the roofs, maybe, but none of the reward)
        Assert.True(driver.World.Essence.CollectedThisRun - essenceBefore < 10);
        essenceBefore = driver.World.Essence.CollectedThisRun;
        Assert.True(defeated.Essence > BossFight.FinisherEssencePerHit * hits.Count);
        int last = driver.World.Essence.CollectedThisRun, biggestStep = 0, ticks = 0;
        bool held = false;
        for (int i = 0; i < 60 * 4; i++)
        {
            // hop any gap (running into one without jumping drops him in it now)
            var track = driver.World.Track;
            bool gapAhead = driver.World.Runner.State == RunnerState.Running
                            && track.RoofAt(track.RunnerTrackX + track.Speed * 0.1 + 22) == null;
            held = gapAhead ? !held : false;
            driver.Tick(jump: held);
            int now = driver.World.Essence.CollectedThisRun;
            biggestStep = System.Math.Max(biggestStep, now - last);
            if (now > last)
                ticks++;
            last = now;
        }
        Assert.True(driver.World.Essence.CollectedThisRun >= essenceBefore + defeated.Essence);
        Assert.True(ticks > 60, $"counted in over only {ticks} ticks");
        Assert.True(biggestStep <= defeated.Essence / 20, $"{biggestStep} at once");
        Assert.Equal(RunnerState.Running, driver.World.Runner.State);
    }

    [Fact]
    public void RhinosCharge_RunsRightPastHim_AndAJumpClearsIt()
    {
        foreach (bool jump in new[] { true, false })
        {
            var driver = new Driver();
            var boss = driver.StartBoss(BossId.Rhino);
            boss.ForcedMove = BossMove.HornCharge;
            boss.HoldMoves = false;
            bool jumped = false, wentPast = false;
            for (int i = 0; i < 60 * 4 && driver.World.Runner.State != RunnerState.Dead; i++)
            {
                if (boss.Move == BossMove.HornCharge)
                    boss.HoldMoves = true;
                float gap = boss.X - boss.Info.HalfWidth - RooftopTrack.RunnerX;
                bool press = jump && boss.BodyIsDeadly && !jumped && gap < 150;
                jumped |= press;
                driver.Tick(jump: press || (jumped && driver.World.Runner.State == RunnerState.Airborne));
                wentPast |= boss.X < RooftopTrack.RunnerX - 60;
            }
            if (jump)
            {
                Assert.True(wentPast);
                Assert.NotEqual(RunnerState.Dead, driver.World.Runner.State);
            }
            else
                Assert.Equal(RunnerState.Dead, driver.World.Runner.State);
        }
    }

    [Fact]
    public void UpInTheAir_HisLinesComeAtSpiderMansHeight()
    {
        var driver = new Driver();
        var boss = driver.StartBoss(BossId.DocOck);
        // jump, and once he's well up in the air, he lunges
        for (int i = 0; i < 40 && driver.World.Runner.FeetY > boss.Floor - 90; i++)
            driver.Tick(jump: true);
        Assert.NotEqual(RunnerState.Running, driver.World.Runner.State);
        boss.ForcedMove = BossMove.TentacleLunge;
        boss.HoldMoves = false;
        typeof(BossFight).GetField("_cooldown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(boss, 0f);
        float chest = 0;
        for (int i = 0; i < 60 && boss.Strikes.Count == 0; i++)
        {
            driver.Tick(jump: true);
            chest = driver.World.Runner.FeetY - HazardField.RunnerHeight / 2;
        }
        Assert.NotEmpty(boss.Strikes);
        Assert.True(boss.Strikes[0].Y < boss.Floor - 60, $"the tentacle should come at him up in the air: {boss.Strikes[0].Y} floor {boss.Floor} chest {chest} {driver.World.Runner.State}");
        Assert.True(System.Math.Abs(boss.Strikes[0].Y - chest) < 30);
    }
}
