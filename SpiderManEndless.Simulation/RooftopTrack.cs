using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// Building color scheme - each one matches a panel in the city tileset.
/// </summary>
public enum BuildingStyle { Blue = 0, Green = 1, Red = 2 }

/// <summary>
/// A window on a building. Column is relative to the building, row is the actual tile row.
/// Windows are 2x2 tiles.
/// </summary>
public readonly record struct WindowSlot(int Column, int Row);

/// <summary>
/// Web anchor point in track space. X is distance along the whole track (not screen x), Y is
/// from the top of the screen and can go negative if the anchor is above the screen.
/// </summary>
public readonly record struct WebAnchor(double X, float Y);

/// <summary>
/// Something solid on top of a roof that he can stand on (a landed pylon's top). Track space.
/// </summary>
public readonly record struct Platform(double Left, double Right, float Top);

/// <summary>
/// A single building: a run of columns with a flat roof at <see cref="TopRow"/> that goes down
/// off the bottom of the screen.
/// </summary>
public sealed class Building
{
    public Building(int startColumn, int widthTiles, int topRow, BuildingStyle style, IReadOnlyList<WindowSlot> windows)
    {
        StartColumn = startColumn;
        WidthTiles = widthTiles;
        TopRow = topRow;
        Style = style;
        Windows = windows;
    }

    /// <summary>First column, counted along the whole track (not the screen)</summary>
    public int StartColumn { get; }
    public int WidthTiles { get; }
    /// <summary>One past the last column</summary>
    public int EndColumn => StartColumn + WidthTiles;
    /// <summary>Roof tile row. Lower number = taller building (row 0 is the top of the screen).</summary>
    public int TopRow { get; }
    public BuildingStyle Style { get; }
    public IReadOnlyList<WindowSlot> Windows { get; }
}

/// <summary>
/// The endless city. The runner doesn't actually move forward - the track scrolls past him and
/// we keep generating random-height buildings (sometimes with gaps) just off the right side.
/// </summary>
/// <remarks>
/// This is part of the simulation, so it only changes inside <see cref="Advance"/> (once per tick),
/// uses the tick's dt, and pulls randomness from the world's seeded RNG. Same seed = same city
/// every time. No MonoGame stuff in here, the views just read from it to draw.
///
/// Units: a tile is <see cref="TileSize"/> world units and the screen is <see cref="Rows"/> tiles
/// tall. Positions are in "track space" (distance along the whole track); the view subtracts
/// <see cref="ScrollX"/> to get screen coordinates.
/// </remarks>
public sealed class RooftopTrack
{
    /// <summary>World units per tile. Tiles are 16px in the art, drawn at 2x.</summary>
    public const int TileSize = 32;

    /// <summary>Rows of tiles on screen (15 * 32 = 480, same as the world height)</summary>
    public const int Rows = 15;

    // roof height range in tile rows. 6 = tall building, 11 = short
    public const int MinTopRow = 6;
    public const int MaxTopRow = 11;

    /// <summary>Max a roof can go up or down compared to the last building (in tiles)</summary>
    public const int MaxStepRows = 2;

    public const int MinWidthTiles = 6;
    public const int MaxWidthTiles = 16;

    // gap sizes in tiles. each new building rolls one of:
    //   no gap     - buildings touch
    //   small gap  - you can just jump it
    //   big gap    - too far to jump at starting speed, you need to jump and then swing
    //
    // the chances shift toward big gaps as the run goes on (difficulty 0 -> 1, see HazardField.DifficultyAt)
    // at the start only about 1 gap in 7 needs a swing, so there's room to learn it
    public const float NoGapChance = 0.45f;
    public const float SmallGapChance = 0.4f;      // whatever's left over = big gap
    public const float HardNoGapChance = 0.15f;
    public const float HardSmallGapChance = 0.32f;
    public const int SmallGapMin = 2;
    public const int SmallGapMax = 4;
    public const int BigGapMin = 9;
    public const int BigGapMax = 13;

    /// <summary>Runner's x on screen (world units from the left edge)</summary>
    public const float RunnerX = 200f;

    /// <summary>How far ahead of the runner we generate buildings. Bigger than any window size.</summary>
    public const float LookAhead = 1800f;

    // drop buildings once they're this far off the left side
    private const double DiscardMargin = 600;

    // a continue puts him at least this many tiles in from the start of a roof, with at least
    // ResumeRunwayTiles of roof left in front of him (so he isn't brought back right at an edge)
    private const int SafeInsetTiles = 3;
    public const int ResumeRunwayTiles = 8;

    // ---- speed ----

    /// <summary>Cruising speed (units/sec) at the start of a run</summary>
    public const float BaseSpeed = 395f;

    /// <summary>The fastest the city ever cruises, only reached deep into a run</summary>
    public const float MaxSpeed = 640f;

    /// <summary>
    /// The cruising speed steps up at these distances and holds steady in between, so you get
    /// time to settle in at each speed. It climbs gently through the stages, and only gets
    /// really fast past 7000 m (the late game). Before, it climbed every second you survived,
    /// to more than twice the starting speed by 2000 m, and the art turned into a blur
    /// </summary>
    public static readonly (double Meters, float Speed)[] SpeedMilestones =
    {
        (0, BaseSpeed), (1000, 415), (2000, 435), (3000, 455), (4000, 475),
        (5000, 495), (6000, 515), (7000, 560), (8000, 600), (9000, MaxSpeed),
    };

    /// <summary>How many meters a step up in speed takes to ease in</summary>
    public const double SpeedChangeMeters = 150;

    // a swing can leave the city going faster than cruising speed. it slows back down to it
    // quickly (a burst of momentum, not a new normal). if it's slower it speeds back up at
    // SpeedRecovery
    public const float SpeedDecaySeconds = 0.9f;
    public const float SpeedRecovery = 500f;

    private readonly DeterministicRandom _random;
    private readonly List<Building> _buildings = new();
    private readonly List<Platform> _platforms = new();
    private int _nextColumn;
    private double _distanceOffset;     // keeps the score the same when a continue moves the runner ahead

    public RooftopTrack(DeterministicRandom random, StageDirector stages = null)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
        Stages = stages;
        Generate();
    }

    /// <summary>
    /// Which stage is where, so the buildings follow each stage's layout (null = New York the whole way)
    /// </summary>
    public StageDirector Stages { get; }

    /// <summary>The distance in meters at a track x (the same measure as <see cref="DistanceMeters"/>)</summary>
    public double MetersAt(double trackX) => (trackX + _distanceOffset) / UnitsPerMeter;

    /// <summary>Buildings currently on screen or coming up, left to right</summary>
    public IReadOnlyList<Building> Buildings => _buildings;

    /// <summary>Total scroll distance in world units. Double so long runs don't get jittery.</summary>
    public double ScrollX { get; private set; }

    /// <summary>Runner's position along the track (he's fixed on screen, the track moves)</summary>
    public double RunnerTrackX => ScrollX + RunnerX;

    /// <summary>
    /// Normal speed of the city: steps up at distance milestones (see <see cref="SpeedMilestones"/>)
    /// </summary>
    public float CruiseSpeed => CruiseSpeedAt(DistanceMeters + (Stages?.SpeedMetersOffset ?? 0));

    /// <summary>The cruising speed at a distance</summary>
    public static float CruiseSpeedAt(double meters)
    {
        float speed = SpeedMilestones[0].Speed;
        for (int i = 1; i < SpeedMilestones.Length; i++)
        {
            var (at, next) = SpeedMilestones[i];
            if (meters <= at)
                break;
            // ease from the last step to this one over SpeedChangeMeters
            double t = Math.Min(1, (meters - at) / SpeedChangeMeters);
            t = t * t * (3 - 2 * t);
            speed += (next - speed) * (float)t;
        }
        return MathF.Min(MaxSpeed, speed);
    }

    /// <summary>
    /// Current scroll speed in units/sec. Normally the cruising speed, but during (and right after)
    /// a swing it's whatever speed the swing gave him.
    /// </summary>
    public float Speed { get; private set; } = BaseSpeed;

    /// <summary>
    /// World units in a meter of distance run. Picked so running covers 100 m in about 12 seconds
    /// (a fast human sprint) and swinging about twice as fast. Raise it to make the counter climb
    /// slower; everything measured in meters (spawns, boards, difficulty) follows
    /// </summary>
    public const float UnitsPerMeter = 44f;

    /// <summary>Distance run in meters (see <see cref="UnitsPerMeter"/>)</summary>
    public double DistanceMeters => (ScrollX + _distanceOffset) / UnitsPerMeter;

    /// <summary>Set to false when the run ends so the city stops</summary>
    public bool IsScrolling { get; internal set; } = true;

    /// <summary>
    /// True while swinging. The runner controls the scroll position then (see <see cref="DriveScroll"/>)
    /// instead of the track moving on its own.
    /// </summary>
    public bool ScrollDrivenByRunner { get; internal set; }

    /// <summary>Drops straight to cruising speed (a cutscene keeps a steady pace)</summary>
    internal void SetCruising() => Speed = CruiseSpeed;

    /// <summary>
    /// Lets the runner set the scroll position and speed directly. Used while swinging since the
    /// swing decides the speed.
    /// </summary>
    internal void DriveScroll(double scrollX, float speed)
    {
        ScrollX = scrollX;
        Speed = speed;
    }

    /// <summary>
    /// Used by a continue: puts the runner on the nearest roof that's safe to start from (at his
    /// current spot if there's roof there, otherwise the next building ahead) and starts the city
    /// scrolling again at cruising speed. Moving the scroll doesn't change <see cref="DistanceMeters"/>,
    /// so the score stays exactly what it was when he died.
    /// </summary>
    internal void Resume()
    {
        double here = RunnerTrackX;
        double target = double.NaN;
        foreach (var building in _buildings)
        {
            double inset = building.StartColumn * (double)TileSize + SafeInsetTiles * TileSize;
            double last = building.EndColumn * (double)TileSize - SafeInsetTiles * TileSize;
            double spawn = Math.Max(here, inset);
            if (last - spawn >= (ResumeRunwayTiles - SafeInsetTiles) * TileSize)
            {
                target = spawn;
                break;
            }
        }

        // no roof that long (the Grid's buildings are narrow): the roomiest roof ahead instead, a
        // tile in from its edge. Never left hanging over a gap
        if (double.IsNaN(target))
        {
            double best = -1;
            foreach (var building in _buildings)
            {
                double start = building.StartColumn * (double)TileSize + TileSize;
                double end = building.EndColumn * (double)TileSize - TileSize;
                double spawn = Math.Max(here, start);
                if (end - spawn > best)
                {
                    best = end - spawn;
                    target = spawn;
                }
            }
            if (double.IsNaN(target))
                target = here;
        }

        double newScroll = target - RunnerX;
        _distanceOffset -= newScroll - ScrollX;     // same score, different spot on the map
        ScrollX = newScroll;

        Speed = CruiseSpeed;
        ScrollDrivenByRunner = false;
        IsScrolling = true;
        Generate();
        Discard();
    }

    /// <summary>
    /// Scrolls the track and spawns new buildings ahead. Call this once per tick.
    /// </summary>
    public void Advance(float deltaSeconds)
    {
        if (IsScrolling)
        {
            // go back to cruising speed - slowly if we're going fast (keeps momentum), faster if we're slow
            float cruise = CruiseSpeed;
            if (Speed < cruise)
                Speed = MathF.Min(cruise, Speed + SpeedRecovery * deltaSeconds);
            else
                Speed = cruise + (Speed - cruise) * MathF.Exp(-deltaSeconds / SpeedDecaySeconds);

            if (!ScrollDrivenByRunner)
                ScrollX += Speed * deltaSeconds;
        }

        Generate();
        Discard();
    }

    /// <summary>
    /// Roof y at a given spot on the track, or null if it's a gap
    /// </summary>
    public float? RoofAt(double trackX)
    {
        foreach (var building in _buildings)
        {
            if (trackX >= building.StartColumn * (double)TileSize && trackX < building.EndColumn * (double)TileSize)
                return building.TopRow * TileSize;
        }
        return null;
    }

    /// <summary>Things on roofs he can stand on (landed pylons). The hazards keep this up to date.</summary>
    public IReadOnlyList<Platform> Platforms => _platforms;

    internal void ClearPlatforms() => _platforms.Clear();
    internal void AddPlatform(Platform platform) => _platforms.Add(platform);

    /// <summary>
    /// What he'd stand on at a spot: the roof, or a platform on it if his feet are above the
    /// platform's top (or less than <see cref="Runner.StepTolerance"/> below it, so he can step up
    /// onto it like a roof). Null if it's a gap.
    /// </summary>
    public float? SurfaceAt(double trackX, float feetY)
    {
        float? surface = RoofAt(trackX);
        foreach (var platform in _platforms)
        {
            if (trackX >= platform.Left && trackX < platform.Right
                && feetY <= platform.Top + Runner.StepTolerance
                && (surface is null || platform.Top < surface.Value))
            {
                surface = platform.Top;
            }
        }
        return surface;
    }

    /// <summary>Roof y, or the bottom of the screen if it's a gap</summary>
    public float GroundYAt(double trackX) => RoofAt(trackX) ?? Rows * TileSize;

    private void Generate()
    {
        double needed = ScrollX + LookAhead;
        while (_nextColumn * (double)TileSize < needed)
            AddBuilding();
    }

    private void Discard()
    {
        while (_buildings.Count > 1 && _buildings[0].EndColumn * (double)TileSize < ScrollX - DiscardMargin)
            _buildings.RemoveAt(0);
    }

    private int PickGap(StageProfile profile, double meters)
    {
        // harder further along
        float d = Stages?.DifficultyAt(meters) ?? HazardField.DifficultyAt(meters);
        float noGap = profile.NoGapChance + (profile.HardNoGapChance - profile.NoGapChance) * d;
        float smallGap = profile.SmallGapChance + (profile.HardSmallGapChance - profile.SmallGapChance) * d;

        float roll = _random.NextFloat();
        if (roll < noGap)
            return 0;
        if (roll < noGap + smallGap)
            return _random.NextInt(SmallGapMin, SmallGapMax + 1);
        return _random.NextInt(BigGapMin, BigGapMax + 1);
    }

    private static readonly StageProfile NewYork = StageDirector.ProfileFor(StageId.NewYork);

    // ---- boss arenas ----

    /// <summary>Chance an arena building has a small gap before it (if the boss's arena has gaps)</summary>
    public const float ArenaGapChance = 0.15f;

    /// <summary>Chance an arena building is a step up or down from the last</summary>
    public const float ArenaStepChance = 0.2f;

    public const int ArenaMinWidthTiles = 10;
    public const int ArenaMaxWidthTiles = 18;

    /// <summary>Arena roofs stay between these rows (low enough to leave room to fight above)</summary>
    public const int ArenaHighestRow = 9;
    public const int ArenaLowestRow = 12;

    private (int Gap, int Width, int Top) ArenaBuilding(StageProfile profile, int previous)
    {
        bool gaps = Stages.ArenaBoss is BossId boss && Bosses.InfoFor(boss).ArenaGaps;
        // always roll the same numbers, so the rest of the city doesn't shift
        bool gapRoll = _random.Chance(ArenaGapChance);
        bool stepRoll = _random.Chance(ArenaStepChance);
        bool up = _random.Chance(0.5f);
        int width = _random.NextInt(ArenaMinWidthTiles, ArenaMaxWidthTiles + 1);

        int highest = Math.Max(ArenaHighestRow, profile.MinTopRow);
        int lowest = Math.Min(ArenaLowestRow, profile.MaxTopRow);
        if (highest > lowest)
            highest = lowest = Math.Clamp(previous, ArenaHighestRow, ArenaLowestRow);
        int top = Math.Clamp(previous, highest, lowest);
        if (stepRoll && !FlatArena)
            top = Math.Clamp(top + (up ? -1 : 1), highest, lowest);
        int gap = gaps && gapRoll && !FlatArena ? SmallGapMin : 0;
        return (gap, width, top);
    }

    /// <summary>
    /// Throws away the buildings that haven't come on screen yet and makes them again, so a change
    /// to the layout ahead (a boss arena starting right now, from the debug key) shows up at once
    /// </summary>
    /// <summary>While set, a boss arena's roofs don't step up or down (during Doc Ock's launch)</summary>
    internal bool FlatArena { get; set; }

    internal void RebuildAhead()
    {
        double keepTo = ScrollX + World.Width + TileSize;
        while (_buildings.Count > 1 && _buildings[^1].StartColumn * (double)TileSize > keepTo)
            _buildings.RemoveAt(_buildings.Count - 1);
        _nextColumn = _buildings[^1].EndColumn;
        Generate();
    }

    private void AddBuilding()
    {
        int gap, width, top;

        if (_buildings.Count == 0)
        {
            // first roof is long and medium height so you don't die right away
            gap = 0;
            width = 24;
            top = 9;
        }
        else
        {
            // the stage's layout where this building starts (it can be a little ahead of the
            // stage change, since buildings are made ahead of time)
            double meters = MetersAt(_nextColumn * (double)TileSize);
            var profile = Stages?.ProfileAt(meters) ?? NewYork;
            int previous = _buildings[^1].TopRow;

            if (Stages != null && Stages.IsArena(meters))
            {
                // a boss arena: flat, with the odd step up or down and (for most bosses) the odd
                // small gap to hop. Nothing in it but the boss and what he throws
                (gap, width, top) = ArenaBuilding(profile, previous);
            }
            else if (Stages != null && Stages.IsCalm(meters))
            {
                // around a stage change the ground is flat with no gaps, so he can watch the
                // change happen. (always roll the same numbers, so the rest of the city doesn't shift)
                _random.NextFloat();
                gap = 0;
                width = _random.NextInt(MinWidthTiles, MaxWidthTiles + 1);
                top = previous;
            }
            else
            {
                gap = PickGap(profile, meters);
                width = _random.NextInt(profile.MinWidthTiles, profile.MaxWidthTiles + 1);

                // random height but within the stage's step of the last roof. A roof outside the
                // stage's range (just after a stage change) heads back into it a step at a time
                int step = profile.MaxStepRows;
                int lowest = Math.Max(profile.MinTopRow, previous - step);
                int highest = Math.Min(profile.MaxTopRow, previous + step);
                if (lowest > highest)
                    lowest = highest = previous < profile.MinTopRow
                        ? Math.Min(previous + step, profile.MaxTopRow)
                        : Math.Max(previous - step, profile.MinTopRow);
                top = _random.NextInt(lowest, highest + 1);
            }
        }

        var style = (BuildingStyle)_random.NextInt(3);

        // windows are 2x2, placed on a grid (every 4 columns, every 3 rows)
        var windows = new List<WindowSlot>();
        for (int row = top + 2; row + 2 <= Rows; row += 3)
        {
            for (int column = 1; column + 2 <= width - 1; column += 4)
            {
                if (_random.Chance(0.55f))
                    windows.Add(new WindowSlot(column, row));
            }
        }

        int start = _nextColumn + gap;
        _buildings.Add(new Building(start, width, top, style, windows));
        _nextColumn = start + width;
    }
}
