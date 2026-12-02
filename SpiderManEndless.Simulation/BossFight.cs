using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>Where a boss fight is up to</summary>
public enum BossMode
{
    /// <summary>Coming in from the right (can't be hit yet)</summary>
    Entering,
    /// <summary>Fighting: a run of attacks, then an opening</summary>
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
    /// <summary>The opening: after a run of attacks he comes right up to Spider-Man, worn out, and can be hit</summary>
    Approach,
    // Green Goblin
    PumpkinBomb, FingerZap, GliderDive,
    // Rhino
    Stomp, Debris, HornCharge,
    // Sandman
    Sandball, SandPunch, SandWall, SandRise,
    // Electro
    BoltShot, CallPylons, ShockBall, LightningWall,
    // Venom
    SwingIn, Pounce, WebBlast, CallSymbiotes, SymbiotePods, SymbioteWall, GooDash,
    // Doctor Octopus
    SpikeBall, TentacleLunge, LaunchGuards, MiniMissiles, TentacleGatling,
}

/// <summary>What the boss looks like he's doing (the view picks his animation from this)</summary>
public enum BossPose
{
    Idle, Move, Windup, Attack, Throw, Charge, ArmsUp, Dive, Hurt, Down, Extended, Swing, Crouch, Leap, Blob,
    Spread, Energy, Taunt, Tired,
}

/// <summary>Something a boss threw or shot</summary>
public enum BossShotKind
{
    /// <summary>Green Goblin's finger zap (straight along a line)</summary>
    Zap,
    /// <summary>Electro's yellow bolt (straight along a line)</summary>
    Bolt,
    /// <summary>Sandman's sand grenade: lands on the roof ahead as a lump of sand</summary>
    Sandball,
    /// <summary>Venom's web blast: lands on the roof ahead as a sticky patch of webbing</summary>
    Web,
    /// <summary>Doc Ock's spiked ball: lands ahead, then rolls slowly at you</summary>
    SpikeBall,
    /// <summary>Doc Ock's mini missile: lands ahead and sits there, fizzing</summary>
    Missile,
    /// <summary>The Goblin's pumpkin bomb: lands ahead and sits there, ticking</summary>
    Pumpkin,
    /// <summary>A chunk of roof Rhino tore up and threw</summary>
    Rubble,
    /// <summary>Electro's ball of electricity: lands ahead and crackles</summary>
    Shock,
    /// <summary>A shockwave rolling along the roof (Rhino's stomp, Venom landing)</summary>
    Wave,
}

/// <summary>
/// A boss's projectile. Position is track space. In the air, velocity is relative to the screen;
/// once it's landed it sits on the roof (moving with it), plus <see cref="VelocityX"/> along it
/// </summary>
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

    /// <summary>How big it's drawn</summary>
    public float Radius { get; internal set; }

    public float Gravity { get; internal set; }
    public float Age { get; internal set; }

    /// <summary>True once it's down on the roof (an obstacle to jump)</summary>
    public bool IsLanded { get; internal set; }

    /// <summary>Seconds since it landed</summary>
    public float LandedSeconds { get; internal set; }

    /// <summary>
    /// The size of the part that's deadly, a bit smaller than it's drawn (so a jump that looks
    /// like it cleared it did)
    /// </summary>
    public float HitRadius => IsLanded ? Radius * 0.6f : Radius * 0.75f;

    /// <summary>Kept for the view: true for a spiked ball rolling along the roof</summary>
    public bool IsRolling => IsLanded && Kind == BossShotKind.SpikeBall;
}

/// <summary>What a boss is about to do, marked out ahead of time</summary>
public enum BossTelegraphKind
{
    /// <summary>Something's coming along this line (jump it if it's low, stay down if it's high)</summary>
    Lane,
    /// <summary>Something's going to land on this spot on the roof</summary>
    Spot,
}

/// <summary>
/// A warning of an attack: where it'll go, shown for as long as he winds up. What it shows is
/// exactly what happens
/// </summary>
public sealed class BossTelegraph
{
    internal BossTelegraph(BossTelegraphKind kind, double x, float y, float seconds)
    {
        Kind = kind;
        X = x;
        Y = y;
        Seconds = seconds;
    }

    public BossTelegraphKind Kind { get; }

    /// <summary>A spot's track x; for a lane, the track x of the boss's end of it</summary>
    public double X { get; internal set; }

    /// <summary>The lane's height, or the roof under the spot</summary>
    public float Y { get; internal set; }

    /// <summary>How long it shows for</summary>
    public float Seconds { get; }

    public float Age { get; internal set; }

    /// <summary>0 when it appears, 1 when the attack comes</summary>
    public float Progress => Math.Clamp(Age / MathF.Max(0.01f, Seconds), 0f, 1f);
}

/// <summary>A wall a boss puts up on the roof ahead: punch through it</summary>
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
    /// <summary>Venom's punch (and the Goblin's glider swipe)</summary>
    Punch,
    /// <summary>A crackle of electricity out of Electro</summary>
    Spark,
    /// <summary>The shockwave along the roof where Venom lands</summary>
    Shockwave,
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
/// One boss fight, from him coming in to going down. It runs in a rhythm the player can learn:
/// <list type="bullet">
/// <item>A run of 3-5 attacks. Each one winds up first, long enough to react to (less time the
/// further and harder the run), with a warning showing exactly where it'll go: a line along the
/// height something will come at (low: jump it; high: stay down), or a mark on the roof where
/// something will land (it sits there like an obstacle: jump it). While he's dangerous he's
/// outlined red.</item>
/// <item>Then the opening: he comes right up to Spider-Man, worn out, outlined white. Any hit
/// lands (punch, kick, coming down on him, or just running into him). After a while he backs off
/// and starts again.</item>
/// </list>
/// Touching him is only deadly while he's outlined red <i>and</i> coming at you bodily (the
/// Goblin's glider dive). One hit from anything of his ends the run, as ever.
/// </summary>
public sealed class BossFight
{
    // ---- timing ----

    /// <summary>How long he takes to come in at the start</summary>
    public const float EnterSeconds = 1.6f;

    /// <summary>How long he reels after a hit</summary>
    public const float HurtSeconds = 0.55f;

    /// <summary>Spider-Man can't be hurt for this long after landing a hit</summary>
    public const float RunnerSafeAfterHitSeconds = 0.9f;

    /// <summary>How long a phase change takes (it's a breather)</summary>
    public const float PhaseChangeSeconds = 1.6f;

    /// <summary>Electro's floor flashes this long before it's live</summary>
    public const float FloorWarnSeconds = 1.8f;

    // Doc Ock's missile launch, a little cutscene: the alarm (he climbs up onto the missile in
    // the bay on his tentacles), the missile lifting off with him on it, Spider-Man webbing up
    // after it, then landing on it up in the sky
    public const float LaunchAlarmSeconds = 2.0f;
    public const float LaunchLiftSeconds = 1.6f;
    public const float LaunchZipSeconds = 1.1f;
    public const float LaunchLandSeconds = 0.9f;
    public const float LaunchSeconds = LaunchAlarmSeconds + LaunchLiftSeconds + LaunchZipSeconds + LaunchLandSeconds;

    /// <summary>When the launch cuts to the sky (hidden by a flash): partway through the web zip</summary>
    public const float LaunchSkyAt = LaunchAlarmSeconds + LaunchLiftSeconds + LaunchZipSeconds * 0.8f;

    /// <summary>Beeps of the alarm, this far apart</summary>
    public const float AlarmEvery = 0.42f;

    /// <summary>The nose of the missile in the bay (screen y), where Doc Ock climbs to</summary>
    public const float BayMissileNoseY = 70f;

    /// <summary>How long the going-down takes once he's beaten</summary>
    public const float DefeatSeconds = 2.2f;

    /// <summary>Feet this close above his top count as coming down on him</summary>
    public const float StompReach = 30f;

    /// <summary>Gap between Spider-Man and him when he's come right up (in reach of a punch)</summary>
    public const float CloseGap = 22f;

    /// <summary>Where he comes in from (screen x)</summary>
    public const float EnterFromX = 940f;

    /// <summary>Essence for beating him: this, plus so much a hit</summary>
    public const int BaseEssence = 100;
    public const int EssencePerHit = 15;

    private readonly List<BossShot> _shots = new();
    private readonly List<BossWall> _walls = new();
    private readonly List<BossStrike> _strikes = new();
    private readonly List<BossTelegraph> _telegraphs = new();
    private readonly DeterministicRandom _random;

    public BossFight(BossId id, int maxHits, float difficulty, DeterministicRandom random, RooftopTrack track)
    {
        Info = Bosses.InfoFor(id);
        MaxHits = id == BossId.FinalBoss ? Bosses.FinalBossHits : maxHits;
        Difficulty = Math.Clamp(difficulty, 0f, 1f);
        _random = random;
        _floor = track.RoofAt(track.ScrollX + 600) ?? 380;
        _lastScroll = track.ScrollX;
        X = EnterFromX;
        Y = HomeY;
        _attacksLeft = NewCombo();
        SetMode(BossMode.Entering);
    }

    public BossInfo Info { get; }
    public BossId Id => Info.Id;

    /// <summary>Hits it takes to beat him, and how many he's taken</summary>
    public int MaxHits { get; }
    public int HitsTaken { get; private set; }
    public int HitsLeft => MaxHits - HitsTaken;

    /// <summary>0 (start of a run) to 1 (as hard as it gets): less warning, quicker attacks</summary>
    public float Difficulty { get; }

    /// <summary>1, 2 or 3 (see <see cref="Bosses.PhaseFor"/>)</summary>
    public int Phase { get; private set; } = 1;

    public BossMode Mode { get; private set; }
    public float ModeSeconds { get; private set; }
    public BossMove Move { get; private set; }
    public float MoveSeconds { get; private set; }
    public BossPose Pose { get; private set; } = BossPose.Move;

    /// <summary>Screen x of his middle</summary>
    public float X { get; private set; }

    /// <summary>His feet (Doc Ock: the bottom of his tentacles; see <see cref="StiltLift"/>)</summary>
    public float Y { get; private set; }

    /// <summary>True while he's dangerous (winding up and doing an attack): outlined red. Dodge</summary>
    public bool IsThreatening { get; private set; }

    /// <summary>True while he's open to a hit: outlined white. Any hit lands</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Seconds he's been open</summary>
    public float OpenSeconds { get; private set; }

    /// <summary>True while his body itself is coming at you (touching him then is the end)</summary>
    public bool BodyIsDeadly { get; private set; }

    /// <summary>Doc Ock: how high his body is held up on his tentacles above <see cref="Y"/></summary>
    public float StiltLift { get; private set; }

    /// <summary>Old names the view still asks about</summary>
    public bool Armored => false;
    public bool InBackground => false;

    /// <summary>For tests and the debug keys: his next attack is this one</summary>
    internal BossMove? ForcedMove { get; set; }

    /// <summary>For tests: while set he doesn't start another move</summary>
    internal bool HoldMoves { get; set; }

    /// <summary>Doc Ock's launch: where the missile in the bay is on screen (set by the world each tick)</summary>
    internal float BayMissileX { get; set; } = 500;

    /// <summary>True during Doc Ock's missile launch (a cutscene: Spider-Man's input is ignored)</summary>
    public bool LaunchCinematic => Mode == BossMode.PhaseChange && Id == BossId.DocOck && Phase >= 3;

    /// <summary>During the launch, how far up the bay's missile has gone (0 on its pad, 1 off the top)</summary>
    public float LaunchRise
    {
        get
        {
            if (!LaunchCinematic)
                return SkyArena ? 1 : 0;
            float k = (ModeSeconds - LaunchAlarmSeconds) / LaunchLiftSeconds;
            return Math.Clamp(k, 0f, 1f);
        }
    }

    /// <summary>During the launch's web zip, how far along it is (0 to 1); null otherwise</summary>
    public float? LaunchZip
    {
        get
        {
            if (!LaunchCinematic || SkyArena)
                return null;
            float t = ModeSeconds - LaunchAlarmSeconds - LaunchLiftSeconds;
            return t < 0 ? null : Math.Clamp(t / (LaunchSkyAt - LaunchAlarmSeconds - LaunchLiftSeconds), 0f, 1f);
        }
    }

    /// <summary>True during the launch while Spider-Man is still down on the roofs (the view draws him scripted)</summary>
    public bool LaunchScripted => LaunchCinematic && !SkyArena;

    /// <summary>Doc Ock's last phase is up on the missile, in the sky</summary>
    public bool SkyArena { get; private set; }

    /// <summary>Seconds since he was last hit (the view flashes him)</summary>
    public float SinceHit { get; private set; } = 99f;

    public bool IsOver => Mode == BossMode.Gone;

    public IReadOnlyList<BossShot> Shots => _shots;
    public IReadOnlyList<BossWall> Walls => _walls;
    public IReadOnlyList<BossStrike> Strikes => _strikes;
    public IReadOnlyList<BossTelegraph> Telegraphs => _telegraphs;

    private float _floor;
    private double _lastScroll;
    private float _cooldown;
    private int _attacksLeft;
    private BossMove _lastMove;
    private int _step;
    private float _fromX, _fromY;
    private float _laneY;
    private float _warn;
    private double _spotX;
    private bool _flag;
    private float _clock;

    /// <summary>The roof the fight is on</summary>
    public float Floor => _floor;

    /// <summary>Where he hangs back between moves (screen x)</summary>
    public float HomeX => Id switch
    {
        BossId.Rhino => 560,
        BossId.Sandman => 580,
        BossId.DocOck => Phase == 2 ? 700 : 600,
        BossId.Venom => 620,
        _ => 600,
    };

    /// <summary>Feet height where he hangs back</summary>
    public float HomeY => Id switch
    {
        BossId.GreenGoblin => _floor - 140,
        BossId.Electro => Phase >= 2 ? _floor - 165 : _floor - 150,
        BossId.Venom => _floor - 140,
        _ => _floor,
    };

    /// <summary>Screen x of his middle when he's come right up to Spider-Man (in reach of a punch)</summary>
    public float CloseX => MathF.Min(RooftopTrack.RunnerX + 28 + VisualHalfWidth, RooftopTrack.RunnerX + 52 + Info.HalfWidth);

    /// <summary>Half his drawn width (the Goblin's glider sticks out past his body), so he stands clear of Spider-Man</summary>
    private float VisualHalfWidth => Id switch
    {
        BossId.Rhino => 53,
        BossId.GreenGoblin => 42,
        BossId.DocOck => 34,
        BossId.Venom => 42,
        _ => MathF.Max(Info.HalfWidth, 20),
    };

    /// <summary>His body (Doc Ock's held up on his tentacles)</summary>
    public HitBox HurtBoxOn(RooftopTrack track)
    {
        double x = track.ScrollX + X;
        if (Pose == BossPose.Blob)
            return HitBox.Around(x, Y - 40, 40, 40);
        return HitBox.Standing(x, Y - StiltLift, Info.HalfWidth, Info.Height);
    }

    // ================================================================================
    // pacing: how long things take (easier at the start of a run, harder further on)
    // ================================================================================

    private float Lerp(float easy, float hard) => easy + (hard - easy) * Difficulty;

    /// <summary>How long an attack winds up (with its warning showing) before it comes</summary>
    private float WarnSeconds => Lerp(1.0f, 0.62f) * (1 - 0.05f * (Phase - 1));

    /// <summary>A breather between attacks (so he's landed from the last jump before the next)</summary>
    private float NextCooldown() => Lerp(0.95f, 0.55f) * _random.NextFloat(0.9f, 1.15f);

    /// <summary>How long he stays open once he's come up to Spider-Man</summary>
    private float OpenTime => Lerp(2.4f, 1.7f);

    /// <summary>How many attacks before the next opening: 3 to 5</summary>
    private int NewCombo() => 3 + (int)(_random.NextFloat() * 2.999f);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>A shot along this line: feet this high clear it (jump it)</summary>
    private float LowLane => _floor - 20;

    /// <summary>A shot along this line goes over his head, unless he jumps (stay down)</summary>
    private float HighLane => _floor - 96;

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

        _clock += dt;
        ModeSeconds += dt;
        SinceHit += dt;
        OpenSeconds += dt;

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
                    _cooldown = 0.8f;
                    Pose = BossPose.Taunt;
                }
                break;
            }
            case BossMode.Fighting:
                if (Move == BossMove.None)
                {
                    Settle(dt);
                    _cooldown -= dt;
                    if (_cooldown <= 0 && runner.State != RunnerState.Dead && !HoldMoves)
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
                X += 160 * dt * MathF.Max(0, 1 - ModeSeconds / HurtSeconds);
                if (!Info.Flies)
                    Y += (_floor - Y) * (1 - MathF.Exp(-12 * dt));
                if (ModeSeconds >= HurtSeconds)
                {
                    SetMode(BossMode.Fighting);
                    _cooldown = 0.8f;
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

        UpdateStilts(dt);
        UpdateTelegraphs(dt);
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
        IsOpen = false;
        IsThreatening = false;
        BodyIsDeadly = false;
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
        float step = dx * rate;
        if (!Info.Flies)
            step = Math.Clamp(step, -320 * dt, 320 * dt);
        X += step;
        Y += (HomeY - Y) * rate;
        bool there = MathF.Abs(dx) < 6;
        Pose = there ? BossPose.Idle : BossPose.Move;
        if (Id == BossId.Electro && Phase >= 2)
            Pose = BossPose.Energy;
        IsOpen = false;
        IsThreatening = false;
        BodyIsDeadly = false;
        if (Info.Flies && there)
            Y = HomeY + 6 * MathF.Sin(ModeSeconds * 2.6f);
    }

    /// <summary>Doc Ock is always up on his tentacles, rising and sinking as he walks on them</summary>
    private void UpdateStilts(float dt)
    {
        if (Id != BossId.DocOck)
        {
            StiltLift = 0;
            return;
        }
        float want;
        if (Mode == BossMode.Defeated || Mode == BossMode.Gone)
            want = 0;
        else if (LaunchCinematic && ModeSeconds >= LaunchAlarmSeconds)
            want = 0;      // standing on the missile
        else if (LaunchCinematic)
            want = MathF.Max(0, _floor - BayMissileNoseY - 10) * Smooth((ModeSeconds - 0.5f) / (LaunchAlarmSeconds - 0.6f));
        else if (Move == BossMove.Approach && IsOpen)
            want = 14;     // lowered down to Spider-Man, worn out
        else if (Phase == 2)
            want = 96 + 22 * MathF.Sin(_clock * 1.7f);       // high up off to the side
        else
            want = 44 + 18 * MathF.Sin(_clock * 2.2f);
        StiltLift += (want - StiltLift) * (1 - MathF.Exp(-6 * dt));
    }

    // ================================================================================
    // picking moves: a run of attacks, then the opening
    // ================================================================================

    private (BossMove Move, float Weight)[] AttacksNow() => (Id, Phase) switch
    {
        (BossId.GreenGoblin, 1) => new[] { (BossMove.PumpkinBomb, 3f), (BossMove.FingerZap, 3f) },
        (BossId.GreenGoblin, _) => new[] { (BossMove.PumpkinBomb, 2.5f), (BossMove.FingerZap, 2f), (BossMove.GliderDive, 3f) },
        (BossId.Rhino, _) => new[] { (BossMove.Stomp, 3f), (BossMove.Debris, 2.5f), (BossMove.HornCharge, 2.5f) },
        (BossId.Sandman, _) => new[] { (BossMove.Sandball, 3f), (BossMove.SandPunch, 2.5f), (BossMove.SandWall, 1.5f),
            (BossMove.SandRise, 2f) },
        (BossId.Electro, 1) => new[] { (BossMove.BoltShot, 3f), (BossMove.CallPylons, 2f), (BossMove.ShockBall, 2.5f) },
        (BossId.Electro, _) => new[] { (BossMove.LightningWall, 3f), (BossMove.BoltShot, 3f) },
        (BossId.Venom, 1) => new[] { (BossMove.Pounce, 3f), (BossMove.WebBlast, 3f) },
        (BossId.Venom, 2) => new[] { (BossMove.Pounce, 2f), (BossMove.WebBlast, 2.5f), (BossMove.SwingIn, 3f) },
        (BossId.Venom, _) => new[] { (BossMove.GooDash, 2.5f), (BossMove.CallSymbiotes, 1.5f), (BossMove.SymbiotePods, 1.5f),
            (BossMove.SymbioteWall, 1.5f), (BossMove.WebBlast, 2f), (BossMove.SwingIn, 1.5f) },
        (BossId.DocOck, 1) => new[] { (BossMove.TentacleLunge, 3f), (BossMove.SpikeBall, 3f) },
        (BossId.DocOck, 2) => new[] { (BossMove.LaunchGuards, 4f), (BossMove.TentacleLunge, 2f), (BossMove.SpikeBall, 1f) },
        (BossId.DocOck, _) => new[] { (BossMove.MiniMissiles, 3f), (BossMove.TentacleGatling, 2.5f), (BossMove.TentacleLunge, 2f) },
        _ => new[] { (BossMove.Stomp, 1f) },
    };

    /// <summary>His next move: an attack (never the same twice in a row), or the opening once the run's done</summary>
    internal BossMove PickMove()
    {
        if (ForcedMove is BossMove forced)
            return forced;
        if (_attacksLeft <= 0)
            return BossMove.Approach;
        var moves = AttacksNow();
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
        if (move == BossMove.Approach)
            _attacksLeft = NewCombo();
        else
            _attacksLeft--;
        _step = 0;
        _flag = false;
        _fromX = X;
        _fromY = Y;
        _warn = WarnSeconds;
        // high shots only when he's on the roof to stay down (a high one at a swing would be no warning at all)
        bool grounded = runner.State == RunnerState.Running;
        _laneY = grounded && _random.Chance(0.5f) ? HighLane : LowLane;
        IsOpen = false;
        IsThreatening = move != BossMove.Approach;
        BodyIsDeadly = false;
        events.Raise(new BossAttacked(tick, Id, move, track.ScrollX + X, Y - Info.Height / 2));
        if (IsThreatening)
            events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Boss));
    }

    private void EndMove()
    {
        Move = BossMove.None;
        MoveSeconds = 0;
        IsOpen = false;
        IsThreatening = false;
        BodyIsDeadly = false;
        _cooldown = NextCooldown();
    }

    /// <summary>Glides from where the move started to (x, y), from <paramref name="from"/> seconds in over <paramref name="seconds"/></summary>
    private void GlideTo(float x, float y, float from, float seconds)
    {
        float t = Smooth((MoveSeconds - from) / seconds);
        X = _fromX + (x - _fromX) * t;
        Y = _fromY + (y - _fromY) * t;
    }

    private void MarkFrom()
    {
        _fromX = X;
        _fromY = Y;
    }

    // ---- warnings, and the attacks they warn of ----

    /// <summary>Marks the line a shot will come along, for the wind up</summary>
    private void WarnLane(RooftopTrack track, float y, float seconds)
        => _telegraphs.Add(new BossTelegraph(BossTelegraphKind.Lane, track.ScrollX + X - Info.HalfWidth, y, seconds));

    /// <summary>
    /// Picks a spot on the roof ahead of Spider-Man for something to land on (so it'll be there,
    /// on screen at <paramref name="screenX"/>, when it lands <paramref name="inSeconds"/> from now) and marks it
    /// </summary>
    private double WarnSpot(RooftopTrack track, float screenX, float inSeconds)
    {
        double x = track.ScrollX + screenX + MathF.Max(0, track.Speed) * inSeconds;
        float roof = track.RoofAt(x) ?? _floor;
        _telegraphs.Add(new BossTelegraph(BossTelegraphKind.Spot, x, roof, inSeconds));
        return x;
    }

    /// <summary>A shot straight along a line, from his front: it goes exactly where the warning showed</summary>
    private void FireAlong(RooftopTrack track, BossShotKind kind, float y, float speed, float radius)
        => _shots.Add(new BossShot(kind, track.ScrollX + X - Info.HalfWidth, y, -speed, 0, radius));

    /// <summary>Throws something in an arc from (fromX, fromY) to land on a roof spot (track x) after so long</summary>
    private void LobTo(RooftopTrack track, BossShotKind kind, float fromX, float fromY, double spotX, float seconds, float radius)
    {
        const float gravity = 1100f;
        float roof = track.RoofAt(spotX) ?? _floor;
        // where the spot will be on screen when it lands
        float toX = (float)(spotX - track.ScrollX) - MathF.Max(0, track.Speed) * seconds;
        float toY = roof - radius;
        float vx = (toX - fromX) / seconds;
        float vy = (toY - fromY - 0.5f * gravity * seconds * seconds) / seconds;
        _shots.Add(new BossShot(kind, track.ScrollX + fromX, fromY, vx, vy, radius, gravity));
    }

    /// <summary>A shockwave out of his front, rolling along the roof at Spider-Man (jump it)</summary>
    private void Shockwave(RooftopTrack track, float fromScreenX)
        => _shots.Add(new BossShot(BossShotKind.Wave, track.ScrollX + fromScreenX, _floor - 8, -Lerp(70f, 140f), 0, 9f)
        {
            IsLanded = true,
        });

    /// <summary>A strike out of him (a tentacle, a fist), along a line, after its own warning</summary>
    private void Strike(BossStrikeKind kind, float fromX, float y, float halfHeight, float warn)
        => _strikes.Add(new BossStrike(kind, fromX, RooftopTrack.RunnerX - 70, y, halfHeight, warn, 0.12f, 0.16f, 0.16f));

    /// <summary>A low strike (shin high, a jump clears it) or a high one (over his head unless he jumps)</summary>
    private float StrikeY(float lane) => lane == LowLane ? _floor - 14 : HighLane;
    private static float StrikeHalf(float lane, float low) => lane == low ? 9f : 10f;

    // ================================================================================
    // the moves
    // ================================================================================

    private void UpdateMove(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick,
        float dt)
    {
        float t = MoveSeconds;
        float w = _warn;
        switch (Move)
        {
            // ---- the opening: he comes right up to Spider-Man, worn out ----
            case BossMove.Approach:
            {
                const float come = 0.8f, leave = 0.6f;
                float open = OpenTime;
                float closeY = OpenY();
                if (t < come)
                {
                    Pose = BossPose.Move;
                    GlideTo(CloseX, closeY, 0, come);
                }
                else if (t < come + open)
                {
                    X = CloseX;
                    Y = closeY + (Info.Flies && !(Id == BossId.Venom) ? 3 * MathF.Sin(t * 4) : 0);
                    Pose = BossPose.Tired;
                    if (!IsOpen)
                        OpenSeconds = 0;
                    IsOpen = true;
                }
                else if (t < come + open + leave)
                {
                    IsOpen = false;
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    Pose = BossPose.Move;
                    GlideTo(HomeX, HomeY, come + open, leave);
                }
                else
                    EndMove();
                break;
            }

            // ---- Green Goblin ----
            case BossMove.PumpkinBomb:
                // throws a pumpkin bomb onto the roof ahead: it sits there ticking (jump it)
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 520), w + 0.7f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Pumpkin, X - 20, Y - 50, _spotX, 0.7f, 11f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;

            case BossMove.FingerZap:
            {
                // drops (or rises) to the height of the line, then zaps straight along it
                Pose = t < w ? BossPose.Charge : BossPose.Attack;
                float handY = _laneY + Info.Height * 0.45f;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _laneY, w);
                }
                if (t < w)
                    GlideTo(X, handY, 0, MathF.Min(0.5f, w * 0.6f));
                else if (_step == 1)
                {
                    _step = 2;
                    FireAlong(track, BossShotKind.Zap, _laneY, Lerp(430f, 540f), 8f);
                }
                if (t >= w + 0.5f)
                    EndMove();
                break;
            }

            case BossMove.GliderDive:
            {
                // gets level with just over Spider-Man's head, then flies along that line right
                // over him and off the left (stay down: a jump goes into him), and comes back around
                float skimY = _floor - HazardField.RunnerHeight - 26;
                float bodyLine = skimY - Info.Height / 2;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, bodyLine, w);
                }
                if (t < w)
                {
                    Pose = BossPose.Windup;
                    GlideTo(700, skimY, 0, MathF.Min(0.6f, w * 0.7f));
                }
                else if (X > -160)
                {
                    Pose = BossPose.Dive;
                    BodyIsDeadly = true;
                    X -= Lerp(560f, 680f) * dt;
                    Y = skimY;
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
            case BossMove.Stomp:
                // rears up and stomps: a shockwave along the roof (jump it)
                Pose = t < w ? BossPose.Windup : BossPose.Attack;
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _floor - 8, w);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    Shockwave(track, X - Info.HalfWidth);
                }
                if (t >= w + 0.6f)
                    EndMove();
                break;

            case BossMove.Debris:
                // tears up a chunk of roof and throws it ahead of Spider-Man (jump it)
                Pose = t < w ? BossPose.Crouch : BossPose.Throw;
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(380, 500), w + 0.75f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Rubble, X - 30, Y - 100, _spotX, 0.75f, 12f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;

            case BossMove.HornCharge:
            {
                // paws the ground, charges in, and slams to a stop (well short of Spider-Man): the
                // slam sends a shockwave at him (jump it). Then he backs off
                const float charge = 0.45f, back = 0.7f;
                float stopX = 360;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _floor - 8, w + charge);
                }
                Y = _floor;
                if (t < w)
                    Pose = BossPose.Windup;
                else if (t < w + charge)
                {
                    Pose = BossPose.Move;
                    X = _fromX + (stopX - _fromX) * Smooth((t - w) / charge);
                }
                else if (_step == 1)
                {
                    _step = 2;
                    X = stopX;
                    Pose = BossPose.Attack;
                    Shockwave(track, X - Info.HalfWidth);
                    MarkFrom();
                }
                else if (t < w + charge + 0.4f)
                    Pose = BossPose.Attack;
                else if (t < w + charge + 0.4f + back)
                {
                    Pose = BossPose.Move;
                    IsThreatening = false;
                    GlideTo(HomeX, _floor, w + charge + 0.4f, back);
                }
                else
                    EndMove();
                break;
            }

            // ---- Sandman ----
            case BossMove.Sandball:
            {
                // lobs a sand grenade (two, further on) onto the roof ahead: each lands as a lump of sand
                int balls = Difficulty > 0.5f ? 2 : 1;
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 470), w + 0.8f);
                    if (balls > 1)
                        WarnSpot(track, 470 + 250, w + 0.8f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Sandball, X - 30, Y - 90, _spotX, 0.8f, 12f);
                    if (balls > 1)
                        LobTo(track, BossShotKind.Sandball, X - 30, Y - 90, _spotX + 250 + 70, 0.8f, 12f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;
            }

            case BossMove.SandPunch:
            {
                // walks in a bit, and his fist shoots out along the roof as a club of sand (jump it)
                const float walk = 0.5f;
                Y = _floor;
                if (t < walk)
                {
                    Pose = BossPose.Move;
                    GlideTo(430, _floor, 0, walk);
                }
                else if (_step == 0)
                {
                    _step = 1;
                    Pose = BossPose.Windup;
                    Strike(BossStrikeKind.SandFist, X - Info.HalfWidth, _floor - 14, 10, w);
                }
                else if (t < walk + w)
                    Pose = BossPose.Windup;
                else
                {
                    Pose = BossPose.Attack;
                    if (t >= walk + w + 0.7f)
                        EndMove();
                }
                break;
            }

            case BossMove.SandWall:
                // a wall of sand rises on the roof ahead: punch through it
                Pose = BossPose.ArmsUp;
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, World.Width - 60, w * 0.6f);
                }
                if (_step == 1 && t >= w * 0.6f)
                {
                    _step = 2;
                    _walls.Add(new BossWall(false, _spotX, track.RoofAt(_spotX) ?? _floor));
                    events.Raise(new BossWallRaised(tick, _spotX));
                }
                if (t >= w * 0.6f + 0.6f)
                    EndMove();
                break;

            case BossMove.SandRise:
            {
                // up on a column of sand, and down come two grenades from up there (jump each)
                const float rise = 0.6f, sink = 0.5f, between = 1.0f;
                Pose = BossPose.Extended;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 480), rise + w + 0.8f);
                }
                if (t < rise)
                    Y = _floor - 150 * Smooth(t / rise);
                else
                    Y = _floor - 150 + 4 * MathF.Sin(t * 4);
                if (_step == 1 && t >= rise + w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Sandball, X - 20, Y - 60, _spotX, 0.8f, 12f);
                    _spotX = WarnSpot(track, _random.NextFloat(400, 480), between + 0.8f);
                }
                if (_step == 2 && t >= rise + w + between)
                {
                    _step = 3;
                    LobTo(track, BossShotKind.Sandball, X - 20, Y - 60, _spotX, 0.8f, 12f);
                }
                if (t >= rise + w + between + 0.8f)
                {
                    float k = (t - rise - w - between - 0.8f) / sink;
                    Y = _floor - 150 * (1 - Smooth(k));
                    if (k >= 1)
                    {
                        Y = _floor;
                        EndMove();
                    }
                }
                break;
            }

            // ---- Electro ----
            case BossMove.BoltShot:
            {
                // gets level with a line and fires a bolt straight along it. Over the live floor the
                // line can be at any height (get above or below it)
                Pose = t < w ? BossPose.Charge : BossPose.Attack;
                if (_step == 0)
                {
                    _step = 1;
                    if (Phase >= 2)
                    {
                        float chest = runner.FeetY - HazardField.RunnerHeight / 2;
                        _laneY = Math.Clamp(chest + _random.NextFloat(-30, 30), 120, _floor - 70);
                    }
                    WarnLane(track, _laneY, w);
                }
                if (t < w)
                    GlideTo(X, _laneY + Info.Height * 0.45f, 0, MathF.Min(0.5f, w * 0.6f));
                else if (_step == 1)
                {
                    _step = 2;
                    FireAlong(track, BossShotKind.Bolt, _laneY, Lerp(460f, 580f), 9f);
                }
                if (t >= w + 0.5f)
                    EndMove();
                break;
            }

            case BossMove.ShockBall:
                // lobs a ball of electricity onto the roof ahead: it crackles there (jump it)
                Pose = t < w ? BossPose.Charge : BossPose.Throw;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 520), w + 0.75f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Shock, X - 20, Y - 60, _spotX, 0.75f, 11f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;

            case BossMove.CallPylons:
                // pylons crash down onto the roof ahead (they warn where; jump them)
                Pose = BossPose.ArmsUp;
                if (t >= 0.3f && _step == 0)
                {
                    _step = 1;
                    float fall = MathF.Max(0.9f, w + 0.3f);
                    double first = track.RunnerTrackX + MathF.Max(1, track.Speed) * (fall + HazardField.PylonLandsAheadSeconds);
                    if (track.RoofAt(first) is float pylonRoof)
                        hazards.SpawnBossPylon(first, pylonRoof, fall);
                    if (Difficulty > 0.5f && track.RoofAt(first + 320) is float secondRoof)
                        hazards.SpawnBossPylon(first + 320, secondRoof, fall);
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.LightningWall:
            {
                // a wall of lightning across the screen with one wide gap in it: get to the gap
                Pose = BossPose.ArmsUp;
                float warn = w + 0.4f;
                if (_step == 0)
                {
                    _step = 1;
                    float chest = runner.FeetY - HazardField.RunnerHeight / 2;
                    // the gap's never far: somewhere he can get to in the time
                    float gap = Math.Clamp(chest + (_random.Chance(0.5f) ? 1 : -1) * _random.NextFloat(60, 130), 120, _floor - 110);
                    const float halfGap = 85;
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
            case BossMove.Pounce:
            {
                // crouches, leaps down onto the roof well ahead, and the landing sends a shockwave
                // along it (jump it). Then he leaps back up
                const float leap = 0.6f, back = 0.6f;
                float landX = 470;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _floor - 8, w + leap);
                }
                if (t < w)
                    Pose = BossPose.Crouch;
                else if (t < w + leap)
                {
                    Pose = BossPose.Leap;
                    float k = (t - w) / leap;
                    X = _fromX + (landX - _fromX) * Smooth(k);
                    Y = _fromY + (_floor - _fromY) * k - 120 * MathF.Sin(k * MathF.PI);
                }
                else if (_step == 1)
                {
                    _step = 2;
                    X = landX;
                    Y = _floor;
                    Pose = BossPose.Crouch;
                    Shockwave(track, X - Info.HalfWidth);
                    MarkFrom();
                }
                else if (t < w + leap + 0.4f)
                    Pose = BossPose.Crouch;
                else if (t < w + leap + 0.4f + back)
                {
                    IsThreatening = false;
                    Pose = BossPose.Leap;
                    float k = (t - w - leap - 0.4f) / back;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * k - 100 * MathF.Sin(k * MathF.PI);
                }
                else
                    EndMove();
                break;
            }

            case BossMove.WebBlast:
                // flings a blast of webbing onto the roof ahead: it sticks there (jump it)
                Pose = t < w ? BossPose.Windup : BossPose.Attack;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 520), w + 0.7f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Web, X - 30, Y - 70, _spotX, 0.7f, 13f);
                }
                if (t >= w + 0.7f)
                    EndMove();
                break;

            case BossMove.SwingIn:
            {
                // swings down on a web to the roof a little way off, and punches along the roof
                // (a low punch: jump it). Then leaps back up
                const float swing = 0.7f, leap = 0.6f;
                float landX = 420;
                if (t < swing)
                {
                    Pose = BossPose.Swing;
                    float k = Smooth(t / swing);
                    X = _fromX + (landX - _fromX) * k;
                    Y = _fromY + (_floor - _fromY) * MathF.Sin(k * MathF.PI / 2);
                }
                else if (_step == 0)
                {
                    _step = 1;
                    X = landX;
                    Y = _floor;
                    Pose = BossPose.Windup;
                    Strike(BossStrikeKind.Punch, X - Info.HalfWidth, _floor - 14, 9, w);
                }
                else if (t < swing + w)
                    Pose = BossPose.Windup;
                else if (t < swing + w + 0.5f)
                    Pose = BossPose.Attack;
                else if (t < swing + w + 0.5f + leap)
                {
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    IsThreatening = false;
                    Pose = BossPose.Leap;
                    float k = (t - swing - w - 0.5f) / leap;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * k - 110 * MathF.Sin(k * MathF.PI);
                }
                else
                    EndMove();
                break;
            }

            case BossMove.CallSymbiotes:
                // a couple of symbiotes come flying in (punch or kick them, or get out of their way)
                Pose = BossPose.Taunt;
                if (t >= 0.5f && _step == 0)
                {
                    _step = 1;
                    float speed = Lerp(70f, 150f);
                    hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 30, _floor - 120, speed);
                    if (Difficulty > 0.35f)
                        hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 260, _floor - 190, speed);
                }
                if (t >= 1.4f)
                    EndMove();
                break;

            case BossMove.SymbiotePods:
                Pose = BossPose.Spread;
                if (t >= 0.45f && _step == 0)
                {
                    _step = 1;
                    double x = track.ScrollX + World.Width + 40;
                    if (track.RoofAt(x) is float podRoof)
                        hazards.SpawnBossPylon(x, podRoof, 0);
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.SymbioteWall:
                Pose = BossPose.Spread;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, World.Width - 60, w * 0.6f);
                }
                if (_step == 1 && t >= w * 0.6f)
                {
                    _step = 2;
                    _walls.Add(new BossWall(true, _spotX, track.RoofAt(_spotX) ?? _floor));
                    events.Raise(new BossWallRaised(tick, _spotX));
                }
                if (t >= w * 0.6f + 0.6f)
                    EndMove();
                break;

            case BossMove.GooDash:
            {
                // turns into a huge blob of goo, leaps up off the top, and comes crashing down on a
                // spot ahead (marked): the crash sends a shockwave along the roof (jump it)
                const float up = 0.45f, down = 0.45f;
                Pose = BossPose.Blob;
                float landX = 460;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _floor - 8, w + down);
                }
                if (t < up)
                    GlideTo(560, -160, 0, up);
                else if (t < w)
                {
                    X = landX;
                    Y = -160;
                }
                else if (t < w + down)
                {
                    float k = (t - w) / down;
                    X = landX;
                    Y = -160 + (_floor + 160) * k * k;
                }
                else if (_step == 1)
                {
                    _step = 2;
                    Y = _floor;
                    Shockwave(track, X - 40);
                    MarkFrom();
                }
                else if (t < w + down + 0.7f)
                {
                    IsThreatening = false;
                    Pose = BossPose.Leap;
                    float k = (t - w - down) / 0.7f;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * k - 120 * MathF.Sin(k * MathF.PI);
                }
                else
                    EndMove();
                break;
            }

            // ---- Doctor Octopus ----
            case BossMove.SpikeBall:
                // lobs a spiked ball onto the roof ahead: it rolls slowly toward Spider-Man (jump it)
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(440, 540), w + 0.75f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.SpikeBall, X - 20, Y - StiltLift - 70, _spotX, 0.75f, 12f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;

            case BossMove.TentacleLunge:
                // a tentacle shoots out along a line, high (stay down) or low (jump it)
                Pose = t < w ? BossPose.Windup : BossPose.Attack;
                if (_step == 0)
                {
                    _step = 1;
                    Strike(BossStrikeKind.Tentacle, X - 20, StrikeY(_laneY), StrikeHalf(_laneY, LowLane), w);
                }
                if (t >= w + 0.6f)
                    EndMove();
                break;

            case BossMove.TentacleGatling:
            {
                // three tentacles one after another, each with its own warning: there's time to land
                // between them
                Pose = BossPose.Spread;
                float between = Lerp(1.15f, 0.85f);
                float strikeWarn = Lerp(0.75f, 0.55f);
                while (_step < 3 && t >= _step * between)
                {
                    float lane = _step == 0 ? _laneY : (_random.Chance(0.5f) && runner.State == RunnerState.Running ? HighLane : LowLane);
                    Strike(BossStrikeKind.Tentacle, X - 20, StrikeY(lane), StrikeHalf(lane, LowLane), strikeWarn);
                    _step++;
                }
                if (_step >= 3 && t >= 2 * between + strikeWarn + 0.6f)
                    EndMove();
                break;
            }

            case BossMove.LaunchGuards:
                // sends in his flying guards (punch or kick them, or get out of their way)
                Pose = BossPose.Spread;
                if (t >= 0.6f && _step == 0)
                {
                    _step = 1;
                    float speed = Lerp(60f, 140f);
                    int count = Difficulty > 0.45f ? 2 : 1;
                    for (int i = 0; i < count; i++)
                        hazards.SpawnBossMinion(EnemyKind.Flyer, track.ScrollX + World.Width + 30 + i * 260,
                            _floor - 110 - 70 * (i % 2), speed);
                }
                if (t >= 1.6f)
                    EndMove();
                break;

            case BossMove.MiniMissiles:
            {
                // fires two mini missiles up that come down on two spots ahead (jump each)
                Pose = t < w ? BossPose.Windup : BossPose.Spread;
                if (_step == 0)
                {
                    _step = 1;
                    _spotX = WarnSpot(track, _random.NextFloat(400, 450), w + 0.8f);
                    WarnSpot(track, 450 + 260, w + 0.8f);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    LobTo(track, BossShotKind.Missile, X - 20, Y - StiltLift - 80, _spotX, 0.8f, 10f);
                    LobTo(track, BossShotKind.Missile, X - 10, Y - StiltLift - 90, _spotX + 260 + 30, 0.8f, 10f);
                }
                if (t >= w + 0.9f)
                    EndMove();
                break;
            }

            default:
                EndMove();
                break;
        }
    }

    /// <summary>Where he is when he's come up to Spider-Man to be hit (feet)</summary>
    private float OpenY()
    {
        if (Id == BossId.Electro && Phase >= 2)
            return _floor - 150;        // over the live floor: hanging in the air (fly into him)
        if (Id is BossId.GreenGoblin or BossId.Electro)
            return _floor - 4;          // hovering just off the roof, in reach of a punch
        return _floor;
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
        _telegraphs.Clear();
        hazards.ClearForBoss(events, tick);
        events.Raise(new BossPhaseChanged(tick, Id, Phase));
        _attacksLeft = NewCombo();

        if (Id == BossId.Electro && Phase >= 2)
            runner.StartFlappy(track);
        if (Id == BossId.DocOck && Phase >= 3)
        {
            // flat roofs from here (he's not steering through the cutscene)
            _flag = false;
            track.FlatArena = true;
            track.RebuildAhead();
            runner.Ride(track);
        }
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

            case BossId.DocOck when Phase >= 3:
            {
                // the launch: as the alarm goes he walks back to the missile in the bay and climbs
                // up its gantry on his tentacles, onto its nose. It lifts off with him on it, up off
                // the top of the screen; Spider-Man webs up after it, and they land on it in the sky
                duration = LaunchSeconds;
                float t = ModeSeconds, lift = LaunchAlarmSeconds, zip = lift + LaunchLiftSeconds;
                float before = t - dt;
                if (t < lift)
                {
                    int beeps = (int)(t / AlarmEvery);
                    if (before < 0 || (int)(before / AlarmEvery) != beeps)
                        events.Raise(new MissileLaunchBeat(tick, LaunchBeat.Alarm));
                    Pose = MathF.Abs(BayMissileX - X) > 8 ? BossPose.Move : BossPose.Taunt;
                    X += Math.Clamp((BayMissileX - X) * (1 - MathF.Exp(-3 * dt)), -260 * dt, 260 * dt);
                    Y = _floor;
                }
                else if (t < zip)
                {
                    if (before < lift)
                        events.Raise(new MissileLaunchBeat(tick, LaunchBeat.Liftoff));
                    // up he goes, standing on its nose, faster and faster
                    float k = (t - lift) / LaunchLiftSeconds;
                    Pose = BossPose.Taunt;
                    X = BayMissileX;
                    Y = BayMissileNoseY - BayMissileRise(k);
                }
                else if (t < LaunchSkyAt)
                {
                    if (before < zip)
                        events.Raise(new MissileLaunchBeat(tick, LaunchBeat.WebZip));
                    X = HomeX;
                    Y = -300;
                }
                else
                {
                    if (!SkyArena)
                    {
                        SkyArena = true;
                        runner.DropOnto(_floor - 200);
                    }
                    // drops onto the missile ahead of him
                    float k = Math.Clamp((t - LaunchSkyAt) / (LaunchSeconds - LaunchSkyAt - 0.2f), 0f, 1f);
                    Pose = k < 1 ? BossPose.Move : BossPose.Taunt;
                    X = HomeX;
                    Y = -160 + (_floor + 160) * k * k;
                    if (k >= 1 && before < t && !_flag)
                    {
                        _flag = true;
                        events.Raise(new MissileLaunchBeat(tick, LaunchBeat.Touchdown));
                    }
                }
                break;
            }

            default:
                // a breather: he backs off to where he hangs out
                Pose = BossPose.Taunt;
                X += (HomeX - X) * (1 - MathF.Exp(-3 * dt));
                Y += (HomeY - Y) * (1 - MathF.Exp(-4 * dt));
                break;
        }
        if (ModeSeconds >= duration)
        {
            track.FlatArena = false;
            SetMode(BossMode.Fighting);
            _cooldown = 0.8f;
        }
    }

    /// <summary>How far the bay's missile has risen (pixels) at this point of its lift (0 to 1)</summary>
    public static float BayMissileRise(float k) => (World.Height + 520) * k * k;

    /// <summary>Where the missile in the underwater bay is on screen, this far into the stage (it drifts slowly left)</summary>
    public static float BayMissileScreenX(double metersIntoStage) => MathF.Round(500 - (float)Math.Clamp(metersIntoStage, 0, 1600) * 0.2f);

    // ================================================================================
    // getting hit
    // ================================================================================

    private void CheckBody(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        if (runner.State == RunnerState.Dead)
            return;

        var hurt = HurtBoxOn(track);
        var lethal = HazardField.LethalBox(track, runner);
        bool attackHit = runner.IsAttackActive && HazardField.AttackBox(track, runner).Overlaps(hurt);
        bool touching = lethal.Overlaps(hurt);
        double middleX = (hurt.Left + hurt.Right) / 2;
        float middleY = (hurt.Top + hurt.Bottom) / 2;

        // open: any hit lands (a punch, a kick, coming down on him, running into him)
        if (IsOpen)
        {
            if (attackHit || touching)
            {
                bool fromAbove = runner.State == RunnerState.Airborne && runner.FeetY <= hurt.Top + StompReach;
                TakeHit(track, runner, hazards, essence, events, tick, middleX, fromAbove ? hurt.Top : middleY);
                if (fromAbove)
                {
                    runner.AutoAttack(AttackKind.AirKick);
                    runner.BounceOff(track);
                }
            }
            return;
        }

        // not open: hits bounce off (it says so), touching him does nothing, unless his body's
        // coming at you
        if (attackHit && runner.AttackStartTick != _lastBlocked)
        {
            _lastBlocked = runner.AttackStartTick;
            events.Raise(new BossBlocked(tick, Id, hurt.Left, middleY));
        }
        if (BodyIsDeadly && touching && !hazards.IsInvulnerable)
            hazards.KillBy(track, runner, RunEndReason.Boss, middleX, middleY);
    }

    private long _lastBlocked = -1;

    private void TakeHit(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick, double x, float y)
    {
        HitsTaken++;
        SinceHit = 0;
        if (runner.IsAttacking)
            runner.AttackLanded();
        hazards.GrantInvulnerability(RunnerSafeAfterHitSeconds);
        _strikes.Clear();
        _telegraphs.Clear();
        IsOpen = false;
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
        // reels back, then a new run of attacks
        _attacksLeft = NewCombo();
        SetMode(BossMode.Hurt);
    }

    private void Defeat(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        SetMode(BossMode.Defeated);
        _shots.Clear();
        _strikes.Clear();
        _walls.Clear();
        _telegraphs.Clear();
        hazards.ClearForBoss(events, tick);
        runner.EndFlappy();
        int value = BaseEssence + EssencePerHit * MaxHits;
        double x = track.ScrollX + X;
        float y = Y - StiltLift - Info.Height / 2;
        essence.SpawnBurst(x, y, value, _random);
        events.Raise(new BossDefeated(tick, Id, x, y, value));
    }

    // ================================================================================
    // shots, strikes, walls, warnings
    // ================================================================================

    private void UpdateTelegraphs(float dt)
    {
        for (int i = 0; i < _telegraphs.Count; i++)
        {
            var telegraph = _telegraphs[i];
            telegraph.Age += dt;
            if (telegraph.Kind == BossTelegraphKind.Lane)
                telegraph.X = _lastScroll + X - Info.HalfWidth;     // the line runs from wherever he is
            if (telegraph.Age >= telegraph.Seconds)
                _telegraphs.RemoveAt(i--);
        }
    }

    private void UpdateShots(RooftopTrack track, Runner runner, HazardField hazards, float dt, double scrollDelta)
    {
        bool alive = runner.State != RunnerState.Dead;
        for (int i = 0; i < _shots.Count; i++)
        {
            var shot = _shots[i];
            shot.Age += dt;

            if (shot.IsLanded)
            {
                // sitting on the roof, moving with it (plus rolling, for some), and following it
                // up and down
                shot.LandedSeconds += dt;
                shot.X += shot.VelocityX * dt;
                if (track.RoofAt(shot.X) is float under)
                    shot.Y = under - shot.Radius;
                else
                    shot.Y += 400 * dt;
            }
            else
            {
                shot.VelocityY += shot.Gravity * dt;
                shot.X += shot.VelocityX * dt + scrollDelta;
                shot.Y += shot.VelocityY * dt;

                // a thrown thing lands on the roof and stays (an obstacle); a straight shot goes on
                if (shot.Gravity > 0 && track.RoofAt(shot.X) is float roof && shot.Y + shot.Radius >= roof && shot.VelocityY >= 0)
                {
                    shot.IsLanded = true;
                    shot.Y = roof - shot.Radius;
                    shot.VelocityY = 0;
                    shot.VelocityX = shot.Kind == BossShotKind.SpikeBall ? -Lerp(50f, 90f) : 0;
                    shot.Gravity = 0;
                }
            }

            if (alive && !hazards.IsInvulnerable
                && HazardField.LethalBox(track, runner).DistanceTo(shot.X, shot.Y) <= shot.HitRadius)
            {
                _shots.RemoveAt(i--);
                hazards.KillBy(track, runner, RunEndReason.Boss, shot.X, shot.Y);
                alive = false;
                continue;
            }

            float screenX = (float)(shot.X - track.ScrollX);
            if (screenX < -60 || screenX > World.Width + 600 || shot.Y > World.Height + 60 || shot.Y < -400)
                _shots.RemoveAt(i--);
        }
    }

    private void UpdateStrikes(RooftopTrack track, Runner runner, HazardField hazards, float dt)
    {
        for (int i = 0; i < _strikes.Count; i++)
        {
            var strike = _strikes[i];
            strike.Age += dt;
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
                yield return (shot.X, shot.Y, 0.5f + 0.5f * Math.Clamp(1 - (float)(shot.X - head) / 600f, 0f, 1f));
        }
        foreach (var strike in _strikes)
        {
            if (strike.IsWarning)
                yield return (track.ScrollX + strike.FromX - 60, strike.Y, 0.6f + 0.4f * Math.Clamp(strike.Age / strike.WarnSeconds, 0f, 1f));
        }
        foreach (var telegraph in _telegraphs)
            yield return (telegraph.X, telegraph.Y, 0.5f + 0.5f * telegraph.Progress);
        foreach (var wall in _walls)
        {
            if (!wall.IsBroken && wall.X > head)
                yield return (wall.X, runner.FeetY - 30, 0.4f + 0.5f * Math.Clamp(1 - (float)(wall.X - head) / 500f, 0f, 1f));
        }
        if (BodyIsDeadly)
            yield return (track.ScrollX + X, Y - Info.Height / 2, 0.9f);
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
        _telegraphs.Clear();
        _lastScroll = track.ScrollX;
        if (Mode is BossMode.Defeated or BossMode.Gone)
            return;
        Move = BossMove.None;
        MoveSeconds = 0;
        IsOpen = false;
        IsThreatening = false;
        BodyIsDeadly = false;
        if (Mode != BossMode.PhaseChange)
            SetMode(BossMode.Fighting);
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
