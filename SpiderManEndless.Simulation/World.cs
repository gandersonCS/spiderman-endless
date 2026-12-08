using System.Collections.Generic;
using System.Numerics;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// Everything that exists in the game world.
/// </summary>
/// <remarks>
/// The world is measured in its own units, not in screen pixels: how it appears on screen
/// (its scale, which part is visible, split screen, etc.) is up to the views that draw it.
/// </remarks>
public sealed class World
{
    /// <summary>
    /// The width of the world, in world units
    /// </summary>
    public const float Width = 800f;

    /// <summary>
    /// The height of the world, in world units
    /// </summary>
    public const float Height = 480f;

    // Where the first player appears; each later player appears a little further down
    private static readonly Vector2 SpawnPosition = new(100, 100);
    private static readonly Vector2 SpawnSpacing = new(0, 80);

    // A list (rather than a dictionary) keeps the players in a predictable order
    private readonly List<PlayerAvatar> _players = new();

    /// <summary>
    /// The random number generator for everything in the world.
    /// </summary>
    public DeterministicRandom Random { get; }

    /// <summary>
    /// The players' avatars, in the order they joined
    /// </summary>
    public IReadOnlyList<PlayerAvatar> Players => _players;

    /// <summary>
    /// The starter's wandering placeholder. Not drawn anymore, I just left it in so the starter tests still pass
    /// </summary>
    public Wanderer Wanderer { get; }

    /// <summary>
    /// The endless rooftops scrolling past
    /// </summary>
    public RooftopTrack Track { get; private set; }

    /// <summary>
    /// Spider-Man himself
    /// </summary>
    public Runner Runner { get; private set; }

    /// <summary>
    /// Spider-Essence orbs for the current run
    /// </summary>
    public EssenceField Essence { get; private set; }

    /// <summary>
    /// Soldiers, bullets, pylons and pumpkin bombs, plus the spider sense and combo
    /// </summary>
    public HazardField Hazards { get; private set; }

    /// <summary>Powerups out in the city, and whichever one he has on</summary>
    public Powerups Powerups { get; private set; }

    /// <summary>Which stage the run is in, and when it changes</summary>
    public StageDirector Stages { get; private set; }

    /// <summary>The boss fight going on right now, or null</summary>
    public BossFight Boss { get; private set; }

    /// <summary>A boss waiting in the next stage is seen in the background from this far before the change...</summary>
    public const double FlybyStartMeters = 330;

    /// <summary>...until this far before it</summary>
    public const double FlybyEndMeters = 80;

    private DeterministicRandom _bossRandom;
    private double _sightedAt = double.NaN;

    /// <summary>The stage-change cutscene playing right now, or null</summary>
    public Cutscene Cutscene { get; private set; }

    /// <summary>
    /// After a continue he stands still and looks around for this long before the city starts
    /// moving again, so the player can get their bearings
    /// </summary>
    public const float ReadyAfterContinueSeconds = 1.6f;

    /// <summary>Seconds left of that pause, or 0 when he's running</summary>
    public float ReadySeconds { get; private set; }

    /// <summary>True while the player is steering (not in a cutscene, or the pause after a continue)</summary>
    public bool PlayerInControl => Cutscene == null && ReadySeconds <= 0;

    /// <summary>Most continues a single run can use</summary>
    public const int MaxContinues = 4;

    /// <summary>What the first continue of a run costs, in Spider-Essence</summary>
    public const int FirstContinueCost = 1000;

    /// <summary>How much more each continue in the same run costs than the one before</summary>
    public const int ContinueCostStep = 250;

    /// <summary>Continues used so far this run</summary>
    public int ContinuesUsed { get; private set; }

    /// <summary>Continues left this run</summary>
    public int ContinuesLeft => MaxContinues - ContinuesUsed;

    /// <summary>What the next continue costs (1000, 1250, 1500, 1750)</summary>
    public int NextContinueCost => Chapter != null ? 0 : FirstContinueCost + ContinueCostStep * ContinuesUsed;   // free in the campaign

    /// <summary>True if he's dead and the run still has continues left (the player may not be able to afford one)</summary>
    public bool CanContinue => Runner.State == RunnerState.Dead && ContinuesUsed < MaxContinues;

    /// <param name="seed">The seed for the world's random numbers</param>
    /// <param name="chapter">The campaign chapter to play, or null for a normal (endless) run</param>
    public World(ulong seed, CampaignChapter chapter = null)
    {
        Random = new DeterministicRandom(seed);
        Wanderer = new Wanderer(new Vector2(100, 100), new Vector2(Width / 2, 200));
        Chapter = chapter;

        // the stage order gets its own RNG too, so stages didn't change what city a seed makes
        Stages = NewStageDirector(new DeterministicRandom(seed ^ StageSeedMix));
        Track = new RooftopTrack(Random, Stages);
        Runner = new Runner(Track);

        // orbs get their own RNG (based off the seed) so adding them didn't change what city a
        // seed makes
        Essence = new EssenceField(new DeterministicRandom(seed ^ EssenceSeedMix));

        // hazards get their own RNG too, so they don't change the city or the orbs
        Hazards = new HazardField(new DeterministicRandom(seed ^ HazardSeedMix)) { Stages = Stages };
        _bossRandom = new DeterministicRandom(seed ^ BossSeedMix);

        // powerups get their own RNG too, so they don't change anything else a seed makes
        Powerups = new Powerups(new DeterministicRandom(seed ^ PowerupSeedMix));
        Hazards.Powerups = Powerups;
        SetUpChapterHazards();
    }

    /// <summary>The campaign chapter being played, or null in a normal (endless) run</summary>
    public CampaignChapter Chapter { get; }

    /// <summary>True once the campaign chapter's boss has been beaten (always false in a normal run)</summary>
    public bool ChapterCleared => Stages.ChapterBossBeaten;

    private StageDirector NewStageDirector(DeterministicRandom random)
        => Chapter == null ? new StageDirector(random) : new StageDirector(random, Chapter);

    /// <summary>
    /// Only the first chapter (and a normal run) gets the tutorial boards and the long quiet
    /// opening; later chapters get going sooner
    /// </summary>
    private void SetUpChapterHazards()
    {
        if (Chapter == null || Chapter.Number == 1)
            return;
        Hazards.TutorialBoards = false;
        Hazards.StartMeters = Campaign.ChapterGraceMeters;
    }

    private const ulong BossSeedMix = 0x2545F4914F6CDD1D;
    private const ulong PowerupSeedMix = 0xBF58476D1CE4E5B9;
    private const ulong EssenceSeedMix = 0x9E3779B97F4A7C15;
    private const ulong HazardSeedMix = 0xD1B54A32D192ED03;
    private const ulong StageSeedMix = 0x94D049BB133111EB;

    /// <summary>
    /// Finds the avatar belonging to the player, or null if they have none
    /// </summary>
    public PlayerAvatar FindPlayer(PlayerId player)
        => _players.Find(p => p.Owner == player);

    /// <summary>
    /// Picks the run back up after a death: same city, same distance, same essence collected, with
    /// him standing on a safe roof. Doesn't check that the player can pay (that's up to the game,
    /// which has their saved essence) - it just counts the continue and raises
    /// <see cref="RunContinued"/> so the game can charge for it.
    /// </summary>
    internal bool Continue(EventQueue<GameEvent> events, long tick, bool free = false)
    {
        if (Runner.State != RunnerState.Dead || (!free && !CanContinue))
            return false;

        // a free one (the debug key) costs nothing and doesn't count against the limit
        int cost = free ? 0 : NextContinueCost;
        if (!free)
            ContinuesUsed++;
        Track.Resume();
        Runner.Revive(Track);
        Essence.Resume();
        Powerups.Resume();
        Hazards.Resume(Track);
        Boss?.Resume(Track, Runner);
        Cutscene = null;

        // stand still and look around for a moment before it all gets moving
        ReadySeconds = ReadyAfterContinueSeconds;
        Track.IsScrolling = false;
        events.Raise(new RunContinued(tick, ContinuesUsed, cost, Track.DistanceMeters));
        return true;
    }

    /// <summary>
    /// Starts a new run with a fresh city and puts Spider-Man back on the first roof. Uses the same
    /// random stream so it's still deterministic
    /// </summary>
    internal void Restart()
    {
        // the new run's stage order comes from the same number as the buildings' first roll, so
        // it doesn't take anything extra out of the random stream
        ulong stageSeed = Random.State ^ StageSeedMix;
        Stages = NewStageDirector(new DeterministicRandom(stageSeed));
        Track = new RooftopTrack(Random, Stages);
        Runner = new Runner(Track);
        ContinuesUsed = 0;
        Cutscene = null;
        ReadySeconds = 0;
        ulong essenceSeed = ((ulong)Random.NextUInt() << 32) | Random.NextUInt();
        Essence = new EssenceField(new DeterministicRandom(essenceSeed ^ EssenceSeedMix));
        ulong hazardSeed = ((ulong)Random.NextUInt() << 32) | Random.NextUInt();
        Hazards = new HazardField(new DeterministicRandom(hazardSeed ^ HazardSeedMix)) { Stages = Stages };
        _bossRandom = new DeterministicRandom(hazardSeed ^ BossSeedMix);
        // (made from the hazards' number, so it doesn't take anything extra out of the random stream)
        Powerups = new Powerups(new DeterministicRandom(hazardSeed ^ PowerupSeedMix));
        Hazards.Powerups = Powerups;
        SetUpChapterHazards();
        Boss = null;
        _sightedAt = double.NaN;
    }

    /// <summary>
    /// Runs the boss side of things, once a tick after the hazards: the sighting before his stage,
    /// bringing him in once the arena's ready, the fight, and ending it once he's gone
    /// </summary>
    internal void UpdateBoss(EventQueue<GameEvent> events, long tick, float dt)
    {
        double meters = Track.DistanceMeters;

        // the boss waiting in the next stage goes by in the background
        if (Stages.NextStageBoss is BossId coming && Stages.NextBoundaryMeters != _sightedAt
            && meters >= Stages.NextBoundaryMeters - FlybyStartMeters)
        {
            _sightedAt = Stages.NextBoundaryMeters;
            events.Raise(new BossSighted(tick, coming));
        }

        if (Boss == null)
        {
            if (Stages.StageBoss is BossId boss && !Stages.BossFightActive && meters >= Stages.BossFightMeters
                && Cutscene == null && Runner.State != RunnerState.Dead)
                StartBoss(boss, events, tick);
            return;
        }

        Boss.BayMissileX = BossFight.BayMissileScreenX(
            Stages.Current.Stage == StageId.Underwater ? meters - Stages.Current.StartMeters : 0);
        Boss.Update(Track, Runner, Hazards, Essence, events, tick, dt);
        Essence.TargetShiftX = Boss.RunnerShiftX;
        if (Boss.IsOver)
        {
            Essence.TargetShiftX = 0;
            var id = Boss.Id;
            bool sky = Boss.SkyArena;
            Stages.EndBossFight(meters);
            if (sky)
            {
                // beaten up on the missile: he dives off it, back down into the city (the next stage)
                var (_, switchAt) = Cutscene.TimingOf(TransitionKind.SkyDive);
                Stages.DiveOut(meters + Track.CruiseSpeed * switchAt / RooftopTrack.UnitsPerMeter);
            }
            Hazards.Boss = null;
            Boss = null;
            events.Raise(new BossFightEnded(tick, id));
            if (Chapter != null && id == Chapter.Boss)
                events.Raise(new ChapterCleared(tick, Chapter.Number));
        }
    }

    private void StartBoss(BossId id, EventQueue<GameEvent> events, long tick)
    {
        float difficulty = Stages.DifficultyAt(HazardField.LastMilestone(Track.DistanceMeters));
        int hits = Bosses.HitsFor(difficulty);
        Boss = new BossFight(id, hits, difficulty, _bossRandom, Track);
        Hazards.Boss = Boss;
        Hazards.ClearForBoss(events, tick);
        ContinuesUsed = 0;
        Stages.BossFightStarted();
        events.Raise(new BossFightStarted(tick, id, Boss.MaxHits, Boss.Info.Phases));
    }

    /// <summary>
    /// For the debug key: a boss comes in right now (this stage's, or Rhino in a stage without
    /// one), on an arena made right away
    /// </summary>
    internal void StartBossNow(BossId? boss)
    {
        if (Boss != null || Stages.StageBoss != null || Cutscene != null || Runner.State == RunnerState.Dead)
            return;
        var id = boss ?? Bosses.ForStage(Stages.Current.Stage) ?? BossId.Rhino;
        if (!Bosses.All.ContainsKey(id))
            return;
        Stages.ScheduleBoss(id, Track.DistanceMeters + 4);
        Track.RebuildAhead();
    }

    /// <summary>
    /// Counts down the pause after a continue; when it's over the city starts moving. Returns true
    /// while it's still on
    /// </summary>
    internal bool UpdateReady(float dt)
    {
        if (ReadySeconds <= 0)
            return false;
        ReadySeconds -= dt;
        if (ReadySeconds > 0)
            return true;
        ReadySeconds = 0;
        Track.IsScrolling = true;
        Runner.LockControls();
        return false;
    }

    /// <summary>
    /// Starts the cutscene into the next stage when he's close enough to the boundary that it
    /// comes right at the cutscene's change of scenery
    /// </summary>
    internal void StartCutsceneIfDue(EventQueue<GameEvent> events, long tick)
    {
        if (Cutscene != null || Runner.State == RunnerState.Dead)
            return;
        var kind = Stages.NextTransition;
        var (_, switchAt) = Cutscene.TimingOf(kind);
        double lead = Track.CruiseSpeed * switchAt / RooftopTrack.UnitsPerMeter;
        if (Track.DistanceMeters < Stages.NextBoundaryMeters - lead)
            return;

        Cutscene = new Cutscene(Stages.Current.Stage, Stages.NextStage, kind);
        Track.SetCruising();
        Runner.TakeOver(Track);
        Hazards.ClearForCutscene();
        events.Raise(new CutsceneStarted(tick, Cutscene.From, Cutscene.To, kind));
    }

    /// <summary>Moves the cutscene along (its sounds, and handing control back at the end)</summary>
    internal void UpdateCutscene(float dt, EventQueue<GameEvent> events, long tick)
    {
        if (Cutscene == null)
            return;
        float before = Cutscene.Seconds;
        Cutscene.Seconds += dt;
        foreach (var (at, beat) in Cutscene.Beats)
        {
            if (before < at && Cutscene.Seconds >= at)
                events.Raise(new CutsceneBeatReached(tick, Cutscene.Kind, beat));
        }
        if (Cutscene.Seconds >= Cutscene.Duration)
        {
            Cutscene = null;
            Runner.LockControls();
            events.Raise(new CutsceneEnded(tick));
        }
    }

    internal PlayerAvatar AddPlayer(PlayerId player)
    {
        var avatar = new PlayerAvatar(player, SpawnPosition + SpawnSpacing * _players.Count);
        _players.Add(avatar);
        return avatar;
    }

    internal void RemovePlayer(PlayerId player)
        => _players.RemoveAll(p => p.Owner == player);
}
