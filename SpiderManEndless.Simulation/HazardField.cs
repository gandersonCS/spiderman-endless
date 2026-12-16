using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// Everything that's out to get him: task force soldiers (on roofs and flying), their bullets,
/// pylons (on roofs, or dropped from the sky) and pumpkin bombs (launched along his height from the right).
/// Also runs the spider sense, the combo, close calls, invulnerability, and the spawn director that
/// decides what comes next.
/// </summary>
/// <remarks>
/// <para>
/// Works like <see cref="RooftopTrack"/> and <see cref="EssenceField"/>: it only changes in
/// <see cref="Update"/> (once a tick, after the runner moves), with its own seeded RNG so adding
/// hazards didn't change what city a seed makes.
/// </para>
/// <para>
/// Everything is one hit. Getting shot, crushed, blown up, or running into a soldier (without
/// attacking) or the side of a pylon ends the run (<see cref="Runner.Kill"/>). Attacking a soldier
/// beats him: he gets knocked back in a random direction, then bursts into Spider-Essence that flies
/// to you. Beating a soldier or a close call makes him briefly invulnerable to hazards (not to gaps
/// or walls), and running into another soldier while he's invulnerable takes that one down too, so
/// one good hit can carry him through a swarm.
/// </para>
/// <para>
/// Difficulty (<see cref="Difficulty"/>, 0 to 1) climbs with distance: faster bullets, flyers and
/// falling things, more spawns, more pumpkin bombs, and more essence for beating soldiers.
/// The director also adapts to how he plays (<see cref="AirShare"/>). Every kind of threat
/// always shows up, but after <see cref="FocusStartMeters"/> the split between air units (flyers,
/// pumpkin bombs, falling pylons) and ground units (rooftop soldiers, shielded or not, and pylons
/// on the roofs) goes 70/30 toward whichever way he plays: swinging = air, jumping roof to roof =
/// ground. Before that it's 50/50.
/// </para>
/// <para>
/// Fairness: nothing for the first <see cref="GraceMeters"/>, at most <see cref="MaxThreats"/>
/// spider-sense threats at once, pylons go near the middle of wide roofs (never where he lands
/// from a gap), and things on roofs are spaced so there's room to land between them.
/// </para>
/// <para>
/// Every threat has a move that answers it. The attack button does a different move depending on
/// what he's doing (see <see cref="AttackKind"/>), so soldiers are answered by being in the right
/// place when you press it:
/// <list type="bullet">
/// <item>Soldier on a roof (standing, running at you, or shooting): jab him, kick him from the air,
/// or land on his head. Shooters' bullets are dodged by changing height first</item>
/// <item>Oscorp guard (throws a punch): jab him before his fist comes out, or kick him from the air</item>
/// <item>Shielded soldier on a roof (sets off the spider sense): a jab or upward kick just hits the
/// shield. Dive kick down onto him (attack while falling) or swing kick him; or just go over him</item>
/// <item>Soldier in the air (shooting or not): a jab can't reach him. Upward kick (attack while
/// jumping up), dive kick, or swing kick. Flyers drop into reach of a jump from the roof he's on</item>
/// <item>Pylon on a roof: jump over it (or onto it: the top is solid)</item>
/// <item>Pylon dropping from the sky: swing, to get past before it lands</item>
/// <item>Pumpkin bomb: shows up at the right edge at his height, then launches along that line: get off the line (jump, drop or swing)</item>
/// </list>
/// Running into a soldier without attacking ends the run. Going over or under one is always fine.
/// </para>
/// </remarks>
public sealed class HazardField
{
    // ---- difficulty ----

    /// <summary>Nothing spawns until he's run this far (the controls hint is still up)</summary>
    public const double GraceMeters = 300;

    /// <summary>
    /// How hard it gets over a whole run (meters, difficulty 0 to 1). It climbs slowly and keeps
    /// climbing, like Jetpack Joyride or Subway Surfers: the first few thousand meters stay
    /// friendly so getting better at the game means longer runs, and it only gets truly hard
    /// deep into a run. It's the same all the way through, whatever stage you're on (a new stage
    /// just eases off for a moment, see <see cref="StageDirector.DifficultyAt"/>)
    /// </summary>
    /// <remarks>
    /// Before, each stage climbed from easy to nearly the hardest within about 1500 m, so every
    /// stage got brutal fast and a good player couldn't last much longer than a new one
    /// </remarks>
    public static readonly (double Meters, float Difficulty)[] DifficultyCurve =
    {
        (0, 0f), (GraceMeters, 0.08f), (1000, 0.22f), (2000, 0.34f), (3000, 0.44f), (5000, 0.56f),
        (7000, 0.65f), (10000, 0.78f), (15000, 0.9f), (20000, 1f),
    };

    /// <summary>Meters after the grace distance it takes to reach full difficulty</summary>
    public const double RampMeters = 20000 - GraceMeters;

    /// <summary>
    /// The difficulty only goes up at milestones this far apart, and holds steady in between (so
    /// it steps up rather than creeping up all the time)
    /// </summary>
    public const double DifficultyStepMeters = 250;

    /// <summary>A distance rounded down to the last difficulty milestone</summary>
    public static double LastMilestone(double meters) => Math.Floor(meters / DifficultyStepMeters) * DifficultyStepMeters;

    // seconds between spawns at cruising speed, at the easiest and hardest. Going faster than
    // cruising speed (swinging) makes spawns come faster too, so they keep up with him
    // (it used to be 2.1 to 0.85: so little came at you early that runs felt empty)
    public const float EasySpawnSeconds = 1.15f;
    public const float HardSpawnSeconds = 0.55f;

    // ---- adapting to how he plays ----

    /// <summary>How many seconds of play <see cref="AirShare"/> mostly reflects</summary>
    public const float AdaptSeconds = 6f;

    /// <summary>How many seconds of his height the flyers aim for</summary>
    public const float HeightAverageSeconds = 1.5f;

    // ---- soldiers ----

    /// <summary>Chance a soldier is a shooter, at the easiest and hardest</summary>
    public const float EasyShooterChance = 0.1f;
    public const float HardShooterChance = 0.75f;

    /// <summary>Chance a rooftop soldier has a riot shield, at the easiest and hardest</summary>
    public const float EasyShieldChance = 0.1f;
    public const float HardShieldChance = 0.4f;

    /// <summary>How long a shooter aims before firing (the spider sense warning), easiest and hardest</summary>
    public const float EasyAimSeconds = 0.85f;
    public const float HardAimSeconds = 0.6f;

    /// <summary>The aim stops following him for this long before the shot, so he can dodge it</summary>
    public const float AimLockSeconds = 0.3f;

    /// <summary>Bullet speed on screen, easiest and hardest</summary>
    public const float EasyBulletSpeed = 580f;
    public const float HardBulletSpeed = 950f;

    /// <summary>Time between shots for a shooter that fires more than once</summary>
    public const float ShotCooldownSeconds = 0.55f;

    /// <summary>
    /// Shooters only aim while they're in this band of the screen: far enough ahead that there's
    /// time to react, and not after he's right next to them
    /// </summary>
    /// <remarks>
    /// At top speed a rooftop shooter is only in this band for about the length of one aim, and
    /// swinging past fast enough gets you by before he can shoot at all
    /// </remarks>
    public const float MinShootAhead = 300f;

    /// <summary>
    /// Every bullet takes at least this long to reach him from the moment it's fired. A shooter
    /// that's too close for that doesn't start aiming, and one that ends up too close by the time
    /// he'd fire holds his shot
    /// </summary>
    public const float MinBulletReactionSeconds = 0.35f;

    /// <summary>
    /// A shooter won't start aiming while he's running toward a roof edge he'll reach within this
    /// long, so a bullet never arrives right when he's forced to jump
    /// </summary>
    public const float NoShotBeforeEdgeSeconds = 1.0f;
    public const float MaxShootX = World.Width - 10f;

    /// <summary>How fast a flyer comes at you (on top of the scrolling), easiest and hardest</summary>
    public const float EasyFlyerSpeed = 60f;
    public const float HardFlyerSpeed = 240f;

    /// <summary>
    /// Flying shooters hang back: they move with the city at this fraction of its speed so they
    /// stay on screen long enough to shoot
    /// </summary>
    public const float FlyingShooterKeepUp = 0.55f;

    /// <summary>How fast a rooftop soldier runs at you, easiest and hardest</summary>
    public const float EasyRunnerSpeed = 40f;
    public const float HardRunnerSpeed = 150f;

    /// <summary>Flyers hover this high above the roof (their feet) when he's been on the roofs</summary>
    /// <summary>
    /// Highest a flyer's feet can be: a bit under the top of a swing (<see cref="Runner.SwingCeilingFeetY"/>),
    /// so a swing or a jump off something high can always reach him
    /// </summary>
    public const float HighestFlyerFeetY = Runner.SwingCeilingFeetY + 45f;

    /// <summary>A flyer's feet height kept between the highest he can reach and the lowest it flies over the roof</summary>
    internal static float ClampFlyerFeet(float feetY, float lowest)
        => Math.Clamp(feetY, MathF.Min(HighestFlyerFeetY, lowest), lowest);

    public const float MinFlyerAboveRoof = 95f;
    public const float MaxFlyerAboveRoof = 185f;

    /// <summary>
    /// The highest a flyer's feet can be above the roof he last stood on and still be hit by an
    /// upward kick from a full jump. Flyers above this drift down into reach as they come at him
    /// </summary>
    public const float MaxFlyerReach = 170f;

    /// <summary>How fast a flyer drifts down into reach (units/sec)</summary>
    public const float FlyerDescendSpeed = 140f;

    /// <summary>Flyers start drifting down once they're this close ahead of him (on screen)</summary>
    public const float FlyerDescendAhead = World.Width * 0.85f;

    /// <summary>A flyer drifting down stays at least this far above the roofs under him</summary>
    public const float FlyerRoofClearance = 70f;

    /// <summary>When he's been in the air, flyers come in this far above/below his usual height</summary>
    public const float FlyerHeightSpread = 50f;

    // ---- punching guards ----

    /// <summary>How long a guard winds up before his fist comes out, early in a stage and late</summary>
    public const float EasyPunchWindup = 0.45f;
    public const float HardPunchWindup = 0.3f;

    /// <summary>How long his fist stays out</summary>
    public const float PunchStrikeSeconds = 0.22f;

    /// <summary>How long he takes to pull back after</summary>
    public const float PunchRecoverSeconds = 0.3f;

    /// <summary>How far his fist reaches out in front of him</summary>
    public const float PunchReach = 30f;

    /// <summary>How far a flyer will tip over to aim at you (radians), so he never ends up upside down</summary>
    public const float MaxFlyerTilt = 1.1f;

    // where the gun's muzzle is relative to his feet, for each aim frame (sprite pixels * 1.5)
    internal static readonly (float X, float Y) MuzzleLevel = (-31f, -47f);
    internal static readonly (float X, float Y) MuzzleUp = (-28f, -67f);
    internal static readonly (float X, float Y) MuzzleDown = (-28f, -29f);

    /// <summary>Where a flying Oscorp guard's bazooka fires from, relative to his feet</summary>
    internal static readonly (float X, float Y) MuzzleBazooka = (-25f, -35f);

    /// <summary>Aiming more than this many degrees above/below level uses the up/down frame</summary>
    public const float AimPoseDegrees = 18f;

    /// <summary>How long a knocked-back soldier flies before he bursts into essence</summary>
    public const float KnockSeconds = 0.38f;
    public const float KnockGravity = 900f;

    // ---- pylons ----

    /// <summary>
    /// How long a pylon takes to drop (the warning), easiest and hardest. It's shortened when he's
    /// going fast, so it always lands on screen where he can see it (and doesn't drop at all if it
    /// can't fall for at least <see cref="MinPylonFallSeconds"/>)
    /// </summary>
    public const float EasyPylonFallSeconds = 1.3f;
    public const float HardPylonFallSeconds = 1.0f;
    public const float MinPylonFallSeconds = 0.7f;

    /// <summary>
    /// A dropped pylon lands this long before he'd reach it if he kept running: just in front of
    /// him, never on him. Swing past before it lands, or jump over (or onto) it once it's down
    /// </summary>
    public const float PylonLandsAheadSeconds = 0.35f;

    /// <summary>
    /// A dropped pylon's landing spot can start out at most this far past the right edge of the
    /// screen (it scrolls into view, with its red warning column, before it lands)
    /// </summary>
    public const float PylonDropBeyondScreen = 500f;

    /// <summary>Falling pylons start showing up at this difficulty (about 560 m in)</summary>
    public const float FallingPylonStartDifficulty = 0.03f;

    /// <summary>Pylons only go on roofs at least this wide</summary>
    public const int MinPylonRoofTiles = 10;

    /// <summary>Pylons go within this fraction of the roof's width from its middle</summary>
    public const float PylonCenterJitter = 0.15f;

    // ---- pumpkin bombs ----

    /// <summary>
    /// Pumpkin bombs: the danger up in the air (flyers that don't shoot are just essence now).
    /// They float in from the right, above the height of even a full jump, so running and
    /// jumping on the roofs is always safe from them; they're only in the way of swinging. The
    /// answer is to swing around them: under, over, or not until they've gone by.
    /// Set this to false to switch them off
    /// </summary>
    public static readonly bool PumpkinBombsEnabled = true;

    /// <summary>
    /// A bomb shows up at the right edge and hangs there, fuse lit, with its flight line drawn
    /// across the screen, for this long (easiest and hardest)...
    /// </summary>
    public const float EasyPumpkinWarnSeconds = 0.9f;
    public const float HardPumpkinWarnSeconds = 0.6f;

    /// <summary>...then launches straight along that line this fast (on screen), easiest and hardest</summary>
    public const float EasyPumpkinSpeed = 1050f;
    public const float HardPumpkinSpeed = 1350f;

    /// <summary>The spider sense only goes off for a bomb whose line is within this of his chest</summary>
    public const float PumpkinLaneWarnDistance = 70f;

    /// <summary>A bomb's line is at least this far below the top of the screen</summary>
    public const float PumpkinTopMargin = 36f;

    /// <summary>How much they bob up and down as they float</summary>
    public const float PumpkinBob = 7f;

    /// <summary>Pumpkin bombs start showing up at this difficulty (about 720 m in)</summary>
    public const float PumpkinStartDifficulty = 0.08f;

    /// <summary>
    /// Where a dropped pylon's bottom starts: just inside the top of the screen, so it's in view
    /// for the whole drop (not hidden above the screen for half of it)
    /// </summary>
    public const float DropStartY = 20f;

    // ---- fairness ----

    /// <summary>Spawn this far past the right edge of the screen</summary>
    public const float SpawnAhead = 60f;

    /// <summary>Things on a roof stay at least this many tiles from the start of the roof (room to land)...</summary>
    public const int MinTilesFromRoofStart = 6;
    /// <summary>...plus this many more after a big gap (he lands further in after a swing)...</summary>
    public const int ExtraTilesAfterBigGap = 4;
    /// <summary>...and this many from the end (room to jump them before the edge)</summary>
    public const int MinTilesFromRoofEnd = 5;

    /// <summary>Things on roofs are at least this far apart, so there's room to land between them</summary>
    public const float MinGroundSpacing = 230f;

    /// <summary>
    /// Coming down onto a shielded soldier with his feet no more than this far below the top of
    /// the shield bounces him off it (see <see cref="Runner.BounceOff"/>)
    /// </summary>
    public const float ShieldBounceReach = 22f;

    /// <summary>
    /// A dive kick beats a shielded soldier if his feet are no lower than this below the top of
    /// the shield (he's coming down over it, not into the front of it)
    /// </summary>
    public const float DiveKickReach = 26f;

    /// <summary>Landing on a soldier's head (feet this close to his top, falling) takes him down</summary>
    public const float StompReach = 18f;

    /// <summary>Most spider-sense threats at once: 2 early on, 3 mid-run, 4 when it's hardest</summary>
    public static int MaxThreatsAt(float difficulty) => difficulty < 0.4f ? 2 : difficulty < 0.75f ? 3 : 4;

    // ---- rewards ----

    /// <summary>
    /// Time to keep the combo going at the first stage. Beating a soldier or pulling off a close
    /// call within this long keeps it going
    /// </summary>
    public const float ComboWindowSeconds = 3.5f;

    /// <summary>Each stage of the combo gives this many times longer than the last to keep it going</summary>
    public const float ComboWindowGrowth = 1.3f;

    /// <summary>The longest the combo timer gets, however long the combo</summary>
    public const float MaxComboWindowSeconds = 9f;

    /// <summary>
    /// How long you get to keep a combo of <paramref name="combo"/> going. Grows exponentially
    /// with each stage (3.5s, 4.6s, 5.9s, 7.7s, then 9s from there on)
    /// </summary>
    public static float ComboWindowFor(int combo)
        => MathF.Min(MaxComboWindowSeconds, ComboWindowSeconds * MathF.Pow(ComboWindowGrowth, Math.Max(0, combo - 1)));

    /// <summary>The combo multiplies the essence a soldier drops, up to this</summary>
    public const int MaxComboMultiplier = 5;

    /// <summary>Essence a soldier drops before the combo, at the start of a run (shooters are worth more)...</summary>
    public const int SoldierEssence = 4;
    public const int ShooterEssence = 6;
    /// <summary>A shielded soldier is the hardest to take down, so he's worth the most</summary>
    public const int ShieldedEssence = 8;
    /// <summary>...and it goes up to this many times that at full difficulty</summary>
    public const float HardEssenceBonus = 2f;

    /// <summary>Most essence one soldier can burst into</summary>
    public const int MaxEssencePerSoldier = 40;

    /// <summary>A spider-sense threat that got this close without hitting him is a close call</summary>
    public const float NearMissDistance = 48f;
    public const int NearMissEssence = 3;

    /// <summary>Invulnerable for this long after beating a soldier...</summary>
    public const float DefeatInvulnerableSeconds = 0.45f;
    /// <summary>...and this long after a close call</summary>
    public const float CloseCallInvulnerableSeconds = 0.8f;

    // ---- his body ----

    /// <summary>Half the width of his hurt box (centered on his feet)</summary>
    public const float RunnerHalfWidth = 11f;
    /// <summary>Height of his hurt box (feet up to just under his hands)</summary>
    public const float RunnerHeight = 54f;

    /// <summary>Bullets count as this big for hitting him</summary>
    public const float BulletRadius = 1f;

    // what has to touch him for him to die is smaller than he looks, so a graze that looks like a
    // miss is a miss (close calls still use his full body, so grazes are rewarded instead)
    public const float LethalHalfWidth = 7f;
    public const float LethalHeight = 42f;
    public const float LethalFeetInset = 3f;

    /// <summary>
    /// Running into the side of a landed pylon pops him up onto it, instead of killing him, if his
    /// feet are this close to its top...
    /// </summary>
    public const float VaultReach = 36f;
    /// <summary>...or if he only just landed (he couldn't have jumped yet)</summary>
    public const float VaultAfterLandingSeconds = 0.3f;

    /// <summary>He's been on the ground this long (0 while in the air; starts high, since he didn't just land)</summary>
    private float _groundedSeconds = 10f;

    private readonly DeterministicRandom _random;
    private readonly List<Enemy> _enemies = new();
    private readonly List<Bullet> _bullets = new();
    private readonly List<Pylon> _pylons = new();
    private readonly List<AerialPylon> _aerials = new();
    private readonly List<PumpkinBomb> _pumpkins = new();
    private readonly List<Beam> _beams = new();
    private readonly List<PitBeam> _pitBeams = new();
    private double _lastPitConsidered = double.MinValue;
    private readonly List<Train> _trains = new();
    private int _nextId;
    private float _spawnIn = EasySpawnSeconds;
    private double _lastScrollX;
    private bool _hasLastScroll;
    private float _difficulty;
    private float _averageFeetY;
    private bool _hasAverageFeetY;
    private float? _lastRoofY;

    public HazardField(DeterministicRandom random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public IReadOnlyList<Enemy> Enemies => _enemies;
    public IReadOnlyList<Bullet> Bullets => _bullets;
    public IReadOnlyList<Pylon> Pylons => _pylons;

    /// <summary>Floating pylons (bars of capsules hanging in the air)</summary>
    public IReadOnlyList<AerialPylon> AerialPylons => _aerials;
    public IReadOnlyList<PumpkinBomb> Pumpkins => _pumpkins;

    /// <summary>The Grid's lightning beams (warning, or firing)</summary>
    public IReadOnlyList<Beam> Beams => _beams;

    /// <summary>The Grid's charged pits ahead</summary>
    public IReadOnlyList<PitBeam> PitBeams => _pitBeams;
    public IReadOnlyList<Train> Trains => _trains;

    /// <summary>
    /// Which stage is where (null = New York the whole way, like before stages). Decides the mix
    /// of hazards, the calm stretch around each stage change, and the difficulty
    /// </summary>
    public StageDirector Stages { get; internal set; }

    /// <summary>The rules of the stage he's in right now</summary>
    public StageProfile Profile { get; private set; } = StageDirector.ProfileFor(StageId.NewYork);

    /// <summary>
    /// Distance the spawning starts at. Normally <see cref="GraceMeters"/>; tests turn it down
    /// </summary>
    internal double StartMeters { get; set; } = GraceMeters;

    /// <summary>Whether the Daily Bugle tutorial boards go up (not in the campaign's later chapters)</summary>
    internal bool TutorialBoards { get; set; } = true;

    /// <summary>0 at the start of the run (after the grace distance), 1 at full difficulty</summary>
    public float Difficulty => _difficulty;

    /// <summary>Most spider-sense threats allowed at once right now</summary>
    public int MaxThreats => Barrage ? BarrageMaxThreats : MaxThreatsAt(_difficulty);

    /// <summary>
    /// How much he's been swinging lately (on a web, or flying off one until he lands): 0 = only
    /// running and jumping roof to roof, 1 = swinging all the time. Jumps don't count as air.
    /// Decides the task force's <see cref="Focus"/>
    /// </summary>
    public float AirShare { get; private set; }

    /// <summary>On a web, or still flying from one (a plain jump doesn't count)</summary>
    private bool _swingFlight;

    /// <summary>Soldiers beaten this run</summary>
    public int Defeated { get; private set; }

    /// <summary>
    /// What the task force is set up for right now, from how he's been playing. Changes (with a
    /// <see cref="TaskForceAdapted"/> event the view shows) once he clearly favors the air or the roofs
    /// </summary>
    public TaskForceFocus Focus { get; private set; } = TaskForceFocus.Mixed;

    /// <summary>He's swinging this much of the time (or this little, for the roofs) before the task force switches</summary>
    public const float AirFocusShare = 0.45f;
    public const float GroundFocusShare = 0.2f;

    /// <summary>Once the task force has a focus, this share of spawns are that kind of unit (the rest are the other kind)</summary>
    public const float FocusedShare = 0.7f;

    /// <summary>The task force stays mixed (50/50 air and ground) until this far in</summary>
    public const double MixedUntilMeters = 500;

    /// <summary>Where the task force can start adapting. Normally <see cref="MixedUntilMeters"/>; tests turn it down</summary>
    internal double FocusStartMeters { get; set; } = MixedUntilMeters;

    /// <summary>Chance the next spawn is an air unit (flyer, pumpkin bomb, falling pylon), from the focus</summary>
    public float AirUnitChance => Focus switch
    {
        TaskForceFocus.Air => FocusedShare,
        TaskForceFocus.Ground => 1 - FocusedShare,
        _ => 0.5f,
    };

    /// <summary>
    /// If he keeps playing the same way this far after the last announcement, the task force
    /// doubles down: announces again (one level up) and sends another surge
    /// </summary>
    public const double FocusRepeatMeters = 250;

    private double _focusAnnouncedMeters;
    private int _focusLevel;

    // ---- Daily Bugle boards (the tutorial) ----

    // One board every 100 m, all before anything spawns: the controls at the start, the spider
    // sense at 100 m, and how to beat soldiers at 200 m, right before the first one (at 300 m)

    /// <summary>The "trust your spider sense" board goes up this far in</summary>
    public const double SpiderSenseBoardMeters = 100;

    /// <summary>The "how to beat soldiers" board goes up this far in (the first soldier comes at <see cref="GraceMeters"/>)</summary>
    public const double SoldierBoardMeters = 200;

    private bool _controlsBoardShown;
    private bool _senseBoardShown;
    private bool _soldierBoardShown;

    /// <summary>
    /// False until the first spawn of the run, which is always a normal (unshielded) rooftop
    /// soldier, the one the soldier board just explained
    /// </summary>
    private bool _firstSpawnDone;


    /// <summary>Tests can turn off the hold-fire-before-an-edge rule</summary>
    internal bool HoldFireBeforeEdges { get; set; } = true;

    /// <summary>
    /// Where the thing that ended the run was (track space), so the view can point it out before
    /// the end screen comes up. Null if a hazard didn't do it (he fell, or hit a wall)
    /// </summary>
    public (double X, float Y)? KilledBy { get; private set; }

    /// <summary>Close calls this run</summary>
    public int NearMisses { get; private set; }

    // ---- invulnerability ----

    /// <summary>Time left that nothing here can hurt him (gaps and walls still can)</summary>
    public float InvulnerableSeconds { get; private set; }

    /// <summary>True while he can't be hurt by hazards (the view tints him light blue)</summary>
    public bool IsInvulnerable => InvulnerableSeconds > 0;

    // ---- combo ----

    /// <summary>Soldiers beaten in a row (0 if the combo has run out)</summary>
    public int Combo { get; private set; }

    /// <summary>Time left to beat another soldier and keep the combo going</summary>
    public float ComboSecondsLeft { get; private set; }

    /// <summary>The whole timer for the current stage of the combo (for the bar under the counter)</summary>
    public float CurrentComboWindow => ComboWindowFor(Combo);

    /// <summary>What the combo multiplies essence by (1 to <see cref="MaxComboMultiplier"/>)</summary>
    public int ComboMultiplier => Math.Clamp(Combo, 1, MaxComboMultiplier);

    // ---- spider sense ----

    /// <summary>True while anything dangerous is coming at him</summary>
    public bool SpiderSenseActive { get; private set; }

    /// <summary>How long the spider sense has been going, for its animation</summary>
    public float SpiderSenseSeconds { get; private set; }

    /// <summary>Unit vector (screen space) from his head toward the most urgent threat</summary>
    public float SpiderSenseDirX { get; private set; }
    public float SpiderSenseDirY { get; private set; } = -1;

    /// <summary>0 to 1: how close the most urgent threat is to hitting him</summary>
    public float SpiderSenseUrgency { get; private set; }

    /// <summary>Number of spider-sense threats right now (aiming shooters, bullets, falling pylons, bombs)</summary>
    public int ThreatCount => CountThreats();

    /// <summary>Works out the difficulty for a distance</summary>
    public static float DifficultyAt(double meters)
    {
        // straight lines between the points of the curve
        for (int i = 1; i < DifficultyCurve.Length; i++)
        {
            var (to, hard) = DifficultyCurve[i];
            if (meters < to)
            {
                var (from, easy) = DifficultyCurve[i - 1];
                return easy + (hard - easy) * (float)((meters - from) / (to - from));
            }
        }
        return 1f;
    }

    private static float Lerp(float easy, float hard, float t) => easy + (hard - easy) * t;

    /// <summary>
    /// Spawns, moves and collides everything. Call once per tick, after the runner moves and
    /// before the essence updates (so essence from a soldier beaten this tick starts flying now).
    /// </summary>
    public void Update(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        // things that move relative to the screen (bullets, knocked soldiers, bombs) need to move
        // along with the scroll too, which jumps around during swings
        double scrollDelta = _hasLastScroll ? track.ScrollX - _lastScrollX : 0;
        _lastScrollX = track.ScrollX;
        _hasLastScroll = true;

        double meters = track.DistanceMeters;
        // stepped at the milestones
        double milestone = LastMilestone(meters);
        _difficulty = Stages?.DifficultyAt(milestone) ?? DifficultyAt(milestone);
        Profile = Stages?.ProfileAt(meters) ?? Profile;
        bool alive = runner.State != RunnerState.Dead;

        if (ComboSecondsLeft > 0)
        {
            ComboSecondsLeft = MathF.Max(0, ComboSecondsLeft - dt);
            if (ComboSecondsLeft == 0)
                Combo = 0;
        }
        InvulnerableSeconds = MathF.Max(0, InvulnerableSeconds - dt);

        if (alive)
        {
            Adapt(runner, dt);
            UpdateFocus(track, events, tick);
            UpdateTutorialBoards(track, events, tick);
        }

        // nothing new around a stage change: what's out finishes up, then the new stage starts fresh.
        // Nothing from the stage in a boss arena either: just the boss and what he throws
        bool arena = Stages?.IsArena(meters) ?? false;
        bool calm = (Stages?.IsCalm(meters) ?? false) || arena;
        if (alive && track.IsScrolling && meters >= StartMeters && !calm)
            RunDirector(track, runner, events, tick, dt);

        UpdateEnemies(track, runner, essence, events, tick, dt, scrollDelta, alive);
        UpdateBullets(track, runner, essence, events, tick, dt, scrollDelta);
        UpdatePylons(track, runner, essence, events, tick, dt);
        UpdateAerialPylons(track, runner, essence, events, tick, dt);
        UpdatePumpkins(track, runner, essence, events, tick, dt, scrollDelta);
        KeepEssenceClear(track, essence);
        _essence = essence;
        UpdateBeams(track, runner, essence, events, tick, dt);
        UpdatePitBeams(track, runner, events, tick, dt, alive && track.IsScrolling && meters >= StartMeters && !arena);
        UpdateTrains(track, runner, essence, events, tick, dt);

        if (runner.State == RunnerState.Dead)
        {
            // the run's over: whatever's mid-burst pays out now so it gets saved with the run
            Combo = 0;
            ComboSecondsLeft = 0;
            InvulnerableSeconds = 0;
            foreach (var enemy in _enemies)
            {
                if (enemy.IsKnocked)
                    Burst(enemy, essence, events, tick);
            }
            _enemies.RemoveAll(e => e.IsKnocked);
        }

        UpdateSpiderSense(track, runner, dt);
        Discard(track);
        UpdatePlatforms(track);
    }

    /// <summary>
    /// A continue: clears everything near him so he doesn't come back into a bullet, and gives
    /// him a moment before the next spawn
    /// </summary>
    internal void Resume(RooftopTrack track)
    {
        double clearTo = track.ScrollX + World.Width + SpawnAhead * 4;
        _enemies.RemoveAll(e => e.X < clearTo);
        _pylons.RemoveAll(p => p.X < clearTo);
        _aerials.RemoveAll(a => a.Right < clearTo);
        _pumpkins.Clear();
        _beams.Clear();
        _bullets.Clear();
        _trains.Clear();
        _spawnIn = 2f;
        _hasLastScroll = false;
        Combo = 0;
        ComboSecondsLeft = 0;
        InvulnerableSeconds = 0;
        SpiderSenseActive = false;
        SpiderSenseSeconds = 0;
        _senseThreats.Clear();
        _incoming.Clear();
        KilledBy = null;
        _groundedSeconds = 10f;
        _swingFlight = false;
        _lastRoofY = null;
        UpdatePlatforms(track);
    }

    /// <summary>
    /// A cutscene is starting: everything still out there goes away (nothing can hit him while he
    /// can't steer). The combo stays, and its timer doesn't run while the cutscene plays
    /// </summary>
    internal void ClearForCutscene()
    {
        _enemies.Clear();
        _pylons.Clear();
        _aerials.Clear();
        _pumpkins.Clear();
        _bullets.Clear();
        _trains.Clear();
        _beams.Clear();
        _pitBeams.Clear();
        _hasLastScroll = false;
        SpiderSenseActive = false;
        SpiderSenseSeconds = 0;
        _senseThreats.Clear();
        _incoming.Clear();
    }

    /// <summary>
    /// Skipped a tick (a cutscene, or the pause before a continued run gets going): forget where
    /// the scroll was, so nothing jumps by the distance it moved meanwhile
    /// </summary>
    internal void HoldStill() => _hasLastScroll = false;

    // ================================================================================
    // for boss fights (see BossFight): the boss uses the stage's own hazards for some attacks
    // ================================================================================

    /// <summary>The boss fight going on, or null. Only read here, for the spider sense</summary>
    internal BossFight Boss { get; set; }

    /// <summary>A pumpkin bomb (or VenomWorld goo) that hangs at (x, y) for a moment, then launches left along y</summary>
    internal PumpkinBomb SpawnBossPumpkin(double x, float y, float speed, float warnSeconds)
    {
        var bomb = PumpkinBomb.Hovering(x, y, speed, warnSeconds);
        _pumpkins.Add(bomb);
        return bomb;
    }

    /// <summary>A pylon dropped from the sky onto the roof at x (or one standing on it, if fallSeconds is 0)</summary>
    internal Pylon SpawnBossPylon(double x, float roof, float fallSeconds, ObstacleSkin skin = ObstacleSkin.TaskForce)
    {
        var pylon = fallSeconds > 0
            ? new Pylon(x, DropStartY, roof, fallSeconds) { Skin = skin }
            : new Pylon(x, roof, roof, 0) { Skin = skin };
        _pylons.Add(pylon);
        return pylon;
    }

    /// <summary>A soldier the boss sends in (Venom's symbiotes, Doc Ock's guards)</summary>
    internal Enemy SpawnBossMinion(EnemyKind kind, double x, float y, float speed)
    {
        var enemy = new Enemy(_nextId++, kind, false, x, y, speed)
        {
            IsRunning = kind == EnemyKind.Rooftop && speed > 0,
            HasBazooka = Profile.OscorpGuards,
        };
        _enemies.Add(enemy);
        return enemy;
    }

    /// <summary>A lightning beam across the screen at y (Electro's)</summary>
    internal Beam SpawnBossBeam(float y, float warnSeconds)
    {
        var beam = new Beam(y, warnSeconds);
        _beams.Add(beam);
        return beam;
    }

    /// <summary>Makes him invulnerable for a moment (after he hits a boss), like beating a soldier does</summary>
    internal void GrantInvulnerability(float seconds) => InvulnerableSeconds = MathF.Max(InvulnerableSeconds, seconds);

    /// <summary>Ends the run (something of the boss's got him) and remembers what did it</summary>
    internal void KillBy(RooftopTrack track, Runner runner, RunEndReason reason, double x, float y)
        => Kill(track, runner, reason, x, y);

    /// <summary>
    /// Clears out everything that's out (a boss is coming in, changing phase, or going down), so
    /// it's never his attacks on top of something left over. The combo stays
    /// </summary>
    internal void ClearForBoss(EventQueue<GameEvent> events, long tick)
    {
        // soldiers already beaten still pay out
        foreach (var enemy in _enemies)
        {
            if (enemy.IsKnocked && _essence != null)
                Burst(enemy, _essence, events, tick);
        }
        _enemies.Clear();
        _pylons.Clear();
        _aerials.Clear();
        _pumpkins.Clear();
        _bullets.Clear();
        _trains.Clear();
        _beams.Clear();
        _pitBeams.Clear();
    }

    // for tests: put something exactly where a test wants it
    internal void Add(Enemy enemy) => _enemies.Add(enemy);
    internal void Add(Bullet bullet) => _bullets.Add(bullet);
    internal void Add(Pylon pylon) => _pylons.Add(pylon);
    internal void AddAerial(AerialPylon aerial) => _aerials.Add(aerial);
    internal void Add(PumpkinBomb bomb) => _pumpkins.Add(bomb);
    internal void Add(Train train) => _trains.Add(train);
    internal int NextId() => _nextId++;
    internal void SetAirShare(float share) => AirShare = share;
    internal void SetFocus(TaskForceFocus focus) => Focus = focus;

    /// <summary>Tracks how much he's in the air and how high, so the spawns can match how he plays</summary>
    private void Adapt(Runner runner, float dt)
    {
        _groundedSeconds = runner.State == RunnerState.Running ? _groundedSeconds + dt : 0;

        // swinging, and the flight off the end of a swing, count as air. Jumping doesn't
        if (runner.State == RunnerState.Swinging)
            _swingFlight = true;
        else if (runner.State != RunnerState.Airborne)
            _swingFlight = false;
        float inAir = _swingFlight ? 1 : 0;
        AirShare += (inAir - AirShare) * (1 - MathF.Exp(-dt / AdaptSeconds));

        if (!_hasAverageFeetY)
        {
            _averageFeetY = runner.FeetY;
            _hasAverageFeetY = true;
        }
        _averageFeetY += (runner.FeetY - _averageFeetY) * (1 - MathF.Exp(-dt / HeightAverageSeconds));
    }

    /// <summary>
    /// Switches the task force's focus when he clearly changes how he plays (air or roofs), and
    /// doubles down every <see cref="FocusRepeatMeters"/> while he clearly keeps playing that way.
    /// It switches as many times as he changes style, in either direction
    /// </summary>
    internal void UpdateFocus(RooftopTrack track, EventQueue<GameEvent> events, long tick)     // internal for tests
    {
        if (track.DistanceMeters < Math.Max(StartMeters, FocusStartMeters))
            return;

        // no task force here (the subway): nothing to announce
        if (Profile.RooftopSoldierWeight <= 0 && Profile.FlyerWeight <= 0)
            return;

        // a boss fight: the task force stays out of it (no adapting, nothing announced), and the
        // count toward doubling down starts over once it's done
        if (Boss != null)
        {
            _focusAnnouncedMeters = track.DistanceMeters;
            return;
        }

        // only a clear preference counts. In between, the task force stays as it is
        TaskForceFocus favored;
        if (AirShare >= AirFocusShare)
            favored = TaskForceFocus.Air;
        else if (AirShare <= GroundFocusShare)
            favored = TaskForceFocus.Ground;
        else
            return;

        if (favored != Focus)
            _focusLevel = 1;                    // switched (from mixed, or from the other one)
        else if (track.DistanceMeters - _focusAnnouncedMeters >= FocusRepeatMeters)
            _focusLevel++;                      // same style for a while: double down
        else
            return;

        Focus = favored;
        _focusAnnouncedMeters = track.DistanceMeters;
        events.Raise(new TaskForceAdapted(tick, favored, _focusLevel));
    }

    /// <summary>
    /// The teaching boards, one every 100 m before anything spawns. Each shows once a run; a
    /// continue doesn't show them again
    /// </summary>
    private void UpdateTutorialBoards(RooftopTrack track, EventQueue<GameEvent> events, long tick)
    {
        if (!TutorialBoards)
            return;
        if (!_controlsBoardShown)
        {
            _controlsBoardShown = true;
            events.Raise(new NewsBoardRaised(tick, NewsBoard.Controls));
        }

        if (!_senseBoardShown && track.DistanceMeters >= SpiderSenseBoardMeters)
        {
            _senseBoardShown = true;
            events.Raise(new NewsBoardRaised(tick, NewsBoard.SpiderSense));
        }

        if (!_soldierBoardShown && track.DistanceMeters >= SoldierBoardMeters)
        {
            _soldierBoardShown = true;
            events.Raise(new NewsBoardRaised(tick, NewsBoard.Soldiers));
        }
    }

    /// <summary>The landed pylons' tops are solid, like roofs</summary>
    private void UpdatePlatforms(RooftopTrack track)
    {
        track.ClearPlatforms();
        foreach (var pylon in _pylons)
        {
            if (!pylon.IsFalling && !pylon.IsHanging)
                track.AddPlatform(new Platform(pylon.X - Pylon.HalfWidth, pylon.X + Pylon.HalfWidth, pylon.Top));
        }

        // and the top of a floating pylon: land on it, run along a flat one (not a pumpkin mine)
        foreach (var aerial in _aerials)
        {
            if (aerial.IsStandable)
            {
                var box = aerial.Box;
                track.AddPlatform(new Platform(box.Left, box.Right, box.Top));
            }
        }

        // so is the roof of a train
        foreach (var train in _trains)
            track.AddPlatform(new Platform(train.X, train.X + train.Length, train.Top));
    }

    // ================================================================================
    // spawn director
    // ================================================================================

    /// <summary>How long pylons hold off when a train is waiting for a clear track...</summary>
    public const float ClearForTrainSeconds = 2.5f;
    /// <summary>...and at most this often (so the tracks aren't left empty waiting on trains)</summary>
    public const float TrainHoldCooldownSeconds = 7f;
    private float _clearForTrain = -TrainHoldCooldownSeconds;

    internal enum SpawnKind { RooftopSoldier, Flyer, GroundPylon, FallingPylon, PumpkinBomb, Train, AerialPylon }

    private void RunDirector(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, float dt)
    {
        // faster than cruising speed (swinging) = spawns come faster, so the density per distance
        // stays about the same no matter how he moves
        float pace = MathF.Max(1f, track.Speed / MathF.Max(1f, track.CruiseSpeed));
        _spawnIn -= dt * pace;
        if (_clearForTrain > -TrainHoldCooldownSeconds)
            _clearForTrain -= dt;
        if (_spawnIn > 0)
            return;

        float d = _difficulty;

        // the first thing of the run is always a normal soldier on a roof (what the last board
        // was about). After that, the director picks
        var profile = Profile;
        // (only in New York: a run that starts anywhere else, like a test, just gets the stage's mix)
        var kind = Barrage ? PickBarrageSpawn(profile)
            : !_firstSpawnDone && profile.Id == StageId.NewYork ? SpawnKind.RooftopSoldier : PickSpawn(d, profile);

        // fairness: whatever's out there has to reach him at least a reaction time apart from
        // this, so dodging one thing never drops him straight into the next with nothing he can do
        int enemiesBefore = _enemies.Count, pylonsBefore = _pylons.Count, pumpkinsBefore = _pumpkins.Count,
            aerialsBefore = _aerials.Count;
        bool spawned = kind switch
        {
            SpawnKind.RooftopSoldier => TrySpawnRooftopSoldier(track, d),
            SpawnKind.Flyer => TrySpawnFlyer(track, d),
            SpawnKind.AerialPylon => TrySpawnAerialPylon(track, d),
            SpawnKind.GroundPylon => !TrainComing(track) && _clearForTrain <= 0 && TrySpawnGroundPylon(track),
            SpawnKind.FallingPylon => !TrainComing(track) && _clearForTrain <= 0 && !ArrivalClashes(track, FallingPylonArrival(track, d), 0, 0, 0)
                                      && TrySpawnFallingPylon(track, runner, d, events, tick),
            // the Grid has its charged pits instead (the beams across the screen are kept for later)
            SpawnKind.PumpkinBomb => !profile.Beams && TrySpawnPumpkin(track, runner, d, events, tick),
            SpawnKind.Train => TrySpawnTrain(track, runner, d, events, tick),
            _ => false,
        };

        // (a barrage doesn't care about fair spacing: he's punching through all of it)
        if (spawned && !Barrage && kind is not SpawnKind.FallingPylon and not SpawnKind.Train
            && NewArrivalClashes(track, enemiesBefore, pylonsBefore, pumpkinsBefore, aerialsBefore))
        {
            // too close behind (or in front of) something else: take it back and try again shortly
            _enemies.RemoveRange(enemiesBefore, _enemies.Count - enemiesBefore);
            _pylons.RemoveRange(pylonsBefore, _pylons.Count - pylonsBefore);
            _pumpkins.RemoveRange(pumpkinsBefore, _pumpkins.Count - pumpkinsBefore);
            _aerials.RemoveRange(aerialsBefore, _aerials.Count - aerialsBefore);
            spawned = false;
            ArrivalRejections++;
        }

        // a train needs the track clear: if one didn't fit, stop putting pylons down for a bit so
        // it can (now that there's more on the tracks, it otherwise never got a turn)
        if (kind == SpawnKind.Train && !spawned && _clearForTrain <= -TrainHoldCooldownSeconds)
            _clearForTrain = ClearForTrainSeconds;

        // didn't fit anywhere fair (no roof, too crowded, too many threats): try again shortly.
        // a surge comes quicker
        if (spawned)
            _firstSpawnDone = true;
        float gap = Lerp(EasySpawnSeconds, HardSpawnSeconds, d) * _random.NextFloat(0.75f, 1.25f)
                    * profile.SpawnIntervalScale;
        _spawnIn = !spawned ? 0.2f : gap;
        if (Barrage)
            _spawnIn = !spawned ? 0.1f : BarrageSpawnSeconds * _random.NextFloat(0.7f, 1.3f);
    }

    // ---- the Web Fists powerup: a barrage to plow through, and smashing whatever's in reach ----

    /// <summary>
    /// True while he has the Web Fists on (set by <see cref="Powerups"/>): the task force throws
    /// everything at him, way more often, with no fair spacing, since he can punch through it all
    /// </summary>
    internal bool Barrage { get; set; }

    /// <summary>Seconds between spawns in a barrage (about)</summary>
    public const float BarrageSpawnSeconds = 0.3f;

    /// <summary>Most things coming at him at once in a barrage</summary>
    public const int BarrageMaxThreats = 8;

    /// <summary>How far in front of him the Web Fists reach</summary>
    public const float FistsReach = 40f;

    /// <summary>Mostly soldiers (they pay out essence), plus things to smash</summary>
    private SpawnKind PickBarrageSpawn(StageProfile profile)
    {
        float roll = _random.NextFloat(0, 1);
        if (roll < 0.35f) return SpawnKind.RooftopSoldier;
        if (roll < 0.6f) return SpawnKind.Flyer;
        if (roll < 0.75f) return SpawnKind.GroundPylon;
        if (roll < 0.88f) return SpawnKind.AerialPylon;
        return profile.Beams ? SpawnKind.Flyer : SpawnKind.PumpkinBomb;
    }

    /// <summary>The box the Web Fists hit: his body, stretched out in front of him</summary>
    public static HitBox FistsBox(RooftopTrack track, Runner runner)
    {
        var body = RunnerBox(track, runner);
        return new HitBox(body.Left - 10, body.Top - 12, body.Right + FistsReach, body.Bottom + 6);
    }

    /// <summary>
    /// Something the Web Fists smashed pays out like a beaten soldier: it counts toward the combo,
    /// and its essence (more further into the run, times the combo) bursts out and flies to him
    /// </summary>
    private void PayForSmash(EssenceField essence, double x, float y)
    {
        AddToCombo();
        int value = (int)MathF.Round(SoldierEssence * Lerp(1f, HardEssenceBonus, _difficulty));
        essence?.SpawnBurst(x, y, Math.Min(MaxEssencePerSoldier, value * ComboMultiplier), _random);
    }

    /// <summary>
    /// The Web Fists: punches to pieces anything in reach - soldiers, bullets, pylons (on the roof,
    /// falling or floating), pumpkin bombs and the boss's projectiles. Call once a tick while
    /// they're on
    /// </summary>
    internal void Smash(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events, long tick)
    {
        if (runner.State == RunnerState.Dead)
            return;
        var reach = FistsBox(track, runner);
        bool hit = false;
        float hitY = runner.FeetY - RunnerHeight / 2;

        foreach (var enemy in _enemies)
        {
            if (enemy.IsKnocked || !reach.Overlaps(enemy.Body))
                continue;
            Defeat(enemy, events, tick, shieldBroken: enemy.IsShielded);
            hit = true;
            hitY = (enemy.Body.Top + enemy.Body.Bottom) / 2;
        }
        for (int i = _bullets.Count - 1; i >= 0; i--)
        {
            var bullet = _bullets[i];
            if (reach.DistanceTo(bullet.X, bullet.Y) > BulletRadius + 4)
                continue;
            _bullets.RemoveAt(i);
            events.Raise(new FistsSmashed(tick, SmashKind.Bullet, bullet.X, bullet.Y));
            PayForSmash(essence, bullet.X, bullet.Y);
            hit = true;
        }
        for (int i = _pylons.Count - 1; i >= 0; i--)
        {
            var pylon = _pylons[i];
            if (!reach.Overlaps(pylon.Box))
                continue;
            _pylons.RemoveAt(i);
            events.Raise(new FistsSmashed(tick, SmashKind.Pylon, pylon.X, (pylon.Box.Top + pylon.Box.Bottom) / 2));
            PayForSmash(essence, pylon.X, (pylon.Box.Top + pylon.Box.Bottom) / 2);
            hit = true;
        }
        for (int i = _aerials.Count - 1; i >= 0; i--)
        {
            var aerial = _aerials[i];
            var box = aerial.Box;
            if (!reach.Overlaps(box))
                continue;
            _aerials.RemoveAt(i);
            events.Raise(new FistsSmashed(tick, SmashKind.AerialPylon, (box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2));
            PayForSmash(essence, (box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
            hit = true;
        }
        for (int i = _pumpkins.Count - 1; i >= 0; i--)
        {
            var bomb = _pumpkins[i];
            if (reach.DistanceTo(bomb.X, bomb.Y) > PumpkinBomb.Radius)
                continue;
            _pumpkins.RemoveAt(i);
            // it goes off in his fist (harmless: he's invulnerable) - the usual blast, so it looks and sounds right
            events.Raise(new PumpkinExploded(tick, bomb.X, bomb.Y));
            events.Raise(new FistsSmashed(tick, SmashKind.Pumpkin, bomb.X, bomb.Y));
            PayForSmash(essence, bomb.X, bomb.Y);
            hit = true;
        }
        if (Boss != null)
        {
            foreach (var (x, y) in Boss.SmashShots(reach))
            {
                events.Raise(new FistsSmashed(tick, SmashKind.BossShot, x, y));
                PayForSmash(essence, x, y);
                hit = true;
            }
        }

        // throw a punch (or a kick in the air) for it, if he isn't already mid-attack
        if (hit && !runner.IsAttacking)
            runner.AutoAttack(runner.State switch
            {
                RunnerState.Running => AttackKind.Jab,
                RunnerState.Swinging => AttackKind.SwingKick,
                _ => ContactAttack(false, runner.FeetY - RunnerHeight / 2, hitY),
            });
    }


    // ---- fair spacing: one thing at a time reaches him ----

    /// <summary>
    /// Least time between two hazards reaching him, early on and at the hardest. A new spawn that
    /// would get to him closer than this to something already out there waits for a gap
    /// </summary>
    public const float EasyArrivalSpacing = 0.6f;
    public const float HardArrivalSpacing = 0.42f;

    /// <summary>Spawns held back for being too close to something else (for tuning)</summary>
    public int ArrivalRejections { get; private set; }

    private float ArrivalSpacing => Lerp(EasyArrivalSpacing, HardArrivalSpacing, _difficulty);

    /// <summary>Seconds until something at track x (moving toward him at its own speed) reaches him</summary>
    private static double SecondsToReach(RooftopTrack track, double x, float ownSpeed)
        => (x - track.RunnerTrackX) / MathF.Max(60f, track.Speed + ownSpeed);

    private double ArrivalOf(RooftopTrack track, Enemy enemy)
        => SecondsToReach(track, enemy.X, enemy.Kind == EnemyKind.Flyer || enemy.IsRunning ? enemy.Speed : 0);

    private double ArrivalOf(RooftopTrack track, Pylon pylon) => SecondsToReach(track, pylon.X, 0);

    /// <summary>The same for something that moves across the screen, not along the track (bullets, bombs)</summary>
    private static double ScreenSecondsToReach(RooftopTrack track, double x, float screenSpeed)
        => (x - track.RunnerTrackX) / MathF.Max(60f, screenSpeed);

    // a bomb hangs on screen until it launches, then flies across it
    private double ArrivalOf(RooftopTrack track, PumpkinBomb bomb)
        => (bomb.IsLaunched ? 0 : MathF.Max(0, bomb.WarnSeconds - bomb.Age))
           + ScreenSecondsToReach(track, bomb.X, bomb.IsLaunched ? -bomb.VelocityX : Lerp(EasyPumpkinSpeed, HardPumpkinSpeed, _difficulty));

    /// <summary>When a falling pylon dropped now would land in front of him</summary>
    private float FallingPylonArrival(RooftopTrack track, float d)
    {
        float speed = MathF.Max(1f, track.Speed);
        float reach = World.Width + PylonDropBeyondScreen - RooftopTrack.RunnerX;
        return MathF.Min(Lerp(EasyPylonFallSeconds, HardPylonFallSeconds, d), reach / speed - PylonLandsAheadSeconds)
               + PylonLandsAheadSeconds;
    }

    /// <summary>
    /// True if something already out (not counting the last few of each list, which were just
    /// spawned together, like a swarm) reaches him within the spacing of <paramref name="arrival"/>
    /// </summary>
    private bool ArrivalClashes(RooftopTrack track, double arrival, int newEnemies, int newPylons, int newPumpkins, int newAerials = 0)
    {
        double spacing = ArrivalSpacing;
        bool Near(double other) => other > -0.1 && Math.Abs(other - arrival) < spacing;
        for (int i = 0; i < _enemies.Count - newEnemies; i++)
        {
            var e = _enemies[i];
            if (!e.IsKnocked && e.X > track.RunnerTrackX - 10 && Near(ArrivalOf(track, e)))
                return true;
        }
        for (int i = 0; i < _pylons.Count - newPylons; i++)
        {
            if (_pylons[i].X > track.RunnerTrackX - 10 && Near(ArrivalOf(track, _pylons[i])))
                return true;
        }
        for (int i = 0; i < _pumpkins.Count - newPumpkins; i++)
        {
            if (_pumpkins[i].X > track.RunnerTrackX - 10 && Near(ArrivalOf(track, _pumpkins[i])))
                return true;
        }
        for (int i = 0; i < _aerials.Count - newAerials; i++)
        {
            if (_aerials[i].Right > track.RunnerTrackX - 10 && Near(SecondsToReach(track, _aerials[i].X, 0)))
                return true;
        }
        foreach (var bullet in _bullets)
        {
            if (bullet.X > track.RunnerTrackX && Near(ScreenSecondsToReach(track, bullet.X, -bullet.VelocityX)))
                return true;
        }
        return false;
    }

    /// <summary>Checks what the last spawn added (the first of a group stands for the group)</summary>
    private bool NewArrivalClashes(RooftopTrack track, int enemiesBefore, int pylonsBefore, int pumpkinsBefore, int aerialsBefore)
    {
        int newEnemies = _enemies.Count - enemiesBefore, newPylons = _pylons.Count - pylonsBefore,
            newPumpkins = _pumpkins.Count - pumpkinsBefore, newAerials = _aerials.Count - aerialsBefore;
        double arrival = newEnemies > 0 ? ArrivalOf(track, _enemies[enemiesBefore])
            : newPylons > 0 ? ArrivalOf(track, _pylons[pylonsBefore])
            : newPumpkins > 0 ? ArrivalOf(track, _pumpkins[pumpkinsBefore])
            : newAerials > 0 ? SecondsToReach(track, _aerials[aerialsBefore].X, 0)
            : double.NaN;
        return !double.IsNaN(arrival) && ArrivalClashes(track, arrival, newEnemies, newPylons, newPumpkins, newAerials);
    }

    internal SpawnKind PickSpawn(float d) => PickSpawn(d, StageDirector.ProfileFor(StageId.NewYork));

    internal SpawnKind PickSpawn(float d, StageProfile profile)
    {
        // first: air unit or ground unit, split by the task force's focus (70/30 one way or the
        // other, 50/50 before it adapts). Every kind can still show up either way
        bool air = _random.NextFloat() < Math.Clamp(AirUnitChance * profile.AirUnitScale, 0f, 1f);
        Span<float> weights = stackalloc float[7];
        float total = FillWeights(weights, air, d, profile);

        // a stage with nothing on this side (the subway has no air units but the falling
        // stalactites, say): use the other side
        if (total <= 0)
        {
            air = !air;
            total = FillWeights(weights, air, d, profile);
        }

        float roll = _random.NextFloat() * total;
        for (int i = 0; i < weights.Length; i++)
        {
            roll -= weights[i];
            if (roll < 0)
                return (SpawnKind)i;
        }
        return air ? SpawnKind.Flyer : SpawnKind.RooftopSoldier;
    }

    /// <summary>Spawn weights for one side (air or ground units), adjusted for the stage. Returns their total</summary>
    private static float FillWeights(Span<float> weights, bool air, float d, StageProfile profile)
    {
        weights.Clear();
        bool early = profile.EverythingFromStart;
        if (air)
        {
            // air units: flyers, pumpkin bombs, falling pylons (the last two ease in after a bit;
            // until then every air unit is a flyer)
            weights[(int)SpawnKind.Flyer] = 2.6f * profile.FlyerWeight;
            weights[(int)SpawnKind.AerialPylon] = (2.6f + 1.6f * d) * profile.AerialPylonWeight;
            weights[(int)SpawnKind.FallingPylon] = !early && d < FallingPylonStartDifficulty ? 0
                : (1f + d) * profile.FallingPylonWeight;
            weights[(int)SpawnKind.PumpkinBomb] = !PumpkinBombsEnabled || (!early && d < PumpkinStartDifficulty) ? 0
                : (1f + d) * profile.PumpkinWeight;
        }
        else
        {
            // ground units: soldiers on the roofs (some shielded), pylons on the roofs, and trains
            weights[(int)SpawnKind.RooftopSoldier] = 3.2f * profile.RooftopSoldierWeight;
            weights[(int)SpawnKind.GroundPylon] = 0.9f * profile.GroundPylonWeight;
            weights[(int)SpawnKind.Train] = (1f + d) * profile.TrainWeight;
        }

        float total = 0;
        foreach (float w in weights)
            total += w;
        return total;
    }

    /// <summary>True for the kinds that are air units (flyers, pumpkin bombs, falling pylons)</summary>
    internal static bool IsAirUnit(SpawnKind kind) => kind is SpawnKind.Flyer or SpawnKind.PumpkinBomb or SpawnKind.FallingPylon or SpawnKind.AerialPylon;

    /// <summary>The most a stage can raise the shield chance to</summary>
    public const float MaxShieldChance = 0.75f;

    /// <summary>Track x just off the right side of the screen</summary>
    private static double SpawnX(RooftopTrack track) => track.ScrollX + World.Width + SpawnAhead;

    private bool TrySpawnRooftopSoldier(RooftopTrack track, float d)
    {
        if (FindGroundSpot(track, SpawnX(track), out double x, out float roof) is false)
            return false;

        // shielded soldiers hold their ground and never shoot; of the rest, shooters hold their
        // ground and the others run at you
        // (always roll, so the random numbers line up the same either way)
        float shieldChance = MathF.Min(MaxShieldChance, Lerp(EasyShieldChance, HardShieldChance, d) * Profile.ShieldScale);
        bool shielded = _random.Chance(shieldChance) && _firstSpawnDone;
        bool shooter = !shielded && _random.Chance(Lerp(EasyShooterChance, HardShooterChance, d));
        float speed = shooter || shielded ? 0 : Lerp(EasyRunnerSpeed, HardRunnerSpeed, d) * _random.NextFloat(0.7f, 1.1f);
        var enemy = new Enemy(_nextId++, EnemyKind.Rooftop, shooter, x, roof, speed)
        {
            IsRunning = speed > 0,
            IsShielded = shielded,
            IsPuncher = Profile.OscorpGuards && !shooter && !shielded,
        };
        _enemies.Add(enemy);
        return true;
    }

    private bool TrySpawnFlyer(RooftopTrack track, float d)
    {
        double x = SpawnX(track);
        bool shooter = _random.Chance(Lerp(EasyShooterChance, HardShooterChance, d));

        // on the roofs: over his head (jump or swing up into them). in the air: around the height
        // he's been flying at, so staying up high doesn't dodge everything
        float roof = HighestRoof(track, x - 700, x);
        float overRoof = roof - _random.NextFloat(MinFlyerAboveRoof, MaxFlyerAboveRoof);
        float atHisHeight = _averageFeetY + _random.NextFloat(-FlyerHeightSpread, FlyerHeightSpread);
        float feetY = Lerp(overRoof, atHisHeight, AirShare);
        // never above where he can get to (it used to be able to spawn right up at the top edge of
        // the screen after a few high swings, out of reach of everything)
        feetY = ClampFlyerFeet(feetY, roof - MinFlyerAboveRoof);

        float speed = Lerp(EasyFlyerSpeed, HardFlyerSpeed, d) * _random.NextFloat(0.8f, 1.15f);
        _enemies.Add(new Enemy(_nextId++, EnemyKind.Flyer, shooter, x, feetY, speed) { HasBazooka = Profile.OscorpGuards });

        // a swarm (VenomWorld): the rest of the group trails behind, up and down from the first,
        // and none of them shoot, so it's a lot to punch through but never a wall of bullets
        for (int i = 1; i < Profile.FlyerGroup; i++)
        {
            float offset = (i % 2 == 1 ? -1 : 1) * SwarmSpread * ((i + 1) / 2);
            float y = ClampFlyerFeet(feetY + offset, roof - MinFlyerAboveRoof * 0.6f);
            _enemies.Add(new Enemy(_nextId++, EnemyKind.Flyer, false, x + SwarmSpacing * i, y, speed * 1.05f)
            {
                HasBazooka = Profile.OscorpGuards,
            });
        }
        return true;
    }

    /// <summary>In a swarm, each flyer trails this far behind the one before...</summary>
    public const float SwarmSpacing = 85f;
    /// <summary>...and this far above or below the first</summary>
    public const float SwarmSpread = 46f;

    // ================================================================================
    // floating pylons
    // ================================================================================

    /// <summary>
    /// How high a floating pylon's bottom hangs over the roof when it's for running under. Spider-Man
    /// is <see cref="RunnerHeight"/> tall, so there's always clear room, but jumping into it is death
    /// </summary>
    public const float AerialUnderMin = 92f;
    public const float AerialUnderMax = 118f;

    /// <summary>A low one ("a hurdle") floats this far over the roof: too low to run under, so jump it</summary>
    public const float AerialHurdleMin = 14f;
    public const float AerialHurdleMax = 26f;

    /// <summary>
    /// Puts a floating pylon just off the right of the screen, over a roof, in one of three shapes,
    /// each with a way past:
    /// <list type="bullet">
    /// <item>hanging: standing up, 1 to 3 capsules, high enough to run under (don't jump!)</item>
    /// <item>beam: lying flat, 2 to 4 capsules, high enough to run under, low enough to swing over</item>
    /// <item>hurdle: one capsule (two, later) floating just off the roof: jump or swing over it</item>
    /// </list>
    /// </summary>
    internal bool TrySpawnAerialPylon(RooftopTrack track, float d)
    {
        int shape = _random.NextInt(0, 3);
        bool vertical = shape != 1;
        int segments = shape switch
        {
            0 => _random.NextInt(1, d > 0.4f ? 4 : 3),
            1 => _random.NextInt(2, d > 0.4f ? 5 : 4),
            _ => d > 0.5f && _random.Chance(0.4f) ? 2 : 1,
        };
        float length = segments * AerialPylon.Segment;
        float halfX = vertical ? AerialPylon.Thickness : length / 2;

        // over a roof, the same height all the way under it (and a bit either side)
        double x = SpawnX(track) + halfX + 20;
        float? roof = track.RoofAt(x);
        if (roof is not float top)
            return false;
        for (double probe = x - halfX - 24; probe <= x + halfX + 24; probe += 12)
        {
            if (track.RoofAt(probe) != top)
                return false;
        }

        float bottom = shape switch
        {
            2 => top - _random.NextFloat(AerialHurdleMin, AerialHurdleMax),
            _ => top - _random.NextFloat(AerialUnderMin, AerialUnderMax),
        };
        float centerY = vertical ? bottom - length / 2 : bottom - AerialPylon.Thickness / 2;

        // nothing else right there (a ground pylon or soldier would block the way under or over)
        foreach (var pylon in _pylons)
        {
            if (Math.Abs(pylon.X - x) < halfX + 90)
                return false;
        }
        foreach (var enemy in _enemies)
        {
            if (enemy.Kind == EnemyKind.Rooftop && Math.Abs(enemy.X - x) < halfX + 120)
                return false;
        }

        _aerials.Add(new AerialPylon(x, centerY, segments, vertical));
        return true;
    }

    /// <summary>
    /// No essence on top of anything that kills: orbs on a pylon, a floating bar or a soldier
    /// standing on the roof are moved over it (or under a floating one), so following a trail is
    /// never what gets you killed
    /// </summary>
    private void KeepEssenceClear(RooftopTrack track, EssenceField essence)
    {
        if (essence == null)
            return;
        double from = track.ScrollX - 40, to = track.ScrollX + World.Width + 900;
        foreach (var pylon in _pylons)
        {
            if (pylon.IsFalling || pylon.IsHanging || pylon.X < from || pylon.X > to)
                continue;
            essence.KeepClearOf(pylon.Box, pylon.RoofY, canGoUnder: pylon.IsHovering);
        }
        foreach (var aerial in _aerials)
        {
            if (aerial.Right < from || aerial.X > to)
                continue;
            essence.KeepClearOf(aerial.Box, track.RoofAt(aerial.X) ?? World.Height, canGoUnder: true);
        }
        foreach (var enemy in _enemies)
        {
            if (enemy.Kind != EnemyKind.Rooftop || enemy.IsKnocked || enemy.X < from || enemy.X > to)
                continue;
            essence.KeepClearOf(HitBox.Standing(enemy.X, enemy.Y, Enemy.BodyHalfWidth, Enemy.BodyHeight), enemy.Y, canGoUnder: false);
        }
    }

    /// <summary>
    /// He landed right in front of a (single) pylon with no time to jump: pop him onto it. Only
    /// standing on the roof (his grounded clock is 0 the whole time he's in the air, so without
    /// that any jump that touched any pylon got lifted onto it), and never onto a stack: a taller
    /// pylon takes a real, held jump
    /// </summary>
    private bool JustLandedInFrontOf(Pylon pylon, Runner runner)
        => runner.State == RunnerState.Running && _groundedSeconds < VaultAfterLandingSeconds && pylon.BodyHeight <= Pylon.Height + 2;

    private void UpdateAerialPylons(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        foreach (var aerial in _aerials)
        {
            aerial.Age += dt;
            if (runner.State == RunnerState.Dead)
                continue;

            var box = aerial.Box;
            // its top is solid (see UpdatePlatforms): standing or landing on it is fine. Only its
            // sides and underneath are deadly
            bool onTop = aerial.IsStandable && runner.FeetY <= box.Top + Runner.StepTolerance;
            if (!onTop && LethalBox(track, runner).Overlaps(box) && !IsInvulnerable)
            {
                Kill(track, runner, RunEndReason.HitPylon, aerial.X, aerial.Top);
                continue;
            }

            if (!aerial.Passed)
            {
                aerial.Closest = MathF.Min(aerial.Closest, RunnerBox(track, runner).DistanceTo(box));
                if (box.Right < track.RunnerTrackX - RunnerHalfWidth)
                {
                    aerial.Passed = true;
                    CloseCall(aerial.Closest, aerial.X, aerial.Top, track, runner, essence, events, tick);
                }
            }
        }
    }

    private bool TrySpawnGroundPylon(RooftopTrack track)
    {
        if (FindPylonSpot(track, SpawnX(track), double.MaxValue, out double x, out float roof) is false)
            return false;
        // Oscorp: some float in the air instead (run under, or swing over)
        if (Profile.HoverPylonChance > 0 && _random.Chance(Profile.HoverPylonChance))
        {
            float y = roof - _random.NextFloat(HoverClearanceMin, HoverClearanceMax);
            _pylons.Add(new Pylon(x, y, roof, fallSeconds: 0, hovering: true));
            return true;
        }
        // sometimes two stacked: a taller jump (hold the button), like Joyride's long zappers
        int stack = Profile.StackedPylons && _random.Chance(Lerp(StackedPylonChanceEasy, StackedPylonChanceHard, _difficulty)) ? 2 : 1;
        _pylons.Add(new Pylon(x, roof, roof, fallSeconds: 0) { Stack = stack });
        return true;
    }

    /// <summary>Chance a ground pylon comes as a stack of two (early on and at the hardest)</summary>
    public const float StackedPylonChanceEasy = 0.15f;
    public const float StackedPylonChanceHard = 0.4f;

    /// <summary>How far above the floor a hovering pylon's bottom floats (room to run under it)</summary>
    public const float HoverClearanceMin = 96f;
    public const float HoverClearanceMax = 120f;

    /// <summary>How far a hovering pylon bobs up and down</summary>
    public const float HoverBob = 8f;

    /// <summary>
    /// Drops a pylon straight down onto the roof just in front of where he'll be when it lands
    /// (if he keeps running at the speed he is now). It never moves sideways or follows him.
    /// Only while he's running on a roof (so the prediction is right and he can still jump or
    /// swing), and only where it lands on screen
    /// </summary>
    /// <summary>Y of a hanging stalactite's tip (its root is up off the top of the screen)</summary>
    public const float StalactiteHangY = Pylon.StalactiteHeight - 6;

    private bool TrySpawnFallingPylon(RooftopTrack track, Runner runner, float d, EventQueue<GameEvent> events, long tick)
    {
        // the subway: a stalactite hanging from the tunnel roof ahead, there to see as it comes.
        // It stops him swinging up high, and drops when he gets near, landing just in front of
        // him as a heap of rubble to jump
        if (Profile.ShatteringDrops)
        {
            if (CountThreats() >= MaxThreats)
                return false;
            // the first fair spot a little way along (not just the one spot right at the edge)
            double at = SpawnX(track);
            float? found = null;
            for (int step = 0; step < 24 && found == null; step++, at += RooftopTrack.TileSize)
            {
                if (DropSpot(track, at) is float spot && !GroundClutterNear(at, Pylon.HalfWidth * 6))
                    found = spot;
            }
            if (found is not float floor)
                return false;
            at -= RooftopTrack.TileSize;
            var stalactite = new Pylon(at, StalactiteHangY, floor, Lerp(EasyPylonFallSeconds, HardPylonFallSeconds, d))
            {
                Shatters = true,
            };
            stalactite.IsFalling = false;
            stalactite.IsHanging = true;
            _pylons.Add(stalactite);
            return true;
        }

        // not while he's already dealing with something else, or mid-swing (his speed changes
        // through a swing, so where he'll be can't be predicted)
        if (CountThreats() >= MaxThreats || runner.State == RunnerState.Swinging)
            return false;

        // going fast shortens the drop so the spot isn't too far off screen, and if it would be
        // too short, don't drop one
        float speed = MathF.Max(1f, track.Speed);
        float reach = World.Width + PylonDropBeyondScreen - RooftopTrack.RunnerX;
        float seconds = MathF.Min(Lerp(EasyPylonFallSeconds, HardPylonFallSeconds, d),
            reach / speed - PylonLandsAheadSeconds);
        if (seconds < MinPylonFallSeconds)
            return false;

        double target = track.RunnerTrackX + speed * (seconds + PylonLandsAheadSeconds);
        if (DropSpot(track, target) is not float roof || GroundClutterNear(target, Pylon.HalfWidth * 6))
            return false;

        _pylons.Add(new Pylon(target, DropStartY, roof, seconds) { Shatters = Profile.ShatteringDrops });
        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
        return true;
    }

    /// <summary>
    /// The roof y at a landing spot if there's a few tiles of roof around it, else null. After a
    /// gap it has to be as far in as anything else on a roof (see <see cref="LandingTiles"/>):
    /// he can come down off a jump or a swing right at the start of the roof, with no time to jump
    /// a pylon that's just landed there
    /// </summary>
    private float? DropSpot(RooftopTrack track, double x)
    {
        const int size = RooftopTrack.TileSize;
        if (BuildingAt(track, x, out int gap) is not Building building)
            return null;
        float margin = Profile.RoofMarginScale;
        double fromStart = x - building.StartColumn * (double)size;
        double needed = FlushWithPrevious(track, building) ? 3 * size : MathF.Max(3, LandingTiles(gap) * margin) * size;
        if (fromStart < needed || building.EndColumn * (double)size - x < 3 * size)
            return null;
        return building.TopRow * size;
    }

    /// <summary>
    /// Puts a pumpkin bomb at the right edge of the screen, at the height of his chest right now.
    /// That height is its flight line, fixed: it hangs there with the line drawn (the warning),
    /// then launches straight along it. If he's still on the line when it launches, the spider
    /// sense goes off. Get off the line: jump over it, drop under it, or swing past it
    /// </summary>
    internal bool TrySpawnPumpkin(RooftopTrack track, Runner runner, float d, EventQueue<GameEvent> events, long tick)
    {
        if (CountThreats() >= MaxThreats)
            return false;

        // only lined up on him while he's running along a roof, where a jump always clears it.
        // Lined up on him in the air (mid-swing, or flying high), its line was wherever his swing
        // happened to be and he couldn't steer out of it
        if (runner.State != RunnerState.Running)
            return false;

        // the line is wherever his chest is right now
        float y = Math.Max(runner.FeetY - RunnerHeight / 2, PumpkinTopMargin);

        // it hangs on screen first (so it's never off to the side where you can't see it), and not
        // inside a building
        double x = track.ScrollX + World.Width - 30;
        if (track.RoofAt(x) is float roof && roof < y + PumpkinBomb.Radius + PumpkinBob)
            return false;

        float speed = Lerp(EasyPumpkinSpeed, HardPumpkinSpeed, d);
        float warn = Lerp(EasyPumpkinWarnSeconds, HardPumpkinWarnSeconds, d);
        var bomb = PumpkinBomb.Hovering(x, y, speed, warn);
        _pumpkins.Add(bomb);
        return true;
    }

    // ---- lightning beams (the Grid) ----

    /// <summary>How long a beam's line shows before it fires, early on and at the hardest</summary>
    public const float EasyBeamWarnSeconds = 1.15f;
    public const float HardBeamWarnSeconds = 0.85f;

    /// <summary>Beams keep at least this far from the top and bottom of the screen</summary>
    public const float BeamMargin = 70f;

    /// <summary>
    /// A beam never comes closer than this (from its band's edge) to where he is when its line
    /// appears, to the roofs ahead where he'd run, or to the Spider-Essence trail ahead
    /// </summary>
    public const float BeamClearance = 34f;

    /// <summary>How high a full jump takes him above the roof (what a jump between roofs passes through)</summary>
    private const float JumpRise = Runner.JumpSpeed * Runner.JumpSpeed / (2 * Runner.Gravity);

    private EssenceField _essence;

    /// <summary>
    /// A lightning beam across the screen. It's a lane to keep out of, never aimed at him: it goes
    /// at the height that's furthest from where he is, from the roofs ahead (running on them and
    /// jumping between them), and from the Spider-Essence trail. So doing nothing different, or
    /// following the essence, is always safe; and the essence trail bends around it. If there's
    /// no such lane, no beam
    /// </summary>
    internal bool TrySpawnBeam(RooftopTrack track, Runner runner, float d, EventQueue<GameEvent> events, long tick)
    {
        if (CountThreats() >= MaxThreats || runner.State == RunnerState.Dead)
            return false;
        float warn = Lerp(EasyBeamWarnSeconds, HardBeamWarnSeconds, d);
        float? y = PickBeamLane(track, runner, warn);
        if (y == null)
            return false;
        _beams.Add(new Beam(y.Value, warn));
        _essence?.BendAround(y.Value, Beam.HalfHeight + BeamClearance * 0.6f, track.ScrollX);
        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Beam));
        return true;
    }

    /// <summary>The beam height furthest from everywhere he's likely to be, or null if none is clear enough</summary>
    internal float? PickBeamLane(RooftopTrack track, Runner runner, float warn)
    {
        // what to keep clear of: spans of height (top, bottom)
        var avoid = new List<(float Top, float Bottom)>
        {
            (runner.FeetY - RunnerHeight, runner.FeetY),     // where he is now
        };
        double from = track.RunnerTrackX - 40;
        double to = track.RunnerTrackX + track.Speed * (warn + Beam.FireSeconds) + 220;
        var buildings = track.Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            var b = buildings[i];
            double start = b.StartColumn * (double)RooftopTrack.TileSize, end = b.EndColumn * (double)RooftopTrack.TileSize;
            if (end < from || start > to)
                continue;
            float roof = b.TopRow * RooftopTrack.TileSize;
            avoid.Add((roof - RunnerHeight, roof));                          // running on it
            // a jump onto it (or off it) arcs up through the space above it
            avoid.Add((roof - RunnerHeight - JumpRise * 0.85f, roof - RunnerHeight));
        }
        if (_essence != null)
        {
            foreach (var orb in _essence.Orbs)
                if (orb.X >= from && orb.X <= to)
                    avoid.Add((orb.Y - 10, orb.Y + 10));
        }

        float best = -1, bestY = 0;
        for (float y = BeamMargin; y <= World.Height - BeamMargin; y += 4)
        {
            float top = y - Beam.HalfHeight, bottom = y + Beam.HalfHeight;
            float clear = float.MaxValue;
            foreach (var (t, b) in avoid)
                clear = MathF.Min(clear, MathF.Max(t - bottom, top - b));   // negative if they overlap
            if (clear > best)
            {
                best = clear;
                bestY = y;
            }
        }
        return best >= BeamClearance ? bestY : null;
    }

    internal void Add(Beam beam) => _beams.Add(beam);
    internal void Add(PitBeam pit) => _pitBeams.Add(pit);

    // ---- charged pits (the Grid) ----

    /// <summary>The chance a pit in the Grid is charged, early on and at the hardest</summary>
    public const float EasyPitChargeChance = 0.3f;
    public const float HardPitChargeChance = 0.6f;

    /// <summary>Only pits at least this wide get charged (a jump clears anything narrower too fast)</summary>
    public const int MinChargedPitTiles = 4;

    /// <summary>
    /// For this long after he was on a web (the swing ran out, or he let go to chain the next
    /// one), or after he hit something or bounced off it in the air, coming down over a charged
    /// pit doesn't count yet: time to get the next web out. A plain jump never gets this
    /// </summary>
    public const float WebCarrySeconds = 0.45f;

    private float _sinceOnWeb = float.MaxValue;

    /// <summary>How far ahead of a charged pit he is when its warning starts</summary>
    public const float PitWarnDistance = 360f;

    private void UpdatePitBeams(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, float dt, bool active)
    {
        // charge some of the pits coming up (each one is decided once, as it comes into view)
        double horizon = track.ScrollX + World.Width + 120;
        var buildings = track.Buildings;
        for (int i = 0; i + 1 < buildings.Count; i++)
        {
            double left = buildings[i].EndColumn * (double)RooftopTrack.TileSize;
            double right = buildings[i + 1].StartColumn * (double)RooftopTrack.TileSize;
            if (right - left < MinChargedPitTiles * RooftopTrack.TileSize || left <= _lastPitConsidered || left > horizon)
                continue;
            _lastPitConsidered = left;
            if (!active || Stages == null)
                continue;
            double meters = track.MetersAt(left);
            if (!Stages.ProfileAt(meters).Beams || Stages.IsCalm(meters) || Stages.IsCalm(track.MetersAt(right)))
                continue;
            float chance = Lerp(EasyPitChargeChance, HardPitChargeChance, DifficultyAt(meters));
            if (_random.Chance(chance))
                _pitBeams.Add(new PitBeam(left, right));
        }

        bool alive = runner.State != RunnerState.Dead;
        double front = track.RunnerTrackX + RunnerHalfWidth;
        if (runner.State == RunnerState.Swinging)
            _sinceOnWeb = 0;
        else if (runner.State == RunnerState.Running)
            _sinceOnWeb = float.MaxValue;       // a fresh jump starts with nothing carried over
        else
            _sinceOnWeb += dt;
        for (int i = 0; i < _pitBeams.Count; i++)
        {
            var pit = _pitBeams[i];
            if (pit.Right < track.ScrollX - 100 && !pit.IsFiring)
            {
                _pitBeams.RemoveAt(i--);
                continue;
            }
            if (pit.HasFired)
            {
                pit.SinceFired += dt;
                continue;
            }

            // he's coming up on it: the warning (and the spider sense, once)
            if (!pit.IsArmed && alive && pit.Left - front <= PitWarnDistance && pit.Right > track.RunnerTrackX)
            {
                pit.IsArmed = true;
                events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Beam));
            }

            pit.IsHeldOff = false;
            if (!alive)
                continue;
            var lethal = LethalBox(track, runner);

            // he's made it past: it goes off behind him anyway (so you see what you got away from)
            if (pit.IsArmed && lethal.Left >= pit.Right - PitBeam.EdgeMargin)
            {
                pit.HasFired = true;
                pit.Harmless = true;
                events.Raise(new BeamFired(tick, World.Height));
                continue;
            }

            bool over = lethal.Right > pit.Left + PitBeam.EdgeMargin && lethal.Left < pit.Right - PitBeam.EdgeMargin;
            if (!over)
                continue;

            // on a web: safe
            if (runner.State == RunnerState.Swinging)
            {
                pit.IsHeldOff = true;
                pit.Exposed = 0;
                continue;
            }

            // still going up (a jump, or flying off the end of a swing): that's the time he has
            // to get a web out (a web can only go out once he's starting to come down). Just off
            // a web, or just after hitting something: a moment more
            if (runner.VelocityY < 0 || _sinceOnWeb < WebCarrySeconds)
                continue;

            // coming down over it without a web, for more than a moment: it fires
            pit.Exposed += dt;
            if (pit.Exposed >= PitBeam.GraceSeconds && !IsInvulnerable)
            {
                pit.HasFired = true;
                events.Raise(new BeamFired(tick, World.Height));
                Kill(track, runner, RunEndReason.Zapped, track.RunnerTrackX, runner.FeetY - RunnerHeight / 2);
                alive = false;
            }
        }
    }

    private void UpdateBeams(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        bool alive = runner.State != RunnerState.Dead;
        for (int i = 0; i < _beams.Count; i++)
        {
            var beam = _beams[i];
            bool wasFiring = beam.IsFiring;
            beam.Age += dt;
            // essence that's come along since keeps out of its way too
            essence.BendAround(beam.Y, Beam.HalfHeight + BeamClearance * 0.6f, track.ScrollX);
            if (beam.IsFiring && !wasFiring)
                events.Raise(new BeamFired(tick, beam.Y));

            if (beam.IsOver)
            {
                _beams.RemoveAt(i--);
                if (alive)
                    CloseCall(beam.Closest, track.RunnerTrackX + 60, beam.Y, track, runner, essence, events, tick);
                continue;
            }
            if (!beam.IsFiring || !alive)
                continue;

            // the bolt reaches across from the right edge of the screen
            double reachX = track.ScrollX + World.Width * (1 - beam.Reach);
            var lethal = LethalBox(track, runner);
            float gap = MathF.Max(lethal.Top - (beam.Y + Beam.HalfHeight), (beam.Y - Beam.HalfHeight) - lethal.Bottom);
            bool reached = lethal.Right >= reachX;
            if (reached)
                beam.Closest = MathF.Min(beam.Closest, MathF.Max(0, gap));
            if (reached && gap < 0 && !IsInvulnerable)
            {
                Kill(track, runner, RunEndReason.Zapped, track.RunnerTrackX, beam.Y);
                alive = false;
            }
        }
    }

    /// <summary>True if a bomb's flight line passes near his chest</summary>
    private static bool InLane(PumpkinBomb bomb, Runner runner)
        => MathF.Abs(bomb.BaseY - (runner.FeetY - RunnerHeight / 2)) <= PumpkinLaneWarnDistance;

    /// <summary>
    /// The building at a track x and the gap (in tiles) right before it, or null if it's a gap
    /// </summary>
    private static Building BuildingAt(RooftopTrack track, double x, out int gapBefore)
    {
        gapBefore = 0;
        var buildings = track.Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            var building = buildings[i];
            if (x >= building.StartColumn * (double)RooftopTrack.TileSize && x < building.EndColumn * (double)RooftopTrack.TileSize)
            {
                gapBefore = i > 0 ? building.StartColumn - buildings[i - 1].EndColumn : 0;
                return building;
            }
        }
        return null;
    }

    /// <summary>
    /// True if the roof before this one ends right where it starts, at the same height (no gap, no
    /// step). A step down still counts as an edge: something standing at the foot of it is tucked
    /// in the corner, under where he drops off the higher roof, out of reach
    /// </summary>
    private static bool FlushWithPrevious(RooftopTrack track, Building building)
    {
        var buildings = track.Buildings;
        for (int i = 1; i < buildings.Count; i++)
        {
            if (ReferenceEquals(buildings[i], building))
                return buildings[i - 1].EndColumn == building.StartColumn && buildings[i - 1].TopRow == building.TopRow;
        }
        return false;
    }

    /// <summary>True if the next roof starts right where this one ends, at the same height (no gap, no step)</summary>
    private static bool FlushWithNext(RooftopTrack track, Building building)
    {
        var buildings = track.Buildings;
        for (int i = 0; i < buildings.Count - 1; i++)
        {
            if (ReferenceEquals(buildings[i], building))
                return buildings[i + 1].StartColumn == building.EndColumn && buildings[i + 1].TopRow == building.TopRow;
        }
        return false;
    }

    /// <summary>How many tiles in from the start of a roof things have to be, given the gap before it</summary>
    private static int LandingTiles(int gapBefore)
        => MinTilesFromRoofStart + (gapBefore >= RooftopTrack.BigGapMin ? ExtraTilesAfterBigGap : 0);

    /// <summary>
    /// Finds a fair spot for a rooftop soldier at or after <paramref name="from"/>: far enough from
    /// the roof's edges (further after a big gap, where he lands deeper in) and from anything else
    /// on a roof. False if there isn't one nearby.
    /// </summary>
    internal bool FindGroundSpot(RooftopTrack track, double from, out double x, out float roof)
    {
        const int size = RooftopTrack.TileSize;
        // looks well ahead (it used to give up after half a screen, so on short roofs most
        // soldiers never got placed at all)
        for (int step = 0; step < 40; step++)
        {
            double candidate = from + step * size;
            float margin = Profile.RoofMarginScale;
            // the edge margins are for real gaps (landing, jumping off). Where one roof runs
            // straight into the next (a flat floor like Oscorp's lab) there's no edge to keep clear of
            if (BuildingAt(track, candidate, out int gap) is Building building
                && (FlushWithPrevious(track, building)
                    || candidate - building.StartColumn * (double)size >= LandingTiles(gap) * size * margin)
                && (FlushWithNext(track, building)
                    || building.EndColumn * (double)size - candidate >= MinTilesFromRoofEnd * size * margin)
                && !GroundClutterNear(candidate, MinGroundSpacing))
            {
                x = candidate;
                roof = building.TopRow * size;
                return true;
            }
        }

        x = 0;
        roof = 0;
        return false;
    }

    /// <summary>
    /// Finds a spot for a pylon: near the middle of the first wide enough roof that starts at or
    /// after <paramref name="from"/> (well away from where he lands, and from the edge he jumps
    /// off), and no further than <paramref name="to"/>. False if there isn't one.
    /// </summary>
    internal bool FindPylonSpot(RooftopTrack track, double from, double to, out double x, out float roof)
    {
        const int size = RooftopTrack.TileSize;
        var buildings = track.Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            var building = buildings[i];
            double start = building.StartColumn * (double)size;
            double end = building.EndColumn * (double)size;
            double middle = (start + end) / 2;
            if (middle < from || building.WidthTiles < MinPylonRoofTiles)
                continue;
            if (middle > to)
                break;

            int gap = i > 0 ? building.StartColumn - buildings[i - 1].EndColumn : 0;
            double earliest = start + LandingTiles(gap) * size;
            double latest = end - MinTilesFromRoofEnd * size;
            if (earliest > latest)
                continue;

            double jitter = _random.NextFloat(-PylonCenterJitter, PylonCenterJitter) * building.WidthTiles * size;
            double spot = Math.Clamp(middle + jitter, earliest, latest);
            if (spot < from || spot > to || GroundClutterNear(spot, MinGroundSpacing))
                continue;

            x = spot;
            roof = building.TopRow * size;
            return true;
        }

        x = 0;
        roof = 0;
        return false;
    }

    /// <summary>True if a rooftop soldier or a pylon (landed or about to) is within this distance</summary>
    private bool GroundClutterNear(double x, float distance)
    {
        foreach (var pylon in _pylons)
        {
            if (Math.Abs(pylon.X - x) < distance)
                return true;
        }
        foreach (var enemy in _enemies)
        {
            if (enemy.Kind == EnemyKind.Rooftop && !enemy.IsKnocked && Math.Abs(enemy.X - x) < distance)
                return true;
        }
        return false;
    }

    private static float HighestRoof(RooftopTrack track, double from, double to)
    {
        float highest = RooftopTrack.MaxTopRow * RooftopTrack.TileSize;
        for (double x = from; x <= to; x += RooftopTrack.TileSize)
        {
            if (track.RoofAt(x) is float roof)
                highest = MathF.Min(highest, roof);
        }
        return highest;
    }

    // ================================================================================
    // soldiers
    // ================================================================================

    private void UpdateEnemies(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt, double scrollDelta, bool alive)
    {
        var body = RunnerBox(track, runner);
        if (runner.State == RunnerState.Running || _lastRoofY is null)
            _lastRoofY = runner.State == RunnerState.Running ? runner.FeetY : track.GroundYAt(track.RunnerTrackX);

        for (int i = 0; i < _enemies.Count; i++)
        {
            var enemy = _enemies[i];
            enemy.Age += dt;

            if (enemy.IsKnocked)
            {
                // flying away from the hit (moves relative to the screen)
                enemy.KnockedSeconds += dt;
                enemy.X += enemy.KnockVX * dt + scrollDelta;
                enemy.KnockVY += KnockGravity * dt;
                enemy.Y += enemy.KnockVY * dt;
                enemy.Spin += enemy.SpinSpeed * dt;
                if (enemy.KnockedSeconds >= KnockSeconds)
                {
                    Burst(enemy, essence, events, tick);
                    _enemies.RemoveAt(i--);
                }
                continue;
            }

            Move(enemy, track, dt);
            if (enemy.IsShooter)
                UpdateShooter(enemy, track, runner, events, tick, dt, alive);
            if (enemy.IsPuncher)
                UpdatePuncher(enemy, track, runner, events, tick, dt, alive);

            if (!alive)
                continue;

            if (enemy.IsShielded)
            {
                if (UpdateShielded(enemy, track, runner, essence, events, tick))
                    alive = runner.State != RunnerState.Dead;
                continue;
            }

            var lethal = LethalBox(track, runner);
            bool attacked = runner.IsAttackActive && AttackBox(track, runner).Overlaps(enemy.Body);

            // a guard's fist, once it's out, beats running into him along the roof. Getting your
            // jab in first beats it (and so does coming at him through the air: that's a kick)
            if (enemy.IsFistOut && !attacked && !IsInvulnerable && runner.State == RunnerState.Running
                && lethal.Overlaps(enemy.Fist))
            {
                var fist = enemy.Fist;
                Kill(track, runner, RunEndReason.Punched, fist.Left, (fist.Top + fist.Bottom) / 2);
                alive = false;
                continue;
            }

            if (attacked)
            {
                runner.AttackLanded();
                _sinceOnWeb = 0;
                Defeat(enemy, events, tick);
                continue;
            }

            var enemyBody = enemy.Body;
            float enemyMiddle = (enemyBody.Top + enemyBody.Bottom) / 2;

            // coming down on his head takes him out (and bounces him back up, Mario style)
            if (runner.State == RunnerState.Airborne && runner.VelocityY > 0 && lethal.Overlaps(enemyBody)
                && runner.FeetY <= enemyBody.Top + StompReach)
            {
                runner.AutoAttack(AttackKind.AirKick);
                Defeat(enemy, events, tick);
                runner.BounceOff(track);
                _sinceOnWeb = 0;
                continue;
            }

            // right after a hit (or a close call) he plows on through: running into the next one
            // takes him down too, so one good hit carries him through a swarm
            if (IsInvulnerable && body.Overlaps(enemy.ContactBody))
            {
                runner.AutoAttack(ContactAttack(runner.State == RunnerState.Running,
                    runner.FeetY - RunnerHeight / 2, enemyMiddle));
                Defeat(enemy, events, tick);
                continue;
            }

            // running into him without attacking: he takes you down
            if (lethal.Overlaps(enemy.ContactBody))
            {
                Kill(track, runner, RunEndReason.Tackled, enemy.X, enemyMiddle);
                alive = false;
                continue;
            }
        }
    }

    /// <summary>
    /// A shielded soldier. The front of the shield blocks a jab or an upward kick (and touching it
    /// ends the run), but he can be beaten from above with a dive kick, or by a swing kick. Landing
    /// on top of him without attacking bounces him off. Returns true if the run ended
    /// </summary>
    private bool UpdateShielded(Enemy enemy, RooftopTrack track, Runner runner, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        // spider sense as soon as he comes on screen
        if (!enemy.Sensed && enemy.X - track.ScrollX <= World.Width - 20)
        {
            enemy.Sensed = true;
            events.Raise(new SpiderSenseTriggered(tick, ThreatKind.ShieldedSoldier));
        }

        // ...and again when he's close, unless he's already above him (jumping or swinging over)
        bool closeAhead = enemy.X - track.RunnerTrackX <= ShieldCloseWarning && enemy.X > track.RunnerTrackX;
        if (!enemy.SensedClose && closeAhead && runner.FeetY > enemy.Y - Enemy.BodyHeight)
        {
            enemy.SensedClose = true;
            events.Raise(new SpiderSenseTriggered(tick, ThreatKind.ShieldedSoldier));
        }

        var lethal = LethalBox(track, runner);
        var shield = enemy.ShieldedBody;

        if (runner.IsAttackActive && AttackBox(track, runner).Overlaps(shield))
        {
            bool overTheTop = runner.Attack == AttackKind.AirKick && runner.FeetY <= shield.Top + DiveKickReach;
            if (overTheTop || runner.Attack == AttackKind.SwingKick)
            {
                runner.AttackLanded();
                _sinceOnWeb = 0;
                Defeat(enemy, events, tick, shieldBroken: true);
                return false;
            }

            // a jab or a kick into the front of the shield just bounces off it (once per attack)
            if (enemy.BlockedAttackAt != runner.AttackStartTick)
            {
                enemy.BlockedAttackAt = runner.AttackStartTick;
                enemy.LastBlockAge = enemy.Age;
                events.Raise(new AttackBlocked(tick, shield.Left, (shield.Top + shield.Bottom) / 2));
            }
        }

        // coming down on top of him (landing, or a swing dipping low): bounce off his shield
        // instead of dying. Only running (or flying) into the front of it ends the run
        if (lethal.Overlaps(shield) && runner.State != RunnerState.Running && runner.VelocityY >= 0
            && runner.FeetY <= shield.Top + ShieldBounceReach)
        {
            runner.BounceOff(track);
            _sinceOnWeb = 0;
            return false;
        }

        if (!IsInvulnerable && lethal.Overlaps(shield))
        {
            Kill(track, runner, RunEndReason.Tackled, enemy.X, enemy.Y - Enemy.BodyHeight / 2);
            return true;
        }

        // clearing him with not much room to spare is a close call
        if (!enemy.Passed)
        {
            if (shield.Right < lethal.Left)
            {
                enemy.Passed = true;
                CloseCall(enemy.Closest, enemy.X, shield.Top, track, runner, essence, events, tick);
            }
            else if (lethal.Right > shield.Left - NearMissDistance)
            {
                enemy.Closest = MathF.Min(enemy.Closest, lethal.DistanceTo(shield));
            }
        }
        return false;
    }

    /// <summary>
    /// An Oscorp guard throws one punch at you as you come at him along the roof, timed so his
    /// fist comes out just as you'd reach it. Spider sense goes off as he winds up: jump over him,
    /// or come down on him from the air
    /// </summary>
    private void UpdatePuncher(Enemy enemy, RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick,
        float dt, bool alive)
    {
        if (enemy.IsPunching)
        {
            enemy.PunchSeconds += dt;
            if (enemy.PunchSeconds >= enemy.PunchWindup + PunchStrikeSeconds + PunchRecoverSeconds)
            {
                enemy.PunchSeconds = -1;
                enemy.HasPunched = true;
            }
            return;
        }
        if (!alive || enemy.HasPunched || runner.State != RunnerState.Running)
            return;

        // only if he's coming along this roof (not flying over it)
        if (MathF.Abs(runner.FeetY - enemy.Y) > RooftopTrack.TileSize)
            return;
        double gap = enemy.X - Enemy.BodyHalfWidth - (track.RunnerTrackX + RunnerHalfWidth);
        if (gap <= 0)
            return;
        float windup = Lerp(EasyPunchWindup, HardPunchWindup, _difficulty);
        double closing = track.Speed + (enemy.IsRunning ? enemy.Speed : 0);
        if (gap > closing * windup + PunchReach)
            return;

        enemy.PunchWindup = windup;
        enemy.PunchSeconds = 0;
        enemy.IsRunning = false;        // plants his feet
        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Puncher));
    }

    private void Move(Enemy enemy, RooftopTrack track, float dt)
    {
        if (enemy.Kind == EnemyKind.Flyer)
        {
            // shooters hang back to shoot (and hold their spot on screen while aiming, so they
            // can't drift in close and fire point-blank), the rest fly straight at you
            double vx = !enemy.IsShooter ? -enemy.Speed
                : enemy.IsAiming ? track.Speed
                : track.Speed * FlyingShooterKeepUp;
            enemy.X += vx * dt;
            DescendIntoReach(enemy, track, dt);
            enemy.Y = enemy.HoverY + 8f * MathF.Sin(enemy.Age * 3.1f + enemy.Id);
            return;
        }

        if (!enemy.IsRunning)
            return;

        // run at you, but stop at the edge of the roof (or a pylon) instead of running off it
        double next = enemy.X - enemy.Speed * dt;
        if (track.RoofAt(next - Enemy.BodyHalfWidth) == enemy.Y && !PylonNear(next, Enemy.BodyHalfWidth + Pylon.HalfWidth))
            enemy.X = next;
        else
            enemy.IsRunning = false;
    }

    /// <summary>
    /// A flyer coming at him drifts down (never up) until an upward kick from a full jump off the
    /// roof he's on (or last stood on) can reach him, but never down into the roofs under him.
    /// Without this, a flyer that spawned over a tall building could be out of reach for good
    /// once he dropped to a lower one
    /// </summary>
    private void DescendIntoReach(Enemy enemy, RooftopTrack track, float dt)
    {
        if (_lastRoofY is not float roof)
            return;
        float ahead = (float)(enemy.X - track.RunnerTrackX);
        if (ahead <= 0 || ahead > FlyerDescendAhead)
            return;

        float lowestAllowed = HighestRoof(track, enemy.X - 60, enemy.X + 60) - FlyerRoofClearance;
        float target = MathF.Min(roof - MaxFlyerReach, lowestAllowed);
        if (enemy.HoverY < target)
            enemy.HoverY = MathF.Min(target, enemy.HoverY + FlyerDescendSpeed * dt);
    }

    private bool PylonNear(double x, float distance)
    {
        foreach (var pylon in _pylons)
        {
            if (Math.Abs(pylon.X - x) < distance)
                return true;
        }
        return false;
    }

    private void UpdateShooter(Enemy enemy, RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick,
        float dt, bool alive)
    {
        float screenX = (float)(enemy.X - track.ScrollX);
        bool inRange = screenX >= RooftopTrack.RunnerX + MinShootAhead && screenX <= MaxShootX;

        if (!alive || !inRange)
        {
            // too close, gone past, or the run's over: stop aiming (the shot never happens)
            enemy.AimSeconds = -1;
            enemy.AimLocked = false;
            enemy.AimRotation = 0;
            return;
        }

        if (!enemy.IsAiming)
        {
            enemy.Cooldown = MathF.Max(0, enemy.Cooldown - dt);
            // one shooter at a time: nobody starts aiming while someone else is aiming or a bullet
            // is still in the air, so dodging one shot never throws him into the next
            int maxShots = _difficulty < 0.5f ? 1 : 2;
            if (enemy.Cooldown > 0 || enemy.ShotsFired >= maxShots || CountThreats() >= MaxThreats
                || _bullets.Count > 0 || AnotherShooterAiming(enemy) || EdgeComingUp(track, runner)
                || !FarEnoughToShoot(enemy, track, runner))
                return;

            // start aiming: this is the warning
            enemy.AimSeconds = 0;
            enemy.AimLocked = false;
            enemy.AimDuration = Lerp(EasyAimSeconds, HardAimSeconds, _difficulty);
            events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Shooter));
        }

        enemy.AimSeconds += dt;

        // follow him until the last moment, then hold still so he can get out of the way
        if (!enemy.AimLocked)
        {
            Aim(enemy, track, runner);
            if (enemy.AimSeconds >= enemy.AimDuration - AimLockSeconds)
                enemy.AimLocked = true;
        }

        if (enemy.AimSeconds >= enemy.AimDuration)
        {
            if (FarEnoughToShoot(enemy, track, runner))
                Fire(enemy, events, tick);
            else
            {
                // he got too close during the aim: no point-blank shot
                enemy.AimSeconds = -1;
                enemy.AimLocked = false;
                enemy.AimRotation = 0;
                enemy.Cooldown = ShotCooldownSeconds;
            }
        }
    }

    /// <summary>True if he's running and the roof changes (an edge or a gap) within a second or so</summary>
    private bool EdgeComingUp(RooftopTrack track, Runner runner)
    {
        if (!HoldFireBeforeEdges || runner.State != RunnerState.Running)
            return false;
        float? here = track.RoofAt(track.RunnerTrackX);
        double ahead = track.Speed * NoShotBeforeEdgeSeconds;
        for (double x = RooftopTrack.TileSize; x <= ahead; x += RooftopTrack.TileSize)
        {
            if (track.RoofAt(track.RunnerTrackX + x) != here)
                return true;
        }
        return false;
    }

    /// <summary>True if a bullet fired now would take at least <see cref="MinBulletReactionSeconds"/> to reach his chest</summary>
    private bool FarEnoughToShoot(Enemy enemy, RooftopTrack track, Runner runner)
    {
        var muzzle = enemy.Muzzle;
        float dx = (float)(muzzle.X - track.RunnerTrackX);
        float dy = muzzle.Y - (runner.FeetY - RunnerHeight / 2);
        float speed = Lerp(EasyBulletSpeed, HardBulletSpeed, _difficulty);
        return MathF.Sqrt(dx * dx + dy * dy) >= speed * MinBulletReactionSeconds;
    }

    private bool AnotherShooterAiming(Enemy shooter)
    {
        foreach (var enemy in _enemies)
        {
            if (enemy != shooter && enemy.IsAiming)
                return true;
        }
        return false;
    }

    /// <summary>Points the gun at his chest and picks the matching frame</summary>
    private static void Aim(Enemy enemy, RooftopTrack track, Runner runner)
    {
        double targetX = track.RunnerTrackX;
        float targetY = runner.FeetY - RunnerHeight * 0.5f;

        if (enemy.Kind == EnemyKind.Flyer)
        {
            // a flyer turns his whole body toward you (about his middle), gun level in his hands
            enemy.Pose = AimPose.Level;
            float tx = (float)(targetX - enemy.X), ty = targetY - (enemy.Y + Enemy.FlyerPivotY);
            float turn = MathF.Atan2(ty, tx) - MathF.PI;
            if (turn < -MathF.PI)
                turn += 2 * MathF.PI;
            enemy.AimRotation = Math.Clamp(turn, -MaxFlyerTilt, MaxFlyerTilt);
        }
        else
        {
            // pick the pose from the level muzzle, then aim from that pose's muzzle
            enemy.Pose = AimPose.Level;
            var level = enemy.Muzzle;
            float degrees = MathF.Atan2(level.Y - targetY, (float)(level.X - targetX)) * 180f / MathF.PI;
            enemy.Pose = degrees > AimPoseDegrees ? AimPose.Up : degrees < -AimPoseDegrees ? AimPose.Down : AimPose.Level;
        }

        var muzzle = enemy.Muzzle;
        float dx = (float)(targetX - muzzle.X), dy = targetY - muzzle.Y;
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 1)
            return;
        enemy.AimX = dx / length;
        enemy.AimY = dy / length;
    }

    private void Fire(Enemy enemy, EventQueue<GameEvent> events, long tick)
    {
        var muzzle = enemy.Muzzle;
        float speed = Lerp(EasyBulletSpeed, HardBulletSpeed, _difficulty);
        _bullets.Add(new Bullet(muzzle.X, muzzle.Y, enemy.AimX * speed, enemy.AimY * speed));
        events.Raise(new BulletFired(tick, muzzle.X, muzzle.Y));

        enemy.ShotsFired++;
        enemy.AimSeconds = -1;
        enemy.AimLocked = false;
        enemy.LastShotAge = enemy.Age;      // (a flyer stays turned for the kick of the shot; the next aim turns him again)
        enemy.Cooldown = ShotCooldownSeconds;
    }

    /// <summary>
    /// He got hit: knock him back in a random direction (away from Spider-Man), count the combo,
    /// and give Spider-Man a moment of invulnerability
    /// </summary>
    /// <param name="fromRange">True if a web from the Web Shooters got him: Spider-Man wasn't
    /// there, so he doesn't get the moment of invulnerability a punch gives</param>
    private void Defeat(Enemy enemy, EventQueue<GameEvent> events, long tick, bool shieldBroken = false, bool fromRange = false)
    {
        enemy.IsKnocked = true;
        enemy.KnockedSeconds = 0;
        enemy.AimSeconds = -1;
        enemy.AimLocked = false;

        // somewhere between up-and-back and slightly-down-and-back
        float angle = _random.NextFloat(-75f, 25f) * MathF.PI / 180f;
        float speed = _random.NextFloat(420f, 620f);
        enemy.KnockVX = MathF.Cos(angle) * speed;
        enemy.KnockVY = MathF.Sin(angle) * speed;
        enemy.SpinSpeed = _random.NextFloat(8f, 16f) * (_random.Chance(0.5f) ? 1 : -1);

        AddToCombo();
        Defeated++;
        if (!fromRange)
            InvulnerableSeconds = MathF.Max(InvulnerableSeconds, DefeatInvulnerableSeconds);

        // worth more the further into the run, then the combo multiplies it
        int baseEssence = enemy.IsShooter ? ShooterEssence : enemy.IsShielded ? ShieldedEssence : SoldierEssence;
        int scaled = (int)MathF.Round(baseEssence * Lerp(1f, HardEssenceBonus, _difficulty));
        enemy.EssenceValue = Math.Min(MaxEssencePerSoldier, scaled * ComboMultiplier);

        var center = enemy.Body;
        events.Raise(new EnemyDefeated(tick, enemy.X, (center.Top + center.Bottom) / 2, enemy.Kind, enemy.IsShooter,
            Combo, ComboMultiplier, shieldBroken));
    }

    /// <summary>A hit in a boss's finisher: it counts toward the combo like beating a soldier. Returns the combo</summary>
    internal int AddFinisherHit()
    {
        AddToCombo();
        return Combo;
    }

    /// <summary>Another hit (a soldier beaten or a close call): the combo goes up and its timer restarts</summary>
    private void AddToCombo()
    {
        Combo = ComboSecondsLeft > 0 ? Combo + 1 : 1;
        ComboSecondsLeft = ComboWindowFor(Combo);
    }

    /// <summary>A knocked-back soldier bursts into essence that flies to Spider-Man</summary>
    private void Burst(Enemy enemy, EssenceField essence, EventQueue<GameEvent> events, long tick)
    {
        float y = enemy.Y - Enemy.BodyHeight / 2;
        essence.SpawnBurst(enemy.X, y, enemy.EssenceValue, _random);
        events.Raise(new EnemyExploded(tick, enemy.X, y, enemy.EssenceValue));
    }

    // ================================================================================
    // bullets
    // ================================================================================

    private void UpdateBullets(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt, double scrollDelta)
    {
        for (int i = 0; i < _bullets.Count; i++)
        {
            var bullet = _bullets[i];
            bullet.Age += dt;
            bullet.X += bullet.VelocityX * dt + scrollDelta;
            bullet.Y += bullet.VelocityY * dt;

            if (runner.State != RunnerState.Dead)
            {
                // close calls go by his whole body, the hit by the smaller lethal box
                float gap = RunnerBox(track, runner).DistanceTo(bullet.X, bullet.Y) - BulletRadius;
                bullet.Closest = MathF.Min(bullet.Closest, gap);
                bool hit = LethalBox(track, runner).DistanceTo(bullet.X, bullet.Y) <= BulletRadius;
                if (hit && !IsInvulnerable)
                {
                    _bullets.RemoveAt(i--);
                    Kill(track, runner, RunEndReason.Shot, bullet.X, bullet.Y);
                    continue;
                }
                if (hit)
                    bullet.Closest = 0;     // went through him while he was invulnerable: not a close call
            }

            // off screen: it missed
            float screenX = (float)(bullet.X - track.ScrollX);
            if (screenX < -40 || screenX > World.Width + 200 || bullet.Y < -60 || bullet.Y > World.Height + 60)
            {
                _bullets.RemoveAt(i--);
                CloseCall(bullet.Closest, bullet.X, bullet.Y, track, runner, essence, events, tick);
            }
        }
    }

    // ================================================================================
    // pylons
    // ================================================================================

    private void UpdatePylons(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        foreach (var pylon in _pylons)
        {
            pylon.Age += dt;

            // a hanging stalactite lets go when he's close enough that it lands just ahead of him
            if (pylon.IsHanging && runner.State != RunnerState.Dead
                && track.RunnerTrackX + MathF.Max(1f, track.Speed) * (pylon.FallSeconds + PylonLandsAheadSeconds) >= pylon.X)
            {
                pylon.Drop();
                events.Raise(new SpiderSenseTriggered(tick, ThreatKind.FallingPylon));
            }

            bool wasFalling = pylon.IsFalling;

            if (pylon.IsFalling)
            {
                // straight down, speeding up a little as it falls, landing right on time
                float t = pylon.FallProgress;
                pylon.Y = pylon.StartY + (pylon.RoofY - pylon.StartY) * (0.4f * t + 0.6f * t * t);
                if (t >= 1)
                {
                    pylon.Y = pylon.RoofY;
                    pylon.IsFalling = false;
                }
            }

            // a hovering one bobs around where it was put
            if (pylon.IsHovering)
                pylon.Y = pylon.StartY + MathF.Sin(pylon.Age * 2.4f + (float)(pylon.X * 0.013)) * HoverBob;

            bool landed = wasFalling && !pylon.IsFalling;
            if (landed)
                events.Raise(new PylonLanded(tick, pylon.X, pylon.Y, pylon.Shatters));

            if (runner.State == RunnerState.Dead)
                continue;

            var body = RunnerBox(track, runner);
            float gap = body.DistanceTo(pylon.Box);
            bool touching = LethalBox(track, runner).Overlaps(pylon.Box);

            // the top is solid (he lands and runs on it, see RooftopTrack.Platforms)
            bool onTop = !wasFalling && !pylon.IsHanging && runner.FeetY <= pylon.Top + Runner.StepTolerance;

            // ran into the side of a landed pylon near its top, or just after landing in front of
            // it with no time to jump: pop him up onto it instead. Not a floating one (Oscorp's):
            // they're for going under or over, and touching one anywhere but its top is deadly
            if (touching && !wasFalling && !onTop && !pylon.IsHovering && !pylon.IsHanging
                && (runner.FeetY <= pylon.Top + VaultReach || JustLandedInFrontOf(pylon, runner)))
            {
                runner.VaultOnto(track, pylon.Top);
                continue;
            }

            if (touching && !onTop && !IsInvulnerable)
            {
                Kill(track, runner, wasFalling ? RunEndReason.Crushed : RunEndReason.HitPylon, pylon.X, pylon.Top);
                continue;
            }

            if (wasFalling)
                pylon.Closest = MathF.Min(pylon.Closest, gap);

            if (landed)
                CloseCall(pylon.Closest, pylon.X, pylon.Top, track, runner, essence, events, tick);
        }

    }

    // ================================================================================
    // pumpkin bombs
    // ================================================================================

    private void UpdatePumpkins(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt, double scrollDelta)
    {
        for (int i = 0; i < _pumpkins.Count; i++)
        {
            var bomb = _pumpkins[i];
            bomb.Age += dt;
            if (!bomb.IsLaunched)
            {
                // hanging at the edge of the screen, bobbing, until it launches
                bomb.X += scrollDelta;
                bomb.Y = bomb.BaseY + PumpkinBob * MathF.Sin(bomb.Age * 7f);
                if (bomb.Age >= bomb.WarnSeconds)
                {
                    bomb.Launch();
                    events.Raise(new PumpkinLaunched(tick, bomb.X, bomb.Y));
                    if (runner.State != RunnerState.Dead && InLane(bomb, runner))
                        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.PumpkinBomb));
                }
                continue;
            }

            // launched: dead straight along its line, so where it'll go is never a surprise
            bomb.X += bomb.VelocityX * dt + scrollDelta;
            bomb.Y = bomb.BaseY;

            bool hitRoof = track.RoofAt(bomb.X) is float roof && bomb.Y + PumpkinBomb.Radius > roof;
            bool alive = runner.State != RunnerState.Dead;

            // close calls go by his whole body, getting blown up needs the bomb to touch the
            // smaller lethal box
            float gap = RunnerBox(track, runner).DistanceTo(bomb.X, bomb.Y) - PumpkinBomb.Radius;
            bool hitHim = alive && LethalBox(track, runner).DistanceTo(bomb.X, bomb.Y) <= PumpkinBomb.Radius;
            if (alive)
                bomb.Closest = MathF.Min(bomb.Closest, hitHim ? 0 : gap);

            if (hitHim || hitRoof)
            {
                _pumpkins.RemoveAt(i--);
                events.Raise(new PumpkinExploded(tick, bomb.X, bomb.Y));
                if (hitHim && !IsInvulnerable)
                    Kill(track, runner, RunEndReason.Blasted, bomb.X, bomb.Y);
                continue;
            }

            // gone past him and off the left side
            float screenX = (float)(bomb.X - track.ScrollX);
            if (screenX < -60)
            {
                _pumpkins.RemoveAt(i--);
                CloseCall(bomb.Closest, bomb.X, bomb.Y, track, runner, essence, events, tick);
            }
        }
    }

    // ================================================================================
    // subway trains
    // ================================================================================

    /// <summary>How fast a train comes at him on top of the scrolling, easiest and hardest</summary>
    public const float EasyTrainSpeed = 170f;
    public const float HardTrainSpeed = 340f;

    /// <summary>A train shows up this far past the right edge of the screen (the spider sense gives the warning)</summary>
    public const float TrainSpawnAhead = 260f;

    /// <summary>Most cars behind the engine, easiest and hardest</summary>
    public const int EasyMaxCars = 8;
    public const int HardMaxCars = 12;

    /// <summary>Fewest cars behind the engine</summary>
    public const int MinCars = 5;

    /// <summary>True while a train is still coming (its back end hasn't gone past him yet)</summary>
    private bool TrainComing(RooftopTrack track)
    {
        foreach (var train in _trains)
        {
            if (train.X + train.Length > track.RunnerTrackX - 40)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Sends a train down the track at him. Only on level track (with nothing standing on it
    /// between him and the train, since the train would go right through it), one train at a
    /// time, and only while he isn't already dealing with something else
    /// </summary>
    internal bool TrySpawnTrain(RooftopTrack track, Runner runner, float d, EventQueue<GameEvent> events, long tick)
    {
        if (CountThreats() >= MaxThreats || _trains.Count > 0)
            return false;

        double x = track.ScrollX + World.Width + TrainSpawnAhead;
        if (track.RoofAt(x) is not float ground || track.RoofAt(track.RunnerTrackX) != ground)
            return false;

        // the whole way between him and the train has to be the same height (gaps are fine, the
        // train runs over them), and clear
        int maxCars = (int)MathF.Round(Lerp(EasyMaxCars, HardMaxCars, d));
        int cars = _random.NextInt(MinCars, maxCars + 1);
        double back = x + Train.LengthFor(cars);
        for (double at = track.RunnerTrackX - 200; at <= back; at += RooftopTrack.TileSize)
        {
            if (track.RoofAt(at) is float roof && roof != ground)
                return false;
        }
        foreach (var pylon in _pylons)
        {
            if (pylon.X > track.RunnerTrackX - 60)
                return false;
        }
        foreach (var enemy in _enemies)
        {
            if (enemy.Kind == EnemyKind.Rooftop && enemy.X > track.RunnerTrackX - 60)
                return false;
        }

        float speed = Lerp(EasyTrainSpeed, HardTrainSpeed, d) * _random.NextFloat(0.9f, 1.1f);
        _trains.Add(new Train(_nextId++, x, ground, cars, speed));
        events.Raise(new TrainIncoming(tick, x));
        events.Raise(new SpiderSenseTriggered(tick, ThreatKind.Train));
        return true;
    }

    /// <summary>
    /// How far below the slope of a train's nose his feet can be (in the air) and still climb on
    /// instead of being hit
    /// </summary>
    public const float NoseClimbReach = 40f;

    private void UpdateTrains(RooftopTrack track, Runner runner, EssenceField essence, EventQueue<GameEvent> events,
        long tick, float dt)
    {
        foreach (var train in _trains)
        {
            train.Age += dt;
            train.X -= train.Speed * dt;

            if (runner.State == RunnerState.Dead)
                continue;

            var box = train.Box;
            var lethal = LethalBox(track, runner);
            bool onTop = runner.FeetY <= train.Top + Runner.StepTolerance;

            // the engine's nose slopes up like a staircase: he only hits what's actually there
            float shapeTop = train.TopAt(lethal.Right);
            bool hit = lethal.Overlaps(box) && lethal.Bottom > shapeTop;
            if (hit && !onTop)
            {
                // came down on the slope, or caught the front just below the roof: up onto it
                // (like climbing it). Only running straight into it on the track is deadly
                bool airborne = runner.State != RunnerState.Running;
                if (runner.FeetY <= train.Top + VaultReach || (airborne && runner.FeetY <= shapeTop + NoseClimbReach))
                {
                    runner.VaultOnto(track, train.Top);
                    continue;
                }
                if (!IsInvulnerable)
                {
                    Kill(track, runner, RunEndReason.HitTrain, train.X, train.Top + Train.Height / 2);
                    continue;
                }
            }

            // jumping or swinging over the front with not much room to spare is a close call
            if (!train.Passed)
            {
                if (box.Left < lethal.Left)
                {
                    train.Passed = true;
                    CloseCall(train.Closest, train.X, train.Top, track, runner, essence, events, tick);
                }
                else if (!onTop)
                {
                    train.Closest = MathF.Min(train.Closest, RunnerBox(track, runner).DistanceTo(box));
                }
            }
        }
    }

    // ================================================================================
    // shared
    // ================================================================================

    /// <summary>
    /// A threat went by without hitting him. If it got close (but never touched him), that's a
    /// close call: a little essence (flying to him from where the threat was) and a moment of
    /// invulnerability
    /// </summary>
    /// <param name="closest">How close it got to hitting him (0 or less = it touched him)</param>
    private void CloseCall(float closest, double x, float y, RooftopTrack track, Runner runner, EssenceField essence,
        EventQueue<GameEvent> events, long tick)
    {
        if (runner.State == RunnerState.Dead || closest <= 0 || closest > NearMissDistance)
            return;

        NearMisses++;
        InvulnerableSeconds = MathF.Max(InvulnerableSeconds, CloseCallInvulnerableSeconds);

        // close calls count toward the combo too, and get multiplied by it like soldiers do
        AddToCombo();
        int value = (NearMissEssence + (int)MathF.Round(NearMissEssence * _difficulty)) * ComboMultiplier;
        essence.SpawnBurst(x, y, value, _random);
        events.Raise(new NearMiss(tick, track.RunnerTrackX, runner.FeetY - RunnerHeight, value));
    }

    /// <summary>The powerups, so a shield can take a hit before the run ends (set by the world)</summary>
    internal Powerups Powerups { get; set; }

    /// <summary>
    /// A web from the Web Shooters hit a soldier: he goes down like he got punched. A riot shield
    /// stops webs, though (it flashes, like blocking a jab): shielded soldiers still need a dive
    /// kick or a swing kick, so the shooters aren't an answer to everything. Returns true if he
    /// went down
    /// </summary>
    internal bool WebHit(Enemy enemy, EventQueue<GameEvent> events, long tick)
    {
        if (enemy.IsKnocked || !_enemies.Contains(enemy))
            return false;
        if (enemy.IsShielded)
        {
            var shield = enemy.ShieldedBody;
            enemy.LastBlockAge = enemy.Age;
            events.Raise(new AttackBlocked(tick, shield.Left, (shield.Top + shield.Bottom) / 2));
            return false;
        }
        Defeat(enemy, events, tick, fromRange: true);
        return true;
    }

    /// <summary>Ends the run and remembers what did it (unless his shield takes the hit)</summary>
    private void Kill(RooftopTrack track, Runner runner, RunEndReason reason, double x, float y)
    {
        if (runner.State == RunnerState.Dead)
            return;
        if (Powerups?.TryBlockHit(this, x, y) == true)
            return;
        KilledBy = (x, y);
        runner.Kill(track, reason);
    }

    /// <summary>A shielded soldier tingles the spider sense a second time when he's this close ahead</summary>
    public const float ShieldCloseWarning = 260f;

    /// <summary>A soldier this much higher or lower than him (middle to middle) counts as above or below</summary>
    public const float ContactHeightBand = 16f;

    /// <summary>
    /// Which attack plays when he touches a soldier, so the fights don't all look the same: on a
    /// roof a jab; in the air a low (dive) kick if the soldier's below him, an upward kick if he's
    /// level, and an uppercut if he's above
    /// </summary>
    /// <param name="onGround">True if he's running on a roof</param>
    /// <param name="myMiddleY">Y of the middle of his body</param>
    /// <param name="enemyMiddleY">Y of the middle of the soldier's body</param>
    public static AttackKind ContactAttack(bool onGround, float myMiddleY, float enemyMiddleY)
    {
        if (onGround)
            return AttackKind.Jab;
        float below = enemyMiddleY - myMiddleY;      // positive: the soldier is lower down
        if (below > ContactHeightBand)
            return AttackKind.AirKick;
        if (below < -ContactHeightBand)
            return AttackKind.Uppercut;
        return AttackKind.UpwardKick;
    }

    /// <summary>His whole body this tick (for close calls)</summary>
    public static HitBox RunnerBox(RooftopTrack track, Runner runner)
        => HitBox.Standing(track.RunnerTrackX, runner.FeetY, RunnerHalfWidth, RunnerHeight);

    /// <summary>What has to be touched for him to die: a bit smaller than he looks</summary>
    public static HitBox LethalBox(RooftopTrack track, Runner runner)
        => HitBox.Standing(track.RunnerTrackX, runner.FeetY - LethalFeetInset, LethalHalfWidth, LethalHeight);

    /// <summary>
    /// Where his attack reaches, which depends on the attack: the jab is out in front at body
    /// height (it can't reach a flyer), the upward kick reaches high above his head (for flyers),
    /// the dive kick reaches down under his feet (over a shield), and the swing kick reaches
    /// furthest of all
    /// </summary>
    public static HitBox AttackBox(RooftopTrack track, Runner runner)
    {
        double x = track.RunnerTrackX;
        float feet = runner.FeetY;
        return runner.Attack switch
        {
            AttackKind.Jab => new HitBox(x - 8, feet - 66, x + 60, feet + 4),
            AttackKind.UpwardKick => new HitBox(x - 14, feet - 118, x + 50, feet - 10),
            AttackKind.AirKick => new HitBox(x - 16, feet - 46, x + 54, feet + 30),
            AttackKind.SwingKick => new HitBox(x - 22, feet - 96, x + 72, feet + 26),
            _ => new HitBox(x - 18, feet - 88, x + 56, feet + 18),
        };
    }

    private int CountThreats()
    {
        int count = _bullets.Count;
        foreach (var enemy in _enemies)
        {
            if (enemy.IsAiming)
                count++;
        }
        foreach (var pylon in _pylons)
        {
            if (pylon.IsFalling)
                count++;
        }
        count += _pumpkins.Count + _beams.Count;
        foreach (var train in _trains)
        {
            if (!train.Passed)
                count++;
        }
        return count;
    }

    /// <summary>
    /// Points the spider sense at whatever's going to hit him soonest
    /// </summary>
    private void UpdateSpiderSense(RooftopTrack track, Runner runner, float dt)
    {
        if (runner.State == RunnerState.Dead)
        {
            SpiderSenseActive = false;
            SpiderSenseSeconds = 0;
            _senseThreats.Clear();
            _incoming.Clear();
            return;
        }

        double headX = track.RunnerTrackX;
        float headY = runner.FeetY - RunnerHeight;
        float bestUrgency = -1;
        double bestX = 0;
        float bestY = 0;
        _senseThreats.Clear();
        UpdateIncoming(track);

        void Consider(double x, float y, float urgency)
        {
            if (urgency >= SenseMarkerUrgency && _senseThreats.Count < MaxSenseMarkers)
                _senseThreats.Add(new SenseThreat(x, y, Math.Clamp(urgency, 0f, 1f)));
            if (urgency > bestUrgency)
            {
                bestUrgency = urgency;
                bestX = x;
                bestY = y;
            }
        }

        foreach (var enemy in _enemies)
        {
            if (enemy.IsAiming)
            {
                var muzzle = enemy.Muzzle;
                Consider(muzzle.X, muzzle.Y, 0.6f * Math.Clamp(enemy.AimSeconds / enemy.AimDuration, 0f, 1f));
            }
            // a guard winding up (or swinging) a punch: very urgent
            if (enemy.IsPunching && !enemy.IsKnocked && !enemy.HasPunched)
            {
                var fist = enemy.Fist;
                Consider(fist.Left, (fist.Top + fist.Bottom) / 2,
                    0.7f + 0.3f * Math.Clamp(enemy.PunchSeconds / enemy.PunchWindup, 0f, 1f));
            }
        }
        foreach (var enemy in _enemies)
        {
            // shielded soldiers on screen ahead of him, more urgent the closer they get
            if (enemy.IsShielded && !enemy.IsKnocked && enemy.X > headX - 10
                && enemy.X - track.ScrollX <= World.Width - 20)
            {
                float closeness = Math.Clamp(1 - (float)(enemy.X - headX) / 600f, 0f, 1f);
                Consider(enemy.X, enemy.Y - Enemy.BodyHeight / 2, 0.35f + 0.5f * closeness);
            }
        }
        foreach (var bullet in _bullets)
        {
            float distance = (float)Math.Abs(bullet.X - headX) + MathF.Abs(bullet.Y - headY);
            if (bullet.X > headX - 20)
                Consider(bullet.X, bullet.Y, 0.6f + 0.4f * Math.Clamp(1 - distance / 600f, 0f, 1f));
        }
        foreach (var pylon in _pylons)
        {
            if (pylon.IsFalling)
                Consider(pylon.X, pylon.Y - pylon.BodyHeight / 2, pylon.FallProgress);
        }
        foreach (var beam in _beams)
        {
            // its line, ahead of him: more urgent the closer it is to firing, if he's on it
            float off = MathF.Abs(beam.Y - (runner.FeetY - RunnerHeight / 2));
            if (!beam.IsFiring && off < RunnerHeight)
                Consider(headX + 140, beam.Y, 0.5f + 0.5f * Math.Clamp(beam.Age / beam.WarnSeconds, 0f, 1f));
        }
        foreach (var train in _trains)
        {
            // a train coming, more urgent the closer it gets, until he's on it or it's gone by
            if (!train.Passed && runner.FeetY > train.Top + Runner.StepTolerance)
            {
                float closeness = Math.Clamp(1 - (float)(train.X - headX) / 900f, 0f, 1f);
                Consider(Math.Max(train.X, headX + 40), train.Top + 10, 0.45f + 0.55f * closeness);
            }
        }
        foreach (var bomb in _pumpkins)
        {
            // only launched bombs whose line goes through him, coming at him until they've gone past
            if (bomb.IsLaunched && bomb.X > headX - 20 && InLane(bomb, runner))
                Consider(bomb.X, bomb.Y, 0.5f + 0.5f * Math.Clamp(1 - (float)(bomb.X - headX) / 650f, 0f, 1f));
        }

        // whatever the boss is about to do to him
        if (Boss != null)
        {
            foreach (var (x, y, urgency) in Boss.Threats(track, runner))
                Consider(x, y, urgency);
        }

        if (bestUrgency < 0)
        {
            SpiderSenseActive = false;
            SpiderSenseSeconds = 0;
            return;
        }

        SpiderSenseActive = true;
        SpiderSenseSeconds += dt;
        SpiderSenseUrgency = Math.Clamp(bestUrgency, 0f, 1f);

        float dx = (float)(bestX - headX), dy = bestY - headY;
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (length > 1)
        {
            SpiderSenseDirX = dx / length;
            SpiderSenseDirY = dy / length;
        }
    }

    // ---- what the view marks at the edge of the screen ----

    /// <summary>Something the spider sense is tingling about, in track space, and how urgent (0 to 1)</summary>
    public readonly record struct SenseThreat(double X, float Y, float Urgency);

    /// <summary>Something coming in from off the right edge of the screen, and how soon it gets to him</summary>
    public readonly record struct IncomingThreat(float Y, float Seconds, bool Air);

    /// <summary>Spider-sense threats less urgent than this don't get a marker (they'd just be noise)</summary>
    public const float SenseMarkerUrgency = 0.3f;
    public const int MaxSenseMarkers = 4;

    /// <summary>Things off the right edge get an "incoming" marker this long before they reach him</summary>
    public const float IncomingWarnSeconds = 1.6f;

    private readonly List<SenseThreat> _senseThreats = new();
    private readonly List<IncomingThreat> _incoming = new();

    /// <summary>
    /// Everything the spider sense is going off about right now (not just the most urgent), so the
    /// view can mark each one where it is (or where it'll come from, at the edge of the screen)
    /// </summary>
    public IReadOnlyList<SenseThreat> SenseThreats => _senseThreats;

    /// <summary>Hazards still off the right edge that will reach him soon (for the edge markers)</summary>
    public IReadOnlyList<IncomingThreat> Incoming => _incoming;

    private void UpdateIncoming(RooftopTrack track)
    {
        _incoming.Clear();
        double edge = track.ScrollX + World.Width - 6;
        foreach (var enemy in _enemies)
        {
            if (enemy.IsKnocked || enemy.X <= edge)
                continue;
            double t = ArrivalOf(track, enemy);
            if (t < IncomingWarnSeconds)
                _incoming.Add(new IncomingThreat(enemy.Y - Enemy.BodyHeight / 2, (float)t, enemy.Kind == EnemyKind.Flyer));
        }
        foreach (var pylon in _pylons)
        {
            if (pylon.X <= edge)
                continue;
            double t = ArrivalOf(track, pylon);
            if (t < IncomingWarnSeconds)
                _incoming.Add(new IncomingThreat(pylon.Y - pylon.BodyHeight / 2, (float)t, pylon.IsHanging || pylon.IsFalling));
        }
        foreach (var aerial in _aerials)
        {
            if (aerial.X <= edge)
                continue;
            double t = SecondsToReach(track, aerial.X, 0);
            if (t < IncomingWarnSeconds)
                _incoming.Add(new IncomingThreat(aerial.Y, (float)t, true));
        }
        foreach (var train in _trains)
        {
            if (train.Passed || train.X <= edge)
                continue;
            double t = SecondsToReach(track, train.X, train.Speed);
            if (t < IncomingWarnSeconds)
                _incoming.Add(new IncomingThreat(train.Top + 20, (float)t, false));
        }
    }

    private void Discard(RooftopTrack track)
    {
        double behind = track.ScrollX - 200;
        _enemies.RemoveAll(e => e.X < behind || e.Y > World.Height + 300);
        _pylons.RemoveAll(p => p.X < behind);
        _aerials.RemoveAll(a => a.Right < behind);
        _trains.RemoveAll(t => t.X + t.Length < behind);
    }
}
