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

    /// <summary>The name on the title card</summary>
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

    /// <summary>Weight for subway trains (only the subway has them)</summary>
    public float TrainWeight { get; init; }

    /// <summary>Shield chance for rooftop soldiers is multiplied by this</summary>
    public float ShieldScale { get; init; } = 1f;

    /// <summary>
    /// True if its soldiers are Oscorp guards: the ones on the roofs throw a punch when you come
    /// at them, and the flyers carry a bazooka (it fires from lower down, nearer his body)
    /// </summary>
    public bool OscorpGuards { get; init; }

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

/// <summary>
/// Decides which stage the run is in and when it changes, and the difficulty within a stage.
/// </summary>
/// <remarks>
/// <para>
/// A run starts in New York. Every <see cref="StageLengthMeters"/> the stage changes to another
/// one, picked from a shuffled deck of all the others so you see them all before any repeats (and
/// never the same one twice in a row). The order comes from its own seeded random numbers, so a
/// seed always plays the same stages and adding stages didn't change what city a seed makes.
/// </para>
/// <para>
/// Each change has a calm stretch around it so it plays like a short cutscene that he's still in
/// control of: nothing new spawns for <see cref="CalmBeforeMeters"/> before the boundary (whatever's
/// already out finishes up), the ground stays flat and gapless, the view fades the backdrop and the
/// tiles across, shows the title card, and spawning starts again <see cref="CalmAfterMeters"/> into
/// the new stage, with the difficulty back near the bottom.
/// </para>
/// <para>
/// Later, a boss will hold the next change off until it's beaten. That's what
/// <see cref="NextBoundaryMeters"/> is for: it's normally the start of the stage plus
/// <see cref="StageLengthMeters"/>, but it can be moved (see <see cref="SkipToNextStage"/>).
/// </para>
/// </remarks>
public sealed class StageDirector
{
    /// <summary>How far each stage lasts before the next one</summary>
    public const double StageLengthMeters = 2000;

    /// <summary>Nothing new spawns this far before a stage change, so it all clears out</summary>
    public const double CalmBeforeMeters = 70;

    /// <summary>The backdrop and tiles fade to the new stage over this distance after the boundary</summary>
    public const double FadeMeters = 45;

    /// <summary>Spawning starts again this far into a new stage (after the fade and the title card)</summary>
    public const double CalmAfterMeters = 130;

    /// <summary>
    /// After the first stage, the difficulty climbs from its floor to the top over this distance
    /// (eased in, like the first stage)
    /// </summary>
    public const double StageRampMeters = 1500;

    /// <summary>Each stage cleared raises the difficulty a new stage starts at by this much...</summary>
    public const float FloorPerStage = 0.04f;

    /// <summary>...up to this</summary>
    public const float MaxFloor = 0.2f;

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
            RooftopSoldierWeight = 0, FlyerWeight = 0, PumpkinWeight = 0,
            GroundPylonWeight = 1.3f, FallingPylonWeight = 1.6f, TrainWeight = 1.4f,
            EverythingFromStart = true,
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
            GroundPylonWeight = 2f, PumpkinWeight = 3.5f,
            HoverPylonChance = 0.4f,
            EverythingFromStart = true,
        },

        // hardly anywhere to stand: short platforms over big gaps, so it's mostly swinging
        [StageId.Grid] = new()
        {
            Id = StageId.Grid, Name = "THE GRID",
            NoGapChance = 0.05f, HardNoGapChance = 0.02f,
            SmallGapChance = 0.25f, HardSmallGapChance = 0.15f,
            MinWidthTiles = 5, MaxWidthTiles = 9,
            AirUnitScale = 1.3f,
            RoofMarginScale = 0.35f,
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
    private readonly List<StageId> _deck = new();

    public StageDirector(DeterministicRandom random, StageId first = StageId.NewYork)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _visits.Add(new StageVisit(first, 0, 0));
        NextBoundaryMeters = StageLengthMeters;
        NextStage = DrawNext(first);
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
    /// The difficulty (0 to 1) at a distance. The first stage climbs like it always has
    /// (<see cref="HazardField.DifficultyAt"/>); every stage after starts back near the bottom
    /// and climbs again over <see cref="StageRampMeters"/>
    /// </summary>
    public float DifficultyAt(double meters)
    {
        var visit = VisitAt(meters);
        var profile = Profiles[visit.Stage];
        if (visit.Number == 0)
            return Math.Min(1f, HazardField.DifficultyAt(meters) + profile.DifficultyBonus);

        float floor = Math.Min(MaxFloor, FloorPerStage * visit.Number) + profile.DifficultyBonus;
        double t = Math.Clamp((meters - visit.StartMeters - CalmAfterMeters) / StageRampMeters, 0, 1);
        return Math.Min(1f, floor + (1 - floor) * (float)(t * t));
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
            NextBoundaryMeters = visit.StartMeters + StageLengthMeters;
            NextStage = DrawNext(visit.Stage);
            events.Raise(new StageChanged(tick, from, visit.Stage, visit.Number, visit.StartMeters));
        }
    }

    /// <summary>
    /// Starts the change to the next stage right away (for testing stages: the debug key). The
    /// calm stretch still plays out first, so nothing changes under him
    /// </summary>
    internal void SkipToNextStage(double meters)
    {
        double soonest = meters + CalmBeforeMeters;
        if (soonest < NextBoundaryMeters)
            NextBoundaryMeters = soonest;
    }

    /// <summary>
    /// Like <see cref="SkipToNextStage"/>, but to a chosen stage (the debug keys). The stage it
    /// would have gone to goes back in the deck for later
    /// </summary>
    internal void SkipToStage(StageId stage, double meters)
    {
        if (NextStage != stage)
        {
            _deck.Insert(0, NextStage);
            _deck.Remove(stage);
            NextStage = stage;
        }
        SkipToNextStage(meters);
    }

    /// <summary>
    /// Deals the next stage from the deck: every stage but New York once (shuffled), then New York
    /// joins the deck too. Never the stage he's in
    /// </summary>
    private StageId DrawNext(StageId current)
    {
        // the only card left is the stage he's in: shuffle a fresh deck in behind it
        if (_deck.Count == 0 || (_deck.Count == 1 && _deck[0] == current))
            AddShuffledDeck();

        int pick = _deck.FindIndex(stage => stage != current);
        var next = _deck[pick];
        _deck.RemoveAt(pick);
        return next;
    }

    private void AddShuffledDeck()
    {
        var cards = new List<StageId>();
        foreach (StageId stage in Enum.GetValues(typeof(StageId)))
        {
            // New York sits out the first deck (that's where the run started)
            if (stage != StageId.NewYork || _visits.Count > 1)
                cards.Add(stage);
        }
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int j = _random.NextInt(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
        _deck.AddRange(cards);
    }
}
