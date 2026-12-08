using System.Linq;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

public class BossTests
{
    [Fact]
    public void EveryStage_HasItsOwnBoss_AndTheFinalBossWaitsIn2099()
    {
        var bosses = Bosses.SinisterSix.Select(b => Bosses.InfoFor(b).Stage).ToList();
        Assert.Equal(6, bosses.Distinct().Count());
        Assert.Equal(BossId.FinalBoss, Bosses.ForStage(StageId.Future));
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

    [Theory]
    [InlineData(0f, 4)]
    [InlineData(0.3f, 8)]
    [InlineData(0.5f, 8)]
    [InlineData(1f, 8)]
    public void TheFinalBoss_StartsAtFourHits_OneForEachPhase_AndTopsOutAtEight(float difficulty, int hits)
    {
        Assert.Equal(hits, Bosses.FinalBossHitsFor(difficulty));
        Assert.Equal(4, Bosses.InfoFor(BossId.FinalBoss).Phases);
        // one phase per quarter of his health
        Assert.Equal(new[] { 1, 2, 3, 4 }, Enumerable.Range(0, 4).Select(h => Bosses.PhaseFor(4, 4, h)));
    }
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

/// <summary>The opening is earned: a close strike you hit during the wind-up, or dodge</summary>
public class BossStrikeTests
{
    private static readonly CIS580.Simulation.PlayerId Player = new(1);
    private const float Dt = 1f / 60f;

    private static (GameSession Session, BossFight Boss, System.Func<bool, bool, System.Collections.Generic.List<GameEvent>> Tick) Start(BossId id, ulong seed = 4242)
    {
        var session = new GameSession(seed);
        session.AddPlayer(Player);
        long tick = 0;
        var previous = default(CIS580.Simulation.PlayerCommand);
        System.Collections.Generic.List<GameEvent> Tick(bool jump, bool attack)
        {
            var actions = CIS580.Simulation.ActionSet.Empty;
            if (jump) actions = actions.With(GameAction.Jump);
            if (attack) actions = actions.With(GameAction.Attack);
            var command = new CIS580.Simulation.PlayerCommand { Actions = actions };
            session.Tick(new CIS580.Simulation.TickContext(tick++, Dt,
                new[] { new CIS580.Simulation.PlayerInput(Player, command, previous) }));
            previous = command;
            var events = session.Events.Pending.ToList();
            session.Events.Clear();
            return events;
        }
        session.RequestBoss(id);
        for (int i = 0; i < 600 && session.World.Boss?.Mode != BossMode.Fighting; i++)
            Tick(false, false);
        var boss = session.World.Boss!;
        boss.ForcedMove = BossMove.Approach;
        return (session, boss, Tick);
    }

    /// <summary>Waits for the wind-up to start (he's lit white)</summary>
    private static void UntilWindup(BossFight boss, System.Func<bool, bool, System.Collections.Generic.List<GameEvent>> tick)
    {
        for (int i = 0; i < 300 && !boss.IsOpen; i++)
            tick(false, false);
        Assert.True(boss.IsOpen);
    }

    [Theory]
    [InlineData(BossId.Rhino)]
    [InlineData(BossId.GreenGoblin)]
    [InlineData(BossId.Sandman)]
    [InlineData(BossId.Venom)]
    public void HittingHimDuringTheWindup_Counts(BossId id)
    {
        var (session, boss, tick) = Start(id);
        UntilWindup(boss, tick);
        int before = boss.HitsTaken;
        var events = new System.Collections.Generic.List<GameEvent>();
        for (int i = 0; i < 20 && boss.HitsTaken == before; i++)
            events.AddRange(tick(false, i % 4 == 0));
        Assert.Equal(before + 1, boss.HitsTaken);
        Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
    }

    [Fact]
    public void StandingThere_TheStrikeGetsYou_UnlessItsHigh()
    {
        int lowDeaths = 0, highSurvived = 0, lows = 0, highs = 0;
        for (int round = 0; round < 8; round++)
        {
            var (session, boss, tick) = Start(BossId.Rhino, 100 + (ulong)round);
            UntilWindup(boss, tick);
            bool high = boss.StrikeIsHigh;
            for (int i = 0; i < 90 && session.World.Runner.State != RunnerState.Dead; i++)
                tick(false, false);
            bool dead = session.World.Runner.State == RunnerState.Dead;
            if (high) { highs++; if (!dead) highSurvived++; }
            else { lows++; if (dead) lowDeaths++; }
            Assert.Equal(0, boss.HitsTaken);   // and never a free hit
        }
        Assert.True(lows > 0 && highs > 0, $"{lows} low, {highs} high");
        Assert.Equal(lows, lowDeaths);
        Assert.Equal(highs, highSurvived);
    }

    [Fact]
    public void JumpingALowStrike_IsSafe_ButDoesNothing()
    {
        for (int round = 0; round < 12; round++)
        {
            var (session, boss, tick) = Start(BossId.Rhino, 200 + (ulong)round);
            UntilWindup(boss, tick);
            if (boss.StrikeIsHigh)
                continue;
            // wait out the wind-up, then jump (held) just before the strike comes
            while (boss.IsOpen && boss.OpenSeconds < BossFight.EasyStrikeWindupSeconds - 0.2f)
                tick(false, false);
            for (int i = 0; i < 60; i++)
                tick(i < 20, false);
            Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
            Assert.Equal(0, boss.HitsTaken);
            return;
        }
        throw new System.InvalidOperationException("never rolled a low strike");
    }
}

public class BossObstacleTests
{
    [Theory]
    [InlineData(BossId.Rhino, ObstacleSkin.RockPile)]
    [InlineData(BossId.GreenGoblin, ObstacleSkin.PumpkinMine)]
    [InlineData(BossId.Electro, ObstacleSkin.ChargedPylon)]
    [InlineData(BossId.Sandman, ObstacleSkin.SandMound)]
    [InlineData(BossId.DocOck, ObstacleSkin.Tentacle)]
    [InlineData(BossId.FinalBoss, ObstacleSkin.DarkSpiderPylon)]
    public void EachBoss_DropsHisOwnObstacles_ButNeverDuringHisStrike(BossId id, ObstacleSkin skin)
    {
        var session = new GameSession(77);
        session.AddPlayer(new CIS580.Simulation.PlayerId(1));
        session.RequestBoss(id);
        var world = session.World;
        bool sawSkin = false;
        for (long t = 0; t < 60 * 40; t++)
        {
            world.Hazards.GrantInvulnerability(1f);
            session.Tick(new CIS580.Simulation.TickContext(t, 1f / 60f, System.Array.Empty<CIS580.Simulation.PlayerInput>()));
            session.Events.Clear();
            sawSkin |= world.Hazards.Pylons.Any(p => p.Skin == skin) || world.Hazards.AerialPylons.Any(a => a.Skin == skin);
            var boss = world.Boss;
            if (boss?.IsOpen == true)
            {
                double me = world.Track.RunnerTrackX;
                Assert.DoesNotContain(world.Hazards.Pylons, p => p.Skin != ObstacleSkin.TaskForce && p.X > me - 20 && p.X < me + 300);
                Assert.DoesNotContain(world.Hazards.AerialPylons, a => a.Skin != ObstacleSkin.TaskForce && a.X > me - 20 && a.X < me + 300);
            }
            if (sawSkin && t > 60 * 20)
                break;
        }
        Assert.True(sawSkin, $"{id} never dropped a {skin}");
    }
}

public class FinalBossTests
{
    [Fact]
    public void HeOnlyWaitsIn2099_OnceTheSinisterSixAreBeaten()
    {
        var events = new CIS580.Simulation.EventQueue<GameEvent>();
        foreach (bool unlocked in new[] { false, true })
        {
            var stages = new StageDirector(new CIS580.Simulation.DeterministicRandom(3));
            stages.ConfigureFinalBoss(unlocked, beaten: false);
            bool sawHim = false;
            for (int i = 0; i < 60; i++)
            {
                if (stages.StageBoss != null)
                    stages.EndBossFight(stages.BossFightMeters);
                bool to2099 = stages.NextStage == StageId.Future;
                stages.Update(stages.NextBoundaryMeters, events, 0);
                events.Clear();
                if (to2099)
                {
                    // locked: nobody there; unlocked (and not beaten yet): always him
                    Assert.Equal(unlocked ? BossId.FinalBoss : null, stages.StageBoss);
                    sawHim |= stages.StageBoss == BossId.FinalBoss;
                }
            }
            Assert.Equal(unlocked, sawHim);
        }
    }

    [Fact]
    public void BeatingHim_PlaysTheEnding_PaysTenThousand_AndTheRunGoesOn()
    {
        var session = new GameSession(4242);
        var player = new CIS580.Simulation.PlayerId(1);
        session.AddPlayer(player);
        session.RequestBoss(BossId.FinalBoss);
        var world = session.World;
        long tick = 0;
        void Tick() => session.Tick(new CIS580.Simulation.TickContext(tick++, 1f / 60f, System.Array.Empty<CIS580.Simulation.PlayerInput>()));
        bool unmasked = false, ended = false;
        for (int i = 0; i < 60 * 300 && !ended; i++)
        {
            world.Hazards.GrantInvulnerability(1f);
            var boss = world.Boss;
            if (boss?.Mode == BossMode.Fighting && boss.Move == BossMove.None)
                boss.ForcedMove = BossMove.Approach;
            if (boss?.IsOpen == true)
            {
                var hurt = boss.HurtBoxOn(world.Track);
                boss.WebHit(world.Track, world.Runner, world.Hazards, world.Essence, session.Events, tick,
                    (hurt.Left + hurt.Right) / 2, (hurt.Top + hurt.Bottom) / 2, 5);
            }
            Tick();
            unmasked |= session.Events.Pending.Any(e => e is BossUnmasked);
            ended |= session.Events.Pending.Any(e => e is BossFightEnded { Boss: BossId.FinalBoss });
            session.Events.Clear();
        }
        Assert.True(unmasked);
        Assert.True(ended);
        Assert.True(world.Track.IsScrolling);
        Assert.True(world.Essence.CollectedThisRun >= Bosses.FinalBossEssence);
        Assert.NotEqual(RunnerState.Dead, world.Runner.State);
    }

    [Fact]
    public void HisLinesAndStrikes_NeverComeWhileOneOfHisObstaclesIsAhead()
    {
        // a line or a strike over a pylon can leave no way through (jump the pylon into the line,
        // or stay down and hit the pylon), so only his aimed shots share the screen with them
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var session = new GameSession(seed * 991);
            session.AddPlayer(new CIS580.Simulation.PlayerId(1));
            session.RequestBoss(BossId.FinalBoss);
            var world = session.World;
            long tick = 0;
            BossMove started = BossMove.None;
            for (int i = 0; i < 60 * 90; i++)
            {
                world.Hazards.GrantInvulnerability(1f);
                var boss = world.Boss;
                if (boss is { Mode: BossMode.Fighting } && boss.Move != started)
                {
                    started = boss.Move;
                    bool ahead = world.Hazards.Pylons.Any(p => p.Skin != ObstacleSkin.TaskForce && p.X > world.Track.RunnerTrackX - 20)
                        || world.Hazards.AerialPylons.Any(p => p.Skin != ObstacleSkin.TaskForce && p.X > world.Track.RunnerTrackX - 20);
                    if (started is not (BossMove.None or BossMove.DarkWebShot or BossMove.GunShot))
                        Assert.False(ahead, $"{started} started with an obstacle ahead");
                }
                session.Tick(new CIS580.Simulation.TickContext(tick++, 1f / 60f, System.Array.Empty<CIS580.Simulation.PlayerInput>()));
                session.Events.Clear();
            }
        }
    }
}
