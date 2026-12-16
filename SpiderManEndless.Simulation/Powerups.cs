using System;
using System.Collections.Generic;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation
{
    /// <summary>
    /// The four powerups. Shield is held until something hits him; the other three run on a timer
    /// (<see cref="Powerups.ActiveTime"/>)
    /// </summary>
    public enum PowerUpType
    {
        /// <summary>
        /// Punches through everything: soldiers, pylons, bombs, even bullets get smashed before they
        /// reach him, and the task force throws a barrage at him to plow through (falling and walls still kill)
        /// </summary>
        WebFists,
        /// <summary>Takes one hit for him, then breaks</summary>
        Shield,
        /// <summary>The attack button shoots a web instead of punching, taking soldiers (and bosses) down from range</summary>
        WebShooters,
        /// <summary>Pulls in any Spider-Essence nearby</summary>
        Magnet,
    }

    /// <summary>A powerup floating in the city waiting to be grabbed (track space, like the orbs)</summary>
    /// <param name="Id">Counts up from 0, so the view can tell them apart</param>
    public readonly record struct PowerupPickup(double X, float Y, PowerUpType Type, int Id);

    /// <summary>A web fired by the Web Shooters (track space)</summary>
    public sealed class WebShot
    {
        internal WebShot(double x, float y, float vx, float vy)
        {
            X = x;
            Y = y;
            VelocityX = vx;
            VelocityY = vy;
        }

        public double X { get; internal set; }
        public float Y { get; internal set; }

        /// <summary>Velocity relative to the screen (units/sec): always straight ahead</summary>
        public float VelocityX { get; internal set; }
        public float VelocityY { get; internal set; }

        /// <summary>Seconds since it was fired</summary>
        public float Age { get; internal set; }
    }

    /// <summary>
    /// Powerups: spawns the pickups ahead of him, picks them up when he touches one, and runs
    /// whichever one is on.
    /// </summary>
    /// <remarks>
    /// Works like <see cref="EssenceField"/>: it only changes in <see cref="Update"/> (once a tick,
    /// after everything else has moved) and has its own seeded RNG, so adding powerups didn't change
    /// what city, orbs or soldiers a seed makes.
    /// <para>What each one does, and where:</para>
    /// <list type="bullet">
    /// <item>Web Fists: keeps <see cref="HazardField.IsInvulnerable"/> on, calls
    /// <see cref="HazardField.Smash"/> every tick (breaks anything in reach) and turns on
    /// <see cref="HazardField.Barrage"/> (lots more spawns).</item>
    /// <item>Shield: <see cref="HazardField"/> asks <see cref="TryBlockHit"/> before ending the run.</item>
    /// <item>Web Shooters: <see cref="GameSession"/> keeps the attack press from the runner and
    /// hands it here instead. The webs live here; a hit calls <see cref="HazardField.WebHit"/>
    /// (or <see cref="BossFight.WebHit"/>).</item>
    /// <item>Magnet: sets <see cref="EssenceField.MagnetRadius"/>, which pulls orbs in.</item>
    /// </list>
    /// </remarks>
    public sealed class Powerups
    {
        // ---- spawning ----

        /// <summary>Chance each stretch of <see cref="SlotMeters"/> gets a powerup</summary>
        public const float SpawnChance = 0.45f;

        /// <summary>How long Web Fists, Web Shooters and the Magnet last, in seconds</summary>
        public const float ActiveTime = 7f;

        /// <summary>
        /// Seconds he stays invulnerable after the shield breaks or the Web Fists run out, so he
        /// doesn't get hit by whatever he's in the middle of
        /// </summary>
        public const float GracePeriod = 1f;

        /// <summary>The city is split into stretches this long; each rolls <see cref="SpawnChance"/></summary>
        public const double SlotMeters = 120;

        /// <summary>None before this far into a run (same as the hazards' quiet start)</summary>
        public const double FirstMeters = HazardField.GraceMeters;

        /// <summary>Chance one goes just above a roof (grab it running) instead of up in the air (jump or swing for it)</summary>
        public const float RoofChance = 0.5f;

        /// <summary>Middle of a roof one, above the roof</summary>
        public const float AboveRoof = 42f;

        // a floating one sits this far above the tallest roof nearby
        public const float MinAirAboveRoof = 110f;
        public const float MaxAirAboveRoof = 170f;

        /// <summary>Highest one can be placed (keeps it on screen)</summary>
        public const float MinY = 50f;

        /// <summary>Pickup radius around his body (like the orbs', a bit bigger since it's a bigger icon)</summary>
        public const float PickupRadius = 26f;

        /// <summary>
        /// Highest above a roof one can float and still be grabbed with a plain jump from it (a
        /// full jump puts his hands about 196 up, plus the pickup radius; kept a bit under that)
        /// </summary>
        public const float JumpReach = 190f;

        /// <summary>Room a pickup keeps from anything solid (its icon, plus a little)</summary>
        public const float Clearance = 22f;

        /// <summary>A roof one stays at least this far in from either edge of its building</summary>
        public const float RoofEdgeInset = 2 * RooftopTrack.TileSize + PickupRadius;

        // drop pickups once they're this far off the left side
        private const double DiscardMargin = 200;

        // ---- magnet ----

        /// <summary>Orbs this close to his chest get pulled in</summary>
        public const float MagnetRadius = 260f;

        // ---- web shooters ----

        /// <summary>Least time between webs (mashing the button can't go faster than this)</summary>
        public const float WebCooldown = 0.16f;

        /// <summary>
        /// The web leaves his hand this long after the press, when the shooting animation thrusts
        /// his arm out (see the "Web Shoot" frames in WorldView)
        /// </summary>
        public const float WebReleaseSeconds = 0.04f;

        /// <summary>How long the shooting animation plays</summary>
        public const float WebShootAnimSeconds = 0.22f;

        /// <summary>How fast a web flies (relative to the screen)</summary>
        public const float WebSpeed = 1150f;

        /// <summary>
        /// A soldier this close ahead of him (body to body) is too close to web: the attack press
        /// throws his normal punch or kick instead, so the Web Shooters never leave him swinging at
        /// air with a soldier in his face (the web used to take a moment to leave his hand, and up
        /// close that moment got him tackled)
        /// </summary>
        public const float PointBlank = 95f;

        /// <summary>A web hits a soldier when it gets this close to his body</summary>
        public const float WebHitRadius = 14f;

        /// <summary>A web that hasn't hit anything is gone after this long</summary>
        public const float WebMaxSeconds = 1.2f;

        /// <summary>Where the web leaves his hand (in the last "Web Shoot" frame), from his feet</summary>
        public const float WebHandX = 31f, WebHandY = -46f;

        private readonly DeterministicRandom _random;
        private readonly List<PowerupPickup> _pickups = new();
        private readonly List<WebShot> _webs = new();
        private double _nextSlotX = double.NaN;
        private int _spawned;
        private bool _webPending;

        // last tick's runner position so fast swings don't skip over a pickup
        private bool _hasLast;
        private double _lastRunnerX;
        private float _lastFeetY;

        // where the shield took a hit this tick (the event goes out in Update)
        private (double X, float Y)? _shieldBrokeAt;

        public Powerups(DeterministicRandom random)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
        }

        /// <summary>Powerups out in the city that haven't been grabbed</summary>
        public IReadOnlyList<PowerupPickup> Pickups => _pickups;

        /// <summary>Webs in the air from the Web Shooters</summary>
        public IReadOnlyList<WebShot> Webs => _webs;

        /// <summary>The timed powerup that's on (Web Fists, Web Shooters or Magnet), or null</summary>
        public PowerUpType? Active { get; private set; }

        /// <summary>Seconds left on <see cref="Active"/></summary>
        public float SecondsLeft { get; private set; }

        /// <summary>How much of <see cref="Active"/> is left, 1 (just grabbed) to 0</summary>
        public float FractionLeft => Active == null ? 0 : SecondsLeft / ActiveTime;

        /// <summary>
        /// Seconds since he last pressed attack with the Web Shooters on (for the shooting
        /// animation), or -1 if he hasn't
        /// </summary>
        public float ShootSeconds { get; private set; } = -1;

        /// <summary>True while the web-shooting animation should play</summary>
        public bool IsShooting => ShootSeconds >= 0 && ShootSeconds < WebShootAnimSeconds;

        /// <summary>
        /// True if a soldier is right in front of him (see <see cref="PointBlank"/>): with the Web
        /// Shooters on, an attack press then punches instead of shooting
        /// </summary>
        public static bool SoldierPointBlank(World world)
        {
            double x = world.Track.RunnerTrackX;
            float feet = world.Runner.FeetY;
            foreach (var enemy in world.Hazards.Enemies)
            {
                if (enemy.IsKnocked)
                    continue;
                double ahead = enemy.X - x;
                // level with him (their bodies overlap up and down)
                bool level = enemy.Y - Enemy.BodyHeight < feet && feet - Runner.HandHeight - 10 < enemy.Y;
                if (level && ahead > -Enemy.BodyHalfWidth && ahead < PointBlank)
                    return true;
            }
            return false;
        }

        /// <summary>True while he has a shield that'll take the next hit</summary>
        public bool HasShield { get; private set; }

        /// <summary>True if this powerup is on right now</summary>
        public bool IsOn(PowerUpType type) => type == PowerUpType.Shield ? HasShield : Active == type;

        /// <summary>
        /// Spawns new pickups, grabs any he touches, and runs whichever powerup is on. Call once a
        /// tick after the hazards, the boss and the essence have moved.
        /// </summary>
        /// <param name="attackPressed">True if attack was pressed this tick and he's free to act
        /// (with the Web Shooters on, that's a web instead of a punch)</param>
        public void Update(World world, EventQueue<GameEvent> events, long tick, float dt, bool attackPressed = false)
        {
            var track = world.Track;
            var runner = world.Runner;
            var hazards = world.Hazards;
            bool alive = runner.State != RunnerState.Dead;

            if (_shieldBrokeAt is var (bx, by))
            {
                _shieldBrokeAt = null;
                events.Raise(new ShieldBroken(tick, bx, by));
            }

            Generate(track, world.Stages);
            if (!alive)
            {
                // the run's over: everything he had is gone (a continue starts him with nothing)
                EndAll();
                world.Essence.MagnetRadius = 0;
                hazards.Barrage = false;
                Discard(track);
                return;
            }

            if (world.PlayerInControl)
                Collect(track, runner, hazards, events, tick);

            if (Active is PowerUpType type)
            {
                SecondsLeft -= dt;
                if (SecondsLeft <= 0)
                    End(type, hazards, events, tick);
                else
                    Run(type, world, events, tick, dt, attackPressed);
            }
            // the shooters ran out (or got swapped) mid-shot: let the animation finish and stop.
            // Before, ShootSeconds stopped counting the moment they ended, so IsShooting stayed
            // true and he was frozen in the web-shooting pose for the rest of the run
            if (Active != PowerUpType.WebShooters && ShootSeconds >= 0)
                WindDownShooting(world, events, tick, dt);
            KeepReachable(world);
            // the task force throws everything at him while he has the fists on
            hazards.Barrage = Active == PowerUpType.WebFists;
            // the magnet pulls while it's on (the essence does the pulling, see EssenceField)
            world.Essence.MagnetRadius = Active == PowerUpType.Magnet ? MagnetRadius : 0;
            UpdateWebs(world, events, tick, dt);
            Discard(track);
        }

        // ---- spawning ----

        private void Generate(RooftopTrack track, StageDirector stages)
        {
            if (double.IsNaN(_nextSlotX))
                _nextSlotX = track.RunnerTrackX + SlotMeters * RooftopTrack.UnitsPerMeter;

            // wait until the buildings under it have been made
            double coveredTo = track.Buildings[^1].EndColumn * (double)RooftopTrack.TileSize;
            double slot = SlotMeters * RooftopTrack.UnitsPerMeter;
            while (_nextSlotX + 200 < coveredTo)
            {
                // one roll per slot, every slot, so the pattern doesn't depend on where they can go
                double x = _nextSlotX + _random.NextFloat(0, (float)slot * 0.8f);
                bool spawn = _random.Chance(SpawnChance);
                var type = (PowerUpType)_random.NextInt(0, 4);
                bool onRoof = _random.Chance(RoofChance);
                float air = _random.NextFloat(MinAirAboveRoof, MaxAirAboveRoof);
                _nextSlotX += slot;

                double meters = track.MetersAt(x);
                if (!spawn || meters < FirstMeters)
                    continue;
                // not near a stage change; boss arenas and fights do get them (the fights need the help)
                if (stages != null && stages.IsCalm(meters))
                    continue;

                float y;
                if (onRoof && BuildingAt(track, x) is Building building)
                {
                    // kept in from the roof's edges, so it never sits against the wall of a taller
                    // building next door (where running into it means hitting the wall)
                    double left = building.StartColumn * (double)RooftopTrack.TileSize + RoofEdgeInset;
                    double right = building.EndColumn * (double)RooftopTrack.TileSize - RoofEdgeInset;
                    x = left <= right
                        ? Math.Clamp(x, left, right)
                        : (building.StartColumn + building.EndColumn) * (double)RooftopTrack.TileSize / 2;
                    y = building.TopRow * RooftopTrack.TileSize - AboveRoof;
                }
                else
                    y = AirY(track, x, air);
                _pickups.Add(new PowerupPickup(x, y, type, _spawned++));
            }
        }

        /// <summary>The building under a track x, or null over a gap</summary>
        private static Building BuildingAt(RooftopTrack track, double x)
        {
            foreach (var building in track.Buildings)
            {
                if (x >= building.StartColumn * (double)RooftopTrack.TileSize && x < building.EndColumn * (double)RooftopTrack.TileSize)
                    return building;
            }
            return null;
        }

        /// <summary>
        /// Height for one up in the air: clear of every roof around it, but never higher than a
        /// plain jump from the lowest roof he could be coming from reaches (so swinging isn't the
        /// only way to get it, and it can't end up out of reach entirely)
        /// </summary>
        private static float AirY(RooftopTrack track, double x, float air)
        {
            float highest = HighestRoof(track, x - 150, x + 150);
            float y = highest - air;
            if (LowestRoof(track, x - 250, x + 50) is float lowest)
                y = MathF.Max(y, lowest - JumpReach);
            // never down in (or brushing) a roof
            y = MathF.Min(y, highest - Clearance - 16);
            return MathF.Max(MinY, y);
        }

        /// <summary>Y of the lowest roof in a range (largest y), or null if it's all gap</summary>
        private static float? LowestRoof(RooftopTrack track, double from, double to)
        {
            float? lowest = null;
            for (double x = from; x <= to; x += RooftopTrack.TileSize / 2)
            {
                if (track.RoofAt(x) is float roof && (lowest is null || roof > lowest.Value))
                    lowest = roof;
            }
            return lowest;
        }

        // ---- keeping them reachable ----

        /// <summary>
        /// Hazards spawn after the pickups do (just off the right edge), so one can land right on
        /// top of a pickup: a pylon standing over it, a train or a floating bar through it. Every
        /// tick, any pickup still ahead of him that's inside something solid gets nudged to the
        /// nearest side of it he can get to (over the pylon, above the train, above or below the
        /// bar), and never into a roof.
        /// </summary>
        private void KeepReachable(World world)
        {
            var track = world.Track;
            var hazards = world.Hazards;
            double ahead = track.RunnerTrackX + 40;

            for (int i = 0; i < _pickups.Count; i++)
            {
                var pickup = _pickups[i];
                if (pickup.X < ahead)
                    continue;

                float y = pickup.Y;
                // a few passes, in case moving it off one thing puts it into another
                for (int pass = 0; pass < 4; pass++)
                {
                    HitBox? blocking = null;
                    foreach (var box in SolidBoxes(hazards))
                    {
                        if (Touches(box, pickup.X, y))
                        {
                            blocking = box;
                            break;
                        }
                    }
                    if (blocking is not HitBox b)
                        break;

                    float floor = RoofTopNear(track, pickup.X) - Clearance;
                    float up = b.Top - Clearance;
                    float down = b.Bottom + Clearance;
                    bool upOk = up >= MinY;
                    bool downOk = down <= floor;
                    if (upOk && downOk)
                        y = MathF.Abs(up - y) <= MathF.Abs(down - y) ? up : down;
                    else if (upOk)
                        y = up;
                    else if (downOk)
                        y = down;
                    else
                    {
                        y = float.NaN;      // nowhere to put it: drop it rather than leave it stuck
                        break;
                    }
                }

                if (float.IsNaN(y))
                    _pickups.RemoveAt(i--);
                else if (y != pickup.Y)
                    _pickups[i] = pickup with { Y = y };
            }
        }

        /// <summary>Everything solid he can't go through (where it is now, and where a falling one will land)</summary>
        private static IEnumerable<HitBox> SolidBoxes(HazardField hazards)
        {
            foreach (var pylon in hazards.Pylons)
            {
                yield return pylon.Box;
                if (pylon.IsFalling && !pylon.Shatters)
                    yield return HitBox.Standing(pylon.X, pylon.RoofY, Pylon.HalfWidth, pylon.BodyHeight);
            }
            foreach (var aerial in hazards.AerialPylons)
                yield return aerial.Box;
            foreach (var train in hazards.Trains)
                yield return train.Box;
        }

        private static bool Touches(in HitBox box, double x, float y)
            => x + Clearance > box.Left && x - Clearance < box.Right
            && y + Clearance > box.Top && y - Clearance < box.Bottom;

        /// <summary>Top of the tallest roof right around a spot (the bottom of the screen over a gap)</summary>
        private static float RoofTopNear(RooftopTrack track, double x)
        {
            float top = RooftopTrack.Rows * RooftopTrack.TileSize;
            for (double at = x - Clearance; at <= x + Clearance; at += RooftopTrack.TileSize / 2)
            {
                if (track.RoofAt(at) is float roof)
                    top = MathF.Min(top, roof);
            }
            return top;
        }

        /// <summary>Y of the tallest roof in a range (smallest y), or the lowest possible roof if it's all gap</summary>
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

        private void Discard(RooftopTrack track)
        {
            double behind = track.ScrollX - DiscardMargin;
            _pickups.RemoveAll(p => p.X < behind);
        }

        /// <summary>
        /// A continue moves him to a new spot, so forget where he was last tick (otherwise the
        /// pickup box would stretch across the jump)
        /// </summary>
        internal void Resume() => _hasLast = false;

        // ---- picking up ----

        private void Collect(RooftopTrack track, Runner runner, HazardField hazards, EventQueue<GameEvent> events, long tick)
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
            double left = Math.Min(_lastRunnerX, x) - PickupRadius;
            double right = Math.Max(_lastRunnerX, x) + PickupRadius;
            float top = MathF.Min(_lastFeetY, feetY) - Runner.HandHeight - PickupRadius;
            float bottom = MathF.Max(_lastFeetY, feetY) + PickupRadius;

            for (int i = 0; i < _pickups.Count; i++)
            {
                var pickup = _pickups[i];
                if (pickup.X < left || pickup.X > right || pickup.Y < top || pickup.Y > bottom)
                    continue;
                _pickups.RemoveAt(i--);
                Activate(pickup.Type, hazards, events, tick);
                events.Raise(new PowerupCollected(tick, pickup.Type, pickup.X, pickup.Y));
            }

            _lastRunnerX = x;
            _lastFeetY = feetY;
        }

        /// <summary>
        /// Turns a powerup on. A shield just gets added; a timed one replaces whatever timed one
        /// was on (grabbing the same one again starts its timer over)
        /// </summary>
        internal void Activate(PowerUpType type, HazardField hazards, EventQueue<GameEvent> events, long tick)
        {
            if (type == PowerUpType.Shield)
            {
                HasShield = true;
                return;
            }
            if (Active is PowerUpType old && old != type)
            {
                // swapping off the fists: still give him the grace period
                if (old == PowerUpType.WebFists)
                    hazards.GrantInvulnerability(GracePeriod);
                events.Raise(new PowerupEnded(tick, old));
            }
            Active = type;
            SecondsLeft = ActiveTime;
            ShootSeconds = -1;
            _webPending = false;
        }

        // ---- running them ----

        private void Run(PowerUpType type, World world, EventQueue<GameEvent> events, long tick, float dt, bool attackPressed)
        {
            switch (type)
            {
                case PowerUpType.WebFists:
                    // just a little each tick: the hazards count it down, so it runs out on its own
                    // a moment after the fists do
                    world.Hazards.GrantInvulnerability(0.1f);
                    // and anything that gets in reach gets punched to pieces, bullets included
                    if (world.PlayerInControl)
                        world.Hazards.Smash(world.Track, world.Runner, world.Essence, events, tick);
                    break;

                case PowerUpType.WebShooters:
                    UpdateShooting(world, events, tick, dt, attackPressed);
                    break;
            }
        }

        /// <summary>
        /// The Web Shooters: a press starts the shooting animation, and the web leaves his hand when
        /// the arm thrusts out (<see cref="WebReleaseSeconds"/> later)
        /// </summary>
        private void UpdateShooting(World world, EventQueue<GameEvent> events, long tick, float dt, bool attackPressed)
        {
            if (ShootSeconds >= 0)
                ShootSeconds += dt;

            bool ready = ShootSeconds < 0 || ShootSeconds >= WebCooldown;
            if (attackPressed && ready && world.PlayerInControl)
            {
                ShootSeconds = 0;
                _webPending = true;
            }

            if (_webPending && ShootSeconds >= WebReleaseSeconds)
            {
                _webPending = false;
                var web = FireWeb(world.Track, world.Runner);
                events.Raise(new WebShotFired(tick, web.X, web.Y));
            }
        }

        /// <summary>
        /// After the Web Shooters are gone: the shot he'd started still finishes (the web he
        /// already threw still goes), then the pose clears
        /// </summary>
        private void WindDownShooting(World world, EventQueue<GameEvent> events, long tick, float dt)
        {
            ShootSeconds += dt;
            if (_webPending && ShootSeconds >= WebReleaseSeconds)
            {
                _webPending = false;
                var web = FireWeb(world.Track, world.Runner);
                events.Raise(new WebShotFired(tick, web.X, web.Y));
            }
            if (ShootSeconds >= WebShootAnimSeconds)
            {
                ShootSeconds = -1;
                _webPending = false;
            }
        }

        private void End(PowerUpType type, HazardField hazards, EventQueue<GameEvent> events, long tick)
        {
            Active = null;
            SecondsLeft = 0;
            if (type == PowerUpType.WebFists)
                hazards.GrantInvulnerability(GracePeriod);
            events.Raise(new PowerupEnded(tick, type));
        }

        private void EndAll()
        {
            ShootSeconds = -1;
            _webPending = false;
            Active = null;
            SecondsLeft = 0;
            HasShield = false;
            _webs.Clear();
        }

        /// <summary>
        /// Something's about to end the run. If he has a shield it takes the hit instead: it breaks,
        /// he gets <see cref="GracePeriod"/> to get clear, and this returns true (don't end the run)
        /// </summary>
        internal bool TryBlockHit(HazardField hazards, double x, float y)
        {
            if (!HasShield)
                return false;
            HasShield = false;
            hazards.GrantInvulnerability(GracePeriod);
            _shieldBrokeAt = (x, y);
            return true;
        }

        // ---- web shooters ----

        /// <summary>
        /// Shoots a web from his hand, straight ahead. No aiming for him: lining it up is up to
        /// the player (jump or swing to get level with what you want to hit)
        /// </summary>
        private WebShot FireWeb(RooftopTrack track, Runner runner)
        {
            double x = track.RunnerTrackX + WebHandX;
            float y = runner.FeetY + WebHandY;
            var web = new WebShot(x, y, WebSpeed, 0);
            _webs.Add(web);
            return web;
        }

        private void UpdateWebs(World world, EventQueue<GameEvent> events, long tick, float dt)
        {
            var track = world.Track;
            var hazards = world.Hazards;
            for (int i = 0; i < _webs.Count; i++)
            {
                var web = _webs[i];
                web.Age += dt;

                // velocity is relative to the screen, so the scroll gets added on top
                web.X += (web.VelocityX + track.Speed) * dt;
                web.Y += web.VelocityY * dt;

                // hit the first soldier it touches
                Enemy hit = null;
                foreach (var enemy in hazards.Enemies)
                {
                    // a shielded one is hit on his shield (it's in front of him)
                    var body = enemy.IsShielded ? enemy.ShieldedBody : enemy.Body;
                    if (!enemy.IsKnocked && body.DistanceTo(web.X, web.Y) <= WebHitRadius)
                    {
                        hit = enemy;
                        break;
                    }
                }
                if (hit != null)
                {
                    _webs.RemoveAt(i--);
                    // (a riot shield stops it: HazardField raises the block)
                    if (hazards.WebHit(hit, events, tick))
                        events.Raise(new WebShotHit(tick, web.X, web.Y));
                    continue;
                }

                // the boss: lands like a punch when he's open, bounces off when he isn't
                if (world.Boss != null && world.Boss.WebHit(track, world.Runner, hazards, world.Essence, events, tick,
                        web.X, web.Y, WebHitRadius))
                {
                    _webs.RemoveAt(i--);
                    events.Raise(new WebShotHit(tick, web.X, web.Y));
                    continue;
                }

                double onScreen = web.X - track.ScrollX;
                if (web.Age >= WebMaxSeconds || onScreen > World.Width + 40 || onScreen < -40 || web.Y < -40 || web.Y > World.Height + 40)
                    _webs.RemoveAt(i--);
            }
        }
    }

    // ---- events ----

    /// <summary>He grabbed a powerup (where it was, so the view can burst there)</summary>
    public sealed record PowerupCollected(long Tick, PowerUpType Type, double X, float Y) : GameEvent(Tick);

    /// <summary>A timed powerup ran out (or got replaced by a different one)</summary>
    public sealed record PowerupEnded(long Tick, PowerUpType Type) : GameEvent(Tick);

    /// <summary>His shield took a hit for him and broke (where the hit came from)</summary>
    public sealed record ShieldBroken(long Tick, double X, float Y) : GameEvent(Tick);

    /// <summary>The Web Shooters fired a web (from his hand)</summary>
    public sealed record WebShotFired(long Tick, double X, float Y) : GameEvent(Tick);

    /// <summary>A web from the Web Shooters hit a soldier or the boss</summary>
    public sealed record WebShotHit(long Tick, double X, float Y) : GameEvent(Tick);
}

namespace SpiderManEndless.Simulation
{
    /// <summary>What the Web Fists smashed</summary>
    public enum SmashKind { Bullet, Pylon, AerialPylon, Pumpkin, BossShot }

    /// <summary>The Web Fists punched something to pieces (not a soldier: those raise <see cref="EnemyDefeated"/>)</summary>
    public sealed record FistsSmashed(long Tick, SmashKind Kind, double X, float Y) : GameEvent(Tick);
}
