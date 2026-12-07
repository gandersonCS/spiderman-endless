using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// A single Spider-Essence orb in track space (X = distance along the track, Y = from the top
/// of the screen)
/// </summary>
/// <param name="Pack">Index of the pack it came from (starts at 0)</param>
public readonly record struct EssenceOrb(double X, float Y, int Pack);

/// <summary>
/// Spider-Essence from a beaten soldier (or a close call) flying to Spider-Man on its own.
/// Track space, like the orbs.
/// </summary>
public sealed class HomingEssence
{
    internal HomingEssence(double x, float y, float vx, float vy, int pack)
    {
        X = x;
        Y = y;
        VelocityX = vx;
        VelocityY = vy;
        Pack = pack;
    }

    public double X { get; internal set; }
    public float Y { get; internal set; }

    /// <summary>Velocity relative to the screen (units/sec), so the view can stretch it into a streak</summary>
    public float VelocityX { get; internal set; }
    public float VelocityY { get; internal set; }

    /// <summary>Seconds since it burst out</summary>
    public float Age { get; internal set; }

    /// <summary>Which burst it's from (negative, so it never matches an orb pack)</summary>
    public int Pack { get; }
}

/// <summary>
/// How a pack of orbs is arranged
/// </summary>
public enum EssencePackShape { Line, Circle }

/// <summary>
/// Spider-Essence (the currency). Spawns in packs of 3-7 orbs, either in a line or a small circle,
/// ahead of the runner. A pack either sits on a roof or floats in the air where you can jump or
/// swing through it.
/// </summary>
/// <remarks>
/// Works like <see cref="RooftopTrack"/>: it only changes in <see cref="Update"/> (once a tick,
/// after the runner moves) and has its own seeded RNG. I gave it a separate RNG so adding orbs
/// didn't change what city a seed generates. Collected orbs get removed and fire an
/// <see cref="EssenceCollected"/> event so the view/audio can react.
/// </remarks>
public sealed class EssenceField
{
    public const int MinPackSize = 3;
    /// <summary>Biggest pack at the start of a run...</summary>
    public const int EasyMaxPackSize = 7;
    /// <summary>...and at full difficulty (packs get bigger and closer together further into a run)</summary>
    public const int MaxPackSize = 10;

    /// <summary>Spacing between packs is multiplied by this at full difficulty</summary>
    public const float HardSpacingScale = 0.7f;

    /// <summary>Track x where the first pack can show up (just past the right edge of the screen)</summary>
    public const double FirstPackX = 900;

    // spacing between packs in world units
    public const float MinPackSpacing = 450f;
    public const float MaxPackSpacing = 950f;

    /// <summary>Chance a pack tries to go on a roof (if there's no long enough flat roof it floats instead)</summary>
    public const float RoofChance = 0.5f;

    /// <summary>Chance of a circle instead of a line</summary>
    public const float CircleChance = 0.45f;

    // layout sizes (world units)
    public const float LineSpacing = 34f;
    public const float CircleSpacing = 28f;
    public const float MinCircleRadius = 24f;

    /// <summary>Height of a line of orbs above the roof - low enough to grab while running</summary>
    public const float LineAboveRoof = 30f;

    /// <summary>
    /// Height of a circle's center above the roof. Bottom orbs you can run through, top ones you
    /// have to jump for
    /// </summary>
    public const float CircleAboveRoof = 75f;

    // floating packs sit this far above the tallest nearby roof so a jump or swing can reach them
    public const float MinAirAboveRoof = 100f;
    public const float MaxAirAboveRoof = 175f;

    /// <summary>Max slope for a floating line of orbs</summary>
    public const float MaxAirSlope = 0.35f;

    /// <summary>Highest an orb can be placed (keeps them on screen)</summary>
    public const float MinOrbY = 40f;

    /// <summary>Pickup radius around Spider-Man's body (feet to hands)</summary>
    public const float CollectRadius = 24f;

    // drop orbs once they're this far off the left side
    private const double DiscardMargin = 200;

    private static readonly double MaxPackLength = (MaxPackSize - 1) * LineSpacing;

    // homing essence: bursts out, then curves in to him faster and faster
    public const float HomingBurstMinSpeed = 160f;
    public const float HomingBurstMaxSpeed = 320f;
    public const float HomingTopSpeed = 1500f;
    /// <summary>How long it takes to get up to top speed</summary>
    public const float HomingRampSeconds = 0.45f;
    /// <summary>How quickly it turns toward him (higher = tighter)</summary>
    public const float HomingSteer = 9f;
    /// <summary>Picked up once it's this close to his chest</summary>
    public const float HomingCollectRadius = 22f;
    /// <summary>Picked up anyway after this long, so none get lost</summary>
    public const float HomingMaxSeconds = 1.4f;

    private readonly DeterministicRandom _random;
    private readonly List<EssenceOrb> _orbs = new();
    private readonly List<HomingEssence> _homing = new();
    private int _burstCount;
    private double _nextPackX = FirstPackX;
    private int _packCount;

    // last tick's runner position so fast swings don't skip over orbs
    private bool _hasLast;
    private double _lastRunnerX;
    private float _lastFeetY;

    public EssenceField(DeterministicRandom random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    /// <summary>Orbs that haven't been picked up yet</summary>
    public IReadOnlyList<EssenceOrb> Orbs => _orbs;

    /// <summary>Essence flying to him (from beaten soldiers and close calls)</summary>
    public IReadOnlyList<HomingEssence> Homing => _homing;

    /// <summary>Orbs collected this run</summary>
    public int CollectedThisRun { get; private set; }

    /// <summary>Number of packs spawned so far</summary>
    public int PackCount => _packCount;

    /// <summary>
    /// Spawns new packs, picks up any the runner touches, and cleans up old ones. Call once per
    /// tick after the runner updates.
    /// </summary>
    /// <param name="sweepUp">
    /// During a transition cutscene: every orb he passes is his, however high or low it is (the
    /// Spider-Man you see then is acted out, not where he really is, so whether an orb counted
    /// would look random)
    /// </param>
    public void Update(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, float dt = 1f / 60f,
        bool sweepUp = false)
    {
        Generate(track);
        if (runner.State != RunnerState.Dead && MagnetRadius > 0)
            PullIn(track, runner);
        if (runner.State != RunnerState.Dead)
            Collect(track, runner, events, tick, sweepUp);
        UpdateHoming(track, runner, events, tick, dt);
        UpdatePayout(track, runner, events, tick, dt);
        Discard(track);
    }

    // ---- a reward paid out (a beaten boss): counted in a bit at a time, like a dial going up ----

    /// <summary>The <see cref="EssenceCollected.Pack"/> of essence paid out as a reward</summary>
    public const int PayoutPack = int.MinValue;

    /// <summary>How long a reward takes to count in (at most: a small one's quicker)</summary>
    public const float PayoutSeconds = 2.2f;

    /// <summary>The slowest a reward counts in, units a second</summary>
    public const float PayoutMinRate = 40f;

    private int _payoutLeft;
    private float _payoutDelay, _payoutRate, _payoutCarry;

    /// <summary>Essence still to be counted in from a reward</summary>
    public int PayoutLeft => _payoutLeft;

    /// <summary>
    /// Pays him a reward: after <paramref name="delay"/> seconds it counts into his essence a few
    /// at a time (an <see cref="EssenceCollected"/> with <see cref="PayoutPack"/> each tick it goes
    /// up), over about <see cref="PayoutSeconds"/>
    /// </summary>
    internal void StartPayout(int amount, float delay)
    {
        if (amount <= 0)
            return;
        _payoutLeft += amount;
        _payoutDelay = delay;
        _payoutRate = MathF.Max(PayoutMinRate, _payoutLeft / PayoutSeconds);
    }

    private void UpdatePayout(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, float dt)
    {
        if (_payoutLeft <= 0)
            return;
        int amount;
        if (runner.State == RunnerState.Dead)
            amount = _payoutLeft;           // the run's over: all of it, so it's saved with the run
        else
        {
            if (_payoutDelay > 0)
            {
                _payoutDelay -= dt;
                return;
            }
            _payoutCarry += _payoutRate * dt;
            amount = Math.Min(_payoutLeft, (int)_payoutCarry);
            _payoutCarry -= amount;
        }
        if (amount <= 0)
            return;
        _payoutLeft -= amount;
        CollectedThisRun += amount;
        events.Raise(new EssenceCollected(tick, track.RunnerTrackX + TargetShiftX, runner.FeetY - Runner.HandHeight / 2,
            CollectedThisRun, PayoutPack));
    }

    /// <summary>
    /// Bursts <paramref name="count"/> essence out of a spot (a beaten soldier, a close call).
    /// It flies out in all directions, then homes in on him and counts when it gets there.
    /// </summary>
    /// <param name="random">Randomness for the burst directions (the caller's, so this field's own
    /// sequence - and so the orb layout - doesn't depend on how many soldiers got beaten)</param>
    public void SpawnBurst(double x, float y, int count, DeterministicRandom random)
    {
        int pack = -1 - _burstCount++;
        for (int i = 0; i < count; i++)
        {
            float angle = (i + random.NextFloat(-0.35f, 0.35f)) * 2 * MathF.PI / count;
            float speed = random.NextFloat(HomingBurstMinSpeed, HomingBurstMaxSpeed);
            _homing.Add(new HomingEssence(x, y, MathF.Cos(angle) * speed, MathF.Sin(angle) * speed, pack));
        }
    }

    private void UpdateHoming(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, float dt)
    {
        if (_homing.Count == 0)
            return;

        double targetX = track.RunnerTrackX + TargetShiftX;
        float targetY = runner.FeetY - Runner.HandHeight / 2;
        bool dead = runner.State == RunnerState.Dead;

        for (int i = 0; i < _homing.Count; i++)
        {
            var spark = _homing[i];
            spark.Age += dt;

            float dx = (float)(targetX - spark.X), dy = targetY - spark.Y;
            float distance = MathF.Sqrt(dx * dx + dy * dy);

            // the run's over (so it gets saved with the run), it's reached him, or it's taken too long
            if (dead || distance <= HomingCollectRadius || spark.Age >= HomingMaxSeconds)
            {
                _homing.RemoveAt(i--);
                CollectedThisRun++;
                events.Raise(new EssenceCollected(tick, spark.X, spark.Y, CollectedThisRun, spark.Pack));
                continue;
            }

            // steer toward him, faster the longer it's been flying. velocity is relative to the
            // screen (he never moves on screen), so the scroll gets added on top
            float speed = HomingTopSpeed * MathF.Min(1f, spark.Age / HomingRampSeconds);
            float wantX = dx / distance * speed, wantY = dy / distance * speed;
            float steer = 1f - MathF.Exp(-HomingSteer * dt);
            spark.VelocityX += (wantX - spark.VelocityX) * steer;
            spark.VelocityY += (wantY - spark.VelocityY) * steer;

            spark.X += (spark.VelocityX + track.Speed) * dt;
            spark.Y += spark.VelocityY * dt;
        }
    }

    // ---- the Magnet powerup ----

    /// <summary>
    /// While the Magnet powerup is on, orbs this close to his chest fly to him on their own (0 = off).
    /// Set by <see cref="Powerups"/>
    /// </summary>
    public float MagnetRadius { get; internal set; }

    /// <summary>
    /// Turns every orb on screen within <see cref="MagnetRadius"/> into homing essence, so it flies
    /// to him (and counts when it gets there, like essence from a beaten soldier)
    /// </summary>
    private void PullIn(RooftopTrack track, Runner runner)
    {
        double chestX = track.RunnerTrackX + TargetShiftX;
        float chestY = runner.FeetY - Runner.HandHeight / 2;
        double screenRight = track.ScrollX + World.Width;
        float reach = MagnetRadius * MagnetRadius;
        for (int i = _orbs.Count - 1; i >= 0; i--)
        {
            var orb = _orbs[i];
            if (orb.X > screenRight)
                continue;
            float dx = (float)(chestX - orb.X), dy = chestY - orb.Y;
            float distanceSquared = dx * dx + dy * dy;
            if (distanceSquared > reach)
                continue;
            _orbs.RemoveAt(i);
            // start it drifting toward him; the homing does the rest
            float distance = MathF.Max(1f, MathF.Sqrt(distanceSquared));
            _homing.Add(new HomingEssence(orb.X, orb.Y, dx / distance * HomingBurstMinSpeed,
                dy / distance * HomingBurstMinSpeed, orb.Pack));
        }
    }

    /// <summary>
    /// A continue moves the runner to a new spot, so forget where he was last tick. Otherwise the
    /// pickup box would stretch across the jump and grab orbs he never went near.
    /// </summary>
    internal void Resume() => _hasLast = false;

    /// <summary>Puts an orb in the world (for tests)</summary>
    internal void Add(EssenceOrb orb) => _orbs.Add(orb);

    /// <summary>
    /// How far right of his usual spot Spider-Man is on screen (in a boss's finisher he's leapt up
    /// to the boss), so the essence flies to where he actually is
    /// </summary>
    internal float TargetShiftX { get; set; }

    /// <summary>
    /// Moves any orbs ahead of <paramref name="fromX"/> that are within <paramref name="halfHeight"/>
    /// of a beam's line out to just above or below it, so the trail goes around it
    /// </summary>
    /// <summary>How far orbs stay from an obstacle's edge (grabbing one never means touching it)</summary>
    public const float ObstacleClearance = CollectRadius + 10f;

    /// <summary>Orbs this far either side of an obstacle ease up too, so a line arcs over it smoothly</summary>
    public const float ObstacleShoulder = 70f;

    /// <summary>
    /// Moves orbs off an obstacle so following a trail never leads into it: over the top of it (a
    /// line of orbs along the roof turns into an arc that shows where to jump), or, for something
    /// floating with room under it, under it if they were on the lower half. An orb with nowhere
    /// to go is dropped
    /// </summary>
    internal void KeepClearOf(in HitBox box, float roofY, bool canGoUnder)
    {
        float m = ObstacleClearance;
        float above = box.Top - m, below = box.Bottom + m;
        bool roomUnder = canGoUnder && below <= roofY - LineAboveRoof * 0.5f;
        float middle = (box.Top + box.Bottom) / 2;
        for (int i = _orbs.Count - 1; i >= 0; i--)
        {
            var orb = _orbs[i];
            if (orb.X < box.Left - m - ObstacleShoulder || orb.X > box.Right + m + ObstacleShoulder)
                continue;
            bool inside = orb.X >= box.Left - m && orb.X <= box.Right + m && orb.Y >= above && orb.Y <= below;
            if (roomUnder && orb.Y > middle)
            {
                if (inside)
                    _orbs[i] = orb with { Y = below };
                continue;
            }

            // over the top: fully over it, easing back down either side
            double edge = orb.X < box.Left - m ? box.Left - m - orb.X : orb.X > box.Right + m ? orb.X - (box.Right + m) : 0;
            float weight = 1f - (float)(edge / ObstacleShoulder);
            if (orb.Y <= above || weight <= 0 || (!inside && edge == 0))
                continue;
            if (edge > 0 && orb.Y < box.Top - m * 0.3f)
                continue;      // already up high beside it: leave it
            float y = orb.Y + (above - orb.Y) * weight;
            if (y < MinOrbY)
                _orbs.RemoveAt(i);
            else
                _orbs[i] = orb with { Y = y };
        }
    }

    internal void BendAround(float y, float halfHeight, double fromX)
    {
        for (int i = 0; i < _orbs.Count; i++)
        {
            var orb = _orbs[i];
            if (orb.X < fromX || MathF.Abs(orb.Y - y) >= halfHeight)
                continue;
            float moved = orb.Y < y ? y - halfHeight : y + halfHeight;
            _orbs[i] = orb with { Y = moved };
        }
    }

    private void Generate(RooftopTrack track)
    {
        // wait until the buildings under the whole pack have been generated
        double coveredTo = track.Buildings[^1].EndColumn * (double)RooftopTrack.TileSize;
        while (_nextPackX + MaxPackLength < coveredTo)
            AddPack(track);
    }

    private void AddPack(RooftopTrack track)
    {
        // further along = bigger packs, closer together
        float d = HazardField.DifficultyAt(_nextPackX / RooftopTrack.UnitsPerMeter);
        int maxSize = (int)MathF.Round(EasyMaxPackSize + (MaxPackSize - EasyMaxPackSize) * d);
        int count = _random.NextInt(MinPackSize, maxSize + 1);
        var shape = _random.Chance(CircleChance) ? EssencePackShape.Circle : EssencePackShape.Line;

        // circle just big enough that the orbs don't overlap
        float radius = MathF.Max(MinCircleRadius, count * CircleSpacing / (2 * MathF.PI));
        double start = _nextPackX;
        double length = shape == EssencePackShape.Line ? (count - 1) * LineSpacing : 2 * radius;
        double end = start + length;

        bool wantsRoof = _random.Chance(RoofChance);
        float airAbove = _random.NextFloat(MinAirAboveRoof, MaxAirAboveRoof);
        float slope = _random.NextFloat(-MaxAirSlope, MaxAirSlope);

        int pack = _packCount++;
        if (wantsRoof && FlatRoof(track, start - CollectRadius, end + CollectRadius) is float roof)
        {
            // on the roof
            if (shape == EssencePackShape.Line)
                AddLine(pack, count, start, roof - LineAboveRoof, 0);
            else
                AddCircle(pack, count, start + radius, roof - CircleAboveRoof, radius);
        }
        else
        {
            // in the air, above the tallest roof nearby (could be over a gap)
            float highestRoof = HighestRoof(track, start - 200, end);
            float centerY = highestRoof - airAbove;

            if (shape == EssencePackShape.Line)
            {
                float halfRise = MathF.Abs(slope) * (float)length / 2;
                centerY = MathF.Max(centerY, MinOrbY + halfRise);
                AddLine(pack, count, start, centerY - slope * (float)length / 2, slope);
            }
            else
            {
                centerY = MathF.Max(centerY, MinOrbY + radius);
                AddCircle(pack, count, start + radius, centerY, radius);
            }
        }

        float spacingScale = 1f + (HardSpacingScale - 1f) * d;
        _nextPackX = end + _random.NextFloat(MinPackSpacing, MaxPackSpacing) * spacingScale;
    }

    private void AddLine(int pack, int count, double startX, float startY, float slope)
    {
        for (int i = 0; i < count; i++)
        {
            float along = i * LineSpacing;
            _orbs.Add(new EssenceOrb(startX + along, startY + slope * along, pack));
        }
    }

    private void AddCircle(int pack, int count, double centerX, float centerY, float radius)
    {
        // start at the top, go around
        for (int i = 0; i < count; i++)
        {
            float angle = -MathF.PI / 2 + i * 2 * MathF.PI / count;
            _orbs.Add(new EssenceOrb(centerX + radius * MathF.Cos(angle), centerY + radius * MathF.Sin(angle), pack));
        }
    }

    /// <summary>
    /// Returns the roof y if a single flat roof covers the whole range (no gaps or steps), else null
    /// </summary>
    private static float? FlatRoof(RooftopTrack track, double from, double to)
    {
        float? first = track.RoofAt(from);
        if (first is null)
            return null;

        for (double x = from; x < to; x += RooftopTrack.TileSize / 2)
        {
            if (track.RoofAt(x) != first)
                return null;
        }
        return track.RoofAt(to) == first ? first : null;
    }

    /// <summary>
    /// Y of the tallest roof in a range (smallest y), or the lowest possible roof if it's all gap
    /// </summary>
    private static float HighestRoof(RooftopTrack track, double from, double to)
    {
        float highest = RooftopTrack.MaxTopRow * RooftopTrack.TileSize;
        for (double x = from; x <= to; x += RooftopTrack.TileSize / 2)
        {
            if (track.RoofAt(x) is float roof)
                highest = MathF.Min(highest, roof);
        }
        return highest;
    }

    private void Collect(RooftopTrack track, Runner runner, EventQueue<GameEvent> events, long tick, bool sweepUp)
    {
        double x = track.RunnerTrackX;
        float feetY = runner.FeetY;
        if (!_hasLast)
        {
            _lastRunnerX = x;
            _lastFeetY = feetY;
            _hasLast = true;
        }

        // box his body swept through since last tick, padded by the pickup radius
        double left = Math.Min(_lastRunnerX, x) - CollectRadius;
        double right = Math.Max(_lastRunnerX, x) + CollectRadius;
        float top = MathF.Min(_lastFeetY, feetY) - Runner.HandHeight - CollectRadius;
        float bottom = MathF.Max(_lastFeetY, feetY) + CollectRadius;
        if (sweepUp)
        {
            top = float.MinValue;
            bottom = float.MaxValue;
        }

        for (int i = 0; i < _orbs.Count; i++)
        {
            var orb = _orbs[i];
            if (orb.X < left || orb.X > right || orb.Y < top || orb.Y > bottom)
                continue;

            _orbs.RemoveAt(i--);
            CollectedThisRun++;
            events.Raise(new EssenceCollected(tick, orb.X, orb.Y, CollectedThisRun, orb.Pack));
        }

        _lastRunnerX = x;
        _lastFeetY = feetY;
    }

    private void Discard(RooftopTrack track)
    {
        double behind = track.ScrollX - DiscardMargin;
        _orbs.RemoveAll(orb => orb.X < behind);
    }
}
