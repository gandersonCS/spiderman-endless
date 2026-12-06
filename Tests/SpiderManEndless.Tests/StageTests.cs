using System;
using System.Collections.Generic;
using System.Linq;
using CIS580.Simulation;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

public class StageTests
{
    /// <summary>Crosses every boundary up to this far, collecting the stages in order</summary>
    private static List<StageId> StagesUpTo(StageDirector stages, double meters)
    {
        var events = new EventQueue<GameEvent>();
        for (double m = 0; m <= meters; m += 5)
            stages.Update(m, events, 0);
        return stages.Visits.Select(v => v.Stage).ToList();
    }

    /// <summary>Where the first stage of a seed's run ends</summary>
    private static double FirstBoundary(ulong seed) => new StageDirector(new DeterministicRandom(seed)).NextBoundaryMeters;

    [Fact]
    public void ARun_StartsInNewYork_AndEachStageLastsARandomDistance()
    {
        var lengths = new HashSet<double>();
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var stages = new StageDirector(new DeterministicRandom(seed));
            Assert.Equal(StageId.NewYork, stages.VisitAt(0).Stage);
            StagesUpTo(stages, 12_000);
            var visits = stages.Visits;
            Assert.True(visits.Count >= 2);   // stages also wait on boss fights now, so how many fit varies
            for (int i = 1; i < visits.Count; i++)
            {
                double length = visits[i].StartMeters - visits[i - 1].StartMeters;
                Assert.InRange(length, StageDirector.MinStageMeters, StageDirector.MaxStageMeters + 5);
                lengths.Add(Math.Round(length / 50));
            }
        }
        Assert.True(lengths.Count > 6, "stage lengths should vary");
    }

    [Fact]
    public void Stages_OnlyLeadWhereTheyConnect_AndNeverStraightBack()
    {
        var seen = new HashSet<StageId>();
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var visited = StagesUpTo(new StageDirector(new DeterministicRandom(seed)), 40_000);
            for (int i = 1; i < visited.Count; i++)
            {
                Assert.Contains(visited[i], StageDirector.ExitsFrom(visited[i - 1]));
                seen.Add(visited[i]);
                // the only way out of most stages is back to New York, but from there it doesn't go
                // straight back where it came from
                if (i >= 2 && StageDirector.ExitsFrom(visited[i - 1]).Count > 1)
                    Assert.NotEqual(visited[i - 2], visited[i]);
            }
        }
        // every stage turns up, and you never go from the city straight under the bay
        Assert.Equal(Enum.GetValues<StageId>().Length, seen.Count);
        Assert.False(StageDirector.ExitsFrom(StageId.NewYork).Contains(StageId.Underwater));
    }

    [Fact]
    public void EachChange_HasItsOwnKindOfTransition()
    {
        Assert.Equal(TransitionKind.ZipDown, StageDirector.TransitionBetween(StageId.NewYork, StageId.Subway));
        Assert.Equal(TransitionKind.ZipAcross, StageDirector.TransitionBetween(StageId.NewYork, StageId.Grid));
        Assert.Equal(TransitionKind.ZipIntoBuilding, StageDirector.TransitionBetween(StageId.NewYork, StageId.Oscorp));
        Assert.Equal(TransitionKind.Portal, StageDirector.TransitionBetween(StageId.NewYork, StageId.VenomWorld));
        Assert.Equal(TransitionKind.Portal, StageDirector.TransitionBetween(StageId.Grid, StageId.Future));
        Assert.Equal(TransitionKind.ZipUp, StageDirector.TransitionBetween(StageId.Underwater, StageId.NewYork));
        Assert.Equal(TransitionKind.TileBlend, StageDirector.TransitionBetween(StageId.Subway, StageId.Underwater));
        Assert.Equal(TransitionKind.BreakWall, StageDirector.TransitionBetween(StageId.Oscorp, StageId.NewYork));
    }

    [Fact]
    public void TheSameSeed_PlaysTheSameStages()
    {
        var a = StagesUpTo(new StageDirector(new DeterministicRandom(7)), 40_000);
        var b = StagesUpTo(new StageDirector(new DeterministicRandom(7)), 40_000);
        Assert.Equal(a, b);
    }

    [Fact]
    public void TheDifficulty_EasesOffAtAStageChange_ThenCarriesOnClimbing()
    {
        var stages = new StageDirector(new DeterministicRandom(3));
        double L = stages.NextBoundaryMeters;
        StagesUpTo(stages, 4 * L);
        var second = stages.VisitAt(L + 1).Stage;
        float bonus = StageDirector.Profiles[second].DifficultyBonus;

        // a breather as the second stage starts...
        float start = stages.DifficultyAt(L + StageDirector.CalmAfterMeters);
        Assert.True(start < HazardField.DifficultyAt(L + StageDirector.CalmAfterMeters) + bonus - 0.05f);

        // ...then it's back on the run's slow climb (it doesn't start over)
        double later = L + StageDirector.CalmAfterMeters + StageDirector.BreatherMeters + 50;
        Assert.Equal(Math.Min(1f, HazardField.DifficultyAt(later) + bonus), stages.DifficultyAt(later), 3);
        Assert.True(stages.DifficultyAt(3.2 * L) >= stages.DifficultyAt(1.5 * L) - 0.13f);
    }

    [Fact]
    public void TheCalmStretch_CoversTheStageChange()
    {
        var stages = new StageDirector(new DeterministicRandom(3));
        double L = stages.NextBoundaryMeters;
        Assert.False(stages.IsCalm(L / 2));
        Assert.False(stages.IsCalm(L - StageDirector.CalmBeforeMeters - 1));
        Assert.True(stages.IsCalm(L - StageDirector.CalmBeforeMeters + 1));
        Assert.True(stages.IsCalm(L));
        Assert.True(stages.IsCalm(L + StageDirector.CalmAfterMeters - 1));
        Assert.False(stages.IsCalm(L + StageDirector.CalmAfterMeters + 1));

        // it holds once he's crossed over too
        StagesUpTo(stages, L + 10);
        Assert.True(stages.IsCalm(L + 50));
        Assert.False(stages.IsCalm(L + 200));
    }

    [Fact]
    public void SkippingAStage_StartsTheChangeRightAway_AndRaisesStageChanged()
    {
        var stages = new StageDirector(new DeterministicRandom(5));
        var events = new EventQueue<GameEvent>();
        stages.SkipToNextStage(100);
        Assert.Equal(100 + StageDirector.CalmBeforeMeters, stages.NextBoundaryMeters);
        Assert.True(stages.IsCalm(101));

        stages.Update(100 + StageDirector.CalmBeforeMeters, events, 7);
        var changed = Assert.Single(events.Pending.OfType<StageChanged>());
        Assert.Equal(StageId.NewYork, changed.From);
        Assert.Equal(1, changed.Number);
        Assert.Equal(changed.To, stages.Current.Stage);
        Assert.InRange(stages.NextBoundaryMeters - stages.Current.StartMeters, StageDirector.MinStageMeters,
            StageDirector.MaxStageMeters + 1);
    }

    /// <summary>Scrolls a track and records every building it makes</summary>
    private static List<Building> BuildTrack(RooftopTrack track, double toMeters)
    {
        var seen = new Dictionary<int, Building>();
        while (track.DistanceMeters < toMeters)
        {
            track.Advance(1 / 30f);
            foreach (var building in track.Buildings)
                seen[building.StartColumn] = building;
        }
        return seen.Values.OrderBy(b => b.StartColumn).ToList();
    }

    [Fact]
    public void AroundAStageChange_TheGroundIsFlat_WithNoGaps()
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var stages = new StageDirector(new DeterministicRandom(seed));
            var track = new RooftopTrack(new DeterministicRandom(seed), stages);
            var buildings = BuildTrack(track, stages.NextBoundaryMeters + 250);

            for (int i = 1; i < buildings.Count; i++)
            {
                var building = buildings[i];
                // where the gap (if any) would start, which is what the generator goes by
                double meters = track.MetersAt(buildings[i - 1].EndColumn * (double)RooftopTrack.TileSize);
                if (!stages.IsCalm(meters))
                    continue;
                Assert.True(building.StartColumn == buildings[i - 1].EndColumn, $"seed {seed}: gap at {meters:0} m");
                Assert.True(building.TopRow == buildings[i - 1].TopRow, $"seed {seed}: step at {meters:0} m");
            }
        }
    }

    [Fact]
    public void TheSubway_SettlesIntoFlatTrack()
    {
        var stages = new StageDirector(new DeterministicRandom(1), first: StageId.Subway);
        var track = new RooftopTrack(new DeterministicRandom(2), stages);
        var buildings = BuildTrack(track, 800);
        var settled = buildings.Where(b => b.StartColumn * (double)RooftopTrack.TileSize / RooftopTrack.UnitsPerMeter > 300).ToList();
        Assert.NotEmpty(settled);
        Assert.All(settled, b => Assert.Equal(11, b.TopRow));
    }

    [Fact]
    public void TheSubway_SendsTrains_AndNoTaskForce()
    {
        int trains = 0;
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var stages = new StageDirector(new DeterministicRandom(seed), first: StageId.Subway);
            var track = new RooftopTrack(new DeterministicRandom(seed), stages);
            var runner = new Runner(track);
            var essence = new EssenceField(new DeterministicRandom(seed + 100));
            var hazards = new HazardField(new DeterministicRandom(seed + 200)) { Stages = stages, StartMeters = 0 };
            var events = new EventQueue<GameEvent>();
            for (long tick = 0; tick < 60 * 90 && runner.State != RunnerState.Dead; tick++)
            {
                track.Advance(1 / 60f);
                hazards.GrantInvulnerability(1f);     // (nobody's playing: just watching what comes)
                hazards.Update(track, runner, essence, events, tick, 1 / 60f);
                Assert.Empty(hazards.Enemies);
                Assert.Empty(hazards.Pumpkins);
                if (hazards.Trains.Count > 0)
                    break;
            }
            if (events.Pending.Any(e => e is TrainIncoming))
                trains++;
        }
        Assert.True(trains >= 3, $"only {trains} of 6 runs saw a train");
    }

    [Fact]
    public void ATrain_KillsHimIfHeRunsIntoTheFront_ButHeCanRideOnTop()
    {
        var session = new GameSession(1);
        var world = session.World;
        world.Hazards.StartMeters = double.MaxValue;     // just this train
        float ground = world.Track.RoofAt(world.Track.RunnerTrackX).Value;
        world.Hazards.Add(new Train(world.Hazards.NextId(), world.Track.RunnerTrackX + 200, ground, 1, 300));

        var runner = new SessionRunner(session);
        runner.AddPlayer(new PlayerId(1), new DelegateCommandSource(_ => default));
        for (int i = 0; i < 60 && world.Runner.State != RunnerState.Dead; i++)
            runner.Step();
        Assert.Equal(RunnerState.Dead, world.Runner.State);
        Assert.Contains(session.Events.Pending, e => e is RunEnded { Reason: RunEndReason.HitTrain });

        // the roof is solid
        var second = new GameSession(1);
        second.World.Hazards.StartMeters = double.MaxValue;
        ground = second.World.Track.RoofAt(second.World.Track.RunnerTrackX).Value;
        second.World.Hazards.Add(new Train(second.World.Hazards.NextId(), second.World.Track.RunnerTrackX - 100, ground, 3, 50));
        second.World.Track.ClearPlatforms();
        second.World.Track.AddPlatform(new Platform(second.World.Track.RunnerTrackX - 100,
            second.World.Track.RunnerTrackX + 500, ground - Train.Height));
        Assert.Equal(ground - Train.Height, second.World.Track.SurfaceAt(second.World.Track.RunnerTrackX, ground - Train.Height - 10));
    }

    [Fact]
    public void TheDebugKeys_GoToTheChosenStage()
    {
        var stages = new StageDirector(new DeterministicRandom(5));
        var events = new EventQueue<GameEvent>();
        stages.SkipToStage(StageId.Grid, 200);
        Assert.Equal(StageId.Grid, stages.NextStage);
        Assert.True(stages.IsCalm(201));
        stages.Update(200 + StageDirector.CalmBeforeMeters, events, 1);
        Assert.Equal(StageId.Grid, stages.Current.Stage);

        // and the stage after it is one the Grid leads to
        Assert.Contains(stages.NextStage, StageDirector.ExitsFrom(StageId.Grid));
    }
    [Fact]
    public void JumpingOntoATrainsSlopingNose_ClimbsOnInsteadOfHittingIt()
    {
        // a jump from anywhere that comes down on (or over) the engine's sloping nose, short of
        // clearing its roof: he ends up on top, not dead. (Jumping so early that he lands on the
        // track and runs into the front is still deadly)
        int climbed = 0;
        for (int start = 0; start < 40; start++)
        {
            var session = new GameSession(1);
            var world = session.World;
            world.Hazards.StartMeters = double.MaxValue;
            float ground = world.Track.RoofAt(world.Track.RunnerTrackX).Value;
            world.Hazards.Add(new Train(world.Hazards.NextId(), world.Track.RunnerTrackX + 150 + start * 10, ground, 1, 300));
            var runner = new SessionRunner(session);
            int jumpAt = 2;
            runner.AddPlayer(new PlayerId(1), new DelegateCommandSource(tick =>
                tick >= jumpAt && tick < jumpAt + 30 ? new PlayerCommand { Actions = default(ActionSet).With(GameAction.Jump) } : default));
            for (int i = 0; i < 90 && world.Runner.State != RunnerState.Dead; i++)
                runner.Step();
            if (world.Runner.State != RunnerState.Dead)
                climbed++;

        }
        Assert.True(climbed == 40, $"died on {40 - climbed} of 40 jumps that came down on the nose");
    }
}
