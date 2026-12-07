using System.Linq;
using CIS580.Simulation;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

/// <summary>The stage-change cutscenes, the pause after a continue, and the Grid's lightning beams</summary>
public class CutsceneTests
{
    private static readonly PlayerId One = new(1);

    /// <summary>Jumps the gaps (holds jump when there's no roof just ahead), so a test run gets somewhere</summary>
    private static ActionSet Autopilot(World world, long tick)
    {
        var track = world.Track;
        var jump = new ActionSet().With(GameAction.Jump);
        if (world.Runner.State == RunnerState.Running)
        {
            bool gapAhead = track.RoofAt(track.RunnerTrackX + 70) == null || track.RoofAt(track.RunnerTrackX + 40) == null;
            return gapAhead ? jump : default;
        }
        // in the air: swing, letting go and grabbing again now and then
        return tick % 24 < 20 ? jump : default;
    }

    [Fact]
    public void AStageChange_PlaysAsACutscene_TheControlsDoNothing_ThenHeHasControlAgain()
    {
        var session = new GameSession(4);
        session.World.Hazards.StartMeters = double.MaxValue;      // nothing to hit
        var runner = new SessionRunner(session);
        // jump the gaps on the way, and mash jump during the cutscene: it should do nothing
        runner.AddPlayer(One, new DelegateCommandSource(tick => new PlayerCommand
        {
            Actions = session.World.Cutscene != null
                ? (tick % 2 == 0 ? new ActionSet().With(GameAction.Jump) : default)
                : Autopilot(session.World, tick),
        }));
        session.RequestStageSkip();

        Cutscene seen = null;
        bool switchedDuringIt = false;
        for (int i = 0; i < 60 * 30 && session.World.Runner.State != RunnerState.Dead; i++)
        {
            runner.Step();
            var cutscene = session.World.Cutscene;
            if (cutscene != null)
            {
                seen ??= cutscene;
                Assert.Equal(RunnerState.Running, session.World.Runner.State);
                Assert.False(session.World.PlayerInControl);
                if (session.World.Stages.Current.Number == 1)
                    switchedDuringIt = true;
            }
            else if (seen != null)
                break;
        }

        Assert.NotNull(seen);
        Assert.True(switchedDuringIt, "the stage should change during the cutscene");
        Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
        Assert.True(session.World.PlayerInControl);
        Assert.Contains(session.Events.Pending, e => e is CutsceneStarted);
        Assert.Contains(session.Events.Pending, e => e is CutsceneEnded);
        Assert.Equal(StageDirector.TransitionBetween(seen.From, seen.To), seen.Kind);
    }

    [Fact]
    public void ACutscene_ClearsOutTheHazards()
    {
        var session = new GameSession(2);
        var world = session.World;
        var runner = new SessionRunner(session);
        runner.AddPlayer(One, new DelegateCommandSource(tick => new PlayerCommand { Actions = Autopilot(world, tick) }));
        world.Hazards.StartMeters = double.MaxValue;
        world.Hazards.Add(new Bullet(world.Track.RunnerTrackX + 600, world.Runner.FeetY - 30, -10, 0));
        session.RequestStageSkip();
        for (int i = 0; i < 60 * 20 && world.Cutscene == null && world.Runner.State != RunnerState.Dead; i++)
            runner.Step();
        Assert.NotNull(world.Cutscene);
        Assert.Empty(world.Hazards.Bullets);
    }

    private static (GameSession, SessionRunner) GridRun()
    {
        var session = new GameSession(3);
        session.World.Hazards.StartMeters = double.MaxValue;
        var runner = new SessionRunner(session);
        runner.AddPlayer(One, new DelegateCommandSource(_ => default));
        for (int i = 0; i < 3; i++)
            runner.Step();
        return (session, runner);
    }

    [Fact]
    public void ABeam_OnHisLine_ZapsHim_AfterItsWarning()
    {
        var (session, runner) = GridRun();
        var world = session.World;
        world.Hazards.Add(new Beam(world.Runner.FeetY - HazardField.RunnerHeight / 2, 0.5f));

        // nothing yet while its line shows
        for (int i = 0; i < 20; i++)
            runner.Step();
        Assert.NotEqual(RunnerState.Dead, world.Runner.State);

        for (int i = 0; i < 40 && world.Runner.State != RunnerState.Dead; i++)
            runner.Step();
        Assert.Equal(RunEndReason.Zapped, world.Runner.EndReason);
    }

    [Fact]
    public void ABeam_AboveHim_MissesHim()
    {
        var (session, runner) = GridRun();
        var world = session.World;
        world.Hazards.Add(new Beam(world.Runner.FeetY - HazardField.RunnerHeight - 40, 0.3f));
        for (int i = 0; i < 70; i++)
            runner.Step();
        Assert.NotEqual(RunnerState.Dead, world.Runner.State);
        Assert.Empty(world.Hazards.Beams);
    }

    [Fact]
    public void TheGrid_HasBeams_InsteadOfPumpkinBombs()
    {
        Assert.True(StageDirector.Profiles[StageId.Grid].Beams);
        Assert.False(StageDirector.Profiles[StageId.NewYork].Beams);
    }
    [Fact]
    public void OnlyThePortalsIntoVenomWorldAndNuevaYork_DragHimIn()
    {
        Assert.True(new Cutscene(StageId.NewYork, StageId.VenomWorld, TransitionKind.Portal).HasTentacles);
        Assert.True(new Cutscene(StageId.NewYork, StageId.Future, TransitionKind.Portal).HasTentacles);
        var home = new Cutscene(StageId.VenomWorld, StageId.NewYork, TransitionKind.Portal);
        Assert.False(home.HasTentacles);
        Assert.False(home.Beats.Any(b => b.Beat == CutsceneBeat.Grab));
        Assert.True(new Cutscene(StageId.NewYork, StageId.VenomWorld, TransitionKind.Portal).Beats.Any(b => b.Beat == CutsceneBeat.Grab));
    }
    [Fact]
    public void InACutscene_EveryOrbHePasses_IsCollected_HoweverHighOrLow()
    {
        var session = new GameSession(2);
        var world = session.World;
        var runner = new SessionRunner(session);
        runner.AddPlayer(One, new DelegateCommandSource(tick => new PlayerCommand { Actions = Autopilot(world, tick) }));
        world.Hazards.StartMeters = double.MaxValue;
        session.RequestStageSkip();
        for (int i = 0; i < 60 * 20 && world.Cutscene == null && world.Runner.State != RunnerState.Dead; i++)
            runner.Step();
        Assert.NotNull(world.Cutscene);

        // the orbs that pass him during the cutscene (on screen ahead of him now, and nearer than
        // where he'll be when it ends)
        double from = world.Track.RunnerTrackX;
        // (some way above him and below him, where he'd never have touched them)
        var ahead = new[]
        {
            new EssenceOrb(from + 150, world.Runner.FeetY - 260, 900),
            new EssenceOrb(from + 260, world.Runner.FeetY + 120, 900),
            new EssenceOrb(from + 380, 20, 900),
        };
        foreach (var orb in ahead)
            world.Essence.Add(orb);
        var collected = new System.Collections.Generic.HashSet<double>();
        for (int i = 0; i < 60 * 6 && world.Cutscene != null; i++)
        {
            runner.Step();
            foreach (var e in session.Events.Pending)
                if (e is EssenceCollected got)
                    collected.Add(got.X);
        }
        foreach (var orb in ahead)
            Assert.True(collected.Contains(orb.X), $"the orb at height {orb.Y} wasn't collected");
    }
}
