using System;
using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

public enum RunnerState
{
    /// <summary>On a roof, running</summary>
    Running,
    /// <summary>In the air - jumped, ran off a ledge, or let go of a web</summary>
    Airborne,
    /// <summary>Hanging off a web</summary>
    Swinging,
    /// <summary>Game over</summary>
    Dead,
}

/// <summary>
/// Which attack he's doing. Picked when the attack starts, from what he's doing at that moment
/// (one button, his state picks the move). What each one can beat is up to the enemy: a jab can't
/// reach a flyer or get through a riot shield, a dive kick comes down over the shield, a swing
/// kick smashes through anything. See <see cref="HazardField"/>.
/// </summary>
public enum AttackKind
{
    /// <summary>Not attacking</summary>
    None,
    /// <summary>On a roof: jab punch</summary>
    Jab,
    /// <summary>In the air, moving up: upward kick</summary>
    UpwardKick,
    /// <summary>In the air, falling: a dive kick (comes down over riot shields)</summary>
    AirKick,
    /// <summary>
    /// Only from running into a soldier in the air (or just after landing): he uppercuts him
    /// automatically. Not something the attack button does
    /// </summary>
    Uppercut,
    /// <summary>On a web: a swing kick, the strongest attack (reaches furthest, breaks shields)</summary>
    SwingKick,
}

/// <summary>
/// Input for the runner this tick, merged from all players. Jump button: press on a roof to jump,
/// press again in the air (like a double jump) and hold to swing. Attack button (E or left click): attack.
/// </summary>
public readonly record struct RunnerInput(bool JumpPressed, bool JumpDown, bool AttackPressed = false);

/// <summary>
/// Spider-Man in the simulation. We only track him vertically (feet height + state) since he
/// never actually moves sideways - the <see cref="RooftopTrack"/> scrolls under him instead.
/// </summary>
/// <remarks>
/// <para>
/// Controls: press on a roof to jump, hold for a higher jump, release early for a short hop.
/// I added coyote time and a jump buffer so edge jumps don't feel unfair.
/// </para>
/// <para>
/// Pressing the button again while in the air (a second press, like a double jump) and holding it
/// once he starts falling shoots a web at a spot up and ahead of him and he swings from it. The
/// press you jumped with never turns into a swing, so holding jump for a high jump is safe.
/// No fixed anchor points, you can swing from anywhere.
/// </para>
/// <para>
/// The swing is an actual pendulum sim. He keeps whatever speed he came in with, picks up speed
/// at the bottom, and keeps it when he lets go (the city slows back down to cruising speed over
/// time). Because he's fixed on screen, the swing moves the track instead of him. Rope length
/// scales with speed so swings take roughly the same time no matter how fast you're going.
/// Releasing, or swinging up to the same angle you started at, drops you. Hitting a wall or
/// falling in a gap ends the run.
/// </para>
/// <para>
/// Attacking: one button, and what he's doing picks the move. On a roof it's a jab, jumping up it's
/// an upward kick (reaches high, for flyers), coming down it's a dive kick (over shields), and on a
/// web it's a swing kick (reaches furthest, beats everything). Attacks don't change his movement.
/// A jab gets cut off if he leaves the roof, and a kick if he lands. Only the middle of an attack
/// hits (<see cref="IsAttackActive"/>), and an attack that hits nothing leaves him a moment to
/// recover (<see cref="WhiffRecoverySeconds"/>) so mashing the button isn't as good as timing it.
/// Pressing attack near the end of an attack queues the next one (attack buffer).
/// </para>
/// </remarks>
public sealed class Runner
{
    // tuning values (world units / seconds)
    public const float Gravity = 1900f;
    public const float JumpSpeed = 720f;
    /// <summary>How much upward speed you keep if you let go of jump early</summary>
    public const float JumpCut = 0.45f;
    /// <summary>Distance from hands down to feet while hanging on the web</summary>
    public const float HandHeight = 60f;
    /// <summary>How far below a roof he can be and still step up onto it instead of hitting the wall</summary>
    public const float StepTolerance = 28f;
    public const float CoyoteSeconds = 0.09f;
    public const float JumpBufferSeconds = 0.10f;
    // web anchor goes up and ahead of his hands. "ahead" = how far he'd travel in WebAheadSeconds,
    // which keeps swing timing about the same at any speed. bump WebAheadSeconds up for bigger swings.
    // WebAboveRatio = how much higher the anchor is than it is far ahead
    public const float WebAheadSeconds = 0.4f;
    public const float WebAboveRatio = 1.4f;
    public const float MinWebAhead = 120f;

    /// <summary>
    /// Gravity used during the swing. Turning it up makes the pendulum snappier and gives more of a
    /// speed boost at the bottom.
    /// </summary>
    public const float SwingGravity = 1500f;

    /// <summary>Small forward push during the swing so you gain speed over multiple swings</summary>
    public const float SwingDrive = 150f;

    /// <summary>Cap on how much faster than your current speed a swing can launch you</summary>
    public const float MaxEntryBoost = 1.5f;

    /// <summary>
    /// Chained swings can't push him faster than this many times the cruising speed. Without a
    /// cap each swing launched off the last one's speed, so a long chain kept speeding up until
    /// things came across the screen too fast to react to. Raise it for more speed, lower it for
    /// more control
    /// </summary>
    public const float MaxSwingSpeedRatio = 1.2f;

    /// <summary>
    /// The bottom of a swing, where he's moving fastest, can't go faster than this many times the
    /// cruising speed: each swing's pull is turned down to fit (see <see cref="AttachWeb"/>), so a
    /// swing is a quick burst of speed and never a blur
    /// </summary>
    public const float MaxSwingPeakRatio = 1.4f;

    /// <summary>The gentlest a swing's pull gets when it's turned down (it still swings)</summary>
    public const float MinSwingGravity = 350f;

    /// <summary>
    /// A swing's lowest point stays at least this far above the roofs it passes over, so a swing
    /// never drags him into the side of the next building
    /// </summary>
    public const float SwingRoofClearance = 12f;

    /// <summary>
    /// Ledge grab: hitting the side of a roof with his hands still above its edge (his feet up to
    /// this far below the top) pulls him up onto it instead of ending the run
    /// </summary>
    public const float MantleReach = HandHeight + 16f;

    /// <summary>Fraction of upward speed kept on release (the sky limit below stops him rocketing off the top)</summary>
    public const float ReleaseUpFraction = 0.9f;

    // ---- the swing's shape (PS4-style): a quick tug up the web, then the pendulum, then let go ----

    /// <summary>
    /// When the web sticks he's tugged up it: the rope reels in by this share of its length over
    /// <see cref="WebReelSeconds"/>, lifting him a little before the pendulum takes over
    /// </summary>
    public const float WebReelFraction = 0.12f;
    public const float WebReelSeconds = 0.14f;

    /// <summary>
    /// The swing lets go by itself at the top of its arc (when he stops rising), or at this angle
    /// in front of the anchor, whichever comes first, so a held swing always ends higher than a
    /// let-go-early one, and never wraps over the top
    /// </summary>
    public const float MaxSwingAngle = 1.05f;      // radians, about 60 degrees

    /// <summary>
    /// Letting go early (near the bottom of the arc) adds up to this much forward speed on top of
    /// the swing's own. Letting go later trades it for height (see <see cref="ReleaseLift"/>)
    /// </summary>
    public const float ReleaseSpeedBoost = 150f;

    /// <summary>
    /// Letting go late (up in front of the anchor) adds up to this much upward speed. Held all the
    /// way to the top he pops up off the end of the web like a jump
    /// </summary>
    public const float ReleaseLift = 380f;

    /// <summary>The city can't be flung faster than this many times cruising speed by a release</summary>
    public const float MaxReleaseSpeedRatio = 1.5f;

    /// <summary>
    /// Letting go behind the anchor (before the bottom of the swing) only keeps this share of the
    /// boost: a tap of the web is a little hop forward, not a full swing
    /// </summary>
    public const float EarlyReleaseShare = 0.35f;

    /// <summary>
    /// Each web in a row without touching a roof tugs and lifts this much less than the last (down
    /// to <see cref="MinChainStrength"/>), so chaining swings keeps him moving but he can't camp at
    /// the top of the screen out of reach of everything. Landing resets it
    /// </summary>
    public const float ChainFalloff = 0f;
    public const float MinChainStrength = 1f;

    /// <summary>Most a web can lift his feet above where it stuck (times <see cref="ChainStrength"/>)</summary>
    public const float MaxSwingClimb = 110f;

    /// <summary>
    /// The swing ceiling: a web (and the flight off it) can't take his feet more than this far above
    /// the highest roof around him. Keeps him in the play space, where the task force can reach
    /// him and he can see what's coming, however he chains swings
    /// </summary>
    public const float MaxHeightAboveRoofs = 165f;

    /// <summary>...but it can always lift him at least this far above the next roof, so a web out of a gap gets him back on top</summary>
    public const float MinClearAboveRoof = 50f;
    private float _climbLimitY;

    private int _chainedWebs;

    /// <summary>
    /// True while he's in the air because he ran off an edge without jumping (coyote time used up).
    /// Then there's no ledge grab or stepping up: running into a gap without pressing anything drops
    /// him into it, instead of the forgiving landing a jump gets
    /// </summary>
    private bool _walkedOff;
    private float _prevFeetY;

    /// <summary>Gaps this wide or narrower he steps across without jumping (2 tiles, plus slack)</summary>
    public const float SteppableGap = 2 * RooftopTrack.TileSize + 8;

    /// <summary>How wide the gap he's just stepped into is (from his feet to the next roof)</summary>
    private static float GapAhead(RooftopTrack track)
    {
        double x = track.RunnerTrackX - FootBack;
        for (float d = 0; d < 800; d += 4)
        {
            if (track.RoofAt(x + d) != null)
                return d;
        }
        return 800;
    }

    /// <summary>True while he's dropping after running off an edge without jumping</summary>
    public bool WalkedOff => _walkedOff;

    /// <summary>
    /// After letting go of a web he can't shoot the next one for this long (he has to fall a bit),
    /// so chained swings dip between webs like they should instead of hovering
    /// </summary>
    public const float WebCooldownSeconds = 0.2f;
    private float _webCooldown;

    /// <summary>How strong the next web's tug and lift are (1 = fresh off a roof)</summary>
    public float ChainStrength => MathF.Max(MinChainStrength, 1f - ChainFalloff * _chainedWebs);

    /// <summary>
    /// Sky limit: letting go of a web can't fling his feet higher than this (y goes down, so
    /// smaller = higher). Without it each chained swing gained a little height (you attach at the
    /// top of the last arc), so you could climb off the top of the screen and stay up there, out
    /// of reach of everything. About the peak of a full jump from the tallest roof, so normal
    /// play doesn't feel it
    /// </summary>
    public const float SkyLimitFeetY = 60f;

    /// <summary>How long after dying before a button press counts as "continue"</summary>
    public const float ContinueDelaySeconds = 0.8f;

    // how long each attack lasts (also how long its animation plays)
    public const float JabSeconds = 0.32f;
    public const float UpwardKickSeconds = 0.35f;
    public const float AirKickSeconds = 0.30f;
    public const float UppercutSeconds = 0.32f;
    public const float SwingKickSeconds = 0.36f;

    /// <summary>An attack hits from this far into it (0: right away, things come at him fast)...</summary>
    public const float AttackActiveFrom = 0f;
    /// <summary>...until this share of the way through (the rest is the follow-through)</summary>
    public const float AttackActiveShare = 0.75f;

    /// <summary>
    /// After an attack that hit nothing he can't attack again for this long. Hitting something
    /// skips it, so chaining hits (a VenomWorld swarm) flows
    /// </summary>
    public const float WhiffRecoverySeconds = 0.18f;
    /// <summary>An attack press this close to the end of the current attack starts the next one right after</summary>
    public const float AttackBufferSeconds = 0.12f;

    // spots on his body we check for roofs - slightly behind and slightly in front of center
    private const float FootBack = 10f;
    private const float FootFront = 20f;

    private EventQueue<GameEvent> _events;
    private long _tick;
    private float _jumpBuffer;
    private float _coyoteSeconds;
    private bool _canCoyote;
    private bool _jumpHeld;
    private bool _webLocked;
    private float _deadSeconds;
    private float _attackBuffer;
    private float _attackRecovery;
    private bool _attackLanded;

    // pendulum state. theta = rope angle from straight down (negative means he's behind the anchor),
    // omega = how fast it's changing
    private float _theta;
    private float _omega;

    /// <param name="track">Track to start on - he spawns on the first roof</param>
    public Runner(RooftopTrack track)
    {
        FeetY = track.GroundYAt(track.RunnerTrackX);
    }

    public RunnerState State { get; private set; } = RunnerState.Running;

    /// <summary>Y of his feet</summary>
    public float FeetY { get; private set; }

    /// <summary>Vertical speed in units/sec, negative = up</summary>
    public float VelocityY { get; private set; }

    /// <summary>Time since he left the ground, used by the animations</summary>
    public float AirSeconds { get; private set; }

    /// <summary>Current web anchor, null if not swinging</summary>
    public WebAnchor? Anchor { get; private set; }

    public float RopeLength { get; private set; }

    /// <summary>Time since the web was shot, so the view can animate it flying out</summary>
    public float SwingSeconds { get; private set; }

    /// <summary>Y of his hands (where the web comes out)</summary>
    public float HandY => FeetY - HandHeight;

    public RunEndReason? EndReason { get; private set; }

    /// <summary>Seconds since he died (0 while he's alive)</summary>
    public float DeadSeconds => State == RunnerState.Dead ? _deadSeconds : 0;

    /// <summary>True once he's been dead long enough that a jump press continues</summary>
    public bool CanContinueNow => State == RunnerState.Dead && _deadSeconds >= ContinueDelaySeconds;

    /// <summary>The attack he's doing right now (None if he isn't)</summary>
    public AttackKind Attack { get; private set; }

    /// <summary>Time since the current attack started, for the animation and hit timing</summary>
    public float AttackSeconds { get; private set; }

    /// <summary>The tick the current attack started on (tells one attack from the next)</summary>
    public long AttackStartTick { get; private set; } = -1;

    /// <summary>True while an attack is happening</summary>
    public bool IsAttacking => Attack != AttackKind.None;

    /// <summary>
    /// True during the part of the attack that hits (the wind-up and follow-through don't)
    /// </summary>
    public bool IsAttackActive => Attack != AttackKind.None
        && AttackSeconds >= AttackActiveFrom && AttackSeconds <= DurationOf(Attack) * AttackActiveShare;

    /// <summary>True for a moment after an attack that hit nothing (he can't attack yet)</summary>
    public bool IsRecovering => _attackRecovery > 0;

    private bool _autoAttack;

    /// <summary>How long an attack lasts, in seconds</summary>
    public static float DurationOf(AttackKind kind) => kind switch
    {
        AttackKind.Jab => JabSeconds,
        AttackKind.UpwardKick => UpwardKickSeconds,
        AttackKind.AirKick => AirKickSeconds,
        AttackKind.Uppercut => UppercutSeconds,
        AttackKind.SwingKick => SwingKickSeconds,
        _ => 0f,
    };

    /// <summary>
    /// Rope angle from straight up in degrees. Positive if the anchor is in front of him.
    /// </summary>
    public float RopeAngleDegrees(RooftopTrack track)
    {
        if (Anchor is not WebAnchor anchor)
            return 0;
        double ahead = anchor.X - track.RunnerTrackX;
        return MathF.Atan2((float)ahead, HandY - anchor.Y) * 180f / MathF.PI;
    }

    /// <summary>
    /// Steps the runner forward one tick. Returns true when he's dead and the player pressed the
    /// button to continue (the world decides whether they're allowed to).
    /// </summary>
    public bool Update(in RunnerInput input, RooftopTrack track, float dt, EventQueue<GameEvent> events, long tick)
    {
        _events = events;
        _tick = tick;

        _jumpBuffer = input.JumpPressed ? JumpBufferSeconds : MathF.Max(0, _jumpBuffer - dt);
        _attackBuffer = input.AttackPressed ? AttackBufferSeconds : MathF.Max(0, _attackBuffer - dt);
        if (!input.JumpDown)
            _webLocked = false;

        if (State == RunnerState.Dead)
        {
            Attack = AttackKind.None;
            _attackBuffer = 0;

            // fall off screen, then wait for a button press to continue
            _deadSeconds += dt;
            VelocityY += Gravity * dt;
            FeetY += VelocityY * dt;
            return input.JumpPressed && _deadSeconds >= ContinueDelaySeconds;
        }

        if (IsFlappy)
        {
            UpdateFlappy(input, track, dt);
            UpdateAttack(dt);
            return false;
        }

        switch (State)
        {
            case RunnerState.Running:
                UpdateRunning(input, track, dt);
                break;
            case RunnerState.Airborne:
                UpdateAirborne(input, track, dt);
                break;
            case RunnerState.Swinging:
                UpdateSwinging(input, track, dt);
                break;
        }

        // after moving, so a jump and a click on the same tick gives a kick, not a jab
        UpdateAttack(dt);
        return false;
    }

    /// <summary>
    /// Runs the current attack's timer, cuts it off if he's no longer where it started
    /// (ground vs air), and starts a new one if attack was pressed
    /// </summary>
    private void UpdateAttack(float dt)
    {
        if (State == RunnerState.Dead)
        {
            Attack = AttackKind.None;
            return;
        }

        _attackRecovery = MathF.Max(0, _attackRecovery - dt);

        if (Attack != AttackKind.None)
        {
            AttackSeconds += dt;
            bool onGround = State == RunnerState.Running;
            // a jab only on a roof, kicks only in the air (the uppercut plays out wherever it started)
            bool wrongPlace = Attack != AttackKind.Uppercut && (Attack == AttackKind.Jab) != onGround;
            if (wrongPlace || AttackSeconds >= DurationOf(Attack))
            {
                // swung at nothing: a moment before the next one
                if (!_attackLanded && !_autoAttack)
                    _attackRecovery = WhiffRecoverySeconds;
                Attack = AttackKind.None;
            }
        }

        if (Attack == AttackKind.None && _attackBuffer > 0 && _attackRecovery <= 0)
            StartAttack();
    }

    private void StartAttack()
    {
        // ground = jab, on a web = swing kick, going up = upward kick, coming down = dive kick
        Attack = State == RunnerState.Running ? AttackKind.Jab
            : State == RunnerState.Swinging ? AttackKind.SwingKick
            : VelocityY < 0 ? AttackKind.UpwardKick
            : AttackKind.AirKick;
        AttackSeconds = 0;
        _attackBuffer = 0;
        _attackLanded = false;
        _autoAttack = false;
        AttackStartTick = _tick;
        _events.Raise(new RunnerAttacked(_tick, Attack));
    }

    private void UpdateRunning(in RunnerInput input, RooftopTrack track, float dt)
    {
        float? roof = RoofUnderFoot(track);
        if (roof is null)
        {
            // ran off the edge - still give them a few frames to jump (coyote time)
            State = RunnerState.Airborne;
            VelocityY = 0;
            AirSeconds = 0;
            _coyoteSeconds = 0;
            _canCoyote = true;
            // a gap he can step across (the narrowest, often hard to see against the skyline)
            // stays forgiving; anything wider drops him in
            _walkedOff = GapAhead(track) > SteppableGap;
            UpdateAirborne(input, track, dt);
            return;
        }

        // ease up/down to the roof height instead of snapping
        float ease = 1f - MathF.Exp(-18f * dt);
        FeetY += (roof.Value - FeetY) * ease;

        if (_jumpBuffer > 0)
            Jump();
    }

    private void UpdateAirborne(in RunnerInput input, RooftopTrack track, float dt)
    {
        AirSeconds += dt;

        if (_canCoyote)
        {
            _coyoteSeconds += dt;
            if (_coyoteSeconds > CoyoteSeconds)
                _canCoyote = false;
            else if (_jumpBuffer > 0)
                Jump();
        }

        // short hop if they let go early
        if (_jumpHeld && !input.JumpDown && AirSeconds > 0.06f)
        {
            _jumpHeld = false;
            if (VelocityY < 0)
                VelocityY *= JumpCut;
        }

        // pressed again mid-air (not the press he jumped with) and holding when he starts falling -> web swing.
        // _webLocked is set by Jump/Land/ReleaseWeb and only clears when the button is let go
        _webCooldown = MathF.Max(0, _webCooldown - dt);
        if (input.JumpDown && !_webLocked && VelocityY >= 0 && _webCooldown <= 0)
        {
            AttachWeb(track);
            return;
        }

        _prevFeetY = FeetY;
        VelocityY += Gravity * dt;
        FeetY += VelocityY * dt;
        Resolve(track);
    }

    private void UpdateSwinging(in RunnerInput input, RooftopTrack track, float dt)
    {
        AirSeconds += dt;
        SwingSeconds += dt;
        var anchor = Anchor.Value;

        if (!input.JumpDown)
        {
            ReleaseWeb(track);
            return;
        }

        // the tug: reel the rope in for a moment. His speed along the swing stays the same, so a
        // shorter rope swings him round faster (that's what pulls him up)
        if (SwingSeconds <= (_rescue ? RescueReelSeconds : WebReelSeconds) + dt && RopeLength > _reelTo)
        {
            float target = MathF.Max(_reelTo, RopeLength - _reelRate * dt);
            _omega *= RopeLength / target;
            RopeLength = target;
            _maxOmega = _peakSpeed / RopeLength;
        }

        // pendulum update: gravity pulls him back toward hanging straight down, plus a small push
        // while moving forward. split into substeps so it doesn't drift
        const int steps = 4;
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            float alpha = -(_swingGravity / RopeLength) * MathF.Sin(_theta);
            if (_omega > 0)
                alpha += SwingDrive * _strength / RopeLength;
            _omega = MathF.Min(_omega + alpha * h, _maxOmega);     // never past the peak speed
            _theta += _omega * h;
        }

        // get his position/velocity from the pendulum
        float sin = MathF.Sin(_theta), cos = MathF.Cos(_theta);
        double handX = anchor.X + RopeLength * sin;
        float handY = anchor.Y + RopeLength * cos;
        float speedX = RopeLength * _omega * cos;
        VelocityY = -RopeLength * _omega * sin;
        FeetY = handY + HandHeight;

        // he doesn't move on screen, so scroll the city to match the swing
        track.DriveScroll(handX - RooftopTrack.RunnerX, speedX);

        Resolve(track);
        if (State != RunnerState.Swinging)
            return;

        // the web lets go by itself at the top of the arc: once he's in front of the anchor and has
        // stopped rising (or reached the steepest angle), or if he's basically stopped
        bool atPeak = _theta > 0.2f && (VelocityY >= -15f || _theta >= MaxSwingAngle);
        if (atPeak || _omega <= 0.05f || FeetY <= MathF.Max(SkyLimitFeetY, _climbLimitY))
            ReleaseWeb(track);
    }

    /// <summary>
    /// Brings him back after a death: standing on the roof at his spot on the track (the track
    /// has just moved to a safe one, see <see cref="RooftopTrack.Resume"/>)
    /// </summary>
    internal void Revive(RooftopTrack track)
    {
        IsFlappy = false;
        FloorIsLive = false;
        State = RunnerState.Running;
        EndReason = null;
        Anchor = null;
        FeetY = track.GroundYAt(track.RunnerTrackX);
        VelocityY = 0;
        AirSeconds = 0;
        SwingSeconds = 0;
        _deadSeconds = 0;
        _jumpBuffer = 0;        // the press that continued shouldn't also make him jump
        _coyoteSeconds = 0;
        _canCoyote = false;
        _jumpHeld = false;
        _webLocked = true;      // ...or swing, if they're still holding the button
        _chainedWebs = 0;
        _walkedOff = false;
        Attack = AttackKind.None;
        AttackSeconds = 0;
        _attackBuffer = 0;      // ...or attack, if they clicked the Continue button
        _attackRecovery = 0;
        _attackLanded = false;
        _autoAttack = false;
    }

    private void Jump()
    {
        State = RunnerState.Airborne;
        VelocityY = -JumpSpeed;
        AirSeconds = 0;
        _jumpBuffer = 0;
        _canCoyote = false;
        _jumpHeld = true;
        _walkedOff = false;
        _webLocked = true;      // the jump press can't also swing - let go and press again in the air
        _events.Raise(new RunnerJumped(_tick));
    }

    private void AttachWeb(RooftopTrack track)
    {
        // chained swings build on the speed he already has, up to a cap
        float speedCap = track.CruiseSpeed * MaxSwingSpeedRatio;
        float speedX = MathF.Min(track.Speed, speedCap);

        // stick the web up and ahead of him
        float ahead = MathF.Max(MinWebAhead, speedX * WebAheadSeconds);
        float above = ahead * WebAboveRatio;

        // the swing dips (rope - above) below where it starts. If that would drag him into a roof
        // he's swinging over, hang the web higher (a steeper rope dips less)
        float dip = MathF.Sqrt(ahead * ahead + above * above) - above;
        // (only the roofs under the bottom of the arc matter: a roof further on is one he swings up over)
        float allowed = HighestRoofBetween(track, track.RunnerTrackX + 0.4 * ahead, track.RunnerTrackX + 1.6 * ahead)
                        - SwingRoofClearance - FeetY;
        if (allowed < dip)
        {
            float d = MathF.Max(allowed, 6f);
            above = MathF.Min(MathF.Max(above, (ahead * ahead - d * d) / (2 * d)), MaxWebAbove);
        }

        // a web shot from down in a gap, below the roof he's heading for: it sticks up over that
        // roof's edge and he's zipped up it (see RescueReelFraction), instead of a swing that
        // can't climb back out and drops him into the wall
        _rescue = false;
        if (track.RoofAt(track.RunnerTrackX) is null && NextRoofAhead(track, RescueReach) is (double edgeX, float roofTop)
            && FeetY > roofTop - RescueAboveRoof)
        {
            _rescue = true;
            // (an edge further off gets a web part way there: the zip flings him on over it)
            ahead = Math.Clamp((float)(edgeX - track.RunnerTrackX) + RescueAnchorPastEdge, MinWebAhead * 0.8f, RescueMaxAhead);
            above = MathF.Max(HandY - (roofTop - HandHeight - RescueAnchorAboveRoof), ahead * 0.6f);
        }

        Anchor = new WebAnchor(track.RunnerTrackX + ahead, HandY - above);
        RopeLength = MathF.Sqrt(ahead * ahead + above * above);

        // he starts behind the anchor so theta is negative, and the swing ends at the same angle
        // on the other side
        _theta = MathF.Atan2(-ahead, above);

        // turn his current speed into swing speed without losing forward momentum. without this
        // it feels like slamming into a rope
        float cos = MathF.Cos(_theta);
        float speed = MathF.Sqrt(speedX * speedX + VelocityY * VelocityY);
        float tangentSpeed = MathF.Min(MathF.Max(speed, speedX / cos), MaxEntryBoost * speedX / cos);
        tangentSpeed = MathF.Min(tangentSpeed, speedCap / cos);
        _omega = tangentSpeed / RopeLength;

        // a pendulum speeds up as it drops to the bottom: v^2 = v0^2 + 2 g dip. Turn the pull down
        // so the bottom stays under the peak speed (it slows back the same on the way up, so he
        // still comes out of the swing at the speed he went in)
        float peak = track.CruiseSpeed * MaxSwingPeakRatio;
        tangentSpeed = MathF.Min(tangentSpeed, peak);
        _omega = tangentSpeed / RopeLength;
        _maxOmega = peak / RopeLength;
        float drop = MathF.Max(1f, RopeLength - above);
        _swingGravity = Math.Clamp((peak * peak - tangentSpeed * tangentSpeed) / (2 * drop), MinSwingGravity, SwingGravity);
        _peakSpeed = peak;

        // the tug up the web (see WebReelFraction)
        _strength = ChainStrength;
        _chainedWebs++;
        // how high this web can take him: up to MaxSwingClimb above where it stuck, but never more
        // than MaxHeightAboveRoofs over the roofs around him, and always enough to clear the next one
        float roofs = HighestRoofBetween(track, track.RunnerTrackX - 120, track.RunnerTrackX + 3 * ahead);
        _climbLimitY = Math.Clamp(FeetY - MaxSwingClimb * _strength, roofs - MaxHeightAboveRoofs, roofs - MinClearAboveRoof);
        _climbLimitY = MathF.Max(_climbLimitY, SkyLimitFeetY);
        _reelTo = RopeLength * (1 - (_rescue ? RescueReelFraction : WebReelFraction * _strength));
        _reelRate = (RopeLength - _reelTo) / (_rescue ? RescueReelSeconds : WebReelSeconds);
        if (_rescue)
        {
            // a strong, steady pull up the web (the normal swing's speed cap would stall it)
            _swingGravity = MinSwingGravity;
            _peakSpeed = MathF.Max(_peakSpeed, track.CruiseSpeed * MaxSwingPeakRatio);
        }

        State = RunnerState.Swinging;
        SwingSeconds = 0;
        _walkedOff = false;
        track.ScrollDrivenByRunner = true;
        _canCoyote = false;
        _jumpHeld = false;
        _events.Raise(new WebAttached(_tick));
    }

    private float _swingGravity = SwingGravity;
    private float _maxOmega = float.MaxValue;
    private float _peakSpeed = float.MaxValue;
    private float _reelTo;
    private bool _rescue;

    /// <summary>How far ahead a web out of a gap looks for the roof to zip up to</summary>
    public const float RescueReach = 340f;
    /// <summary>A web counts as a rescue web if his feet are lower than this far above the roof ahead</summary>
    public const float RescueAboveRoof = 90f;
    /// <summary>The furthest ahead a rescue web sticks</summary>
    public const float RescueMaxAhead = 230f;
    /// <summary>Zipping up a rescue web he can catch a wall this far below its top and pull himself up</summary>
    public const float RescueMantleReach = 150f;
    /// <summary>A rescue web sticks this far past the roof's edge, and this far above its top</summary>
    public const float RescueAnchorPastEdge = 30f;
    public const float RescueAnchorAboveRoof = 150f;
    /// <summary>A rescue web reels in this share of its length over this long (a zip, not a swing)</summary>
    public const float RescueReelFraction = 0.5f;
    public const float RescueReelSeconds = 0.3f;

    /// <summary>The start x and top of the first roof starting ahead of him within reach, or null</summary>
    private static (double EdgeX, float Top)? NextRoofAhead(RooftopTrack track, float reach)
    {
        foreach (var building in track.Buildings)
        {
            double start = building.StartColumn * (double)RooftopTrack.TileSize;
            if (start > track.RunnerTrackX && start - track.RunnerTrackX <= reach)
                return (start, building.TopRow * RooftopTrack.TileSize);
        }
        return null;
    }

    /// <summary>True while the web out is a rescue web (zipping up out of a gap)</summary>
    public bool IsRescueWeb => _rescue && State == RunnerState.Swinging;
    private float _strength = 1f;
    private float _reelRate;

    /// <summary>Longest a web can hang above his hands (when it's hung high to clear the roofs)</summary>
    private const float MaxWebAbove = 1400f;

    /// <summary>The highest roof top (smallest y) between two track x's, or the bottom of the screen if it's all gap</summary>
    private static float HighestRoofBetween(RooftopTrack track, double from, double to)
    {
        float highest = RooftopTrack.Rows * RooftopTrack.TileSize;
        for (double x = from; x <= to; x += RooftopTrack.TileSize / 2.0)
        {
            if (track.RoofAt(x) is float roof)
                highest = MathF.Min(highest, roof);
        }
        return highest;
    }

    private void ReleaseWeb(RooftopTrack track)
    {
        bool wasSwinging = State == RunnerState.Swinging && Anchor != null;
        State = RunnerState.Airborne;
        Anchor = null;
        track.ScrollDrivenByRunner = false;     // city keeps the swing's speed
        _canCoyote = false;
        _webLocked = true;       // have to release and press again to swing again
        if (VelocityY < 0)
            VelocityY *= ReleaseUpFraction;

        if (wasSwinging)
        {
            // where in the arc he let go: 0 = at the bottom, 1 = up at the steepest angle in front.
            // Early (near the bottom) = more speed, less height. Late = more height, less speed.
            // Behind the anchor (still on the way down) only gets a little of it
            float progress = Math.Clamp(_theta / MaxSwingAngle, -1f, 1f);
            float share = progress >= 0 ? 1f : EarlyReleaseShare;
            float late = MathF.Max(0, progress);
            float speedBoost = ReleaseSpeedBoost * (1 - late) * share;
            float lift = ReleaseLift * late * share * _strength;

            float maxSpeed = track.CruiseSpeed * MaxReleaseSpeedRatio;
            float speed = MathF.Min(maxSpeed, MathF.Max(track.Speed, track.CruiseSpeed) + speedBoost);
            track.DriveScroll(track.ScrollX, speed);
            VelocityY -= lift;
            LastReleaseProgress = progress;
            _webCooldown = WebCooldownSeconds;
        }

        // cap the upward speed so the top of the arc is at the sky limit, or this web's climb
        // limit, whichever is lower (v = sqrt(2 g h))
        if (VelocityY < 0)
        {
            float top = wasSwinging ? MathF.Max(SkyLimitFeetY, _climbLimitY) : SkyLimitFeetY;
            float room = MathF.Max(0f, FeetY - top);
            VelocityY = MathF.Max(VelocityY, -MathF.Sqrt(2f * Gravity * room));
        }
        _events?.Raise(new WebReleased(_tick));
    }

    /// <summary>Where in the arc the last web was let go (0 bottom, 1 top in front, negative behind). For the view's release flash</summary>
    public float LastReleaseProgress { get; private set; }

    /// <summary>
    /// Whichever roof is higher between the spot behind his feet and the spot in front. Null if both are gaps.
    /// Counts the tops of things he can stand on (landed pylons) if he's above them.
    /// </summary>
    private float? RoofUnderFoot(RooftopTrack track)
    {
        double x = track.RunnerTrackX;
        float? back = track.SurfaceAt(x - FootBack, FeetY);
        float? front = track.SurfaceAt(x + FootFront, FeetY);
        if (back is null) return front;
        if (front is null) return back;
        return MathF.Min(back.Value, front.Value);
    }

    /// <summary>
    /// Handles landing on a roof, crashing into a wall, or falling off the bottom
    /// </summary>
    private void Resolve(RooftopTrack track)
    {
        float? roof = RoofUnderFoot(track);
        if (roof is float dropTo && FeetY > dropTo && _walkedOff && State == RunnerState.Airborne)
        {
            float surface = dropTo;
            // dropped off an edge without jumping: he lands only if he came down onto the roof from
            // above. Coming at it from the side (the far wall of a gap) is the wall
            if (_prevFeetY <= surface + 1f)
                Land(track, surface);
            else
                Die(track, RunEndReason.HitWall);
            return;
        }
        if (roof is float surface2 && FeetY > surface2)
        {
            float surface = surface2;   // (named apart from the drop case above)
            float depth = FeetY - surface;
            if (depth > (_rescue && State == RunnerState.Swinging ? RescueMantleReach : MantleReach))
            {
                Die(track, RunEndReason.HitWall);
                return;
            }
            if (depth > StepTolerance)
            {
                // caught the edge with his hands: pull up onto the roof
                Land(track, surface);
                return;
            }
            if (VelocityY >= 0)
            {
                Land(track, surface);
                return;
            }
        }

        if (FeetY > RooftopTrack.Rows * RooftopTrack.TileSize + 140)
            Die(track, RunEndReason.Fell);
    }

    private void Land(RooftopTrack track, float surface)
    {
        float fallSpeed = VelocityY;
        State = RunnerState.Running;
        FeetY = surface;
        VelocityY = 0;
        AirSeconds = 0;
        Anchor = null;
        track.ScrollDrivenByRunner = false;
        _webLocked = true;       // don't auto-swing if they land still holding the button
        _chainedWebs = 0;
        _walkedOff = false;
        _events.Raise(new RunnerLanded(_tick, fallSpeed));
    }

    /// <summary>
    /// He beat a soldier without pressing attack (stomping on one, or plowing on through a swarm
    /// right after a hit): plays the attack that fits (see <see cref="HazardField.ContactAttack"/>)
    /// </summary>
    internal void AutoAttack(AttackKind kind)
    {
        if (State == RunnerState.Dead || kind == AttackKind.None)
            return;
        Attack = kind;
        AttackSeconds = 0;
        _attackBuffer = 0;
        _attackLanded = true;
        _autoAttack = true;
        _attackRecovery = 0;
        AttackStartTick = _tick;
        _events.Raise(new RunnerAttacked(_tick, Attack));
    }

    /// <summary>
    /// His attack hit something: no recovery after it, and he can go straight into the next one
    /// </summary>
    internal void AttackLanded()
    {
        _attackLanded = true;
        _attackRecovery = 0;
    }

    /// <summary>
    /// Puts him on top of something (a pylon he ran into near its top, or just after landing),
    /// running on, instead of letting it kill him
    /// </summary>
    internal void VaultOnto(RooftopTrack track, float top)
    {
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Running)
        {
            FeetY = top;
            VelocityY = 0;
        }
        else
        {
            Land(track, top);
        }
    }

    /// <summary>
    /// Bounces him up off something he came down on (a shielded soldier's shield): lets go of the
    /// web if he's swinging, and pops up like a small jump
    /// </summary>
    internal void BounceOff(RooftopTrack track)
    {
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Swinging)
            ReleaseWeb(track);
        State = RunnerState.Airborne;
        _walkedOff = false;
        VelocityY = -JumpSpeed * BounceFraction;
        _jumpHeld = false;
    }

    /// <summary>
    /// For a cutscene: puts him running on the roof under him (letting go of the web if he's
    /// swinging) and throws away any press he'd made, so he doesn't jump or swing the moment the
    /// player gets control back
    /// </summary>
    internal void TakeOver(RooftopTrack track)
    {
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Swinging)
            ReleaseWeb(track);
        State = RunnerState.Running;
        Anchor = null;
        track.ScrollDrivenByRunner = false;
        FeetY = track.GroundYAt(track.RunnerTrackX);
        VelocityY = 0;
        AirSeconds = 0;
        LockControls();
    }

    /// <summary>Throws away any pending press, and won't swing until jump is let go and pressed again</summary>
    internal void LockControls()
    {
        _walkedOff = false;
        _jumpBuffer = 0;
        _coyoteSeconds = 0;
        _canCoyote = false;
        _jumpHeld = false;
        _webLocked = true;
        Attack = AttackKind.None;
        AttackSeconds = 0;
        _attackBuffer = 0;
    }

    // ---- Electro's live floor ----

    /// <summary>Gravity while hanging on over Electro's live floor (gentler than a jump's)</summary>
    public const float FlappyGravity = 1250f;

    /// <summary>How hard holding the button pulls him up the web (more than gravity, so he climbs)</summary>
    public const float FlappyLift = 2900f;

    /// <summary>Fastest he climbs and falls over the live floor</summary>
    public const float FlappyMaxRise = 430f;
    public const float FlappyMaxFall = 560f;

    /// <summary>His hands can't go higher than this (the top of the screen is a ceiling, not a death)</summary>
    public const float FlappyCeilingY = 26f;

    /// <summary>
    /// True while Electro's floor is charged (his second phase): every roof is deadly, so he hangs
    /// on a web the whole time, Flappy Bird style. Hold the button to climb, let go to drop
    /// </summary>
    public bool IsFlappy { get; private set; }

    /// <summary>True once the floor under him is live (touching it ends the run). There's a warning first</summary>
    public bool FloorIsLive { get; internal set; }

    /// <summary>The floor's about to go live: he pops up into the air and keeps himself up on webs</summary>
    internal void StartFlappy(RooftopTrack track)
    {
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Swinging)
            ReleaseWeb(track);
        IsFlappy = true;
        FloorIsLive = false;
        _walkedOff = false;
        State = RunnerState.Airborne;
        Anchor = null;
        VelocityY = -620f;
        AirSeconds = 0;
        _jumpHeld = false;
        _canCoyote = false;
        track.ScrollDrivenByRunner = false;
    }

    /// <summary>
    /// During a boss's cutscene (Doc Ock's launch) he runs along by himself: kept on the roof under
    /// him, whatever it does, with no web out. Call it every tick instead of updating him
    /// </summary>
    internal void Ride(RooftopTrack track)
    {
        _walkedOff = false;
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Swinging)
            ReleaseWeb(track);
        track.ScrollDrivenByRunner = false;
        Anchor = null;
        State = RunnerState.Running;
        Attack = AttackKind.None;
        VelocityY = 0;
        if (track.RoofAt(track.RunnerTrackX) is float roof)
            FeetY = roof;
    }

    /// <summary>
    /// The web zip up after Doc Ock's missile (scripted): a web to the top of the screen, and he's
    /// pulled up it, faster and faster. <paramref name="progress"/> goes 0 to 1
    /// </summary>
    internal void ZipUp(RooftopTrack track, float dt, float progress, float fromFeetY)
    {
        _walkedOff = false;
        if (State == RunnerState.Dead)
            return;
        if (State != RunnerState.Swinging)
            SwingSeconds = 0;
        State = RunnerState.Swinging;
        track.ScrollDrivenByRunner = false;
        Attack = AttackKind.None;
        Anchor = new WebAnchor(track.RunnerTrackX + 70, -60);
        SwingSeconds += dt;
        float pull = MathF.Max(0, progress - 0.15f) / 0.85f;
        float ground = track.RoofAt(track.RunnerTrackX) ?? fromFeetY;
        FeetY = ground - 520 * pull * pull;
        VelocityY = 0;
    }

    /// <summary>
    /// A boss's finisher (scripted): he's leapt up to the boss and hangs there at this height, no
    /// web out, while every press is a hit. Call it every tick instead of updating him
    /// </summary>
    internal void Suspend(RooftopTrack track, float dt, float feetY)
    {
        _walkedOff = false;
        if (State == RunnerState.Dead)
            return;
        if (State == RunnerState.Swinging)
            ReleaseWeb(track);
        track.ScrollDrivenByRunner = false;
        State = RunnerState.Airborne;
        Anchor = null;
        VelocityY = dt > 0 ? (feetY - FeetY) / dt : 0;
        FeetY = feetY;
        AirSeconds += dt;
        _jumpHeld = false;
        _canCoyote = false;
        _attackBuffer = 0;
        if (Attack != AttackKind.None)
        {
            AttackSeconds += dt;
            if (AttackSeconds >= DurationOf(Attack))
                Attack = AttackKind.None;
        }
    }

    /// <summary>A hit in a boss's finisher: a kick or a punch (they take turns), started over each hit</summary>
    internal void FinisherStrike(int hit)
        => AutoAttack((hit % 3) switch { 0 => AttackKind.Uppercut, 1 => AttackKind.AirKick, _ => AttackKind.UpwardKick });

    /// <summary>Puts him in the air at a height, about to drop (landing on Doc Ock's missile)</summary>
    internal void DropOnto(float feetY)
    {
        if (State == RunnerState.Dead)
            return;
        State = RunnerState.Airborne;
        _walkedOff = false;
        Anchor = null;
        FeetY = feetY;
        VelocityY = 0;
        AirSeconds = 0;
        _jumpHeld = false;
        _canCoyote = false;
    }

    /// <summary>The floor's safe again (Electro's beaten): he drops back down to it</summary>
    internal void EndFlappy()
    {
        if (!IsFlappy)
            return;
        IsFlappy = false;
        FloorIsLive = false;
        if (State == RunnerState.Swinging)
        {
            State = RunnerState.Airborne;
            Anchor = null;
            _events?.Raise(new WebReleased(_tick));
        }
        _webLocked = true;
    }

    private void UpdateFlappy(in RunnerInput input, RooftopTrack track, float dt)
    {
        AirSeconds += dt;
        SwingSeconds += dt;
        bool holding = input.JumpDown;
        VelocityY += (FlappyGravity - (holding ? FlappyLift : 0)) * dt;
        VelocityY = Math.Clamp(VelocityY, -FlappyMaxRise, FlappyMaxFall);
        FeetY += VelocityY * dt;
        if (HandY < FlappyCeilingY)
        {
            FeetY = FlappyCeilingY + HandHeight;
            VelocityY = MathF.Max(0, VelocityY);
        }

        // holding: a web up to the top of the screen, ahead of him (the view draws him swinging)
        if (holding)
        {
            if (State != RunnerState.Swinging)
            {
                State = RunnerState.Swinging;
                SwingSeconds = 0;
                _events.Raise(new WebAttached(_tick));
            }
            Anchor = new WebAnchor(track.RunnerTrackX + 130, -30);
            RopeLength = MathF.Sqrt(130 * 130 + (HandY + 30) * (HandY + 30));
        }
        else if (State == RunnerState.Swinging)
        {
            State = RunnerState.Airborne;
            Anchor = null;
            _events.Raise(new WebReleased(_tick));
        }

        // the floor: live, it's the end. Not live yet, he can stand on it
        if (RoofUnderFoot(track) is float floor && FeetY >= floor)
        {
            if (FloorIsLive)
            {
                FeetY = floor;
                Die(track, RunEndReason.Zapped);
                return;
            }
            FeetY = floor;
            VelocityY = MathF.Min(VelocityY, 0);
        }
        if (FeetY > RooftopTrack.Rows * RooftopTrack.TileSize + 140)
            Die(track, RunEndReason.Fell);
    }

    /// <summary>How big a bounce off a shield is, as a fraction of a jump</summary>
    public const float BounceFraction = 0.7f;

    /// <summary>
    /// Ends the run because something got him (a bullet, a pylon, a pumpkin bomb, a soldier).
    /// Everything is one hit. Does nothing if he's already dead.
    /// </summary>
    internal void Kill(RooftopTrack track, RunEndReason reason)
    {
        if (State == RunnerState.Dead)
            return;
        Die(track, reason);
    }

    private void Die(RooftopTrack track, RunEndReason reason)
    {
        State = RunnerState.Dead;
        EndReason = reason;
        Anchor = null;
        Attack = AttackKind.None;
        track.ScrollDrivenByRunner = false;
        _deadSeconds = 0;
        track.IsScrolling = false;
        if (reason == RunEndReason.HitWall)
            VelocityY = -250f;       // little bounce off the wall
        else if (reason is RunEndReason.Shot or RunEndReason.Blasted or RunEndReason.Tackled or RunEndReason.HitPylon
                 or RunEndReason.Punched or RunEndReason.Zapped or RunEndReason.Boss)
            VelocityY = -380f;       // knocked up into the air before he falls
        else if (reason == RunEndReason.Crushed)
            VelocityY = 0f;
        _events.Raise(new RunEnded(_tick, track.DistanceMeters, reason));
    }
}
