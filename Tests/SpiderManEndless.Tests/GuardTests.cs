using System;
using System.Linq;
using CIS580.Simulation;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Tests;

/// <summary>The Oscorp guards' punch, and flyers turning to aim</summary>
public class GuardTests
{
    private static readonly PlayerId One = new(1);

    private static (GameSession session, SessionRunner runner) Start(Func<long, ActionSet> actionsOnTick)
    {
        var session = new GameSession(1);
        var runner = new SessionRunner(session);
        runner.AddPlayer(One, new DelegateCommandSource(tick => new PlayerCommand { Actions = actionsOnTick(tick) }));
        for (int i = 0; i < 3; i++)
            runner.Step();
        return (session, runner);
    }

    private static Enemy GuardAhead(GameSession session, float ahead)
    {
        var world = session.World;
        double x = world.Track.RunnerTrackX + ahead;
        var enemy = new Enemy(world.Hazards.NextId(), EnemyKind.Rooftop, false, x, world.Track.RoofAt(x).Value, 0)
        {
            IsPuncher = true,
        };
        world.Hazards.Add(enemy);
        return enemy;
    }

    [Fact]
    public void RunningIntoAGuard_GetsYouPunched_AfterAWarning()
    {
        var (session, runner) = Start(_ => default);
        var guard = GuardAhead(session, 320);

        for (int i = 0; i < 120 && session.World.Runner.State != RunnerState.Dead; i++)
            runner.Step();

        Assert.Equal(RunEndReason.Punched, session.World.Runner.EndReason);
        Assert.False(guard.IsKnocked);
        Assert.Contains(session.Events.Pending, e => e is SpiderSenseTriggered { Kind: ThreatKind.Puncher });
    }

    [Fact]
    public void AttackingAGuard_BeatsHisPunch()
    {
        var (session, runner) = Start(tick => tick >= 5 ? new ActionSet().With(GameAction.Attack) : default);
        var guard = GuardAhead(session, 45);

        for (int i = 0; i < 40; i++)
            runner.Step();

        Assert.True(guard.IsKnocked);
        Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
    }

    [Fact]
    public void JumpingWhenHeWindsUp_ClearsHisPunch_AndHeOnlyThrowsOne()
    {
        Enemy guard = null;
        bool jump = false;
        var (session, runner) = Start(_ => jump ? new ActionSet().With(GameAction.Jump) : default);
        guard = GuardAhead(session, 320);

        int punches = 0;
        bool was = false;
        for (int i = 0; i < 120 && session.World.Runner.State != RunnerState.Dead; i++)
        {
            runner.Step();
            if (guard.IsPunching && !was)
            {
                punches++;
                jump = true;          // the spider sense went off: jump
            }
            was = guard.IsPunching;
        }

        Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
        Assert.Equal(1, punches);
    }

    [Fact]
    public void ComingAtAPunchingGuardThroughTheAir_IsAKick()
    {
        // jump just as he winds up: his fist only lands on someone running along the roof
        bool jump = false;
        var (session, runner) = Start(_ => jump ? new ActionSet().With(GameAction.Jump) : default);
        var guard = GuardAhead(session, 320);
        for (int i = 0; i < 150 && session.World.Runner.State != RunnerState.Dead && !guard.IsKnocked; i++)
        {
            runner.Step();
            // jump late, once his fist is nearly out, so he comes down into him
            if (guard.IsPunching && guard.PunchSeconds >= guard.PunchWindup * 0.6f)
                jump = true;
        }
        Assert.NotEqual(RunnerState.Dead, session.World.Runner.State);
    }

    [Fact]
    public void AFlyerTippedDown_ShootsFromLowerDown()
    {
        var flyer = new Enemy(1, EnemyKind.Flyer, true, 500, 200, 0);
        var level = flyer.Muzzle;
        flyer.AimRotation = -0.6f;          // gun tipped down toward him
        var tipped = flyer.Muzzle;

        Assert.True(tipped.Y > level.Y, $"{tipped.Y} vs {level.Y}");
        // still about as far from his middle as before
        float Distance((double X, float Y) m) => MathF.Sqrt(MathF.Pow((float)(m.X - 500), 2) + MathF.Pow(m.Y - (200 + Enemy.FlyerPivotY), 2));
        Assert.Equal(Distance(level), Distance(tipped), 2);
    }
}
