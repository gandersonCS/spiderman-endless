using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>Where a boss fight is up to</summary>
public enum BossMode
{
    /// <summary>Coming in from the right (can't be hit yet)</summary>
    Entering,
    /// <summary>Fighting: picking moves and doing them</summary>
    Fighting,
    /// <summary>Reeling from a hit for a moment</summary>
    Hurt,
    /// <summary>Changing phase (can't be hit): Electro charges the floor, Doc Ock launches the missile</summary>
    PhaseChange,
    /// <summary>Beaten: going down</summary>
    Defeated,
    /// <summary>Gone: the fight's over</summary>
    Gone,
}

/// <summary>A boss's moves (each boss uses his own; see <see cref="BossFight"/>)</summary>
public enum BossMove
{
    None,
    /// <summary>Comes in close: he can be hit, and touching him is deadly</summary>
    Approach,
    // Green Goblin
    PumpkinBomb, FingerZap, GliderDive,
    // Rhino
    LightDash, HeavyRush,
    // Sandman
    Sandball, SandPunch, SandWall, SandRise,
    // Electro
    BoltShot, CallPylons, LightningWall,
    // Venom
    SwingIn, Pounce, GooBlast, CallSymbiotes, SymbiotePods, SymbioteWall, GooDash,
    // Doctor Octopus
    SpikeBall, TentacleLunge, LaunchGuards, MiniMissiles, TentacleGatling,
}

/// <summary>What the boss looks like he's doing (the view picks his animation from this)</summary>
public enum BossPose
{
    Idle, Move, Windup, Attack, Throw, Charge, ArmsUp, Dive, Hurt, Down, Extended, Swing, Crouch, Leap, Blob,
    Spread, Energy, Taunt,
}

/// <summary>Something a boss threw or shot</summary>
public enum BossShotKind
{
    /// <summary>Green Goblin's finger zap</summary>
    Zap,
    /// <summary>Electro's yellow bolt</summary>
    Bolt,
    /// <summary>Sandman's ball of sand (arcs down)</summary>
    Sandball,
    /// <summary>Venom's goo web blast</summary>
    Goo,
    /// <summary>Doc Ock's spiked ball: lands, then rolls along the roof at you</summary>
    SpikeBall,
    /// <summary>Doc Ock's mini missile (on the big missile): steers toward your height</summary>
    Missile,
}

/// <summary>A boss's projectile. Position is track space, velocity is relative to the screen</summary>
public sealed class BossShot
{
    internal BossShot(BossShotKind kind, double x, float y, float vx, float vy, float radius, float gravity = 0)
    {
        Kind = kind;
        X = x;
        Y = y;
        VelocityX = vx;
        VelocityY = vy;
        Radius = radius;
        Gravity = gravity;
    }

    public BossShotKind Kind { get; }
    public double X { get; internal set; }
    public float Y { get; internal set; }
    public float VelocityX { get; internal set; }
    public float VelocityY { get; internal set; }
    public float Radius { get; }
    public float Gravity { get; internal set; }
    public float Age { get; internal set; }

    /// <summary>True once a spiked ball has landed and is rolling along the roof</summary>
    public bool IsRolling { get; internal set; }
}

/// <summary>A wall the boss puts up from the roof to the top of the screen: punch through it (any attack)</summary>
public sealed class BossWall
{
    /// <summary>How thick a wall is</summary>
    public const float Thickness = 52f;

    /// <summary>How long it takes to rise up out of the roof</summary>
    public const float RiseSeconds = 0.35f;

    internal BossWall(bool symbiote, double x, float floor)
    {
        IsSymbiote = symbiote;
        X = x;
        Floor = floor;
    }

    /// <summary>True for Venom's symbiote wall, false for Sandman's sand</summary>
    public bool IsSymbiote { get; }

    /// <summary>Track x of its left side</summary>
    public double X { get; }

    /// <summary>The roof it stands on</summary>
    public float Floor { get; }

    public float Age { get; internal set; }

    /// <summary>0 while it's coming up out of the roof, 1 once it's all the way up</summary>
    public float Risen => Math.Clamp(Age / RiseSeconds, 0f, 1f);

    /// <summary>Its top (it rises from the roof to the top of the screen)</summary>
    public float Top => Floor - (Floor + 40) * Risen;

    public bool IsBroken { get; internal set; }

    /// <summary>Seconds since it was punched through (the view bursts it apart)</summary>
    public float BrokenSeconds { get; internal set; }

    public HitBox Box => new(X, Top, X + Thickness, Floor);
}

/// <summary>What a boss strikes out with along a line</summary>
public enum BossStrikeKind
{
    /// <summary>One of Doc Ock's tentacles</summary>
    Tentacle,
    /// <summary>Sandman's fist, turned to a long club of sand along the ground</summary>
    SandFist,
    /// <summary>Venom's punch</summary>
    Punch,
}

/// <summary>
/// A strike out from the boss toward him along a line: it shows where it'll go first (the warning),
/// shoots out, holds, and pulls back. Deadly from when it shoots out until it's pulled back. Screen
/// space (the boss doesn't move with the city, so neither does his reach)
/// </summary>
public sealed class BossStrike
{
    internal BossStrike(BossStrikeKind kind, float fromX, float toX, float y, float halfHeight, float warn,
        float extend, float hold, float retract)
    {
        Kind = kind;
        FromX = fromX;
        ToX = toX;
        Y = y;
        HalfHeight = halfHeight;
        WarnSeconds = warn;
        ExtendSeconds = extend;
        HoldSeconds = hold;
        RetractSeconds = retract;
    }

    public BossStrikeKind Kind { get; }

    /// <summary>Screen x it comes out from (the boss)</summary>
    public float FromX { get; internal set; }

    /// <summary>Screen x its tip reaches</summary>
    public float ToX { get; }

    /// <summary>Height of its line</summary>
    public float Y { get; }
    public float HalfHeight { get; }
    public float WarnSeconds { get; }
    public float ExtendSeconds { get; }
    public float HoldSeconds { get; }
    public float RetractSeconds { get; }
    public float Age { get; internal set; }

    /// <summary>0 while warning, out to 1, holding at 1, then back to 0</summary>
    public float Extension
    {
        get
        {
            float t = Age - WarnSeconds;
            if (t < 0)
                return 0;
            if (t < ExtendSeconds)
                return t / ExtendSeconds;
            t -= ExtendSeconds;
            if (t < HoldSeconds)
                return 1;
            t -= HoldSeconds;
            return Math.Clamp(1 - t / RetractSeconds, 0f, 1f);
        }
    }

    public bool IsWarning => Age < WarnSeconds;
    public bool IsOver => Age >= WarnSeconds + ExtendSeconds + HoldSeconds + RetractSeconds;

    /// <summary>Screen x of its tip right now</summary>
    public float TipX => FromX + (ToX - FromX) * Extension;

    /// <summary>Deadly once it's out (until it's mostly pulled back)</summary>
    public bool IsDeadly => !IsWarning && Extension > 0.15f;

    public HitBox BoxOn(RooftopTrack track)
        => new(track.ScrollX + TipX, Y - HalfHeight, track.ScrollX + FromX, Y + HalfHeight);
}

/// <summary>
/// A boss fight: the boss, his moves and everything he throws, his health and phases, and how he's
/// hit. Made by the <see cref="World"/> when a boss comes in (see <see cref="StageDirector.StageBoss"/>)
/// </summary>
/// <remarks>
/// <para>
/// The boss keeps pace with Spider-Man: his position is in screen space (<see cref="X"/>), so he
/// stays on screen while the city scrolls. Spider-Man can't move sideways, so each boss comes in close
/// now and then (and passes under or over him) to be hit, and attacks from further back.
/// </para>
/// <para>
/// He's hit like the task force (see <see cref="HazardField"/>): any attack that reaches him, or
/// landing on his head. Ground bosses can be jabbed, flying ones need a kick (jump up into them, or
/// a swing kick). Rhino is the exception: his hide only gives from above (land on him, or dive kick
/// him) and not at all while he's rushing hard. Touching a boss without hitting him ends the run.
/// After each hit he reels and can't be hit again for a moment, so one hit is one hit.
/// </para>
/// <para>
/// His health (<see cref="MaxHits"/>) comes from the run's difficulty when he shows up, and his
/// phase from how much of it is gone (see <see cref="Bosses.PhaseFor"/>).
/// </para>
/// </remarks>
public sealed class BossFight
{
    // ---- timing ----

    /// <summary>How long he takes to come in</summary>
    public const float EnterSeconds = 1.6f;

    /// <summary>How long he reels after a hit</summary>
    public const float HurtSeconds = 0.45f;

    /// <summary>After a hit he can't be hit (or touched) again for this long</summary>
    public const float HitCooldownSeconds = 0.9f;

    /// <summary>...and Spider-Man is invulnerable to his stuff for this long</summary>
    public const float RunnerSafeAfterHitSeconds = 0.6f;

    /// <summary>A phase change takes this long (Electro's floor warning, Doc Ock's launch take longer)</summary>
    public const float PhaseChangeSeconds = 1.4f;

    /// <summary>How long Electro's floor warns before it goes live</summary>
    public const float FloorWarnSeconds = 1.8f;

    /// <summary>How long Doc Ock's missile launch takes (it's in the sky halfway through)</summary>
    public const float LaunchSeconds = 2.8f;

    /// <summary>How long he takes to go down when he's beaten (then the fight ends)</summary>
    public const float DefeatSeconds = 2.2f;

    /// <summary>Coming down on him from this little below the top of his hurt box counts as landing on him</summary>
    public const float StompReach = 28f;

    /// <summary>Up close, his body stops this far in front of Spider-Man's</summary>
    public const float CloseGap = 30f;

    /// <summary>Where he comes in from (screen x)</summary>
    public const float EnterFromX = 940f;

    /// <summary>Essence a beaten boss bursts into: this much, plus <see cref="EssencePerHit"/> for each hit he could take</summary>
    public const int BaseEssence = 100;
    public const int EssencePerHit = 15;

    private readonly DeterministicRandom _random;
    private readonly List<BossShot> _shots = new();
    private readonly List<BossWall> _walls = new();
    private readonly List<BossStrike> _strikes = new();

    public BossFight(BossId id, int maxHits, float difficulty, DeterministicRandom random, RooftopTrack track)
    {
        Info = Bosses.InfoFor(id);
        MaxHits = Math.Max(1, maxHits);
        Difficulty = Math.Clamp(difficulty, 0f, 1f);
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _floor = track.GroundYAt(track.RunnerTrackX);
        X = EnterFromX;
        Y = HomeY;
        Mode = BossMode.Entering;
        _lastScroll = track.ScrollX;
    }

    public BossInfo Info { get; }
    public BossId Id => Info.Id;

    /// <summary>His health, in hits</summary>
    public int MaxHits { get; }
    public int HitsTaken { get; private set; }
    public int HitsLeft => MaxHits - HitsTaken;

    /// <summary>The run's difficulty when he showed up (his moves come faster the higher it is)</summary>
    public float Difficulty { get; }

    /// <summary>1 to <see cref="BossInfo.Phases"/></summary>
    public int Phase { get; private set; } = 1;

    public BossMode Mode { get; private set; }

    /// <summary>Seconds in the current mode</summary>
    public float ModeSeconds { get; private set; }

    public BossMove Move { get; private set; }

    /// <summary>Seconds into the current move</summary>
    public float MoveSeconds { get; private set; }

    public BossPose Pose { get; private set; } = BossPose.Move;

    /// <summary>Screen x of his middle</summary>
    public float X { get; private set; }

    /// <summary>Y of his feet</summary>
    public float Y { get; private set; }

    /// <summary>True while hits just bounce off (Rhino rushing, Venom as a blob)</summary>
    public bool Armored { get; private set; }

    /// <summary>True while Doc Ock is off in the background (his second phase): out of reach, can't be touched</summary>
    public bool InBackground { get; private set; }

    /// <summary>True once Doc Ock's missile has launched: the fight's in the sky, on top of it</summary>
    public bool SkyArena { get; private set; }

    /// <summary>Seconds since he was last hit (the face on the health bar winces for a moment)</summary>
    public float SinceHit { get; private set; } = 99f;

    /// <summary>True when the fight's over and the world should end it</summary>
    public bool IsOver => Mode == BossMode.Gone;

    public IReadOnlyList<BossShot> Shots => _shots;
    public IReadOnlyList<BossWall> Walls => _walls;
    public IReadOnlyList<BossStrike> Strikes => _strikes;

    private float _floor;
    private double _lastScroll;
    private float _cooldown;
    private float _hitCooldown;
    private long _lastHitAttack = -1;
    private long _lastBlockedAttack = -1;
    private int _sinceOpening;
    private BossMove _lastMove;
    private int _step;
    private float _fromX, _fromY;
    private float _laneY;
    private bool _flag;

    /// <summary>The roof the fight is on</summary>
    public float Floor => _floor;

    /// <summary>Where he hangs back between moves (screen x)</summary>
    public float HomeX => Id switch
    {
        BossId.Rhino => 540,
        BossId.Sandman => 570,
        BossId.DocOck => InBackground ? 640 : 590,
        BossId.Venom => 620,
        _ => 600,
    };

    /// <summary>Feet height where he hangs back</summary>
    public float HomeY => Id switch
    {
        BossId.GreenGoblin => _floor - 150,
        BossId.Electro => Phase >= 2 ? _floor - 190 : _floor - 160,
        BossId.Venom => _floor - 150,
        _ => _floor,
    };

    /// <summary>Screen x of his middle when he's come in close (his body just out of Spider-Man's reach to touch, in reach to hit)</summary>
    public float CloseX => RooftopTrack.RunnerX + HazardField.LethalHalfWidth + CloseGap + Info.HalfWidth;

    /// <summary>His hurt box (touch it and it's the end, hit it and he takes a hit)</summary>
    public HitBox HurtBoxOn(RooftopTrack track)
    {
        double x = track.ScrollX + X;
        float height = Info.Height, half = Info.HalfWidth;
        if (Pose == BossPose.Blob)
            return HitBox.Around(x, Y - 40, 40, 40);
        if (Id == BossId.Rhino && Pose == BossPose.Move)
            height = 100;
        return HitBox.Standing(x, Y, half, height);
    }

    // ================================================================================
    // update
    // ================================================================================

    /// <summary>Moves the fight along one tick (after the hazards update)</summary>
    internal void Update(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick, float dt)
    {
        double scrollDelta = track.ScrollX - _lastScroll;
        _lastScroll = track.ScrollX;
        if (track.RoofAt(track.ScrollX + Math.Clamp(X, 0, World.Width)) is float roof && !SkyArena)
            _floor = roof;

        ModeSeconds += dt;
        SinceHit += dt;
        _hitCooldown = MathF.Max(0, _hitCooldown - dt);

        switch (Mode)
        {
            case BossMode.Entering:
            {
                Pose = BossPose.Move;
                float t = Math.Clamp(ModeSeconds / EnterSeconds, 0f, 1f);
                float ease = 1 - (1 - t) * (1 - t);
                X = EnterFromX + (HomeX - EnterFromX) * ease;
                Y = Info.Flies ? HomeY - 120 * (1 - ease) : HomeY;
                if (t >= 1)
                {
                    SetMode(BossMode.Fighting);
                    _cooldown = 0.6f;
                    Pose = BossPose.Taunt;
                }
                break;
            }
            case BossMode.Fighting:
                if (Move == BossMove.None)
                {
                    Settle(dt);
                    _cooldown -= dt;
                    if (_cooldown <= 0 && runner.State != RunnerState.Dead)
                        StartMove(PickMove(), track, runner, events, tick);
                }
                else
                {
                    MoveSeconds += dt;
                    UpdateMove(track, runner, hazards, events, tick, dt);
                }
                break;
            case BossMode.Hurt:
                Pose = BossPose.Hurt;
                X += 140 * dt * MathF.Max(0, 1 - ModeSeconds / HurtSeconds);
                if (!Info.Flies)
                    Y += (_floor - Y) * (1 - MathF.Exp(-12 * dt));
                if (ModeSeconds >= HurtSeconds)
                {
                    SetMode(BossMode.Fighting);
                    _cooldown = 0.5f;
                }
                break;
            case BossMode.PhaseChange:
                UpdatePhaseChange(track, runner, hazards, events, tick, dt);
                break;
            case BossMode.Defeated:
                Pose = BossPose.Down;
                X += 60 * dt;
                Y = MathF.Min(_floor, Y + 420 * dt * MathF.Min(1, ModeSeconds * 2));
                if (ModeSeconds >= DefeatSeconds)
                    SetMode(BossMode.Gone);
                break;
        }

        UpdateShots(track, runner, hazards, dt, scrollDelta);
        UpdateStrikes(track, runner, hazards, dt);
        UpdateWalls(track, runner, hazards, events, tick, dt);
        if (Mode == BossMode.Fighting)
            CheckBody(track, runner, hazards, essence, events, tick);
    }

    private void SetMode(BossMode mode)
    {
        Mode = mode;
        ModeSeconds = 0;
        if (mode != BossMode.Fighting)
        {
            Move = BossMove.None;
            MoveSeconds = 0;
        }
    }

    /// <summary>Drifts back to where he hangs out between moves (coming back in from the right if he's gone off the left)</summary>
    private void Settle(float dt)
    {
        if (X < -120)
            X = EnterFromX;
        float rate = 1 - MathF.Exp(-4f * dt);
        float dx = HomeX - X;
        // on foot he walks there, at most so fast
        float step = dx * rate;
        if (!Info.Flies)
            step = Math.Clamp(step, -320 * dt, 320 * dt);
        X += step;
        Y += (HomeY - Y) * rate;
        bool there = MathF.Abs(dx) < 6;
        Pose = InBackground ? BossPose.Idle : there ? BossPose.Idle : BossPose.Move;
        if (Id == BossId.Electro && Phase >= 2)
            Pose = BossPose.Energy;
        Armored = false;
        // a little bob in the air
        if (Info.Flies && there)
            Y = HomeY + 6 * MathF.Sin(ModeSeconds * 2.6f);
    }

    /// <summary>A move takes about this long to come after the last, less the harder it is</summary>
    private float NextCooldown()
        => (1.25f - 0.6f * Difficulty) * (1f - 0.12f * (Phase - 1)) * _random.NextFloat(0.8f, 1.2f);

    // ================================================================================
    // picking moves
    // ================================================================================

    /// <summary>The moves where he comes in close enough to be hit</summary>
    private static bool IsOpening(BossMove move) => move is BossMove.Approach or BossMove.GliderDive
        or BossMove.LightDash or BossMove.SandPunch or BossMove.SandRise or BossMove.SwingIn or BossMove.Pounce;

    private (BossMove Move, float Weight)[] MovesNow() => (Id, Phase) switch
    {
        (BossId.GreenGoblin, 1) => new[] { (BossMove.PumpkinBomb, 3f), (BossMove.FingerZap, 3f), (BossMove.Approach, 2f) },
        (BossId.GreenGoblin, _) => new[] { (BossMove.PumpkinBomb, 3f), (BossMove.GliderDive, 3f), (BossMove.FingerZap, 1.5f),
            (BossMove.Approach, 1f) },
        (BossId.Rhino, _) => new[] { (BossMove.LightDash, 3f), (BossMove.HeavyRush, 2f) },
        (BossId.Sandman, _) => new[] { (BossMove.Sandball, 3f), (BossMove.SandPunch, 3f), (BossMove.SandWall, 2f),
            (BossMove.SandRise, 2f) },
        (BossId.Electro, 1) => new[] { (BossMove.BoltShot, 3f), (BossMove.CallPylons, 2f), (BossMove.Approach, 2f) },
        (BossId.Electro, _) => new[] { (BossMove.LightningWall, 3f), (BossMove.BoltShot, 2f), (BossMove.Approach, 2f) },
        (BossId.Venom, 1) => new[] { (BossMove.SwingIn, 3f), (BossMove.Pounce, 2f) },
        (BossId.Venom, 2) => new[] { (BossMove.GooBlast, 3f), (BossMove.SwingIn, 2.5f), (BossMove.Pounce, 1.5f) },
        (BossId.Venom, _) => new[] { (BossMove.GooDash, 2.5f), (BossMove.CallSymbiotes, 1.5f), (BossMove.SymbiotePods, 1.5f),
            (BossMove.SymbioteWall, 1.5f), (BossMove.GooBlast, 1.5f), (BossMove.SwingIn, 1.5f), (BossMove.Pounce, 1f) },
        (BossId.DocOck, 1) => new[] { (BossMove.SpikeBall, 3f), (BossMove.TentacleLunge, 3f), (BossMove.Approach, 2f) },
        (BossId.DocOck, 2) => new[] { (BossMove.LaunchGuards, 3f), (BossMove.TentacleLunge, 3f), (BossMove.Approach, 2f) },
        (BossId.DocOck, _) => new[] { (BossMove.MiniMissiles, 3f), (BossMove.TentacleGatling, 2.5f),
            (BossMove.TentacleLunge, 1.5f), (BossMove.Approach, 2f) },
        _ => new[] { (BossMove.Approach, 1f) },
    };

    /// <summary>
    /// Picks his next move: never the same one twice in a row, and never more than two moves
    /// without coming in close (so there's always a chance to hit him soon)
    /// </summary>
    internal BossMove PickMove()
    {
        var moves = MovesNow();
        if (_sinceOpening >= 2)
        {
            var openings = Array.FindAll(moves, m => IsOpening(m.Move));
            if (openings.Length > 0)
                moves = openings;
        }
        float total = 0;
        foreach (var (move, weight) in moves)
            total += move == _lastMove && moves.Length > 1 ? 0 : weight;
        float roll = _random.NextFloat() * total;
        foreach (var (move, weight) in moves)
        {
            if (move == _lastMove && moves.Length > 1)
                continue;
            roll -= weight;
            if (roll < 0)
                return move;
        }
        return moves[^1].Move;
    }

    private void StartMove(BossMove move, RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick)
    {
        Move = move;
        MoveSeconds = 0;
        _lastMove = move;
        _sinceOpening = IsOpening(move) ? 0 : _sinceOpening + 1;
        _step = 0;
        _flag = false;
        _fromX = X;
        _fromY = Y;
        _laneY = _random.Chance(0.5f) ? LowLane : HighLane;
        // Doc Ock in the background steps forward into the fight to come in close
        if (move == BossMove.Approach)
            InBackground = false;
        events.Raise(new BossAttacked(tick, Id, move, track.ScrollX + X, Y - Info.Height / 2));
    }

    private void EndMove()
    {
        Move = BossMove.None;
        MoveSeconds = 0;
        Armored = false;
        _cooldown = NextCooldown();
    }

    /// <summary>A line at his chest while he runs (jump it)</summary>
    private float LowLane => _floor - 24;

    /// <summary>A line a jump would run into (stay down for it)</summary>
    private float HighLane => _floor - 92;

    private float Lerp(float easy, float hard) => easy + (hard - easy) * Difficulty;

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Glides from where the move started to (x, y) over the move's first <paramref name="seconds"/></summary>
    private void GlideTo(float x, float y, float from, float seconds)
    {
        float t = Smooth((MoveSeconds - from) / seconds);
        X = _fromX + (x - _fromX) * t;
        Y = _fromY + (y - _fromY) * t;
    }

    /// <summary>Starts a glide from where he is now (for the next stretch of a move)</summary>
    private void MarkFrom()
    {
        _fromX = X;
        _fromY = Y;
    }

    // ================================================================================
    // the moves
    // ================================================================================

    private void UpdateMove(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick,
        float dt)
    {
        float t = MoveSeconds;
        switch (Move)
        {
            // ---- shared: come in close, open to a hit ----
            case BossMove.Approach:
            {
                float closeY = Info.Flies ? ApproachY() : _floor;
                float hold = Lerp(1.7f, 1.2f);
                if (t < 0.7f)
                {
                    GlideTo(CloseX, closeY, 0, 0.7f);
                    Pose = BossPose.Move;
                }
                else if (t < 0.7f + hold)
                {
                    X = CloseX;
                    Y = closeY + (Info.Flies ? 5 * MathF.Sin(t * 5) : 0);
                    Pose = Id == BossId.Electro && Phase >= 2 ? BossPose.Energy : BossPose.Taunt;
                }
                else
                {
                    if (Id == BossId.DocOck && Phase == 2)
                        InBackground = true;
                    EndMove();
                }
                break;
            }

            // ---- Green Goblin ----
            case BossMove.PumpkinBomb:
                Pose = BossPose.Throw;
                if (t >= 0.35f && _step == 0)
                {
                    _step = 1;
                    double x = track.ScrollX + X - 40;
                    float warn = Lerp(0.85f, 0.6f);
                    float speed = Lerp(620f, 800f);
                    hazards.SpawnBossPumpkin(x, LowLane - 4, speed, warn);
                    // more of them in his second phase: one up high too, so it's a little hop between them
                    if (Phase >= 2)
                        hazards.SpawnBossPumpkin(x + 30, _floor - 150, speed, warn);
                }
                if (t >= 0.75f)
                    EndMove();
                break;

            case BossMove.FingerZap:
            {
                Pose = BossPose.Charge;
                float warn = Lerp(0.6f, 0.42f);
                int shots = Phase >= 2 ? 3 : 2;
                if (t >= warn + _step * 0.28f && _step < shots)
                {
                    _step++;
                    FireAt(track, runner, BossShotKind.Zap, X - 40, Y - 70, Lerp(470f, 600f), 7f);
                }
                if (t >= warn + shots * 0.28f + 0.25f)
                    EndMove();
                break;
            }

            case BossMove.GliderDive:
            {
                // rise up, then dive down and skim along the roof, right through where he is: hit
                // him as he comes, or jump over him
                const float rise = 0.5f, down = 0.42f, skim = 0.8f;
                if (t < rise)
                {
                    Pose = BossPose.Windup;
                    GlideTo(650, _floor - 255, 0, rise);
                }
                else if (t < rise + down)
                {
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    Pose = BossPose.Dive;
                    float k = (t - rise) / down;
                    X = _fromX + (340 - _fromX) * k;
                    Y = _fromY + (_floor - 4 - _fromY) * (k * k);
                }
                else if (t < rise + down + skim)
                {
                    Pose = BossPose.Dive;
                    X = 340 - (340 + 240) * ((t - rise - down) / skim);
                    Y = _floor - 4;
                }
                else
                {
                    X = EnterFromX;
                    Y = HomeY;
                    EndMove();
                }
                break;
            }

            // ---- Rhino ----
            case BossMove.LightDash:
            case BossMove.HeavyRush:
            {
                bool heavy = Move == BossMove.HeavyRush;
                float windup = heavy ? Lerp(1.0f, 0.8f) : Lerp(0.65f, 0.5f);
                Armored = heavy;
                if (t < windup)
                {
                    Pose = BossPose.Windup;
                    Y = _floor;
                }
                else
                {
                    Pose = BossPose.Move;
                    float speed = heavy ? Lerp(780f, 900f) : Lerp(420f, 540f);
                    X -= speed * dt;
                    Y = _floor;
                    if (X < -180)
                    {
                        X = EnterFromX;
                        EndMove();
                    }
                }
                break;
            }

            // ---- Sandman ----
            case BossMove.Sandball:
            {
                Pose = BossPose.Throw;
                int balls = Difficulty > 0.4f ? 2 : 1;
                if (t >= 0.4f + _step * 0.55f && _step < balls)
                {
                    _step++;
                    float lane = _step == 1 ? _laneY : (_laneY == LowLane ? HighLane : LowLane);
                    Lob(track, BossShotKind.Sandball, X - 30, Y - 95, RooftopTrack.RunnerX + 10, lane,
                        Lerp(0.9f, 0.7f), 700f, 13f);
                }
                if (t >= 0.4f + balls * 0.55f + 0.2f)
                    EndMove();
                break;
            }

            case BossMove.SandPunch:
            {
                // walks up, winds up, and his fist shoots out along the roof as a club of sand: jump it.
                // Then he's open for a moment
                const float walk = 0.6f;
                float windup = Lerp(0.55f, 0.4f);
                if (t < walk)
                {
                    Pose = BossPose.Move;
                    GlideTo(CloseX, _floor, 0, walk);
                }
                else if (t < walk + windup)
                {
                    Pose = BossPose.Windup;
                }
                else if (_step == 0)
                {
                    _step = 1;
                    _strikes.Add(new BossStrike(BossStrikeKind.SandFist, X - Info.HalfWidth, RooftopTrack.RunnerX - 90,
                        _floor - 22, 18, 0, 0.14f, 0.3f, 0.25f));
                }
                else
                {
                    Pose = t < walk + windup + 0.7f ? BossPose.Attack : BossPose.Taunt;
                    if (t >= walk + windup + 0.7f + Lerp(1.1f, 0.8f))
                        EndMove();
                }
                break;
            }

            case BossMove.SandWall:
                Pose = BossPose.ArmsUp;
                if (t >= 0.55f && _step == 0)
                {
                    _step = 1;
                    double x = track.ScrollX + World.Width - 80;
                    _walls.Add(new BossWall(false, x, track.RoofAt(x) ?? _floor));
                    events.Raise(new BossWallRaised(tick, x));
                }
                if (t >= 0.95f)
                    EndMove();
                break;

            case BossMove.SandRise:
            {
                // up on a column of sand to swing height, throwing down at him: kick him up there
                const float walk = 0.5f, rise = 0.7f, sink = 0.6f;
                float hold = Lerp(2.2f, 1.7f);
                if (t < walk)
                {
                    Pose = BossPose.Move;
                    GlideTo(CloseX + 4, _floor, 0, walk);
                }
                else if (t < walk + rise)
                {
                    Pose = BossPose.Extended;
                    Y = _floor - 205 * Smooth((t - walk) / rise);
                }
                else if (t < walk + rise + hold)
                {
                    Pose = BossPose.Extended;
                    Y = _floor - 205 + 4 * MathF.Sin(t * 4);
                    if (_step == 0 && t >= walk + rise + hold * 0.4f)
                    {
                        _step = 1;
                        FireAt(track, runner, BossShotKind.Sandball, X - 20, Y - 60, Lerp(380f, 480f), 12f);
                    }
                }
                else if (t < walk + rise + hold + sink)
                {
                    Pose = BossPose.Extended;
                    Y = _floor - 205 * (1 - Smooth((t - walk - rise - hold) / sink));
                }
                else
                {
                    Y = _floor;
                    EndMove();
                }
                break;
            }

            // ---- Electro ----
            case BossMove.BoltShot:
            {
                Pose = _step == 0 ? BossPose.Charge : BossPose.Attack;
                float warn = Lerp(0.6f, 0.42f);
                int shots = Phase >= 2 ? 2 : 1;
                if (t >= warn + _step * 0.35f && _step < shots)
                {
                    _step++;
                    FireAt(track, runner, BossShotKind.Bolt, X - 30, Y - 72, Lerp(560f, 700f), 8f);
                }
                if (t >= warn + shots * 0.35f + 0.25f)
                    EndMove();
                break;
            }

            case BossMove.CallPylons:
                Pose = BossPose.ArmsUp;
                if (t >= 0.6f && _step == 0)
                {
                    _step = 1;
                    float fall = Lerp(1.1f, 0.9f);
                    double first = track.RunnerTrackX + MathF.Max(1, track.Speed) * (fall + HazardField.PylonLandsAheadSeconds);
                    foreach (double x in new[] { first, first + 260 })
                    {
                        if (track.RoofAt(x) is float pylonRoof)
                            hazards.SpawnBossPylon(x, pylonRoof, fall);
                    }
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.LightningWall:
            {
                // a wall of lightning across the screen with one gap in it: get to the gap (Flappy Bird)
                Pose = BossPose.ArmsUp;
                float warn = Lerp(1.3f, 1.0f);
                if (_step == 0)
                {
                    _step = 1;
                    float chest = runner.FeetY - HazardField.RunnerHeight / 2;
                    float gap;
                    int tries = 0;
                    do
                    {
                        gap = _random.NextFloat(110, _floor - 100);
                    } while (MathF.Abs(gap - chest) < 90 && ++tries < 8);
                    const float halfGap = 66;
                    for (float y = 34; y < _floor - 6; y += 28)
                    {
                        if (MathF.Abs(y - gap) > halfGap)
                            hazards.SpawnBossBeam(y, warn);
                    }
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Beam));
                }
                if (t >= warn + Beam.FireSeconds + 0.3f)
                    EndMove();
                break;
            }

            // ---- Venom ----
            case BossMove.SwingIn:
            {
                // swings down on a web, lands in front of him and throws a punch (jump it, or hit him
                // first), then leaps back up
                float windup = Lerp(0.4f, 0.3f);
                const float swing = 0.6f, open = 0.35f, leap = 0.6f;
                if (t < windup)
                    Pose = BossPose.Crouch;
                else if (t < windup + swing)
                {
                    Pose = BossPose.Swing;
                    float k = Smooth((t - windup) / swing);
                    // a pendulum dip down from the perch to the roof in front of him
                    X = _fromX + (CloseX - _fromX) * k;
                    Y = _fromY + (_floor - _fromY) * MathF.Sin(k * MathF.PI / 2);
                }
                else if (t < windup + swing + open)
                {
                    X = CloseX;
                    Y = _floor;
                    Pose = BossPose.Windup;
                }
                else if (_step == 0)
                {
                    _step = 1;
                    _strikes.Add(new BossStrike(BossStrikeKind.Punch, X - Info.HalfWidth, RooftopTrack.RunnerX - 30,
                        _floor - 40, 22, 0, 0.1f, 0.2f, 0.15f));
                    Pose = BossPose.Attack;
                }
                else if (t < windup + swing + open + 0.45f)
                    Pose = BossPose.Attack;
                else if (t < windup + swing + open + 0.45f + leap)
                {
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    Pose = BossPose.Leap;
                    float k = (t - windup - swing - open - 0.45f) / leap;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * k - 120 * MathF.Sin(k * MathF.PI);
                }
                else
                    EndMove();
                break;
            }

            case BossMove.Pounce:
            {
                float windup = Lerp(0.45f, 0.35f);
                const float leap = 0.55f, back = 0.6f;
                float open = Lerp(1.0f, 0.75f);
                if (t < windup)
                    Pose = BossPose.Crouch;
                else if (t < windup + leap)
                {
                    Pose = BossPose.Leap;
                    float k = (t - windup) / leap;
                    X = _fromX + (CloseX - _fromX) * Smooth(k);
                    Y = _fromY + (_floor - _fromY) * k - 140 * MathF.Sin(k * MathF.PI);
                }
                else if (t < windup + leap + open)
                {
                    X = CloseX;
                    Y = _floor;
                    Pose = BossPose.Crouch;
                }
                else if (t < windup + leap + open + back)
                {
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    Pose = BossPose.Leap;
                    float k = (t - windup - leap - open) / back;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * k - 120 * MathF.Sin(k * MathF.PI);
                }
                else
                    EndMove();
                break;
            }

            case BossMove.GooBlast:
                Pose = _step == 0 ? BossPose.Spread : BossPose.Attack;
                if (t >= Lerp(0.55f, 0.4f) && _step == 0)
                {
                    _step = 1;
                    // one at his chest, one where a jump would take him: a little hop goes between
                    float speed = Lerp(430f, 540f);
                    foreach (float lane in new[] { LowLane - 4, _floor - 128 })
                        FireTowards(track, BossShotKind.Goo, X - 40, Y - 60, RooftopTrack.RunnerX, lane, speed, 10f);
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.CallSymbiotes:
                Pose = BossPose.Taunt;
                if (t >= 0.5f && _step == 0)
                {
                    _step = 1;
                    float speed = Lerp(90f, 190f);
                    hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 30, _floor - 130, speed);
                    hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 130, _floor - 205, speed);
                }
                if (t >= 0.9f)
                    EndMove();
                break;

            case BossMove.SymbiotePods:
                Pose = BossPose.Spread;
                if (t >= 0.45f && _step == 0)
                {
                    _step = 1;
                    foreach (double x in new[] { track.ScrollX + World.Width + 40, track.ScrollX + World.Width + 360 })
                    {
                        if (track.RoofAt(x) is float podRoof)
                            hazards.SpawnBossPylon(x, podRoof, 0);
                    }
                }
                if (t >= 0.8f)
                    EndMove();
                break;

            case BossMove.SymbioteWall:
                Pose = BossPose.Spread;
                if (t >= 0.5f && _step == 0)
                {
                    _step = 1;
                    double x = track.ScrollX + World.Width - 80;
                    _walls.Add(new BossWall(true, x, track.RoofAt(x) ?? _floor));
                    events.Raise(new BossWallRaised(tick, x));
                }
                if (t >= 0.9f)
                    EndMove();
                break;

            case BossMove.GooDash:
            {
                // turns into a huge blob of goo, leaps up off the screen, then comes curving down
                // and rolls along the roof right through him: jump it (it can't be hit)
                const float up = 0.45f, hang = 0.45f, down = 0.4f, roll = 0.8f;
                Armored = true;
                Pose = BossPose.Blob;
                if (t < up)
                {
                    GlideTo(560, -160, 0, up);
                }
                else if (t < up + hang)
                {
                    X = 620;
                    Y = -160;
                }
                else if (t < up + hang + down)
                {
                    float k = (t - up - hang) / down;
                    X = 620 - 180 * k;
                    Y = -160 + (_floor + 160) * k * k;
                }
                else if (t < up + hang + down + roll)
                {
                    X = 440 - (440 + 220) * ((t - up - hang - down) / roll);
                    Y = _floor;
                }
                else
                {
                    X = EnterFromX;
                    Y = HomeY;
                    EndMove();
                }
                break;
            }

            // ---- Doctor Octopus ----
            case BossMove.SpikeBall:
                Pose = BossPose.Throw;
                if (t >= 0.4f && _step == 0)
                {
                    _step = 1;
                    Lob(track, BossShotKind.SpikeBall, X - 20, Y - 120, 430, _floor - 13, 0.7f, 900f, 13f);
                }
                if (t >= 0.8f)
                    EndMove();
                break;

            case BossMove.TentacleLunge:
                Pose = _step == 0 ? BossPose.Windup : BossPose.Attack;
                if (_step == 0)
                {
                    _step = 1;
                    float warn = Lerp(0.62f, 0.42f);
                    float from = InBackground ? World.Width - 40 : X - 20;
                    _strikes.Add(new BossStrike(BossStrikeKind.Tentacle, from, RooftopTrack.RunnerX - 90, _laneY, 12,
                        warn, 0.14f, 0.28f, 0.22f));
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Boss));
                }
                if (t >= 1.3f)
                    EndMove();
                break;

            case BossMove.TentacleGatling:
            {
                // a flurry, high and low turn about (like Luffy's Gatling): stay down, jump, stay down...
                Pose = BossPose.Spread;
                int lunges = Difficulty > 0.5f ? 7 : 6;
                const float every = 0.42f;
                if (_step < lunges && t >= 0.4f + _step * every)
                {
                    float lane = (_step % 2 == 0) == (_laneY == LowLane) ? LowLane : HighLane;
                    _strikes.Add(new BossStrike(BossStrikeKind.Tentacle, X - 20, RooftopTrack.RunnerX - 90, lane, 12,
                        0.32f, 0.1f, 0.14f, 0.12f));
                    if (_step == 0)
                        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Boss));
                    _step++;
                }
                if (t >= 0.4f + lunges * every + 0.5f)
                    EndMove();
                break;
            }

            case BossMove.LaunchGuards:
                Pose = BossPose.Spread;
                if (t >= 0.6f && _step == 0)
                {
                    _step = 1;
                    float speed = Lerp(80f, 170f);
                    int count = Difficulty > 0.45f ? 3 : 2;
                    for (int i = 0; i < count; i++)
                        hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 30 + i * 110,
                            _floor - 110 - 70 * (i % 2), speed);
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.MiniMissiles:
                Pose = BossPose.Spread;
                if (_step < 3 && t >= 0.45f + _step * 0.18f)
                {
                    float lane = _step == 1 ? HighLane : LowLane;
                    FireTowards(track, BossShotKind.Missile, X - 20, Y - 100 + _step * 12, RooftopTrack.RunnerX, lane,
                        Lerp(330f, 400f), 9f);
                    _step++;
                }
                if (t >= 1.2f)
                    EndMove();
                break;

            default:
                EndMove();
                break;
        }
    }

    /// <summary>The height a flyer comes in at: just above his head, where a jump kick reaches</summary>
    private float ApproachY()
    {
        if (Id == BossId.Electro && Phase >= 2)
            return _random.NextFloat(170, _floor - 70);
        return _floor - 92;
    }

    // ================================================================================
    // phase changes
    // ================================================================================

    private void StartPhaseChange(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick)
    {
        SetMode(BossMode.PhaseChange);
        _shots.Clear();
        _strikes.Clear();
        _walls.Clear();
        hazards.ClearForBoss(events, tick);
        Armored = false;
        events.Raise(new BossPhaseChanged(tick, Id, Phase));

        if (Id == BossId.Electro && Phase >= 2)
            runner.StartFlappy(track);
    }

    private void UpdatePhaseChange(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        float duration = PhaseChangeSeconds;
        switch (Id)
        {
            case BossId.Electro when Phase >= 2:
                // he turns to pure energy and the floor charges up: when it's live, it's live
                duration = FloorWarnSeconds;
                Pose = BossPose.Energy;
                X += (HomeX - X) * (1 - MathF.Exp(-4 * dt));
                Y += (HomeY - Y) * (1 - MathF.Exp(-4 * dt));
                if (ModeSeconds >= duration && runner.State != RunnerState.Dead)
                    runner.FloorIsLive = true;
                break;

            case BossId.DocOck when Phase == 2:
                // backs off into the background
                Pose = BossPose.Move;
                InBackground = ModeSeconds > 0.6f;
                X += (HomeX - X) * (1 - MathF.Exp(-3 * dt));
                Y = _floor;
                break;

            case BossId.DocOck when Phase >= 3:
                // the missile launches: it's the ground from here on, up in the sky
                duration = LaunchSeconds;
                Pose = BossPose.Taunt;
                InBackground = false;
                if (ModeSeconds >= LaunchSeconds / 2 && !SkyArena)
                    SkyArena = true;
                X += (HomeX - X) * (1 - MathF.Exp(-3 * dt));
                Y = _floor;
                break;

            default:
                Pose = BossPose.Taunt;
                X += (HomeX - X) * (1 - MathF.Exp(-3 * dt));
                Y += (HomeY - Y) * (1 - MathF.Exp(-4 * dt));
                break;
        }
        if (ModeSeconds >= duration)
        {
            SetMode(BossMode.Fighting);
            _cooldown = 0.4f;
            _sinceOpening = 0;
        }
    }

    // ================================================================================
    // getting hit
    // ================================================================================

    private void CheckBody(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        if (runner.State == RunnerState.Dead || InBackground)
            return;

        var hurt = HurtBoxOn(track);
        var lethal = HazardField.LethalBox(track, runner);
        bool attackHit = runner.IsAttackActive && runner.AttackStartTick != _lastHitAttack
                         && HazardField.AttackBox(track, runner).Overlaps(hurt);
        bool falling = runner.State == RunnerState.Airborne && runner.VelocityY > 0;
        bool fromAbove = runner.FeetY <= hurt.Top + StompReach;
        bool stomp = falling && fromAbove && lethal.Overlaps(hurt);
        bool diveKick = attackHit && runner.Attack == AttackKind.AirKick && fromAbove;
        bool canHurt = _hitCooldown <= 0 && !Armored;
        double middleX = (hurt.Left + hurt.Right) / 2;
        float middleY = (hurt.Top + hurt.Bottom) / 2;

        if (Id == BossId.Rhino)
        {
            // his hide only gives from above, and not while he's rushing
            if (stomp || diveKick)
            {
                if (canHurt)
                    TakeHit(track, runner, hazards, essence, events, tick, middleX, hurt.Top, stomp);
                else
                    Blocked(runner, events, tick, middleX, hurt.Top);
                runner.BounceOff(track);
                return;
            }
            if (attackHit)
                Blocked(runner, events, tick, hurt.Left, middleY);
        }
        else
        {
            if ((attackHit || stomp) && canHurt)
            {
                TakeHit(track, runner, hazards, essence, events, tick, middleX, middleY, stomp);
                if (stomp)
                {
                    runner.AutoAttack(AttackKind.AirKick);
                    runner.BounceOff(track);
                }
                return;
            }
            if (stomp)
            {
                // came down on him while he can't be hit: bounce off
                if (attackHit)
                    Blocked(runner, events, tick, middleX, hurt.Top);
                runner.BounceOff(track);
                return;
            }
            if (attackHit && Armored)
                Blocked(runner, events, tick, hurt.Left, middleY);
        }

        // touching him without hitting him: he takes you down (not while he's still reeling)
        if (_hitCooldown <= 0 && !hazards.IsInvulnerable && lethal.Overlaps(hurt))
            hazards.KillBy(track, runner, RunEndReason.Boss, middleX, middleY);
    }

    private void Blocked(Runner runner, EventQueue<GameEvent> events, long tick, double x, float y)
    {
        if (runner.AttackStartTick == _lastBlockedAttack && runner.IsAttacking)
            return;
        _lastBlockedAttack = runner.AttackStartTick;
        events.Raise(new BossBlocked(tick, Id, x, y));
    }

    private void TakeHit(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick, double x, float y, bool stomp)
    {
        HitsTaken++;
        SinceHit = 0;
        _hitCooldown = HitCooldownSeconds;
        _lastHitAttack = stomp && !runner.IsAttacking ? _lastHitAttack : runner.AttackStartTick;
        runner.AttackLanded();
        hazards.GrantInvulnerability(RunnerSafeAfterHitSeconds);
        _strikes.Clear();       // whatever he was swinging at you stops
        Armored = false;
        events.Raise(new BossHit(tick, Id, HitsLeft, x, y));

        if (HitsLeft <= 0)
        {
            Defeat(track, runner, hazards, essence, events, tick);
            return;
        }

        int phase = Bosses.PhaseFor(Info.Phases, MaxHits, HitsTaken);
        if (phase > Phase)
        {
            Phase = phase;
            StartPhaseChange(track, runner, hazards, events, tick);
            return;
        }
        SetMode(BossMode.Hurt);
    }

    private void Defeat(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        SetMode(BossMode.Defeated);
        _shots.Clear();
        _strikes.Clear();
        _walls.Clear();
        hazards.ClearForBoss(events, tick);
        InBackground = false;
        runner.EndFlappy();
        int value = BaseEssence + EssencePerHit * MaxHits;
        double x = track.ScrollX + X;
        float y = Y - Info.Height / 2;
        essence.SpawnBurst(x, y, value, _random);
        events.Raise(new BossDefeated(tick, Id, x, y, value));
    }

    // ================================================================================
    // shots, strikes and walls
    // ================================================================================

    /// <summary>Shoots straight at his chest (where he is right now)</summary>
    private void FireAt(RooftopTrack track, Runner runner, BossShotKind kind, float fromX, float fromY, float speed, float radius)
        => FireTowards(track, kind, fromX, fromY, RooftopTrack.RunnerX, runner.FeetY - HazardField.RunnerHeight / 2, speed, radius);

    private void FireTowards(RooftopTrack track, BossShotKind kind, float fromX, float fromY, float toX, float toY,
        float speed, float radius)
    {
        float dx = toX - fromX, dy = toY - fromY;
        float length = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        _shots.Add(new BossShot(kind, track.ScrollX + fromX, fromY, dx / length * speed, dy / length * speed, radius));
    }

    /// <summary>Throws something in an arc so it passes through (toX, toY) after <paramref name="seconds"/></summary>
    private void Lob(RooftopTrack track, BossShotKind kind, float fromX, float fromY, float toX, float toY, float seconds,
        float gravity, float radius)
    {
        float vx = (toX - fromX) / seconds;
        float vy = (toY - fromY - 0.5f * gravity * seconds * seconds) / seconds;
        _shots.Add(new BossShot(kind, track.ScrollX + fromX, fromY, vx, vy, radius, gravity));
    }

    private void UpdateShots(RooftopTrack track, Runner runner, HazardField hazards, float dt, double scrollDelta)
    {
        bool alive = runner.State != RunnerState.Dead;
        for (int i = 0; i < _shots.Count; i++)
        {
            var shot = _shots[i];
            shot.Age += dt;

            if (shot.IsRolling)
            {
                // rolling along the roof at him; off the end of a roof it drops
                shot.X += shot.VelocityX * dt + scrollDelta;
                if (track.RoofAt(shot.X) is float under)
                    shot.Y = under - shot.Radius;
                else
                    shot.Y += 400 * dt;
            }
            else
            {
                shot.VelocityY += shot.Gravity * dt;
                if (shot.Kind == BossShotKind.Missile && alive)
                {
                    // steers toward his height, a little
                    float want = runner.FeetY - HazardField.RunnerHeight / 2 - shot.Y;
                    shot.VelocityY += Math.Clamp(want * 3f, -220f, 220f) * dt;
                    shot.VelocityY = Math.Clamp(shot.VelocityY, -160f, 160f);
                }
                shot.X += shot.VelocityX * dt + scrollDelta;
                shot.Y += shot.VelocityY * dt;

                if (track.RoofAt(shot.X) is float roof && shot.Y + shot.Radius > roof && shot.VelocityY >= 0)
                {
                    if (shot.Kind == BossShotKind.SpikeBall)
                    {
                        shot.IsRolling = true;
                        shot.Y = roof - shot.Radius;
                        shot.VelocityX = -Lerp(330f, 420f);
                        shot.VelocityY = 0;
                    }
                    else
                    {
                        _shots.RemoveAt(i--);
                        continue;
                    }
                }
            }

            if (alive && !hazards.IsInvulnerable
                && HazardField.LethalBox(track, runner).DistanceTo(shot.X, shot.Y) <= shot.Radius)
            {
                _shots.RemoveAt(i--);
                hazards.KillBy(track, runner, RunEndReason.Boss, shot.X, shot.Y);
                alive = false;
                continue;
            }

            float screenX = (float)(shot.X - track.ScrollX);
            if (screenX < -60 || screenX > World.Width + 300 || shot.Y > World.Height + 60 || shot.Y < -300)
                _shots.RemoveAt(i--);
        }
    }

    private void UpdateStrikes(RooftopTrack track, Runner runner, HazardField hazards, float dt)
    {
        for (int i = 0; i < _strikes.Count; i++)
        {
            var strike = _strikes[i];
            strike.Age += dt;
            // a fist or punch comes out of his body, wherever he is
            if (strike.Kind != BossStrikeKind.Tentacle && Mode == BossMode.Fighting)
                strike.FromX = X - Info.HalfWidth;
            if (strike.IsOver)
            {
                _strikes.RemoveAt(i--);
                continue;
            }
            if (strike.IsDeadly && runner.State != RunnerState.Dead && !hazards.IsInvulnerable
                && HazardField.LethalBox(track, runner).Overlaps(strike.BoxOn(track)))
            {
                hazards.KillBy(track, runner, RunEndReason.Boss, track.ScrollX + strike.TipX, strike.Y);
            }
        }
    }

    private void UpdateWalls(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick,
        float dt)
    {
        for (int i = 0; i < _walls.Count; i++)
        {
            var wall = _walls[i];
            wall.Age += dt;
            if (wall.IsBroken)
            {
                wall.BrokenSeconds += dt;
                if (wall.BrokenSeconds > 0.6f)
                    _walls.RemoveAt(i--);
                continue;
            }
            if (wall.X + BossWall.Thickness < track.ScrollX - 60)
            {
                _walls.RemoveAt(i--);
                continue;
            }
            if (runner.State == RunnerState.Dead)
                continue;

            var box = wall.Box;
            // any attack that reaches it breaks it
            if (runner.IsAttackActive && HazardField.AttackBox(track, runner).Overlaps(box))
            {
                wall.IsBroken = true;
                runner.AttackLanded();
                hazards.GrantInvulnerability(0.25f);
                events.Raise(new BossWallBroken(tick, wall.X, runner.FeetY - HazardField.RunnerHeight / 2));
                continue;
            }
            if (!hazards.IsInvulnerable && HazardField.LethalBox(track, runner).Overlaps(box))
                hazards.KillBy(track, runner, RunEndReason.Boss, wall.X, runner.FeetY - HazardField.RunnerHeight / 2);
        }
    }

    // ================================================================================
    // spider sense, continues
    // ================================================================================

    /// <summary>What's about to hit him (for the spider sense): (track x, y, urgency 0 to 1)</summary>
    internal IEnumerable<(double X, float Y, float Urgency)> Threats(RooftopTrack track, Runner runner)
    {
        double head = track.RunnerTrackX;
        foreach (var shot in _shots)
        {
            if (shot.X > head - 20)
                yield return (shot.X, shot.Y, 0.55f + 0.45f * Math.Clamp(1 - (float)(shot.X - head) / 600f, 0f, 1f));
        }
        foreach (var strike in _strikes)
        {
            if (strike.IsWarning)
                yield return (track.ScrollX + strike.FromX - 60, strike.Y, 0.6f + 0.4f * Math.Clamp(strike.Age / strike.WarnSeconds, 0f, 1f));
        }
        foreach (var wall in _walls)
        {
            if (!wall.IsBroken && wall.X > head)
                yield return (wall.X, runner.FeetY - 30, 0.4f + 0.5f * Math.Clamp(1 - (float)(wall.X - head) / 500f, 0f, 1f));
        }
        if (Mode == BossMode.Fighting && Move != BossMove.None && MoveSeconds < 0.6f && !InBackground)
            yield return (track.ScrollX + X, Y - Info.Height / 2, 0.5f);
    }

    /// <summary>
    /// He continued after dying mid-fight: the boss backs off and everything he'd thrown goes, and
    /// (Electro's second phase) the floor warns again before it's live
    /// </summary>
    internal void Resume(RooftopTrack track, Runner runner)
    {
        _shots.Clear();
        _strikes.Clear();
        _walls.Clear();
        _lastScroll = track.ScrollX;
        if (Mode is BossMode.Defeated or BossMode.Gone)
            return;
        Move = BossMove.None;
        MoveSeconds = 0;
        Armored = false;
        if (Mode != BossMode.PhaseChange)
            SetMode(BossMode.Fighting);
        if (Id == BossId.DocOck && Phase == 2)
            InBackground = true;
        X = HomeX + 40;
        Y = HomeY;
        _cooldown = 2.0f;
        if (Id == BossId.Electro && Phase >= 2)
        {
            runner.StartFlappy(track);
            SetMode(BossMode.PhaseChange);
        }
    }
}
