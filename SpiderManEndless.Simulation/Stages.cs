using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>The places a run can go. A run always starts in <see cref="NewYork"/></summary>
public enum StageId
{
    NewYork,
    VenomWorld,
    Subway,
    Oscorp,
    Grid,
    Underwater,
    Future,
}

/// <summary>
/// The gameplay rules for one stage: how the ground is laid out and what gets thrown at him. How a
/// stage looks and sounds is up to the views (see the game's StageArt).
/// </summary>
/// <remarks>
/// Every multiplier is 1 for New York, which plays exactly like the game did before stages
/// existed. A weight of 0 means that kind of thing never shows up in the stage.
/// </remarks>
public sealed record StageProfile
{
    public StageId Id { get; init; }

    /// <summary>The stage's name</summary>
    public string Name { get; init; } = "";

    // ---- ground ----

    /// <summary>Chance a new building has no gap before it, at the easiest and hardest</summary>
    public float NoGapChance { get; init; } = RooftopTrack.NoGapChance;
    public float HardNoGapChance { get; init; } = RooftopTrack.HardNoGapChance;

    /// <summary>Chance of a small (jumpable) gap; whatever's left over is a big (swing) gap</summary>
    public float SmallGapChance { get; init; } = RooftopTrack.SmallGapChance;
    public float HardSmallGapChance { get; init; } = RooftopTrack.HardSmallGapChance;

    public int MinWidthTiles { get; init; } = RooftopTrack.MinWidthTiles;
    public int MaxWidthTiles { get; init; } = RooftopTrack.MaxWidthTiles;

    /// <summary>Roof height range in tile rows (lower = taller)</summary>
    public int MinTopRow { get; init; } = RooftopTrack.MinTopRow;
    public int MaxTopRow { get; init; } = RooftopTrack.MaxTopRow;

    /// <summary>Most a roof can step up or down from the last one</summary>
    public int MaxStepRows { get; init; } = RooftopTrack.MaxStepRows;

    // ---- hazards ----

    /// <summary>Time between spawns is multiplied by this (less than 1 = more stuff)</summary>
    public float SpawnIntervalScale { get; init; } = 1f;

    /// <summary>Chance the next spawn is an air unit, multiplied by this (then clamped 0..1)</summary>
    public float AirUnitScale { get; init; } = 1f;

    // weights the spawn director's picks get multiplied by
    public float RooftopSoldierWeight { get; init; } = 1f;
    public float FlyerWeight { get; init; } = 1f;
    public float GroundPylonWeight { get; init; } = 1f;
    public float FallingPylonWeight { get; init; } = 1f;
    public float PumpkinWeight { get; init; } = 1f;

    /// <summary>Whether ground pylons sometimes come stacked two high (not where they're turnstiles and rubble)</summary>
    public bool StackedPylons { get; init; } = true;

    /// <summary>Weight for floating pylons (bars hanging in the air)</summary>
    public float AerialPylonWeight { get; init; } = 1f;

    /// <summary>Weight for subway trains (only the subway has them)</summary>
    public float TrainWeight { get; init; }

    /// <summary>Shield chance for rooftop soldiers is multiplied by this</summary>
    public float ShieldScale { get; init; } = 1f;

    /// <summary>
    /// True if its soldiers are Oscorp guards: the ones on the roofs throw a punch when you come
    /// at them, and the flyers carry a bazooka (it fires from lower down, nearer his body)
    /// </summary>
    public bool OscorpGuards { get; init; }

    /// <summary>True if it has lightning beams instead of pumpkin bombs (the Grid)</summary>
    public bool Beams { get; init; }

    /// <summary>What drops from above breaks apart when it lands (the subway's stalactites)</summary>
    public bool ShatteringDrops { get; init; }

    /// <summary>True if falling pylons and pumpkin bombs can show up from the very start of the stage</summary>
    public bool EverythingFromStart { get; init; }

    /// <summary>Chance a ground pylon floats in the air instead (Oscorp)</summary>
    public float HoverPylonChance { get; init; }

    /// <summary>Flyers come in groups of this many (one shooter at most, the rest fly straight at him)</summary>
    public int FlyerGroup { get; init; } = 1;

    /// <summary>
    /// Rooftop soldiers keep this share of the usual distance from roof edges (the Grid's
    /// platforms are too short for the full distance)
    /// </summary>
    public float RoofMarginScale { get; init; } = 1f;

    /// <summary>Added to the difficulty floor (the Future is a little harder than New York)</summary>
    public float DifficultyBonus { get; init; }
}

/// <summary>A stage he got to in this run</summary>
/// <param name="Stage">Which stage</param>
/// <param name="Number">0 for the first stage of the run, 1 for the next, ...</param>
/// <param name="StartMeters">Where it started (the boundary he crossed into it)</param>
public readonly record struct StageVisit(StageId Stage, int Number, double StartMeters);

/// <summary>How the scene changes from one stage to the next (see <see cref="Cutscene"/>)</summary>
public enum TransitionKind
{
    /// <summary>Web zip: two webs, pull back like a slingshot, and fling himself up out of the top of the screen</summary>
    ZipUp,
    /// <summary>Web zip down, out of the bottom of the screen (down into the subway)</summary>
    ZipDown,
    /// <summary>Web zip far off into the distance, ahead</summary>
    ZipAcross,
    /// <summary>Web zip far off into the distance, crashing in through a building's window (into Oscorp)</summary>
    ZipIntoBuilding,
    /// <summary>A portal opens on the roof ahead; he leaps through, and comes flying out of one on the other side</summary>
    Portal,
    /// <summary>He smashes through a wall (out of Oscorp)</summary>
    BreakWall,
    /// <summary>
    /// Doc Ock beaten up in the sky: he leaps off the missile and dives back down through the
    /// clouds, into the next stage's rooftops
    /// </summary>
    SkyDive,
    /// <summary>He keeps running while the tiles and the backdrop change around him (not used now)</summary>
    TileBlend,
    /// <summary>
    /// Web slingshot through a cracked brick wall at the end of the tunnel, breaking into Doc Ock's
    /// base under the bay
    /// </summary>
    BreakIn,
}

/// <summary>
/// Decides which stage the run is in, when it changes, which stage comes next, and the difficulty.
/// </summary>
/// <remarks>
/// <para>
/// A run starts in New York. Each stage lasts a random distance (<see cref="MinStageMeters"/> to
/// <see cref="MaxStageMeters"/>), then the run moves on to one of the stages it connects to (see
/// <see cref="ExitsFrom"/>): you can't get from the city straight to the bottom of the bay, you go
/// down through the subway. The picks come from the director's own seeded random numbers, so a
/// seed always plays the same stages.
/// </para>
/// <para>
/// Each change is a short cutscene (see <see cref="Cutscene"/>): the HUD goes, he takes himself
/// there (a web zip, a portal, smashing through a wall), and the new stage starts. There's a calm
/// stretch around it: nothing new spawns for <see cref="CalmBeforeMeters"/> before the boundary,
/// the ground stays flat and gapless, and spawning starts again <see cref="CalmAfterMeters"/> into
/// the new stage.
/// </para>
/// <para>
/// Bosses: whenever the next stage is picked, it rolls to see if that stage's boss is waiting in it
/// (<see cref="NextStageBoss"/>, see <see cref="Bosses"/> for the chances). If he is, he's seen in
/// the background just before the change, and once the new stage's calm stretch is over the ground
/// turns into a flat arena (<see cref="IsArena"/>) and he comes in to fight (<see cref="BossFightMeters"/>).
/// The next change is held off (<see cref="NextBoundaryMeters"/> goes to infinity) until he's beaten.
/// </para>
/// </remarks>
public sealed class StageDirector
{
    /// <summary>The shortest a stage lasts</summary>
    public const double MinStageMeters = 850;

    /// <summary>The longest a stage lasts</summary>
    public const double MaxStageMeters = 1500;

    /// <summary>
    /// Which stages each stage leads to. New York is the hub; the subway leads on down under the
    /// bay; the Grid can portal out to VenomWorld or 2099
    /// </summary>
    public static readonly IReadOnlyDictionary<StageId, StageId[]> Exits = new Dictionary<StageId, StageId[]>
    {
        [StageId.NewYork] = new[] { StageId.Subway, StageId.Grid, StageId.Oscorp, StageId.VenomWorld, StageId.Future },
        [StageId.VenomWorld] = new[] { StageId.NewYork },
        [StageId.Subway] = new[] { StageId.NewYork, StageId.Underwater },
        [StageId.Oscorp] = new[] { StageId.NewYork },
        [StageId.Grid] = new[] { StageId.NewYork, StageId.VenomWorld, StageId.Future },
        [StageId.Underwater] = new[] { StageId.NewYork },
        [StageId.Future] = new[] { StageId.NewYork },
    };

    /// <summary>The stages a stage leads to</summary>
    public static IReadOnlyList<StageId> ExitsFrom(StageId stage) => Exits[stage];

    /// <summary>How he gets from one stage to another</summary>
    public static TransitionKind TransitionBetween(StageId from, StageId to) => (from, to) switch
    {
        (StageId.NewYork, StageId.Subway) => TransitionKind.ZipDown,
        (StageId.NewYork, StageId.Grid) => TransitionKind.ZipAcross,
        (StageId.NewYork, StageId.Oscorp) => TransitionKind.ZipIntoBuilding,
        (StageId.Subway, StageId.NewYork) => TransitionKind.ZipUp,
        (StageId.Underwater, StageId.NewYork) => TransitionKind.ZipUp,
        (StageId.Subway, StageId.Underwater) => TransitionKind.BreakIn,
        (StageId.Grid, StageId.NewYork) => TransitionKind.ZipAcross,
        (StageId.Oscorp, _) => TransitionKind.BreakWall,
        // everything else (New York to VenomWorld or 2099 and back, the Grid out to them, and the
        // debug keys jumping anywhere) goes through a portal
        _ => TransitionKind.Portal,
    };

    /// <summary>Nothing new spawns this far before a stage change, so it all clears out</summary>
    public const double CalmBeforeMeters = 70;

    /// <summary>The backdrop and tiles fade to the new stage over this distance after the boundary</summary>
    public const double FadeMeters = 45;

    /// <summary>Spawning starts again this far into a new stage (after the cutscene)</summary>
    public const double CalmAfterMeters = 130;

    /// <summary>
    /// A new stage eases off the difficulty by this much as it starts (a moment to take in the
    /// new place)...
    /// </summary>
    public const float StageBreather = 0.1f;

    /// <summary>...back to normal this far in (after the calm stretch)</summary>
    public const double BreatherMeters = 300;

    /// <summary>The stage gameplay rules, by <see cref="StageId"/></summary>
    public static readonly IReadOnlyDictionary<StageId, StageProfile> Profiles = new Dictionary<StageId, StageProfile>
    {
        [StageId.NewYork] = new() { Id = StageId.NewYork, Name = "NEW YORK" },

        // the city, taken over: fewer gaps, a lot more task force (all symbiotes), flyers swarming
        // in groups, and symbiote pods instead of pylons
        [StageId.VenomWorld] = new()
        {
            Id = StageId.VenomWorld, Name = "VENOMWORLD",
            NoGapChance = 0.62f, HardNoGapChance = 0.4f,
            SpawnIntervalScale = 0.62f,
            RooftopSoldierWeight = 1.3f, FlyerWeight = 1.4f,
            FlyerGroup = 3,
        },

        // flat track with the odd electrified gap. No task force: trains, things on the track and
        // stalactites dropping from the tunnel roof
        [StageId.Subway] = new()
        {
            Id = StageId.Subway, Name = "THE SUBWAY",
            NoGapChance = 0.82f, HardNoGapChance = 0.7f,
            SmallGapChance = 1f, HardSmallGapChance = 1f,      // whatever isn't flat is a small gap
            MinWidthTiles = 10, MaxWidthTiles = 22,
            MinTopRow = 11, MaxTopRow = 11, MaxStepRows = 1,
            SpawnIntervalScale = 0.8f,
            RooftopSoldierWeight = 0, FlyerWeight = 0, PumpkinWeight = 0, AerialPylonWeight = 0, StackedPylons = false,
            GroundPylonWeight = 1.3f, FallingPylonWeight = 1.6f, TrainWeight = 1.4f,
            EverythingFromStart = true,
            ShatteringDrops = true,
        },

        // one long lab floor, no gaps at all, packed with soldiers (lots of shields), pumpkin bombs
        // and lab equipment
        [StageId.Oscorp] = new()
        {
            Id = StageId.Oscorp, Name = "OSCORP LABS",
            NoGapChance = 1f, HardNoGapChance = 1f,
            MinWidthTiles = 14, MaxWidthTiles = 26,
            MinTopRow = 12, MaxTopRow = 12, MaxStepRows = 1,
            SpawnIntervalScale = 0.6f,
            ShieldScale = 2f,
            OscorpGuards = true,
            GroundPylonWeight = 1.6f, PumpkinWeight = 3f, AerialPylonWeight = 1.7f,
            RooftopSoldierWeight = 1.3f,
            HoverPylonChance = 0.4f,
            EverythingFromStart = true,
        },

        // hardly anywhere to stand: short platforms over big gaps, so it's mostly swinging
        [StageId.Grid] = new()
        {
            Id = StageId.Grid, Name = "THE GRID",
            NoGapChance = 0.05f, HardNoGapChance = 0.02f,
            SmallGapChance = 0.35f, HardSmallGapChance = 0.25f,
            MinWidthTiles = 6, MaxWidthTiles = 10,
            AirUnitScale = 1.3f,
            RoofMarginScale = 0.35f,
            Beams = true,
        },

        // lots of floor, fewer soldiers, a few more obstacles
        [StageId.Underwater] = new()
        {
            Id = StageId.Underwater, Name = "UNDER THE BAY",
            NoGapChance = 0.7f, HardNoGapChance = 0.55f,
            MinWidthTiles = 8, MaxWidthTiles = 18,
            SpawnIntervalScale = 1.35f,
            RooftopSoldierWeight = 0.6f, FlyerWeight = 0.6f,
            OscorpGuards = true,
            GroundPylonWeight = 1.6f, FallingPylonWeight = 1.3f,
        },

        // New York in 2099: the same, but a bit harder
        [StageId.Future] = new()
        {
            Id = StageId.Future, Name = "NUEVA YORK 2099",
            SpawnIntervalScale = 0.9f,
            DifficultyBonus = 0.12f,
        },
    };

    /// <summary>The rules for a stage</summary>
    public static StageProfile ProfileFor(StageId stage) => Profiles[stage];

    private readonly DeterministicRandom _random;
    private readonly List<StageVisit> _visits = new();

    public StageDirector(DeterministicRandom random, StageId first = StageId.NewYork)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
        // the boss rolls get their own numbers, so they don't change which stages a seed plays
        _bossRandom = new DeterministicRandom(random.State ^ BossSeedMix);
        _visits.Add(new StageVisit(first, 0, 0));
        NextBoundaryMeters = NextLength();
        NextStage = DrawNext(first);
        RollBoss();
    }

    /// <summary>
    /// A campaign chapter (see <see cref="Campaign"/>): it starts in the chapter's start stage, moves
    /// into the chapter's own stage after the lead-in (if those differ), stays there, and the boss
    /// always comes in once he's run <see cref="CampaignChapter.BossAtMeters"/>
    /// </summary>
    public StageDirector(DeterministicRandom random, CampaignChapter chapter)
        : this(random, (chapter ?? throw new ArgumentNullException(nameof(chapter))).StartStage)
    {
        Chapter = chapter;
        _bossComing = false;
        if (chapter.HasLeadIn)
        {
            // a short run in the start stage, then the usual transition into the chapter's stage
            // (with the boss seen in the background just before it, like a boss waiting in a normal run)
            NextStage = chapter.Stage;
            NextBoundaryMeters = Campaign.LeadInMeters;
            _bossComing = true;
        }
        else
        {
            NextBoundaryMeters = double.PositiveInfinity;
            ScheduleBoss(chapter.Boss, chapter.BossAtMeters);
        }
    }

    // ---- the campaign ----

    /// <summary>The campaign chapter this run is, or null in a normal (endless) run</summary>
    public CampaignChapter Chapter { get; }

    /// <summary>True once this chapter's boss has been beaten</summary>
    public bool ChapterBossBeaten { get; private set; }

    /// <summary>
    /// The city's cruising speed is worked out as if he'd run this much further already (later
    /// campaign chapters start faster). 0 in a normal run
    /// </summary>
    public double SpeedMetersOffset => Chapter?.SpeedMetersOffset ?? 0;

    // ---- bosses ----

    /// <summary>A boss comes in this far into his stage (once the stage's calm stretch is over)</summary>
    public const double BossAfterMeters = CalmAfterMeters;

    /// <summary>The arena (flat ground) starts this far before he comes in</summary>
    public const double ArenaLeadMeters = 15;

    /// <summary>After a boss is beaten the arena carries on this far (a couple of seconds), then the stage goes back to normal</summary>
    public const double ArenaAfterMeters = 22;

    /// <summary>After a boss is beaten, the stage lasts at least this much longer</summary>
    public const double StageAfterBossMeters = 350;

    private const ulong BossSeedMix = 0xBF58476D1CE4E5B9;
    private readonly DeterministicRandom _bossRandom;
    private bool _bossComing;
    private double _heldBoundary;

    /// <summary>The chance the next stage rolled for will have its boss (see <see cref="Bosses"/>)</summary>
    public float BossChance { get; private set; } = Bosses.StartChance;

    /// <summary>
    /// The boss waiting in the next stage (he's seen in the background just before the change), or
    /// null if there isn't one
    /// </summary>
    public BossId? NextStageBoss => _bossComing && !double.IsPositiveInfinity(NextBoundaryMeters)
        ? Bosses.ForStage(NextStage) : null;

    /// <summary>The boss in this stage who hasn't been beaten yet (waiting to come in, or fighting), or null</summary>
    public BossId? StageBoss { get; private set; }

    /// <summary>True while a boss fight is on</summary>
    public bool BossFightActive { get; private set; }

    /// <summary>Where this stage's boss comes in (only means something while <see cref="StageBoss"/> is set)</summary>
    public double BossFightMeters { get; private set; } = double.PositiveInfinity;

    /// <summary>Where the flat boss arena starts and ends (the end is infinite while the fight is on)</summary>
    public double ArenaFromMeters { get; private set; } = double.PositiveInfinity;
    public double ArenaUntilMeters { get; private set; } = double.PositiveInfinity;

    /// <summary>True where the ground is a boss arena: flat, and nothing from the stage spawns</summary>
    public bool IsArena(double meters) => meters >= ArenaFromMeters && meters < ArenaUntilMeters;

    /// <summary>The boss the arena at a distance is for (null outside an arena)</summary>
    public BossId? ArenaBoss { get; private set; }

    /// <summary>
    /// True once the final boss can turn up in 2099 (the save has all of the Sinister Six beaten);
    /// until then nobody's waiting there
    /// </summary>
    public bool FinalBossUnlocked { get; private set; }

    /// <summary>True once he's been beaten (before that, he's always waiting in 2099; after, it's the usual roll)</summary>
    public bool FinalBossBeaten { get; private set; }

    /// <summary>
    /// Tells the run about the final boss (from the save, when the run starts): whether he can turn
    /// up yet, and whether he's been beaten before. If 2099's already the next stage, it's rolled again
    /// </summary>
    public void ConfigureFinalBoss(bool unlocked, bool beaten)
    {
        FinalBossUnlocked = unlocked;
        FinalBossBeaten = beaten;
        // a campaign chapter brings its own boss in (the final boss in chapter 7, whatever the save says)
        if (Chapter != null)
            return;
        if (Bosses.ForStage(NextStage) == BossId.FinalBoss)
            _bossComing = FinalBossComes();
    }

    /// <summary>Is the final boss waiting in 2099? Not until he's unlocked; always, until he's beaten; then the usual roll</summary>
    private bool FinalBossComes() => FinalBossUnlocked && (!FinalBossBeaten || _bossRandom.Chance(BossChance));

    /// <summary>Rolls for a boss in the stage just picked as the next one</summary>
    private void RollBoss()
    {
        var boss = Bosses.ForStage(NextStage);
        if (boss == BossId.FinalBoss)
        {
            // 2099: the one behind it all, once he's shown himself (the chance doesn't change for him)
            _bossComing = FinalBossComes();
            if (!_bossComing)
                BossChance = Bosses.NextChance(BossChance, bossCame: false);
            return;
        }
        if (boss == null)
        {
            // nobody to fight there: still a stage gone by
            _bossComing = false;
            BossChance = Bosses.NextChance(BossChance, bossCame: false);
            return;
        }
        _bossComing = _bossRandom.Chance(BossChance);
        BossChance = Bosses.NextChance(BossChance, _bossComing);
    }

    /// <summary>For the debug keys: the stage coming next will have its boss in it</summary>
    internal void ForceBossNext() => _bossComing = true;

    /// <summary>Puts a boss in the stage he's in now, coming in at <paramref name="meters"/></summary>
    internal void ScheduleBoss(BossId boss, double meters)
    {
        StageBoss = boss;
        ArenaBoss = boss;
        BossFightMeters = meters;
        ArenaFromMeters = meters - ArenaLeadMeters;
        ArenaUntilMeters = double.PositiveInfinity;
        if (!double.IsPositiveInfinity(NextBoundaryMeters))
            _heldBoundary = NextBoundaryMeters;
        NextBoundaryMeters = double.PositiveInfinity;
    }

    /// <summary>The boss came in</summary>
    internal void BossFightStarted() => BossFightActive = true;

    /// <summary>
    /// The boss is beaten (and gone): the arena ends a couple of seconds on, and the stage carries
    /// on to its planned end (but at least <see cref="StageAfterBossMeters"/> more)
    /// </summary>
    internal void EndBossFight(double meters)
    {
        StageBoss = null;
        BossFightActive = false;
        BossFightMeters = double.PositiveInfinity;
        ArenaUntilMeters = meters + ArenaAfterMeters;
        if (Chapter != null)
        {
            // the chapter's won: no more stage changes (unless he dives off Doc Ock's missile)
            ChapterBossBeaten = true;
            NextBoundaryMeters = double.PositiveInfinity;
            return;
        }
        NextBoundaryMeters = Math.Max(_heldBoundary, meters + StageAfterBossMeters);
    }

    /// <summary>A random length for a stage</summary>
    private double NextLength() => Math.Round(_random.NextFloat((float)MinStageMeters, (float)MaxStageMeters));

    /// <summary>How the next change will play out</summary>
    public TransitionKind NextTransition => _diveOut ? TransitionKind.SkyDive : TransitionBetween(Current.Stage, NextStage);

    private bool _diveOut;

    /// <summary>
    /// Doc Ock's beaten up on the missile: the next stage starts right away (at
    /// <paramref name="meters"/>), and he gets there by diving off it
    /// </summary>
    internal void DiveOut(double meters)
    {
        _diveOut = true;
        NextBoundaryMeters = meters;
    }

    /// <summary>Every stage this run has been to, in order (the last one is the one he's in)</summary>
    public IReadOnlyList<StageVisit> Visits => _visits;

    /// <summary>The stage he's in right now</summary>
    public StageVisit Current => _visits[^1];

    /// <summary>The stage that comes after this one</summary>
    public StageId NextStage { get; private set; }

    /// <summary>Where the next stage starts</summary>
    public double NextBoundaryMeters { get; private set; }

    /// <summary>The stage at a distance. Looks ahead too (the next stage), since the track is built a little ahead</summary>
    public StageVisit VisitAt(double meters)
    {
        if (meters >= NextBoundaryMeters)
            return new StageVisit(NextStage, Current.Number + 1, NextBoundaryMeters);
        for (int i = _visits.Count - 1; i > 0; i--)
        {
            if (meters >= _visits[i].StartMeters)
                return _visits[i];
        }
        return _visits[0];
    }

    /// <summary>The rules at a distance</summary>
    public StageProfile ProfileAt(double meters) => Profiles[VisitAt(meters).Stage];

    /// <summary>
    /// True in the calm stretch around a stage change: just before the boundary, and the start of
    /// every stage but the first (the first has its own tutorial grace distance)
    /// </summary>
    public bool IsCalm(double meters)
    {
        if (meters >= NextBoundaryMeters - CalmBeforeMeters && meters < NextBoundaryMeters + CalmAfterMeters)
            return true;
        var visit = VisitAt(meters);
        return visit.Number > 0 && meters < visit.StartMeters + CalmAfterMeters;
    }

    /// <summary>
    /// The difficulty (0 to 1) at a distance: the run's slow climb (<see cref="HazardField.DifficultyAt"/>),
    /// plus a little for the harder stages (<see cref="StageProfile.DifficultyBonus"/>), eased off
    /// for a moment at the start of each new stage (<see cref="StageBreather"/>)
    /// </summary>
    public float DifficultyAt(double meters)
    {
        var visit = VisitAt(meters);
        var profile = Profiles[visit.Stage];
        float difficulty = HazardField.DifficultyAt(meters) + profile.DifficultyBonus + (Chapter?.DifficultyBonus ?? 0f);
        if (visit.Number > 0)
        {
            double t = Math.Clamp((meters - visit.StartMeters - CalmAfterMeters) / BreatherMeters, 0, 1);
            difficulty -= StageBreather * (1 - (float)t);
        }
        return Math.Clamp(difficulty, 0f, 1f);
    }

    /// <summary>
    /// Crosses into the next stage once he reaches the boundary. Call once per tick, after the
    /// track moves
    /// </summary>
    internal void Update(double meters, EventQueue<GameEvent> events, long tick)
    {
        while (meters >= NextBoundaryMeters)
        {
            var from = Current.Stage;
            var visit = new StageVisit(NextStage, Current.Number + 1, NextBoundaryMeters);
            _visits.Add(visit);
            _diveOut = false;
            NextBoundaryMeters = visit.StartMeters + NextLength();
            bool bossHere = _bossComing;
            NextStage = DrawNext(visit.Stage);
            RollBoss();
            events.Raise(new StageChanged(tick, from, visit.Stage, visit.Number, visit.StartMeters));

            if (Chapter != null)
            {
                // a chapter stays in its stage once it gets there; its boss comes in at the objective
                // distance (but never before the new stage's calm stretch is over)
                _bossComing = false;
                NextBoundaryMeters = double.PositiveInfinity;
                if (visit.Stage == Chapter.Stage && !ChapterBossBeaten && StageBoss == null)
                    ScheduleBoss(Chapter.Boss, Math.Max(Chapter.BossAtMeters, visit.StartMeters + BossAfterMeters));
                continue;
            }

            // his boss was waiting for him: he comes in once the calm stretch is over
            if (bossHere && Bosses.ForStage(visit.Stage) is BossId boss)
                ScheduleBoss(boss, visit.StartMeters + BossAfterMeters);
        }
    }

    /// <summary>
    /// Starts the change to the next stage right away (for testing stages: the debug key). The
    /// calm stretch still plays out first, so nothing changes under him
    /// </summary>
    internal void SkipToNextStage(double meters)
    {
        // not while a boss is holding the stage
        if (StageBoss != null)
            return;
        double soonest = meters + CalmBeforeMeters;
        if (soonest < NextBoundaryMeters)
            NextBoundaryMeters = soonest;
    }

    /// <summary>
    /// Like <see cref="SkipToNextStage"/>, but to a chosen stage (the debug keys), even one this
    /// stage doesn't lead to (that goes through a portal)
    /// </summary>
    internal void SkipToStage(StageId stage, double meters)
    {
        if (StageBoss != null)
            return;
        if (stage != Current.Stage)
            NextStage = stage;
        SkipToNextStage(meters);
    }

    /// <summary>
    /// Picks the next stage from the ones this stage leads to: not straight back to where he just
    /// came from if there's anywhere else to go, and more likely somewhere he hasn't been lately
    /// </summary>
    private StageId DrawNext(StageId current)
    {
        var options = new List<StageId>(ExitsFrom(current));
        if (options.Count > 1 && _visits.Count > 1)
            options.Remove(_visits[^2].Stage);

        // a stage seen in the last few visits is less likely to come up again
        var weights = new float[options.Count];
        float total = 0;
        for (int i = 0; i < options.Count; i++)
        {
            bool recent = false;
            for (int v = Math.Max(0, _visits.Count - 4); v < _visits.Count; v++)
                recent |= _visits[v].Stage == options[i];
            weights[i] = recent ? 1f : 3f;
            total += weights[i];
        }
        float roll = _random.NextFloat() * total;
        for (int i = 0; i < options.Count; i++)
        {
            roll -= weights[i];
            if (roll < 0)
                return options[i];
        }
        return options[^1];
    }
}
