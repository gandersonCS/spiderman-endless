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
    /// <summary>
    /// Beaten: he hangs there in the air, stunned, and Spider-Man leaps up to him and gets to hit
    /// him as fast as he can (every hit adds to the combo and drops essence) until time's up
    /// </summary>
    Finisher,
    /// <summary>Beaten: knocked flying</summary>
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
    BoltShot, CallPylons, ShockBall, LightningBeam,
    // Venom
    SwingIn, Pounce, WebBlast, CallSymbiotes, SymbiotePods, SymbioteWall, GooDash,
    // Doctor Octopus
    SpikeBall, TentacleLunge, LaunchGuards, MiniMissiles, TentacleGatling,
    // the final boss (the dark suit Spider-Man): he fights like Spider-Man
    SwingKick, SwingPunch, Uppercut, DarkWebShot, GunShot, DarkPumpkins, WebLines, DarkPylons,
    // ...and his spider mech, walking through 2099 behind him (the thing Electro was powering)
    MechLaser,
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
    /// <summary>Sandman's grenade going off in the air: a cloud of sand for a moment</summary>
    SandBurst,
    /// <summary>The final boss's gun: a bullet straight along the line he aimed</summary>
    Bullet,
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

    public BossShotKind Kind { get; internal set; }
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
    /// Thrown to a spot in the air instead of onto the roof: it stops there after
    /// <see cref="ArriveSeconds"/> and hangs (moving with the city, like anything on a roof).
    /// A sand grenade goes off instead (<see cref="BossShotKind.SandBurst"/>)
    /// </summary>
    public bool Floats { get; internal set; }

    /// <summary>For one thrown into the air: how long it takes to get there</summary>
    public float ArriveSeconds { get; internal set; }

    /// <summary>A sand cloud is only there this long</summary>
    public const float BurstSeconds = 0.45f;

    /// <summary>
    /// The size of the part that's deadly, a bit smaller than it's drawn (so a jump that looks
    /// like it cleared it did)
    /// </summary>
    public float HitRadius => Kind == BossShotKind.SandBurst ? Radius * 0.8f : IsLanded ? Radius * 0.6f : Radius * 0.75f;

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
    /// <summary>Something's going to end up at this spot in the air (it hangs there, or goes off)</summary>
    Air,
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

    /// <summary>A lane's half height; an air mark's size</summary>
    public float Radius { get; internal set; } = 16;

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
    /// <summary>The final boss's long web line, shot straight across along a line</summary>
    WebLine,
    /// <summary>His spider mech's eye laser, from the background straight across along a line</summary>
    MechLaser,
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

    /// <summary>
    /// Everything a boss throws flies this much of its old time (faster). The warning before it
    /// (the wind-up and the mark on the roof) is the time to react; the throw itself is quick
    /// </summary>
    public const float ShotFlightScale = 0.6f;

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
        MaxHits = id == BossId.FinalBoss ? Bosses.FinalBossHitsFor(difficulty) : maxHits;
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

    // ---- the close strike (the opening): see BossMove.Approach ----

    /// <summary>How long he winds up (lit white, open to a hit), early on and at the hardest</summary>
    public const float EasyStrikeWindupSeconds = 0.85f;
    public const float HardStrikeWindupSeconds = 0.55f;

    /// <summary>How long the strike itself is deadly</summary>
    public const float StrikeSeconds = 0.15f;

    /// <summary>
    /// A low strike covers from the roof up to this high (jump it: a full jump clears it easily,
    /// a tap doesn't); a high one from <see cref="HighStrikeBottom"/> up to <see cref="HighStrikeTop"/>
    /// over the roof (over his head standing; jumping puts him in it)
    /// </summary>
    public const float LowStrikeTop = 46f;
    public const float HighStrikeBottom = 70f;
    public const float HighStrikeTop = 140f;

    /// <summary>The strike reaches this far back past where Spider-Man stands</summary>
    public const float StrikeReachBehind = 40f;

    private float StrikeWindupSeconds => Lerp(EasyStrikeWindupSeconds, HardStrikeWindupSeconds) * (IsFinal ? 0.9f : 1f);

    /// <summary>True for the final boss: the hardest fight, so everything's a bit quicker</summary>
    private bool IsFinal => Id == BossId.FinalBoss;

    /// <summary>True for a high strike (stay down), false for a low one (jump)</summary>
    public bool StrikeIsHigh { get; private set; }

    /// <summary>True while the strike is out (deadly)</summary>
    public bool IsStriking { get; private set; }

    /// <summary>Middle of the strike's band (y)</summary>
    public float StrikeLaneY => StrikeIsHigh ? _floor - (HighStrikeBottom + HighStrikeTop) / 2 : _floor - LowStrikeTop / 2;

    private float StrikeHalfHeight => StrikeIsHigh ? (HighStrikeTop - HighStrikeBottom) / 2 : LowStrikeTop / 2;

    /// <summary>Where the strike is deadly: the band, from his front back past Spider-Man</summary>
    public HitBox StrikeBoxOn(RooftopTrack track)
        => new(track.ScrollX + RooftopTrack.RunnerX - StrikeReachBehind, StrikeLaneY - StrikeHalfHeight,
            track.ScrollX + X, StrikeLaneY + StrikeHalfHeight);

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
    private BossMove? _waitingMove;        // picked, but waiting for his obstacle to go by first
    private int _attacksLeft;
    private BossMove _lastMove;
    private int _step;
    private float _fromX, _fromY;
    private float _laneY;
    private float _warn;
    private double _spotX;
    private bool _flag;
    private bool _two;
    private float _spotY;
    private double _spot2X;
    private float _spot2Y;
    private float _mark;
    private float _aimSeconds, _aimDuration;
    private float _clock;

    /// <summary>True while he's aiming a shot at Spider-Man (the view draws the line it'll go along)</summary>
    public bool IsAiming { get; private set; }

    /// <summary>True for the last moment of an aim, once the line's stopped following him</summary>
    public bool AimLocked { get; private set; }

    /// <summary>How far through the aim he is, 0 to 1</summary>
    public float AimProgress { get; private set; }

    /// <summary>Where an aimed shot will come from (screen), and which way it'll go (a unit vector)</summary>
    public float AimFromX { get; private set; }
    public float AimFromY { get; private set; }
    public float AimX { get; private set; } = -1;
    public float AimY { get; private set; }

    /// <summary>Rhino's charge: only this much of him (from the roof up) is deadly, so a jump clears it</summary>
    public const float ChargeHeight = 66f;

    /// <summary>The roof the fight is on</summary>
    public float Floor => _floor;

    /// <summary>Where he hangs back between moves (screen x)</summary>
    public float HomeX => Id switch
    {
        BossId.Rhino => 560,
        BossId.Sandman => 580,
        BossId.DocOck => Phase == 2 ? 700 : 600,
        BossId.Venom => 620,
        BossId.FinalBoss => 610,
        _ => 600,
    };

    /// <summary>Feet height where he hangs back</summary>
    public float HomeY => Id switch
    {
        BossId.GreenGoblin => _floor - 140,
        BossId.Electro => _floor - 150,
        BossId.Venom => _floor - 140,
        BossId.FinalBoss => _floor - 150,      // swinging up there, like Spider-Man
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
        BossId.Venom => 34,
        BossId.FinalBoss => 24,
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

    /// <summary>
    /// The part of him that's deadly while his body's coming at you: all of him, except Rhino's
    /// head-down charge (just his horn and shoulders, low enough to jump)
    /// </summary>
    public HitBox DeadlyBoxOn(RooftopTrack track)
    {
        if (Id == BossId.Rhino && Move == BossMove.HornCharge)
            return HitBox.Standing(track.ScrollX + X, Y, Info.HalfWidth * 0.85f, ChargeHeight);
        // a dash through the air: just the band his warning showed
        if (Move is BossMove.GliderDive or BossMove.Pounce or BossMove.SwingKick)
            return HitBox.Standing(track.ScrollX + X, _laneY + DashHalfHeight, Info.HalfWidth * 0.8f, DashHalfHeight * 2);
        return HurtBoxOn(track);
    }

    /// <summary>Half the height of what's deadly in a dash through the air (and of its warning)</summary>
    public const float DashHalfHeight = 18f;

    /// <summary>
    /// The line a dash through the air goes along: at Spider-Man's height when he's up in the air,
    /// but never low enough to touch someone standing on the roof (so getting down onto the roof
    /// always gets out of the way). On the roof, just over his head (stay down)
    /// </summary>
    private float DashLane(Runner runner)
    {
        float highest = _floor - HazardField.RunnerHeight - 14 - DashHalfHeight;
        if (runner.State == RunnerState.Running)
            return highest;
        float chest = runner.FeetY - HazardField.RunnerHeight / 2;
        return Math.Clamp(chest, 60, highest);
    }

    // ================================================================================
    // pacing: how long things take (easier at the start of a run, harder further on)
    // ================================================================================

    private float Lerp(float easy, float hard) => easy + (hard - easy) * Difficulty;

    /// <summary>How long an attack winds up (with its warning showing) before it comes</summary>
    private float WarnSeconds => Lerp(1.0f, 0.62f) * (1 - 0.05f * (Phase - 1)) * (IsFinal ? 0.85f : 1f);

    /// <summary>A breather between attacks (so he's landed from the last jump before the next)</summary>
    private float NextCooldown() => Lerp(0.95f, 0.55f) * _random.NextFloat(0.9f, 1.15f) * (IsFinal ? 0.7f : 1f);

    /// <summary>How many attacks before the next opening: 3 to 5 (the final boss's last phase, 4 to 6)</summary>
    private int NewCombo() => (IsFinal && Phase >= 4 ? 4 : 3) + (int)(_random.NextFloat() * 2.999f);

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
                UpdateObstacles(track, hazards, dt);
                if (Move == BossMove.None)
                {
                    Settle(dt);
                    _cooldown -= dt;
                    if (_cooldown <= 0 && runner.State != RunnerState.Dead && !HoldMoves)
                    {
                        // the close strike waits until his last obstacle's gone by (one thing at a time).
                        // So does everything the final boss does but his aimed shots (a lane or a strike
                        // over a pylon can leave no way through: jump the pylon into the line, or stay
                        // down and hit it)
                        // (the move he picked waits: picking again would favour the ones that don't)
                        var next = _waitingMove ?? PickMove();
                        bool waits = next == BossMove.Approach
                            || (IsFinal && next is not (BossMove.DarkWebShot or BossMove.GunShot));
                        if (waits && ForcedMove == null && ObstacleOnTheWay(track, hazards))
                        {
                            _waitingMove = next;
                            _cooldown = 0.25f;
                        }
                        else
                        {
                            _waitingMove = null;
                            StartMove(next, track, runner, hazards, events, tick);
                        }
                    }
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
            case BossMode.Finisher:
                UpdateFinisher(track, runner, hazards, essence, events, tick);
                break;
            case BossMode.Defeated when IsFinal:
                UpdateEnding(track, runner, hazards, events, tick, dt);
                break;
            case BossMode.Defeated:
                Pose = BossPose.Down;
                if (_finished)
                {
                    // the last hit knocks him flying, up and away off the right
                    X += 420 * dt;
                    Y += (-320 + 900 * ModeSeconds) * dt;
                    if (ModeSeconds >= FinisherReturnSeconds + 0.8f)
                        track.FlatArena = false;
                }
                else
                {
                    X += 60 * dt;
                    Y = MathF.Min(_floor, Y + 420 * dt * MathF.Min(1, ModeSeconds * 2));
                }
                if (ModeSeconds >= DefeatSeconds)
                {
                    track.FlatArena = false;
                    SetMode(BossMode.Gone);
                }
                break;
        }

        // up on Doc Ock's missile it's one long flat missile, no steps or gaps
        if (SkyArena && Mode != BossMode.Gone)
            track.FlatArena = true;

        UpdateStilts(dt);
        UpdateTelegraphs(dt);
        UpdateShots(track, runner, hazards, dt, scrollDelta);
        UpdateStrikes(track, runner, hazards, events, tick, dt);
        UpdateWalls(track, runner, hazards, events, tick, dt);
        if (Mode == BossMode.Fighting)
            CheckBody(track, runner, hazards, essence, events, tick);
    }

    private void SetMode(BossMode mode)
    {
        Mode = mode;
        ModeSeconds = 0;
        _waitingMove = null;
        IsOpen = false;
        IsStriking = false;
        IsThreatening = false;
        BodyIsDeadly = false;
        StopAiming();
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
        IsOpen = false;
        IsStriking = false;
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
        if (Mode is BossMode.Defeated or BossMode.Gone or BossMode.Finisher)
            want = 0;
        else if (LaunchCinematic && ModeSeconds >= LaunchAlarmSeconds)
            want = 0;      // standing on the missile
        else if (LaunchCinematic)
            want = MathF.Max(0, _floor - BayMissileNoseY - 10) * Smooth((ModeSeconds - 0.5f) / (LaunchAlarmSeconds - 0.6f));
        else if (Move == BossMove.Approach && MoveSeconds > 0.3f)
            want = 0;      // down off his tentacles to Spider-Man, worn out
        else if (Phase == 2)
            want = 100 + 22 * MathF.Sin(_clock * 1.7f);      // high up off to the side
        else
            want = 62 + 18 * MathF.Sin(_clock * 2.2f);
        StiltLift += (want - StiltLift) * (1 - MathF.Exp(-6 * dt));
    }

    // ================================================================================
    // picking moves: a run of attacks, then the opening
    // ================================================================================

    private (BossMove Move, float Weight)[] AttacksNow() => (Id, Phase) switch
    {
        (BossId.GreenGoblin, 1) => new[] { (BossMove.PumpkinBomb, 3f), (BossMove.FingerZap, 3f), (BossMove.GliderDive, 1.5f) },
        (BossId.GreenGoblin, _) => new[] { (BossMove.PumpkinBomb, 2.5f), (BossMove.FingerZap, 2.5f), (BossMove.GliderDive, 3f) },
        (BossId.Rhino, _) => new[] { (BossMove.Stomp, 2f), (BossMove.Debris, 2.5f), (BossMove.HornCharge, 3f) },
        (BossId.Sandman, _) => new[] { (BossMove.Sandball, 3f), (BossMove.SandPunch, 2.5f), (BossMove.SandWall, 1.5f),
            (BossMove.SandRise, 2f) },
        (BossId.Electro, 1) => new[] { (BossMove.BoltShot, 3f), (BossMove.LightningBeam, 2.5f), (BossMove.ShockBall, 2f),
            (BossMove.CallPylons, 1.5f) },
        // supercharged: the same moves, more of each (two bolts, two beams, two pylons)
        (BossId.Electro, _) => new[] { (BossMove.BoltShot, 3f), (BossMove.LightningBeam, 2.5f), (BossMove.ShockBall, 2f),
            (BossMove.CallPylons, 1.5f) },
        (BossId.Venom, 1) => new[] { (BossMove.Pounce, 3f), (BossMove.WebBlast, 3f) },
        (BossId.Venom, 2) => new[] { (BossMove.Pounce, 2f), (BossMove.WebBlast, 2.5f), (BossMove.SwingIn, 3f) },
        (BossId.Venom, _) => new[] { (BossMove.GooDash, 2.5f), (BossMove.CallSymbiotes, 1.5f), (BossMove.SymbiotePods, 1.5f),
            (BossMove.SymbioteWall, 1.5f), (BossMove.WebBlast, 2f), (BossMove.SwingIn, 1.5f) },
        (BossId.DocOck, 1) => new[] { (BossMove.TentacleLunge, 3f), (BossMove.SpikeBall, 3f) },
        (BossId.DocOck, 2) => new[] { (BossMove.LaunchGuards, 4f), (BossMove.TentacleLunge, 2f), (BossMove.SpikeBall, 1f) },
        (BossId.DocOck, _) => new[] { (BossMove.MiniMissiles, 3f), (BossMove.TentacleGatling, 2.5f), (BossMove.TentacleLunge, 2f) },
        // the final boss fights like Spider-Man: swinging in to punch and kick, webs, and more of
        // everything every phase (his gun from phase 2, his pylons and web lines, and in the last
        // phase all of it)
        (BossId.FinalBoss, 1) => new[] { (BossMove.SwingKick, 3f), (BossMove.SwingPunch, 3f), (BossMove.DarkWebShot, 2.5f),
            (BossMove.DarkPumpkins, 1.5f) },
        (BossId.FinalBoss, 2) => new[] { (BossMove.SwingKick, 2.5f), (BossMove.SwingPunch, 2f), (BossMove.Uppercut, 2f),
            (BossMove.DarkWebShot, 2f), (BossMove.GunShot, 3f), (BossMove.DarkPumpkins, 1.5f), (BossMove.MechLaser, 1.5f) },
        (BossId.FinalBoss, 3) => new[] { (BossMove.SwingKick, 2f), (BossMove.Uppercut, 2f), (BossMove.GunShot, 2.5f),
            (BossMove.WebLines, 3f), (BossMove.DarkPylons, 2f), (BossMove.DarkPumpkins, 1.5f), (BossMove.DarkWebShot, 1.5f),
            (BossMove.MechLaser, 2f) },
        (BossId.FinalBoss, _) => new[] { (BossMove.SwingKick, 2f), (BossMove.SwingPunch, 1.5f), (BossMove.Uppercut, 2f),
            (BossMove.DarkWebShot, 2f), (BossMove.GunShot, 2.5f), (BossMove.WebLines, 2.5f), (BossMove.DarkPylons, 2f),
            (BossMove.DarkPumpkins, 2f), (BossMove.MechLaser, 2.5f) },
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

    private void StartMove(BossMove move, RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick)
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
        _two = false;
        _mark = 0;
        StopAiming();
        _fromX = X;
        _fromY = Y;
        _warn = WarnSeconds;
        // high shots only when he's on the roof to stay down (a high one at a swing would be no warning at all)
        bool grounded = runner.State == RunnerState.Running;
        // (and never a stay-down shot while one of his obstacles is coming that needs jumping)
        bool high = grounded && _random.Chance(0.5f);
        _laneY = high && !ObstacleOnTheWay(track, hazards) ? HighLane : LowLane;
        IsOpen = false;
        IsStriking = false;
        IsThreatening = move != BossMove.Approach;
        BodyIsDeadly = false;
        events.Raise(new BossAttacked(tick, Id, move, track.ScrollX + X, Y - Info.Height / 2));
        if (IsThreatening)
            events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Boss));
    }

    private void EndMove()
    {
        StopAiming();
        Move = BossMove.None;
        MoveSeconds = 0;
        IsOpen = false;
        IsStriking = false;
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
    private void WarnLane(RooftopTrack track, float y, float seconds, float halfHeight = 8)
        => _telegraphs.Add(new BossTelegraph(BossTelegraphKind.Lane, track.ScrollX + X - Info.HalfWidth, y, seconds)
        {
            Radius = halfHeight,
        });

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
    private float StrikeY(float lane) => lane == LowLane ? _floor - 14 : lane;
    private static float StrikeHalf(float lane, float low) => lane == low ? 9f : 10f;

    /// <summary>
    /// The line for an attack along a line: on the roof, low (jump it) or high (stay down); up in
    /// the air, at his height (so staying up there swinging is no way out)
    /// </summary>
    private float AttackLane(Runner runner)
    {
        if (runner.State == RunnerState.Running)
            return _random.Chance(0.5f) ? HighLane : LowLane;
        float chest = runner.FeetY - HazardField.RunnerHeight / 2;
        return Math.Clamp(chest, 50, LowLane);
    }

    /// <summary>
    /// Picks where a bomb goes and marks it: a spot on the roof ahead, or (in the air) a spot ahead
    /// at Spider-Man's height (if he's on the roof, at the height a jump would take him through)
    /// </summary>
    private void PlaceBomb(RooftopTrack track, Runner runner, bool air, float screenX, float inSeconds, out double x, out float y)
    {
        if (!air)
        {
            x = WarnSpot(track, screenX, inSeconds);
            y = 0;
            return;
        }
        float chest = runner.FeetY - HazardField.RunnerHeight / 2;
        y = runner.State == RunnerState.Running ? _floor - 120 : Math.Clamp(chest, 60, _floor - 60);
        x = track.ScrollX + screenX + MathF.Max(0, track.Speed) * inSeconds;
        _telegraphs.Add(new BossTelegraph(BossTelegraphKind.Air, x, y, inSeconds));
    }

    private void ThrowBomb(RooftopTrack track, BossShotKind kind, float fromX, float fromY, bool air, double x, float y,
        float seconds, float radius)
    {
        if (air)
            LobToAir(track, kind, fromX, fromY, x, y, seconds, radius);
        else
            LobTo(track, kind, fromX, fromY, x, seconds, radius);
    }

    /// <summary>
    /// Where a sand grenade's going to go off in the air: right where Spider-Man is now, when it
    /// gets there (so staying put gets him; moving off the mark doesn't). Marks it
    /// </summary>
    private (double X, float Y) BurstSpot(RooftopTrack track, Runner runner, float inSeconds)
    {
        float chest = runner.FeetY - HazardField.RunnerHeight / 2;
        float y = Math.Clamp(chest, 60, _floor - HazardField.RunnerHeight / 2);
        double x = track.ScrollX + RooftopTrack.RunnerX + 16 + MathF.Max(0, track.Speed) * inSeconds;
        _telegraphs.Add(new BossTelegraph(BossTelegraphKind.Air, x, y, inSeconds) { Radius = SandBurstRadius });
        return (x, y);
    }

    /// <summary>Throws something in an arc to a spot in the air (track x, y), where it stops (or goes off)</summary>
    private void LobToAir(RooftopTrack track, BossShotKind kind, float fromX, float fromY, double spotX, float spotY,
        float seconds, float radius)
    {
        const float gravity = 900f;
        float toX = (float)(spotX - track.ScrollX) - MathF.Max(0, track.Speed) * seconds;
        float vx = (toX - fromX) / seconds;
        float vy = (spotY - fromY - 0.5f * gravity * seconds * seconds) / seconds;
        _shots.Add(new BossShot(kind, track.ScrollX + fromX, fromY, vx, vy, radius, gravity)
        {
            Floats = true,
            ArriveSeconds = seconds,
        });
    }

    /// <summary>How big a sand grenade's cloud is when it goes off</summary>
    public const float SandBurstRadius = 30f;

    // ---- aiming like a soldier with a gun ----

    /// <summary>How long he aims before a shot (a bit longer than a soldier: he's further away)</summary>
    private float AimSeconds => Lerp(1.05f, 0.8f) * (IsFinal ? 0.85f : 1f);

    /// <summary>Where his shots come from (screen): his hand</summary>
    private (float X, float Y) Muzzle => Id switch
    {
        BossId.GreenGoblin => (X - Info.HalfWidth - 8, Y - Info.Height * 0.62f),
        BossId.Electro => (X - Info.HalfWidth - 6, Y - Info.Height * 0.62f),
        BossId.FinalBoss => (X - Info.HalfWidth - 10, Y - Info.Height * 0.66f),
        _ => (X - Info.HalfWidth - 4, Y - Info.Height * 0.6f),
    };

    /// <summary>
    /// Aims a shot at Spider-Man like a soldier aims his gun: the line follows his chest, then holds
    /// still for the last moment (that's the time to move), then the shot goes straight along it.
    /// True the tick it fires
    /// </summary>
    private bool AimAndFire(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, BossShotKind kind, float duration, float radius, float dt)
    {
        if (!IsAiming)
        {
            IsAiming = true;
            AimLocked = false;
            _aimSeconds = 0;
            _aimDuration = duration;
        }
        _aimSeconds += dt;
        var (mx, my) = Muzzle;
        AimFromX = mx;
        AimFromY = my;
        if (!AimLocked)
        {
            float tx = RooftopTrack.RunnerX - mx, ty = runner.FeetY - HazardField.RunnerHeight * 0.5f - my;
            float length = MathF.Sqrt(tx * tx + ty * ty);
            if (length > 1)
            {
                AimX = tx / length;
                AimY = ty / length;
            }
            if (_aimSeconds >= _aimDuration - HazardField.AimLockSeconds)
                AimLocked = true;
        }
        AimProgress = Math.Clamp(_aimSeconds / _aimDuration, 0f, 1f);
        if (_aimSeconds < _aimDuration)
            return false;
        float speed = Lerp(HazardField.EasyBulletSpeed, HazardField.HardBulletSpeed);
        _shots.Add(new BossShot(kind, track.ScrollX + mx, my, AimX * speed, AimY * speed, radius));
        events.Raise(new BulletFired(tick, track.ScrollX + mx, my));
        StopAiming();
        return true;
    }

    private void StopAiming()
    {
        IsAiming = false;
        AimLocked = false;
        AimProgress = 0;
    }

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
            // ---- the opening, earned: he comes right up to Spider-Man and winds up a close strike.
            // While he winds up he's lit white: hit him then (punch, kick, land on him) and it's a
            // hit. Or dodge it: a low strike (jump it) or a high one (stay down), as the red band
            // shows. Get caught by the strike and that's the run ----
            case BossMove.Approach:
            {
                const float come = 0.7f, leave = 0.6f;
                float windup = StrikeWindupSeconds;
                float closeY = OpenY();
                if (t < come)
                {
                    Pose = BossPose.Move;
                    GlideTo(CloseX, closeY, 0, come);
                }
                else if (t < come + windup)
                {
                    X = CloseX;
                    Y = closeY;
                    Pose = BossPose.Windup;
                    if (!IsOpen)
                    {
                        OpenSeconds = 0;
                        StrikeIsHigh = runner.State == RunnerState.Running && _random.Chance(0.5f);
                        WarnLane(track, StrikeLaneY, windup, StrikeHalfHeight);
                        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Boss));
                    }
                    IsOpen = true;
                    IsThreatening = false;
                }
                else if (t < come + windup + StrikeSeconds)
                {
                    // the strike: too late to hit him now
                    IsOpen = false;
                    IsThreatening = true;
                    IsStriking = true;
                    Pose = BossPose.Attack;
                    if (runner.State != RunnerState.Dead && !hazards.IsInvulnerable
                        && HazardField.LethalBox(track, runner).Overlaps(StrikeBoxOn(track)))
                        hazards.KillBy(track, runner, RunEndReason.Boss, track.ScrollX + X - Info.HalfWidth, StrikeLaneY);
                }
                else if (t < come + windup + StrikeSeconds + leave)
                {
                    // dodged it: he backs off (nothing for it but staying alive)
                    IsStriking = false;
                    IsThreatening = false;
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    Pose = BossPose.Move;
                    GlideTo(HomeX, HomeY, come + windup + StrikeSeconds, leave);
                }
                else
                    EndMove();
                break;
            }

            // ---- Green Goblin ----
            case BossMove.PumpkinBomb:
            {
                // throws a pumpkin bomb onto the roof ahead (it sits there ticking: jump it) or up
                // to a spot in the air at Spider-Man's height (it hangs there: go over or under it).
                // Further on, two: one of each
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                float flight = ShotFlightScale * 0.75f;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.5f);
                    _two = Phase >= 2 || Difficulty > 0.5f;
                    PlaceBomb(track, runner, _flag, _random.NextFloat(420, 500), w + flight, out _spotX, out _spotY);
                    if (_two)
                        PlaceBomb(track, runner, !_flag, 500 + 260, w + flight, out _spot2X, out _spot2Y);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    ThrowBomb(track, BossShotKind.Pumpkin, X - 20, Y - 50, _flag, _spotX, _spotY, flight, 12f);
                    if (_two)
                        ThrowBomb(track, BossShotKind.Pumpkin, X - 20, Y - 50, !_flag, _spot2X, _spot2Y, flight, 12f);
                }
                if (t >= w + flight + 0.1f)
                    EndMove();
                break;
            }

            case BossMove.FingerZap:
            {
                // points a finger at Spider-Man the way a soldier aims a gun: the line follows him,
                // then holds still for a moment (get off it), and the zap goes straight along it.
                // Twice in a row, further on
                int zaps = Phase >= 2 || Difficulty > 0.5f ? 2 : 1;
                Y += (HomeY - 10 - Y) * (1 - MathF.Exp(-3 * dt));
                if (_step < zaps)
                {
                    if (t < _mark)
                        Pose = BossPose.Attack;
                    else
                    {
                        Pose = BossPose.Charge;
                        if (AimAndFire(track, runner, events, tick, BossShotKind.Zap, _step == 0 ? AimSeconds : AimSeconds * 0.8f, 6f, dt))
                        {
                            _step++;
                            _mark = t + 0.4f;
                        }
                    }
                }
                else
                {
                    Pose = BossPose.Attack;
                    if (t >= _mark + 0.2f)
                        EndMove();
                }
                break;
            }

            case BossMove.GliderDive:
            {
                // gets level with a line and flies along it on the glider, right through where
                // Spider-Man is and off the left, then comes back around. On the roof the line's just
                // over his head (stay down); up in the air it's at his height (get off it)
                if (_step == 0)
                {
                    _step = 1;
                    _laneY = DashLane(runner);
                    WarnLane(track, _laneY, w, DashHalfHeight);
                }
                float skimY = _laneY + Info.Height / 2;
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
            {
                // tears up a chunk of roof and throws it: onto the roof ahead (jump it), or hard and
                // flat along a line (at his height if he's up in the air)
                Pose = t < w ? BossPose.Crouch : BossPose.Throw;
                Y = _floor;
                float flight = ShotFlightScale * 0.75f;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.4f);
                    if (_flag)
                    {
                        _laneY = AttackLane(runner);
                        WarnLane(track, _laneY, w);
                    }
                    else
                        _spotX = WarnSpot(track, _random.NextFloat(380, 500), w + flight);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    if (_flag)
                        FireAlong(track, BossShotKind.Rubble, _laneY, Lerp(620f, 780f), 13f);
                    else
                        LobTo(track, BossShotKind.Rubble, X - 30, Y - 100, _spotX, flight, 12f);
                }
                if (t >= w + 0.8f)
                    EndMove();
                break;
            }

            case BossMove.HornCharge:
            {
                // paws the ground, then charges head down along the roof, right past Spider-Man and
                // off the left (jump him: his lowered horn and shoulders are all that's deadly), and
                // comes back in from the right
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    WarnLane(track, _floor - ChargeHeight / 2, w, ChargeHeight / 2);
                }
                if (t < w)
                    Pose = BossPose.Windup;
                else if (X > -200)
                {
                    Pose = BossPose.Move;
                    BodyIsDeadly = true;
                    X -= Lerp(540f, 660f) * dt;
                }
                else
                {
                    X = EnterFromX;
                    EndMove();
                }
                break;
            }

            // ---- Sandman ----
            case BossMove.Sandball:
            {
                // lobs a sand grenade: onto the roof ahead (a lump of sand: jump it), or to go off in
                // the air right where Spider-Man is (get away from the mark). Further on, both
                float flight = ShotFlightScale * 0.8f;
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                Y = _floor;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.5f);
                    _two = Difficulty > 0.5f;
                    if (_flag)
                        (_spotX, _spotY) = BurstSpot(track, runner, w + flight);
                    else
                        _spotX = WarnSpot(track, _random.NextFloat(400, 470), w + flight);
                    if (_two)
                    {
                        if (_flag)
                            _spot2X = WarnSpot(track, _random.NextFloat(440, 520), w + flight);
                        else
                            (_spot2X, _spot2Y) = BurstSpot(track, runner, w + flight + 0.9f);
                    }
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    if (_flag)
                        LobToAir(track, BossShotKind.Sandball, X - 30, Y - 90, _spotX, _spotY, flight, 12f);
                    else
                        LobTo(track, BossShotKind.Sandball, X - 30, Y - 90, _spotX, flight, 12f);
                    if (_two && _flag)
                        LobTo(track, BossShotKind.Sandball, X - 30, Y - 90, _spot2X, flight, 12f);
                }
                // the second, in the air, a beat later
                if (_step == 2 && _two && !_flag && t >= w + 0.9f)
                {
                    _step = 3;
                    LobToAir(track, BossShotKind.Sandball, X - 30, Y - 90, _spot2X, _spot2Y, flight, 12f);
                }
                if (t >= w + flight + (_two && !_flag ? 0.9f : 0))
                    EndMove();
                break;
            }

            case BossMove.SandPunch:
            {
                // walks in a bit, and his fist shoots out as a long club of sand along a line: shin
                // high (jump it), head high (stay down), or at his height if he's in the air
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
                    float lane = AttackLane(runner);
                    Strike(BossStrikeKind.SandFist, X - Info.HalfWidth, StrikeY(lane), lane == LowLane ? 10 : 12, w);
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
                // a wall of sand rises on the roof ahead, too tall to get over: punch through it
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
                // up on a column of sand, and from up there two grenades, one after the other, each
                // going off in the air where Spider-Man is when it's thrown (get away from the mark)
                const float rise = 0.6f, sink = 0.5f, between = 1.1f;
                float flight = ShotFlightScale * 0.8f;
                Pose = BossPose.Extended;
                if (t < rise)
                    Y = _floor - 150 * Smooth(t / rise);
                else
                    Y = _floor - 150 + 4 * MathF.Sin(t * 4);
                if (_step == 0 && t >= rise)
                {
                    _step = 1;
                    (_spotX, _spotY) = BurstSpot(track, runner, w + flight);
                }
                if (_step == 1 && t >= rise + w)
                {
                    _step = 2;
                    LobToAir(track, BossShotKind.Sandball, X - 20, Y - 60, _spotX, _spotY, flight, 12f);
                    (_spotX, _spotY) = BurstSpot(track, runner, between + flight);
                }
                if (_step == 2 && t >= rise + w + between)
                {
                    _step = 3;
                    LobToAir(track, BossShotKind.Sandball, X - 20, Y - 60, _spotX, _spotY, flight, 12f);
                }
                if (t >= rise + w + between + flight)
                {
                    float k = (t - rise - w - between - flight) / sink;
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
                // aims at Spider-Man like a soldier with a gun (the line follows him, then holds
                // still: get off it) and fires a bolt straight along it. Twice, supercharged
                int bolts = Phase >= 2 || Difficulty > 0.6f ? 2 : 1;
                Y += (HomeY - Y) * (1 - MathF.Exp(-3 * dt));
                if (_step < bolts)
                {
                    if (t < _mark)
                        Pose = BossPose.Attack;
                    else
                    {
                        Pose = BossPose.Charge;
                        if (AimAndFire(track, runner, events, tick, BossShotKind.Bolt, _step == 0 ? AimSeconds : AimSeconds * 0.8f, 7f, dt))
                        {
                            _step++;
                            _mark = t + 0.4f;
                        }
                    }
                }
                else
                {
                    Pose = BossPose.Attack;
                    if (t >= _mark + 0.2f)
                        EndMove();
                }
                break;
            }

            case BossMove.ShockBall:
            {
                // throws a ball of electricity onto the roof ahead (it crackles there: jump it) or to
                // a spot in the air at Spider-Man's height (it hangs there: go over or under it)
                Pose = t < w ? BossPose.Charge : BossPose.Throw;
                float flight = ShotFlightScale * 0.75f;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.4f);
                    PlaceBomb(track, runner, _flag, _random.NextFloat(420, 520), w + flight, out _spotX, out _spotY);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    ThrowBomb(track, BossShotKind.Shock, X - 20, Y - 60, _flag, _spotX, _spotY, flight, 11f);
                }
                if (t >= w + flight + 0.1f)
                    EndMove();
                break;
            }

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
                    if ((Phase >= 2 || Difficulty > 0.5f) && track.RoofAt(first + 320) is float secondRoof)
                        hazards.SpawnBossPylon(first + 320, secondRoof, fall);
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
                }
                if (t >= 1.0f)
                    EndMove();
                break;

            case BossMove.LightningBeam:
            {
                // raises his arms and a bolt of lightning shoots across the whole screen, at the
                // height Spider-Man's at when its line shows (the Grid's lightning, aimed at him: get
                // off the line). Supercharged, a second one right after, at wherever he's got to
                Pose = BossPose.ArmsUp;
                float warn = Lerp(HazardField.EasyBeamWarnSeconds, HazardField.HardBeamWarnSeconds);
                int beams = Phase >= 2 ? 2 : 1;
                float every = warn + Beam.FireSeconds * 0.6f;
                while (_step < beams && t >= _step * every)
                {
                    float chest = runner.FeetY - HazardField.RunnerHeight / 2;
                    hazards.SpawnBossBeam(Math.Clamp(chest, HazardField.BeamMargin, _floor - HazardField.RunnerHeight / 2), warn);
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Beam));
                    _step++;
                }
                if (t >= (beams - 1) * every + warn + Beam.FireSeconds + 0.2f)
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
                    // Spider-Man's up in the air: Venom springs at him instead, straight along a line
                    // at his height, right through and off the left (get off the line)
                    _flag = runner.State != RunnerState.Running;
                    if (_flag)
                    {
                        _laneY = DashLane(runner);
                        WarnLane(track, _laneY, w, DashHalfHeight);
                        _step = 10;
                    }
                    else
                    {
                        _step = 1;
                        WarnLane(track, _floor - 8, w + leap);
                    }
                }
                if (_step >= 10)
                {
                    float feet = _laneY + Info.Height / 2;
                    if (t < w)
                    {
                        Pose = BossPose.Crouch;
                        GlideTo(MathF.Max(X, 640), feet, 0, MathF.Min(0.5f, w * 0.6f));
                    }
                    else if (X > -180)
                    {
                        Pose = BossPose.Leap;
                        BodyIsDeadly = true;
                        X -= Lerp(600f, 720f) * dt;
                        Y = feet;
                    }
                    else
                    {
                        X = EnterFromX;
                        Y = HomeY;
                        EndMove();
                    }
                    break;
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
                // flings a blast of webbing onto the roof ahead (it sticks there: jump it), or, when
                // Spider-Man's up in the air (sometimes on the roof too), aims one straight at him
                // like a soldier with a gun (get off the line before it holds still)
                if (_step == 0 && (runner.State != RunnerState.Running || _random.Chance(0.4f)))
                    _step = 10;
                if (_step >= 10)
                {
                    if (_step == 10)
                    {
                        Pose = BossPose.Windup;
                        if (AimAndFire(track, runner, events, tick, BossShotKind.Web, AimSeconds, 8f, dt))
                        {
                            _step = 11;
                            _mark = t;
                        }
                    }
                    else
                    {
                        Pose = BossPose.Attack;
                        if (t >= _mark + 0.5f)
                            EndMove();
                    }
                    break;
                }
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
                    _laneY = AttackLane(runner);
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
                    float lane = AttackLane(runner);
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
                // fires two mini missiles: one comes down on a spot on the roof ahead (jump it), the
                // other stops dead in the air at Spider-Man's height and hangs there fizzing (go over
                // or under it)
                Pose = t < w ? BossPose.Windup : BossPose.Spread;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.5f);
                    PlaceBomb(track, runner, _flag, _random.NextFloat(400, 450), w + 0.8f, out _spotX, out _spotY);
                    PlaceBomb(track, runner, !_flag, 450 + 270, w + 0.8f, out _spot2X, out _spot2Y);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    ThrowBomb(track, BossShotKind.Missile, X - 20, Y - StiltLift - 60, _flag, _spotX, _spotY, ShotFlightScale * 0.8f, 10f);
                    ThrowBomb(track, BossShotKind.Missile, X - 10, Y - StiltLift - 70, !_flag, _spot2X, _spot2Y, ShotFlightScale * 0.8f, 10f);
                }
                if (t >= w + 0.9f)
                    EndMove();
                break;
            }

            // ---- the final boss: the dark suit Spider-Man. Everything Spider-Man can do, at you ----
            case BossMove.SwingKick:
            {
                // swings into line with a lane and comes through it feet first, right through where
                // Spider-Man is and off the left, then swings back in from the right. On the roof
                // the lane's just over his head (stay down); up in the air it's at his height (get off it)
                if (_step == 0)
                {
                    _step = 1;
                    _laneY = DashLane(runner);
                    WarnLane(track, _laneY, w, DashHalfHeight);
                }
                float feet = _laneY + Info.Height / 2;
                if (t < w)
                {
                    Pose = BossPose.Windup;
                    GlideTo(720, feet, 0, MathF.Min(0.55f, w * 0.7f));
                }
                else if (X > -160)
                {
                    Pose = BossPose.Dive;
                    BodyIsDeadly = true;
                    X -= Lerp(640f, 780f) * dt;
                    Y = feet;
                }
                else
                {
                    X = EnterFromX;
                    Y = HomeY;
                    EndMove();
                }
                break;
            }

            case BossMove.SwingPunch:
            case BossMove.Uppercut:
            {
                // swings down onto the roof a little way off and strikes along a line: the punch
                // shin high (jump it) or head high (stay down); the uppercut always comes up high
                // (stay down). Up in the air either one comes at his height. Then he springs back up
                const float swing = 0.6f, back = 0.55f;
                float landX = Move == BossMove.Uppercut ? 400 : 430;
                bool uppercut = Move == BossMove.Uppercut;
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
                    float lane = runner.State != RunnerState.Running ? AttackLane(runner) : uppercut ? HighLane : AttackLane(runner);
                    Strike(BossStrikeKind.Punch, X - Info.HalfWidth, StrikeY(lane), StrikeHalf(lane, LowLane), w);
                }
                else if (t < swing + w)
                    Pose = uppercut ? BossPose.Crouch : BossPose.Windup;
                else if (t < swing + w + 0.4f)
                    Pose = BossPose.Attack;
                else if (t < swing + w + 0.4f + back)
                {
                    if (!_flag)
                    {
                        _flag = true;
                        MarkFrom();
                    }
                    IsThreatening = false;
                    Pose = uppercut ? BossPose.Attack : BossPose.Leap;
                    float k = (t - swing - w - 0.4f) / back;
                    X = _fromX + (HomeX - _fromX) * Smooth(k);
                    Y = _fromY + (HomeY - _fromY) * Smooth(k) - (uppercut ? 0 : 100 * MathF.Sin(k * MathF.PI));
                }
                else
                    EndMove();
                break;
            }

            case BossMove.DarkWebShot:
            case BossMove.GunShot:
            {
                // aims like a soldier with a gun (the line follows Spider-Man, then holds still: get
                // off it) and fires straight along it: webs, or his gun. More shots each phase, and
                // the ones after the first are aimed quicker
                bool gun = Move == BossMove.GunShot;
                int shots = gun ? Math.Clamp(Phase, 2, 3) : Math.Clamp(Phase - 1, 1, 3);
                Y += (HomeY - 10 - Y) * (1 - MathF.Exp(-3 * dt));
                if (_step < shots)
                {
                    if (t < _mark)
                        Pose = BossPose.Attack;
                    else
                    {
                        Pose = BossPose.Charge;
                        float aim = _step == 0 ? AimSeconds : AimSeconds * (gun ? 0.6f : 0.75f);
                        if (AimAndFire(track, runner, events, tick, gun ? BossShotKind.Bullet : BossShotKind.Web, aim,
                                gun ? 5f : 8f, dt))
                        {
                            _step++;
                            _mark = t + (gun ? 0.25f : 0.35f);
                        }
                    }
                }
                else
                {
                    Pose = BossPose.Attack;
                    if (t >= _mark + 0.2f)
                        EndMove();
                }
                break;
            }

            case BossMove.DarkPumpkins:
            {
                // a Goblin's pumpkin bomb (he took them off him): one onto the roof ahead (jump
                // it) and one to a spot in the air at Spider-Man's height (go over or under it)
                Pose = t < w ? BossPose.Windup : BossPose.Throw;
                float flight = ShotFlightScale * 0.75f;
                if (_step == 0)
                {
                    _step = 1;
                    _flag = runner.State != RunnerState.Running || _random.Chance(0.5f);
                    PlaceBomb(track, runner, _flag, _random.NextFloat(420, 500), w + flight, out _spotX, out _spotY);
                    PlaceBomb(track, runner, !_flag, 500 + 260, w + flight, out _spot2X, out _spot2Y);
                }
                if (_step == 1 && t >= w)
                {
                    _step = 2;
                    ThrowBomb(track, BossShotKind.Pumpkin, X - 20, Y - 50, _flag, _spotX, _spotY, flight, 12f);
                    ThrowBomb(track, BossShotKind.Pumpkin, X - 20, Y - 50, !_flag, _spot2X, _spot2Y, flight, 12f);
                }
                if (t >= w + flight + 0.1f)
                    EndMove();
                break;
            }

            case BossMove.WebLines:
            {
                // long web lines shot straight across the whole screen, one after another, each
                // with its own warning: shin high (jump it), head high (stay down), or at his height
                // up in the air. Two, three from phase 3
                Pose = BossPose.Charge;
                int lines = Phase >= 3 ? 3 : 2;
                float between = Lerp(1.05f, 0.8f);
                float lineWarn = Lerp(0.72f, 0.5f);
                while (_step < lines && t >= _step * between)
                {
                    float lane = AttackLane(runner);
                    _strikes.Add(new BossStrike(BossStrikeKind.WebLine, X - Info.HalfWidth, -40, StrikeY(lane),
                        StrikeHalf(lane, LowLane), lineWarn, 0.1f, 0.22f, 0.18f));
                    _step++;
                }
                if (_step >= lines && t >= (lines - 1) * between + lineWarn + 0.55f)
                    EndMove();
                break;
            }

            case BossMove.MechLaser:
            {
                // his spider mech, out in the city behind, turns its eyes on Spider-Man: a laser
                // straight across along a line, each with its own warning: shin high (jump it), head
                // high (stay down), or at his height up in the air. Two from phase 3
                Pose = BossPose.ArmsUp;
                int beams = Phase >= 3 ? 2 : 1;
                float between = Lerp(1.15f, 0.9f);
                float beamWarn = Lerp(0.85f, 0.6f);
                while (_step < beams && t >= _step * between)
                {
                    float lane = AttackLane(runner);
                    _strikes.Add(new BossStrike(BossStrikeKind.MechLaser, World.Width + 40, -40, StrikeY(lane),
                        StrikeHalf(lane, LowLane), beamWarn, 0.08f, 0.3f, 0.15f));
                    _step++;
                }
                if (_step >= beams && t >= (beams - 1) * between + beamWarn + 0.6f)
                    EndMove();
                break;
            }

            case BossMove.DarkPylons:
                // pylons with his dark spider on them crash down onto the roof ahead (they warn
                // where; jump them). Two from phase 3
                Pose = BossPose.ArmsUp;
                if (t >= 0.3f && _step == 0)
                {
                    _step = 1;
                    float fall = MathF.Max(0.85f, w + 0.25f);
                    double first = track.RunnerTrackX + MathF.Max(1, track.Speed) * (fall + HazardField.PylonLandsAheadSeconds);
                    if (track.RoofAt(first) is float pylonRoof)
                        hazards.SpawnBossPylon(first, pylonRoof, fall, ObstacleSkin.DarkSpiderPylon);
                    if (Phase >= 3 && track.RoofAt(first + 330) is float secondRoof)
                        hazards.SpawnBossPylon(first + 330, secondRoof, fall, ObstacleSkin.DarkSpiderPylon);
                    events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
                }
                if (t >= 0.95f)
                    EndMove();
                break;

            default:
                EndMove();
                break;
        }
    }

    /// <summary>Where he is when he's come up to Spider-Man to be hit (feet)</summary>
    private float OpenY()
    {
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
                        track.FlatArena = true;
                        track.RebuildAhead();     // the missile ahead: flat from here on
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

    // ================================================================================
    // his own obstacles (like Spider-Man Unlimited's bosses): dropped on the roof ahead between
    // attacks, so a fight is a chase, not standing still
    // ================================================================================

    /// <summary>Seconds between his obstacles, early on and at the hardest</summary>
    public const float EasyObstacleSeconds = 3.4f;
    public const float HardObstacleSeconds = 2.1f;

    /// <summary>How far off the right of the screen they're dropped</summary>
    public const float ObstacleAhead = 60f;

    private float _obstacleIn = 2.5f;

    /// <summary>Obstacles he's dropped this fight (for tests and tuning)</summary>
    public int ObstaclesDropped { get; private set; }

    /// <summary>The final boss drops his much more often</summary>
    public const float FinalEasyObstacleSeconds = 2.3f;
    public const float FinalHardObstacleSeconds = 1.4f;

    private void UpdateObstacles(RooftopTrack track, HazardField hazards, float dt)
    {
        _obstacleIn -= dt;
        if (_obstacleIn > 0)
            return;

        // never in the way of the opening (the close strike is the moment to fight him, not to
        // be jumping something), never up on the missile, and one at a time
        bool strikeComing = Move == BossMove.Approach || (_attacksLeft <= 1 && Move != BossMove.None)
            // the final boss only drops them between attacks, never in the middle of one
            || (IsFinal && Move != BossMove.None);
        if (strikeComing || SkyArena || LaunchCinematic || ObstacleOnTheWay(track, hazards))
        {
            _obstacleIn = 0.5f;
            return;
        }

        double x = track.ScrollX + World.Width + ObstacleAhead;
        if (track.RoofAt(x) is not float roof || track.RoofAt(x - 40) != roof || track.RoofAt(x + 40) != roof)
        {
            _obstacleIn = 0.3f;
            return;
        }

        switch (Id)
        {
            case BossId.Rhino:
                hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Skin = ObstacleSkin.RockPile, CustomHeight = 50 });
                break;
            case BossId.Electro:
                hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Skin = ObstacleSkin.ChargedPylon });
                break;
            case BossId.Sandman:
                hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Skin = ObstacleSkin.SandMound, CustomHeight = 44 });
                break;
            case BossId.DocOck:
                hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Skin = ObstacleSkin.Tentacle, CustomHeight = 100 });
                break;
            case BossId.Venom:
                // throws a symbiote pod onto the roof ahead: one (jump it) or two stacked (hold it)
                hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0)
                {
                    Skin = ObstacleSkin.VenomPod,
                    Stack = _random.Chance(0.5f) ? 2 : 1,
                });
                break;
            case BossId.FinalBoss:
            {
                // his own pylons, branded with his dark spider: one on the roof (jump it), two
                // stacked from phase 2 (hold it), or a bar hanging in the air, low (jump it) or high
                // (run under it)
                if (_random.Chance(0.4f))
                {
                    bool low = _random.Chance(0.5f);
                    float bottom = low ? roof - HazardField.AerialHurdleMin - 4 : roof - HazardField.AerialUnderMax;
                    hazards.AddAerial(new AerialPylon(x, bottom - AerialPylon.Segment / 2, 1, vertical: true)
                    {
                        Skin = ObstacleSkin.DarkSpiderBar,
                    });
                }
                else
                {
                    hazards.Add(new Pylon(x, roof, roof, fallSeconds: 0)
                    {
                        Skin = ObstacleSkin.DarkSpiderPylon,
                        Stack = Phase >= 2 && _random.Chance(0.45f) ? 2 : 1,
                    });
                }
                break;
            }
            case BossId.GreenGoblin:
            {
                // a mine left hanging: low (jump it) or high (run under it)
                bool low = _random.Chance(0.5f);
                float bottom = low ? roof - HazardField.AerialHurdleMin - 4 : roof - HazardField.AerialUnderMax;
                hazards.AddAerial(new AerialPylon(x, bottom - AerialPylon.Segment / 2, 1, vertical: true)
                {
                    Skin = ObstacleSkin.PumpkinMine,
                });
                break;
            }
            default:
                return;
        }
        ObstaclesDropped++;
        _obstacleIn = (IsFinal ? Lerp(FinalEasyObstacleSeconds, FinalHardObstacleSeconds) : Lerp(EasyObstacleSeconds, HardObstacleSeconds))
            * (0.8f + 0.4f * _random.NextFloat());
    }

    /// <summary>True if one of his obstacles is still ahead of Spider-Man</summary>
    private static bool ObstacleOnTheWay(RooftopTrack track, HazardField hazards)
    {
        foreach (var pylon in hazards.Pylons)
        {
            if (pylon.Skin != ObstacleSkin.TaskForce && pylon.X > track.RunnerTrackX - 20)
                return true;
        }
        foreach (var aerial in hazards.AerialPylons)
        {
            if (aerial.Skin != ObstacleSkin.TaskForce && aerial.X > track.RunnerTrackX - 20)
                return true;
        }
        return false;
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
        if (BodyIsDeadly && !hazards.IsInvulnerable && lethal.Overlaps(DeadlyBoxOn(track)))
            hazards.KillBy(track, runner, RunEndReason.Boss, middleX, middleY);
    }

    private long _lastBlocked = -1;

    // ---- the powerups ----

    /// <summary>
    /// A web from the Web Shooters at (x, y). If it touches him it lands like a punch when he's
    /// open, or bounces off (it says so) when he isn't. Returns true if it touched him
    /// </summary>
    internal bool WebHit(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick, double x, float y, float radius)
    {
        if (IsOver || InFinisher || runner.State == RunnerState.Dead)
            return false;
        var hurt = HurtBoxOn(track);
        if (hurt.DistanceTo(x, y) > radius)
            return false;
        float middleY = (hurt.Top + hurt.Bottom) / 2;
        // open: a real hit. Guarded: every WebShotsPerHit-th web gets through anyway, so the web
        // shooter powerup always does something, but only once in a while (a chip only counts once
        // he's gone WebChipCooldown without a hit): with the shooters' fire rate, holding attack
        // used to take a hit off him every 0.7 seconds, half a fight in one powerup
        bool chipped = !IsOpen && SinceHit >= WebChipCooldown && ++_webChips >= WebShotsPerHit;
        if (IsOpen || chipped)
        {
            _webChips = 0;
            TakeHit(track, runner, hazards, essence, events, tick, (hurt.Left + hurt.Right) / 2, middleY);
        }
        else
            events.Raise(new BossBlocked(tick, Id, hurt.Left, middleY));
        return true;
    }

    /// <summary>Web shots he blocks before one wears him down into a hit</summary>
    public const int WebShotsPerHit = 4;

    /// <summary>Guarded, his blocked webs only start wearing him down this long after his last hit</summary>
    public const float WebChipCooldown = 3.0f;

    /// <summary>Web shots he's blocked since his last hit from one</summary>
    private int _webChips;

    /// <summary>The Web Fists: breaks any of his projectiles in reach, and returns where each one was</summary>
    internal List<(double X, float Y)> SmashShots(in HitBox reach)
    {
        var smashed = new List<(double X, float Y)>();
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            var shot = _shots[i];
            if (reach.DistanceTo(shot.X, shot.Y) > shot.HitRadius)
                continue;
            _shots.RemoveAt(i);
            smashed.Add((shot.X, shot.Y));
        }
        return smashed;
    }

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
        IsStriking = false;
        events.Raise(new BossHit(tick, Id, HitsLeft, x, y));

        if (HitsLeft <= 0)
        {
            StartFinisher(track, runner, hazards, events, tick);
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

    // ================================================================================
    // the finisher
    // ================================================================================

    /// <summary>How long Spider-Man's leap up to him takes</summary>
    public const float FinisherLeapSeconds = 0.55f;

    /// <summary>How long Spider-Man gets to hit him, once he's up there</summary>
    public const float FinisherSeconds = 4.0f;

    /// <summary>Where he hangs, stunned (screen: the middle of the screen, a bit up)</summary>
    public const float FinisherX = 450f;
    public const float FinisherMidY = 190f;

    /// <summary>
    /// Essence each finisher hit knocks out of him (times the combo multiplier), saved up and
    /// paid once he's down
    /// </summary>
    public const int FinisherEssencePerHit = 4;

    /// <summary>Essence the finisher's hits have knocked out of him so far</summary>
    public int FinisherEssence { get; private set; }

    /// <summary>How long after "defeated" his essence starts counting in</summary>
    public const float PayoutDelaySeconds = 0.5f;

    /// <summary>Presses closer together than this count as one</summary>
    public const float FinisherMinGap = 0.06f;

    /// <summary>How long Spider-Man takes to get back to his spot after the last hit</summary>
    public const float FinisherReturnSeconds = 0.6f;

    /// <summary>How far right Spider-Man goes to get to him (from his usual spot on screen)</summary>
    public const float FinisherReach = FinisherX - 50 - RooftopTrack.RunnerX;

    /// <summary>Hits landed in the finisher</summary>
    public int FinisherHits { get; private set; }

    public bool InFinisher => Mode == BossMode.Finisher;

    /// <summary>True once he's been beaten with a finisher (he goes flying, rather than going down)</summary>
    public bool WasFinished => _finished;

    /// <summary>True once Spider-Man's up there and every press is a hit</summary>
    public bool FinisherHitting => InFinisher && ModeSeconds >= FinisherLeapSeconds;

    /// <summary>Seconds of hitting left</summary>
    public float FinisherSecondsLeft
        => InFinisher ? Math.Clamp(FinisherLeapSeconds + FinisherSeconds - ModeSeconds, 0f, FinisherSeconds) : 0;

    /// <summary>
    /// How far right of his usual spot on screen Spider-Man is (he's leapt up to the boss in the
    /// middle of the screen; the view draws him there, and essence flies to him there)
    /// </summary>
    public float RunnerShiftX => Mode switch
    {
        BossMode.Finisher => FinisherReach * Smooth(ModeSeconds / FinisherLeapSeconds),
        BossMode.Defeated when IsFinal => EndingRunnerShift,
        BossMode.Defeated when _finished => FinisherReach * (1 - Smooth(ModeSeconds / FinisherReturnSeconds)),
        _ => 0,
    };

    /// <summary>Where Spider-Man's feet are in the finisher: leaping up to him, then hanging there</summary>
    internal float FinisherRunnerFeet
    {
        get
        {
            float target = FinisherMidY + HazardField.RunnerHeight / 2;
            float k = Math.Clamp(ModeSeconds / FinisherLeapSeconds, 0f, 1f);
            return _finisherFrom + (target - _finisherFrom) * Smooth(k) - 70 * MathF.Sin(k * MathF.PI);
        }
    }

    private bool _finished;
    private bool _finisherPress;
    private float _finisherFrom;
    private float _lastFinisherHit;

    /// <summary>Attack (or jump) was pressed this tick: in the finisher that's a hit</summary>
    internal void PressFinisher() => _finisherPress = true;

    private void StartFinisher(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick)
    {
        SetMode(BossMode.Finisher);
        _shots.Clear();
        _strikes.Clear();
        _walls.Clear();
        _telegraphs.Clear();
        hazards.ClearForBoss(events, tick);
        runner.EndFlappy();
        _finished = true;
        _finisherPress = false;
        _finisherFrom = runner.FeetY;
        _lastFinisherHit = -1;
        FinisherHits = 0;
        FinisherEssence = 0;
        MarkFrom();
        // flat roofs under him for when he drops back down
        track.FlatArena = true;
        track.RebuildAhead();
        hazards.GrantInvulnerability(FinisherLeapSeconds + FinisherSeconds + FinisherReturnSeconds + 1f);
        events.Raise(new BossFinisherStarted(tick, Id, track.ScrollX + X, Y - StiltLift - Info.Height / 2));
    }

    private void UpdateFinisher(RooftopTrack track, Runner runner, HazardField hazards, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        // knocked up into the middle of the screen, and hanging there, stunned
        Pose = BossPose.Hurt;
        float k = Smooth(ModeSeconds / FinisherLeapSeconds);
        float shake = SinceHit < 0.1f ? 4 * (1 - SinceHit / 0.1f) : 0;
        X = _fromX + (FinisherX - _fromX) * k + shake;
        Y = _fromY + (FinisherMidY + Info.Height / 2 - _fromY) * k + 3 * MathF.Sin(ModeSeconds * 5);

        bool press = _finisherPress;
        _finisherPress = false;
        if (press && FinisherHitting && runner.State != RunnerState.Dead
            && (_lastFinisherHit < 0 || ModeSeconds - _lastFinisherHit >= FinisherMinGap))
        {
            _lastFinisherHit = ModeSeconds;
            FinisherHits++;
            SinceHit = 0;
            int combo = hazards.AddFinisherHit();
            double x = track.ScrollX + X - Info.HalfWidth * 0.5f;
            float y = Y - Info.Height / 2 + _random.NextFloat(-Info.Height * 0.3f, Info.Height * 0.25f);
            // (saved up: he gets it all once the boss is down)
            FinisherEssence += FinisherEssencePerHit * hazards.ComboMultiplier;
            runner.FinisherStrike(FinisherHits);
            events.Raise(new BossFinisherHit(tick, Id, x, y, FinisherHits, combo));
        }

        if (ModeSeconds >= FinisherLeapSeconds + FinisherSeconds)
            Defeat(track, runner, hazards, essence, events, tick);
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
        // his reward, and everything the last hits knocked out of him, counted in once he's down
        int value = IsFinal ? Bosses.FinalBossEssence + FinisherEssence : BaseEssence + EssencePerHit * MaxHits + FinisherEssence;
        if (IsFinal)
        {
            // the ending: the city stops, and it plays out right here (see UpdateEnding)
            track.IsScrolling = false;
            _endingHits = 0;
            _endingLastHit = 0;
            _unmasked = false;
            _flag = false;
            MarkFrom();
        }
        double x = track.ScrollX + X;
        float y = Y - StiltLift - Info.Height / 2;
        essence.StartPayout(value, PayoutDelaySeconds);
        events.Raise(new BossDefeated(tick, Id, x, y, value));
    }

    // ================================================================================
    // the final boss's ending: knocked down out of the air, Spider-Man beats him so hard the dark
    // suit comes apart, and it's Peter Parker kneeling there. Then the screen goes dark (the
    // credits come up once he's gone: see BossFightEnded)
    // ================================================================================

    /// <summary>He drops out of the air onto the roof</summary>
    public const float EndingFallSeconds = 0.7f;

    /// <summary>Then Spider-Man lays into him: a hit this often...</summary>
    public const float EndingHitEvery = 0.2f;

    /// <summary>...until the suit comes apart, this far into the ending</summary>
    public const float EndingUnmaskAt = 3.4f;

    /// <summary>The screen fades out over this long at the end</summary>
    public const float EndingFadeSeconds = 1.4f;

    /// <summary>A moment after the suit comes apart, one last punch knocks Peter flying off the screen</summary>
    public const float EndingKnockAt = EndingUnmaskAt + 0.7f;

    /// <summary>How long the whole ending takes (then the fight's over and the credits roll)</summary>
    public const float EndingSeconds = 9.5f;

    /// <summary>Where he goes down (screen x of his middle), and how far left of him Spider-Man stands to hit him</summary>
    public const float EndingBossX = 470f;
    public const float EndingReach = 46f;

    /// <summary>True while the final boss's ending plays (a cutscene: Spider-Man's input is ignored)</summary>
    public bool EndingCinematic => IsFinal && Mode == BossMode.Defeated;

    /// <summary>True while Spider-Man's laying into him in the ending</summary>
    public bool EndingBeatdown => EndingCinematic && ModeSeconds >= EndingFallSeconds && ModeSeconds < EndingUnmaskAt;

    /// <summary>Hits landed in the ending's beatdown (the view picks his attack from this)</summary>
    public int EndingHits => _endingHits;

    /// <summary>Seconds since the last of those hits</summary>
    public float EndingSinceHit => EndingCinematic ? ModeSeconds - _endingLastHit : 99f;

    /// <summary>True once the suit's come apart: it's Peter Parker</summary>
    public bool Unmasked => _unmasked;

    /// <summary>Seconds since the last punch knocked Peter flying (negative before it)</summary>
    public float EndingKnockSeconds => EndingCinematic ? ModeSeconds - EndingKnockAt : -1f;

    /// <summary>How dark the screen's gone at the very end, 0 to 1</summary>
    public float EndingFade => EndingCinematic
        ? Math.Clamp((ModeSeconds - (EndingSeconds - EndingFadeSeconds)) / EndingFadeSeconds, 0f, 1f)
        : Mode == BossMode.Gone && IsFinal ? 1f : 0f;

    /// <summary>How far right Spider-Man goes in the ending: over to him, to beat him down</summary>
    private float EndingRunnerShift
    {
        get
        {
            float target = EndingBossX - EndingReach - RooftopTrack.RunnerX;
            // from where the finisher left him, over to the boss once he's down
            float k = Smooth((ModeSeconds - EndingFallSeconds * 0.5f) / EndingFallSeconds);
            return FinisherReach + (target - FinisherReach) * k;
        }
    }

    /// <summary>
    /// Where Spider-Man's feet are while he drops back down to the roof from the finisher, at the
    /// start of the ending; null once he's down (he stands on the roof)
    /// </summary>
    internal float? EndingRunnerFeet => EndingCinematic && ModeSeconds < EndingFallSeconds
        ? FinisherMidY + HazardField.RunnerHeight / 2 + (_floor - FinisherMidY - HazardField.RunnerHeight / 2) * Smooth(ModeSeconds / EndingFallSeconds)
        : null;

    private int _endingHits;
    private float _endingLastHit;
    private bool _unmasked;

    private void UpdateEnding(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick,
        float dt)
    {
        float t = ModeSeconds;
        track.IsScrolling = false;
        hazards.GrantInvulnerability(1f);

        if (t < EndingFallSeconds)
        {
            // knocked out of the air, down onto the roof
            Pose = BossPose.Hurt;
            float k = t / EndingFallSeconds;
            X = _fromX + (EndingBossX - _fromX) * Smooth(k);
            Y = _fromY + (_floor - _fromY) * k * k;
        }
        else if (t < EndingUnmaskAt)
        {
            // on his knees, and Spider-Man lays into him: every hit knocks him back a little
            Pose = BossPose.Down;
            X = EndingBossX + (EndingSinceHit < 0.08f ? 3 : 0);
            Y = _floor;
            if (t - _endingLastHit >= EndingHitEvery && t >= EndingFallSeconds + 0.35f)
            {
                _endingLastHit = t;
                _endingHits++;
                SinceHit = 0;
                double x = track.ScrollX + X - Info.HalfWidth * 0.5f;
                float y = Y - Info.Height * (0.35f + 0.3f * _random.NextFloat());
                events.Raise(new BossFinisherHit(tick, Id, x, y, FinisherHits + _endingHits, hazards.Combo));
            }
        }
        else
        {
            // the suit's gone: Peter Parker, beaten
            Pose = BossPose.Down;
            if (!_unmasked)
            {
                _unmasked = true;
                events.Raise(new BossUnmasked(tick, Id, track.ScrollX + EndingBossX, _floor - Info.Height / 2));
            }
            float k = t - EndingKnockAt;
            if (k < 0)
            {
                X = EndingBossX;
                Y = _floor;
            }
            else
            {
                // one last punch, and he goes flying (like a soldier knocked off a roof, just
                // without blowing up): up and away off the right of the screen
                if (!_flag)
                {
                    _flag = true;
                    SinceHit = 0;
                    events.Raise(new BossFinisherHit(tick, Id, track.ScrollX + EndingBossX - 10, _floor - Info.Height * 0.6f,
                        FinisherHits + _endingHits + 1, hazards.Combo));
                }
                X = EndingBossX + 640 * k;
                Y = _floor - 520 * k + 420 * k * k;
            }
        }

        if (t >= EndingSeconds)
        {
            track.IsScrolling = true;
            track.FlatArena = false;
            SetMode(BossMode.Gone);
        }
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

    private void UpdateStrikes(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick, float dt)
    {
        for (int i = 0; i < _strikes.Count; i++)
        {
            var strike = _strikes[i];
            bool warning = strike.Age < strike.WarnSeconds;
            strike.Age += dt;
            if (warning && strike.Age >= strike.WarnSeconds)
                events.Raise(new BossStrikeFired(tick, strike.Kind, strike.Y));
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
        IsStriking = false;
        IsThreatening = false;
        BodyIsDeadly = false;
        if (Mode != BossMode.PhaseChange)
            SetMode(BossMode.Fighting);
        X = HomeX + 40;
        Y = HomeY;
        _cooldown = 2.0f;
    }
}
