using System;
using System.Linq;
using CIS580.Simulation;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

/// <summary>Tests for the swing rework, gap fairness and spawn spacing (Dec 2026 polish pass)</summary>
public class PolishTests
{
    private const float Dt = 1f / 60f;

    /// <summary>
    /// Jumps, shoots a web at the top of the jump and holds it for <paramref name="holdTicks"/>.
    /// Returns (highest his feet got after letting go, city speed when he let go, feet y when the web stuck)
    /// </summary>
    private static (float Apex, float ReleaseSpeed, float AttachY) Swing(int holdTicks)
    {
        var track = new RooftopTrack(new DeterministicRandom(7));
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        bool down = false, released = false;
        int attachTick = -1;
        float apex = float.MaxValue, releaseSpeed = 0, attachY = 0;
        for (long t = 0; t < 400; t++)
        {
            bool want = t < 12 || (attachTick < 0 ? t > 14 && runner.VelocityY >= 0 : t - attachTick < holdTicks);
            bool pressed = want && !down;
            down = want;
            var before = runner.State;
            track.Advance(Dt);
            runner.Update(new RunnerInput(pressed, want), track, Dt, events, t);
            if (attachTick < 0 && runner.State == RunnerState.Swinging)
            {
                attachTick = (int)t;
                attachY = runner.FeetY;
            }
            if (attachTick >= 0 && !released && before == RunnerState.Swinging && runner.State != RunnerState.Swinging)
            {
                released = true;
                releaseSpeed = track.Speed;
            }
            if (released)
                apex = MathF.Min(apex, runner.FeetY);
            if (released && runner.State != RunnerState.Airborne)
                break;
        }
        Assert.True(released, "the web never let go");
        return (apex, releaseSpeed, attachY);
    }

    [Fact]
    public void HoldingTheWeb_LetsGoByItself_HigherThanItStarted()
    {
        var (apex, _, attachY) = Swing(holdTicks: 999);
        Assert.True(apex < attachY - 60, $"apex {apex} vs attached at {attachY}");
    }

    [Fact]
    public void LettingGoEarly_IsFasterButLower_ThanLettingGoLate()
    {
        var early = Swing(holdTicks: 22);
        var late = Swing(holdTicks: 999);
        Assert.True(early.ReleaseSpeed > late.ReleaseSpeed + 100, $"early {early.ReleaseSpeed} late {late.ReleaseSpeed}");
        Assert.True(early.Apex > late.Apex + 60, $"early apex {early.Apex} late apex {late.Apex}");
    }

    [Fact]
    public void ChainedWebs_CantCampAtTheTopOfTheScreen()
    {
        var track = new RooftopTrack(new DeterministicRandom(7));
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        bool down = false;
        float sum = 0;
        int n = 0;
        for (long t = 0; t < 60 * 6; t++)
        {
            // hold every web to the top, and shoot the next one the moment he can
            bool want = t < 12 || runner.State == RunnerState.Swinging
                        || (runner.State == RunnerState.Airborne && runner.VelocityY > 0 && !down)
                        || (runner.State == RunnerState.Running && !down);
            bool pressed = want && !down;
            down = want;
            track.Advance(Dt);
            runner.Update(new RunnerInput(pressed, want), track, Dt, events, t);
            if (t > 120)
            {
                sum += runner.FeetY;
                n++;
            }
        }
        Assert.True(sum / n >= Runner.SwingCeilingFeetY - 1, $"averaged feet y {sum / n} (above the swing ceiling)");
    }

    /// <summary>A session where nothing spawns, pressing nothing</summary>
    private static GameSession Idle(ulong seed)
    {
        var session = new GameSession(seed);
        session.AddPlayer(new PlayerId(1));
        session.World.Hazards.StartMeters = double.MaxValue;
        return session;
    }

    [Fact]
    public void RunningIntoAGap_WithoutJumping_DropsHimIn_UnlessItsTinyOrTheFarRoofIsLower()
    {
        int walkedAcross = 0, gapsMet = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var session = Idle(seed);
            var world = session.World;
            for (long t = 0; t < 60 * 40 && world.Runner.State != RunnerState.Dead; t++)
            {
                double before = world.Track.RunnerTrackX;
                session.Tick(new TickContext(t, Dt, Array.Empty<PlayerInput>()));
                foreach (var b in world.Track.Buildings.Zip(world.Track.Buildings.Skip(1)))
                {
                    double farStart = b.Second.StartColumn * (double)RooftopTrack.TileSize;
                    if (b.Second.StartColumn > b.First.EndColumn && before < farStart + 30 && world.Track.RunnerTrackX >= farStart + 30
                        && world.Runner.State != RunnerState.Dead)
                    {
                        gapsMet++;
                        // (a 2-tile gap he just steps over)
                        if (b.Second.TopRow <= b.First.TopRow && b.Second.StartColumn - b.First.EndColumn > 2)
                            walkedAcross++;     // made it onto a roof as high as (or higher than) the one he left
                    }
                }
            }
        }
        Assert.Equal(0, walkedAcross);
        Assert.True(gapsMet > 0);
    }

    [Fact]
    public void CoyoteTime_StillLetsHimJump_JustAfterTheEdge()
    {
        var track = new RooftopTrack(new DeterministicRandom(3));
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        // run until he's just left the first roof, then press jump
        long t = 0;
        for (; t < 600 && runner.State == RunnerState.Running; t++)
        {
            track.Advance(Dt);
            runner.Update(new RunnerInput(false, false), track, Dt, events, t);
        }
        Assert.Equal(RunnerState.Airborne, runner.State);
        Assert.True(runner.WalkedOff);
        track.Advance(Dt);
        runner.Update(new RunnerInput(true, true), track, Dt, events, t++);
        Assert.True(runner.VelocityY < 0, "the late jump should still count");
        Assert.False(runner.WalkedOff);
    }

    [Fact]
    public void Hazards_ReachHimAReactionTimeApart()
    {
        // an invulnerable run through the first couple of thousand meters: anything the director
        // spawns arrives at least the spacing after whatever came before (swarms count as one)
        var session = new GameSession(11);
        session.AddPlayer(new PlayerId(1));
        var world = session.World;
        var seen = new System.Collections.Generic.HashSet<object>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
        var arrivals = new System.Collections.Generic.List<double>();
        double time = 0;
        bool hold = false;
        var previous = default(PlayerCommand);
        for (long t = 0; t < 60 * 200 && world.Track.DistanceMeters < 2200; t++)
        {
            world.Hazards.GrantInvulnerability(1);
            var track = world.Track;
            // hop the gaps
            hold = world.Runner.State == RunnerState.Running && track.RoofAt(track.RunnerTrackX + track.Speed * 0.1 + 22) == null ? !hold
                : world.Runner.State == RunnerState.Airborne && hold && world.Runner.AirSeconds < 0.25f;
            var command = new PlayerCommand { Actions = hold ? ActionSet.Empty.With(GameAction.Jump) : ActionSet.Empty };
            session.Tick(new TickContext(t, Dt, new[] { new PlayerInput(new PlayerId(1), command, previous) }));
            previous = command;
            time += Dt;
            if (world.Runner.State == RunnerState.Dead)
                session.RequestFreeContinue();
            if (world.Boss != null)
                continue;
            foreach (var e in world.Hazards.Enemies)
                if (seen.Add(e) && e.Kind == EnemyKind.Rooftop && !e.IsRunning)
                    arrivals.Add(time + (e.X - track.RunnerTrackX) / track.Speed);
            foreach (var p in world.Hazards.Pylons)
                if (seen.Add(p) && !p.IsFalling && !p.IsHanging)
                    arrivals.Add(time + (p.X - track.RunnerTrackX) / track.Speed);
        }
        arrivals.Sort();
        int tight = 0;
        for (int i = 1; i < arrivals.Count; i++)
            if (arrivals[i] - arrivals[i - 1] < HazardField.HardArrivalSpacing * 0.8)
                tight++;
        Assert.True(arrivals.Count > 10, $"only {arrivals.Count} ground hazards");
        Assert.True(tight <= arrivals.Count / 10, $"{tight} of {arrivals.Count} came too close together");
    }
}

public class RescueWebTests
{
    [Fact]
    public void AWebFromDownInAGap_GetsHimBackOnTheNextRoof_ClimbingTheWallIfHeHasTo()
    {
        const float Dt = 1f / 60f;
        int rescued = 0, tries = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var track = new RooftopTrack(new DeterministicRandom(seed));
            Building prev = null, next = null;
            for (int guard = 0; guard < 200 && next == null; guard++)
            {
                var bs = track.Buildings;
                for (int i = 1; i < bs.Count; i++)
                    if (bs[i].StartColumn - bs[i - 1].EndColumn >= 6 && bs[i - 1].EndColumn * 32 > track.ScrollX + 300)
                    {
                        prev = bs[i - 1];
                        next = bs[i];
                        break;
                    }
                if (next == null)
                    track.Advance(0.5f);
            }
            if (next == null)
                continue;
            // two thirds of the way across, well below the next roof
            double x = prev.EndColumn * 32.0 + (next.StartColumn - prev.EndColumn) * 32.0 * 0.66;
            track.DriveScroll(x - RooftopTrack.RunnerX, track.CruiseSpeed);
            var runner = new Runner(track);
            var events = new EventQueue<GameEvent>();
            runner.DropOnto(next.TopRow * 32 + 90);
            tries++;
            for (long t = 0; t < 240; t++)
            {
                track.Advance(Dt);
                runner.Update(new RunnerInput(t == 0, t < 90), track, Dt, events, t);
                if (runner.State == RunnerState.Running)
                {
                    rescued++;
                    break;
                }
                if (runner.State == RunnerState.Dead)
                    break;
            }
        }
        Assert.True(tries > 5);
        Assert.Equal(tries, rescued);
    }

    [Fact]
    public void ASwing_NeverGoesAboveTheCeiling()
    {
        const float Dt = 1f / 60f;
        var track = new RooftopTrack(new DeterministicRandom(7));
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        float roof = runner.FeetY, highest = roof;
        bool down = false;
        int attach = -1;
        for (long t = 0; t < 200 && runner.State != RunnerState.Dead; t++)
        {
            bool want = t < 12 || (attach < 0 ? t > 14 && runner.VelocityY >= 0 : true);
            bool pressed = want && !down;
            down = want;
            track.Advance(Dt);
            runner.Update(new RunnerInput(pressed, want), track, Dt, events, t);
            if (attach < 0 && runner.State == RunnerState.Swinging)
                attach = (int)t;
            if (attach >= 0)
                highest = MathF.Min(highest, runner.FeetY);
            if (attach >= 0 && runner.State == RunnerState.Running)
                break;
        }
        Assert.True(highest >= Runner.SwingCeilingFeetY - 1, $"feet got to {highest}, above the ceiling");
    }
}

public class SwingConsistencyTests
{
    private const float Dt = 1f / 60f;

    /// <summary>Holds a web from (feetY, falling at vy, city at speed); returns (rise, ticks on the web, release speed)</summary>
    private static (float Rise, int Ticks, float Speed) FullSwing(float feetY, float vy, float speed)
    {
        var track = new RooftopTrack(new DeterministicRandom(7));
        track.DriveScroll(track.ScrollX, speed);
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        runner.DropOnto(feetY);
        typeof(Runner).GetProperty(nameof(Runner.VelocityY))!.SetValue(runner, vy);
        float start = 0, top = float.MaxValue, releaseSpeed = 0;
        int ticks = 0;
        for (long t = 0; t < 120; t++)
        {
            track.Advance(Dt);
            runner.Update(new RunnerInput(t == 0, true), track, Dt, events, t);
            if (t == 0)
                start = runner.FeetY;
            if (runner.State != RunnerState.Swinging)
            {
                releaseSpeed = track.Speed;
                break;
            }
            ticks++;
            top = MathF.Min(top, runner.FeetY);
        }
        return (start - top, ticks, releaseSpeed);
    }

    [Fact]
    public void TheSameSwing_EveryTime_HoweverFastHeWasFallingOrMoving()
    {
        var reference = FullSwing(200, 0, 395);
        foreach (float vy in new[] { -300f, 150f, 500f, 900f })
            foreach (float speed in new[] { 395f, 470f, 560f })
            {
                var swing = FullSwing(200, vy, speed);
                Assert.Equal(reference.Ticks, swing.Ticks);
                Assert.True(MathF.Abs(swing.Rise - reference.Rise) <= 1f, $"rise {swing.Rise} vs {reference.Rise} (vy {vy}, speed {speed})");
                Assert.True(MathF.Abs(swing.Speed - reference.Speed) <= 1f, $"end speed {swing.Speed} vs {reference.Speed}");
            }
    }

    [Fact]
    public void TheWeb_AlwaysSticksUpOffTheTopOfTheScreen()
    {
        var track = new RooftopTrack(new DeterministicRandom(7));
        var runner = new Runner(track);
        var events = new EventQueue<GameEvent>();
        runner.DropOnto(230);
        track.Advance(Dt);
        runner.Update(new RunnerInput(true, true), track, Dt, events, 0);
        Assert.Equal(RunnerState.Swinging, runner.State);
        Assert.True(runner.Anchor!.Value.Y < 0);
        Assert.Equal(Runner.WebAnchorAhead, (float)(runner.Anchor.Value.X - track.RunnerTrackX), 1);
    }
}

public class AerialPylonTests
{
    [Fact]
    public void EveryFloatingPylon_HasAWayPast()
    {
        int checkedCount = 0;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var track = new RooftopTrack(new DeterministicRandom(seed));
            var hazards = new HazardField(new DeterministicRandom(seed + 50));
            for (int i = 0; i < 40; i++)
            {
                track.Advance(0.25f);
                if (!hazards.TrySpawnAerialPylon(track, (i % 5) / 4f))
                    continue;
                var aerial = hazards.AerialPylons[^1];
                float roof = track.RoofAt(aerial.X)!.Value;
                bool runUnder = aerial.Bottom <= roof - HazardField.RunnerHeight - 30;
                // a jump goes JumpSpeed^2 / 2g up: well clear of the top
                float jumpHeight = Runner.JumpSpeed * Runner.JumpSpeed / (2 * Runner.Gravity);
                bool jumpOver = roof - aerial.Top <= jumpHeight - 10;
                Assert.True(runUnder || jumpOver, $"seed {seed}: bar {aerial.Segments} {(aerial.Vertical ? "up" : "flat")} from {roof - aerial.Bottom} to {roof - aerial.Top} over the roof");
                checkedCount++;
            }
        }
        Assert.True(checkedCount > 50, $"only {checkedCount} spawned");
    }

    [Fact]
    public void RunningIntoAFloatingPylon_EndsTheRun_ButRunningUnderAHighOneDoesnt()
    {
        var session = new GameSession(3);
        session.AddPlayer(new PlayerId(1));
        var world = session.World;
        world.Hazards.StartMeters = double.MaxValue;
        session.Tick(new TickContext(0, 1f / 60f, Array.Empty<PlayerInput>()));
        float roof = world.Runner.FeetY;
        double x = world.Track.RunnerTrackX + 150;
        // a high one over his head, then a hurdle he doesn't jump
        world.Hazards.AddAerial(new AerialPylon(x, roof - 100 - AerialPylon.Segment / 2, 1, true));
        for (long t = 1; t < 30; t++)
            session.Tick(new TickContext(t, 1f / 60f, Array.Empty<PlayerInput>()));
        Assert.NotEqual(RunnerState.Dead, world.Runner.State);
        world.Hazards.AddAerial(new AerialPylon(world.Track.RunnerTrackX + 120, roof - 20 - AerialPylon.Segment / 2, 1, true));
        for (long t = 30; t < 90 && world.Runner.State != RunnerState.Dead; t++)
            session.Tick(new TickContext(t, 1f / 60f, Array.Empty<PlayerInput>()));
        Assert.Equal(RunnerState.Dead, world.Runner.State);
        Assert.Equal(RunEndReason.HitPylon, world.Runner.EndReason);
    }
}

public class StackedPylonTests
{
    /// <summary>Runs at a pylon on a flat stretch and jumps in front of it, holding for holdTicks. True if he got past alive</summary>
    private static bool JumpPast(int stack, int holdTicks)
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var session = new GameSession(seed);
            session.AddPlayer(new PlayerId(1));
            var world = session.World;
            world.Hazards.StartMeters = double.MaxValue;
            session.Tick(new TickContext(0, 1f / 60f, Array.Empty<PlayerInput>()));
            float roof = world.Runner.FeetY;
            double x = world.Track.RunnerTrackX + 260;
            // needs a flat roof from here to well past the pylon
            bool flat = true;
            for (double probe = world.Track.RunnerTrackX; probe < x + 220; probe += 8)
                flat &= world.Track.RoofAt(probe) == roof;
            if (!flat)
                continue;
            world.Hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Stack = stack });
            var previous = default(PlayerCommand);
            int held = -1;
            for (long t = 1; t < 120 && world.Runner.State != RunnerState.Dead; t++)
            {
                double ahead = x - world.Track.RunnerTrackX;
                // (a taller stack needs an earlier jump, as well as a held one)
                if (held < 0 && ahead < (stack == 2 ? 140 : 95))
                    held = 0;
                bool jump = held >= 0 && held < holdTicks;
                if (held >= 0)
                    held++;
                var command = new PlayerCommand { Actions = jump ? ActionSet.Empty.With(GameAction.Jump) : ActionSet.Empty };
                session.Tick(new TickContext(t, 1f / 60f, new[] { new PlayerInput(new PlayerId(1), command, previous) }));
                previous = command;
                if (world.Track.RunnerTrackX > x + 60)
                    return world.Runner.State != RunnerState.Dead;
            }
            return false;
        }
        throw new InvalidOperationException("no flat stretch found");
    }

    [Fact]
    public void ATapJump_ClearsOnePylon_ButNotAStackOfTwo()
    {
        Assert.True(JumpPast(stack: 1, holdTicks: 30));
        Assert.False(JumpPast(stack: 2, holdTicks: 2));
    }

    [Fact]
    public void AHeldJump_ClearsAStackOfTwo()
    {
        Assert.True(JumpPast(stack: 2, holdTicks: 30));
    }
}

public class AerialPlatformTests
{
    [Fact]
    public void LandingOnAFlatFloatingPylon_IsSafe_AndHeRunsAlongIt()
    {
        var session = new GameSession(3);
        session.AddPlayer(new PlayerId(1));
        var world = session.World;
        world.Hazards.StartMeters = double.MaxValue;
        session.Tick(new TickContext(0, 1f / 60f, Array.Empty<PlayerInput>()));
        float roof = world.Runner.FeetY;
        // a long flat beam just under the top of a jump, right where he'll come down
        float beamTop = roof - 100;
        var beam = new AerialPylon(world.Track.RunnerTrackX + 290, beamTop + AerialPylon.Thickness / 2, 4, vertical: false);
        world.Hazards.AddAerial(beam);
        var previous = default(PlayerCommand);
        bool stoodOnIt = false;
        for (long t = 1; t < 120 && world.Runner.State != RunnerState.Dead; t++)
        {
            bool jump = t < 20;
            var command = new PlayerCommand { Actions = jump ? ActionSet.Empty.With(GameAction.Jump) : ActionSet.Empty };
            session.Tick(new TickContext(t, 1f / 60f, new[] { new PlayerInput(new PlayerId(1), command, previous) }));
            previous = command;
            stoodOnIt |= world.Runner.State == RunnerState.Running && MathF.Abs(world.Runner.FeetY - beam.Top) < 1;
        }
        Assert.NotEqual(RunnerState.Dead, world.Runner.State);
        Assert.True(stoodOnIt, "never stood on the beam");
    }

    [Fact]
    public void ThePumpkinMines_AreStillDeadlyOnTop()
    {
        var mine = new AerialPylon(0, 0, 1, vertical: true) { Skin = ObstacleSkin.PumpkinMine };
        Assert.False(mine.IsStandable);
        Assert.True(new AerialPylon(0, 0, 2, vertical: false).IsStandable);
    }
}
