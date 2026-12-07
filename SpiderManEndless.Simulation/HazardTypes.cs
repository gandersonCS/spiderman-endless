using System;

namespace SpiderManEndless.Simulation;

/// <summary>
/// An axis-aligned box in track space (X = distance along the track, Y = from the top of the
/// screen), used for all the hazard collisions
/// </summary>
public readonly record struct HitBox(double Left, float Top, double Right, float Bottom)
{
    /// <summary>A box centered on x, with its bottom at <paramref name="bottom"/></summary>
    public static HitBox Standing(double x, float bottom, float halfWidth, float height)
        => new(x - halfWidth, bottom - height, x + halfWidth, bottom);

    /// <summary>A box centered on a point</summary>
    public static HitBox Around(double x, float y, float halfWidth, float halfHeight)
        => new(x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight);

    public bool Overlaps(in HitBox other)
        => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;

    /// <summary>Distance from a point to the closest point of the box (0 if it's inside)</summary>
    public float DistanceTo(double x, float y)
    {
        double dx = Math.Max(Math.Max(Left - x, 0), x - Right);
        float dy = MathF.Max(MathF.Max(Top - y, 0), y - Bottom);
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Gap between two boxes (0 if they touch or overlap)</summary>
    public float DistanceTo(in HitBox other)
    {
        double dx = Math.Max(Math.Max(Left - other.Right, 0), other.Left - Right);
        float dy = MathF.Max(MathF.Max(Top - other.Bottom, 0), other.Top - Bottom);
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>Where a task force soldier is</summary>
public enum EnemyKind
{
    /// <summary>Stands (or runs at you) on a roof</summary>
    Rooftop,
    /// <summary>Flies at you on a jetpack</summary>
    Flyer,
}

/// <summary>Which way a shooter is pointing its gun. The view picks the matching frame.</summary>
public enum AimPose { Level, Up, Down }

/// <summary>What set off the spider sense</summary>
public enum ThreatKind
{
    /// <summary>A soldier taking aim</summary>
    Shooter,
    /// <summary>A task force pylon dropping out of the sky</summary>
    FallingPylon,
    /// <summary>A shielded soldier on the roof ahead (dive kick or swing kick him, or go over him)</summary>
    ShieldedSoldier,
    /// <summary>A pumpkin bomb flying in from the right</summary>
    PumpkinBomb,
    /// <summary>A subway train coming down the track at him (jump onto it or swing over)</summary>
    Train,
    /// <summary>A lightning beam's line showing across the screen, about to fire (the Grid)</summary>
    Beam,
    /// <summary>An Oscorp guard winding up a punch on the roof ahead (jab him first, jump over him, or kick him from the air)</summary>
    Puncher,
    /// <summary>A boss winding up an attack</summary>
    Boss,
}

/// <summary>
/// A task force soldier. Some shoot at you (spider sense goes off while they aim), some don't.
/// Any of them can be beaten with the right attack (see <see cref="HazardField"/>), and running
/// into one without attacking ends the run.
/// </summary>
/// <remarks>Position is the bottom center of the sprite (his feet).</remarks>
public sealed class Enemy
{
    /// <summary>Half the width of his hurt box (world units)</summary>
    public const float BodyHalfWidth = 15f;
    /// <summary>Height of his hurt box (world units). The sprite is drawn at 1.5x, about 69 tall.</summary>
    public const float BodyHeight = 64f;

    internal Enemy(int id, EnemyKind kind, bool isShooter, double x, float y, float speed)
    {
        Id = id;
        Kind = kind;
        IsShooter = isShooter;
        X = x;
        Y = y;
        HoverY = y;
        Speed = speed;
    }

    public int Id { get; }
    public EnemyKind Kind { get; }

    /// <summary>True if this one shoots at you. Shooters are dangerous to go near.</summary>
    public bool IsShooter { get; }

    /// <summary>
    /// A rooftop soldier behind a riot shield. Never shoots. The shield blocks a jab or an upward
    /// kick, but a dive kick down over the top of it, or a swing kick, beats him. Or just jump or
    /// swing over him (touching the shield ends the run)
    /// </summary>
    public bool IsShielded { get; internal init; }

    /// <summary>True once a shielded soldier has set off the spider sense (it only tingles once each)</summary>
    internal bool Sensed { get; set; }

    /// <summary>True once a shielded soldier has tingled a second time, when he got close</summary>
    internal bool SensedClose { get; set; }

    /// <summary>True once he's gone by under you (a shielded soldier only counts as a close call once)</summary>
    internal bool Passed { get; set; }

    /// <summary>Closest a shielded soldier got to him, for close calls</summary>
    internal float Closest { get; set; } = float.MaxValue;

    /// <summary>What touching a shielded soldier means touching: him and the shield held out in front</summary>
    public HitBox ShieldedBody => new(X - 30, Y - BodyHeight + 2, X + BodyHalfWidth - 5, Y);

    /// <summary>Track x of his center</summary>
    public double X { get; internal set; }

    /// <summary>Y of his feet</summary>
    public float Y { get; internal set; }

    /// <summary>Flyers bob around this height (they drift down into his reach as they come at him)</summary>
    internal float HoverY { get; set; }

    /// <summary>The tick the last attack his shield blocked started on (so one attack only clangs once)</summary>
    internal long BlockedAttackAt { get; set; } = -1;

    /// <summary>His <see cref="Age"/> when his shield last blocked an attack, or -1 (the view flashes the shield)</summary>
    public float LastBlockAge { get; internal set; } = -1;

    /// <summary>
    /// Track-space speed. Rooftop runners move left (toward you) at this, flyers fly at you at
    /// this; shooters use it differently (see <see cref="HazardField"/>)
    /// </summary>
    internal float Speed { get; }

    /// <summary>Seconds since he spawned, for animations</summary>
    public float Age { get; internal set; }

    /// <summary>True while running toward you on a roof (the view plays the run cycle)</summary>
    public bool IsRunning { get; internal set; }

    // ---- shooting ----

    /// <summary>Seconds into the current aim, or -1 if he isn't aiming</summary>
    public float AimSeconds { get; internal set; } = -1;

    /// <summary>How long this aim takes before the shot (gets shorter as the run goes on)</summary>
    public float AimDuration { get; internal set; }

    /// <summary>True while he's lining up a shot (spider sense is going off)</summary>
    public bool IsAiming => AimSeconds >= 0;

    /// <summary>Aim direction, a unit vector in screen space (x is negative: he aims left at you)</summary>
    public float AimX { get; internal set; } = -1;
    public float AimY { get; internal set; }

    /// <summary>True for the last moment of the aim, when the aim stops following you (dodge now!)</summary>
    public bool AimLocked { get; internal set; }

    /// <summary>Which aim frame to draw</summary>
    public AimPose Pose { get; internal set; }

    internal int ShotsFired { get; set; }
    internal float Cooldown { get; set; }

    /// <summary>
    /// A flyer turns his whole body to point his gun at you: how far, in radians, from facing
    /// straight left (positive is clockwise on screen, so negative tips his gun down). 0 when he
    /// isn't aiming
    /// </summary>
    public float AimRotation { get; internal set; }

    /// <summary>A flying Oscorp guard: he carries a bazooka instead of a rifle (it fires from nearer his body)</summary>
    public bool HasBazooka { get; internal init; }

    /// <summary>His <see cref="Age"/> when he last fired, or -1 if he hasn't (the view shows the muzzle flash)</summary>
    public float LastShotAge { get; internal set; } = -1;

    /// <summary>True for a moment after he fires</summary>
    public bool JustFired(float seconds) => LastShotAge >= 0 && Age - LastShotAge < seconds;

    /// <summary>Where a flyer turns about when he aims, relative to his feet (the middle of his body)</summary>
    public const float FlyerPivotY = -33f;

    // ---- punching (Oscorp guards) ----

    /// <summary>
    /// A guard who throws a punch when you come at him along the roof (some stages' rooftop
    /// soldiers). The fist reaches out in front of him: run into it and the run's over. Jab him
    /// before it comes out, jump over him, or kick him from the air instead
    /// </summary>
    public bool IsPuncher { get; internal init; }

    /// <summary>Seconds into his punch, or -1 if he isn't punching</summary>
    public float PunchSeconds { get; internal set; } = -1;

    /// <summary>How long this punch's wind-up lasts (shorter as the run goes on)</summary>
    public float PunchWindup { get; internal set; }

    /// <summary>True while he's punching (winding up or with his fist out)</summary>
    public bool IsPunching => PunchSeconds >= 0;

    /// <summary>True while his fist is out: this is the part that hurts</summary>
    public bool IsFistOut => PunchSeconds >= PunchWindup && PunchSeconds < PunchWindup + HazardField.PunchStrikeSeconds;

    /// <summary>He only throws one punch</summary>
    internal bool HasPunched { get; set; }

    /// <summary>What his fist reaches while it's out: chest high, out in front of him</summary>
    public HitBox Fist => new(X - BodyHalfWidth - HazardField.PunchReach, Y - 48, X - BodyHalfWidth + 4, Y - 24);

    // ---- getting hit ----

    /// <summary>True once he's been hit and is flying away (he can't hurt you anymore)</summary>
    public bool IsKnocked { get; internal set; }

    /// <summary>Seconds since he was hit</summary>
    public float KnockedSeconds { get; internal set; }

    /// <summary>Rotation while flying away (radians)</summary>
    public float Spin { get; internal set; }

    internal float KnockVX { get; set; }
    internal float KnockVY { get; set; }
    internal float SpinSpeed { get; set; }

    /// <summary>Spider-Essence he bursts into</summary>
    internal int EssenceValue { get; set; }

    /// <summary>His hurt box (what Spider-Man's attacks have to reach)</summary>
    public HitBox Body => HitBox.Standing(X, Y, BodyHalfWidth, BodyHeight);

    /// <summary>
    /// What Spider-Man has to touch to get tackled: a bit smaller than he looks, so brushing
    /// past him doesn't count
    /// </summary>
    public HitBox ContactBody => HitBox.Standing(X, Y - 4, BodyHalfWidth - 5, BodyHeight - 12);

    /// <summary>Where his bullets come out (track space), for the current pose</summary>
    public (double X, float Y) Muzzle
    {
        get
        {
            var (dx, dy) = Pose switch
            {
                AimPose.Up => HazardField.MuzzleUp,
                AimPose.Down => HazardField.MuzzleDown,
                _ => HasBazooka ? HazardField.MuzzleBazooka : HazardField.MuzzleLevel,
            };
            if (Kind == EnemyKind.Flyer && AimRotation != 0)
            {
                // turned about the middle of his body
                float cos = MathF.Cos(AimRotation), sin = MathF.Sin(AimRotation);
                float ry = dy - FlyerPivotY;
                return (X + dx * cos - ry * sin, Y + FlyerPivotY + dx * sin + ry * cos);
            }
            return (X + dx, Y + dy);
        }
    }
}

/// <summary>A bullet: drawn in code as a glowing yellow pixel with a pulsing red outline</summary>
public sealed class Bullet
{
    internal Bullet(double x, float y, float vx, float vy)
    {
        X = x;
        Y = y;
        VelocityX = vx;
        VelocityY = vy;
    }

    /// <summary>Track x</summary>
    public double X { get; internal set; }
    public float Y { get; internal set; }

    /// <summary>Velocity on screen (units/sec). Bullets move relative to the screen, not the track.</summary>
    public float VelocityX { get; }
    public float VelocityY { get; }

    public float Age { get; internal set; }

    /// <summary>Closest it got to him, for close calls</summary>
    internal float Closest { get; set; } = float.MaxValue;
}

/// <summary>
/// A task force pylon. Either sits on a roof or drops straight down out of the sky onto one (it
/// never aims at you). Either way it ends up near the middle of a roof, away from where you'd land.
/// Running into its side ends the run; its top is solid, like a roof, so you can land and run on it.
/// </summary>
/// <remarks>Position is the bottom center (where it touches the roof).</remarks>
public sealed class Pylon
{
    /// <summary>Half the width of the hit box (the pylon's body; the flared base is a bit wider)</summary>
    public const float HalfWidth = 17f;
    /// <summary>Height of the pylon (32px sprite at 2x)</summary>
    public const float Height = 62f;

    internal Pylon(double x, float y, float roofY, float fallSeconds, bool hovering = false)
    {
        WasDropped = fallSeconds > 0;
        IsHovering = hovering;
        X = x;
        Y = y;
        RoofY = roofY;
        FallSeconds = fallSeconds;
        IsFalling = fallSeconds > 0;
        StartY = y;
    }

    /// <summary>Track x of its center</summary>
    public double X { get; }

    /// <summary>Y of its bottom</summary>
    public float Y { get; internal set; }

    /// <summary>Y of the roof it's on or will land on</summary>
    public float RoofY { get; }

    /// <summary>True while it's still dropping</summary>
    public bool IsFalling { get; internal set; }

    /// <summary>
    /// True for one floating in the air above the floor (Oscorp's), bobbing gently: run under it
    /// or swing over it
    /// </summary>
    public bool IsHovering { get; }

    /// <summary>True if it dropped from the sky (or the tunnel roof), false if it started on the roof</summary>
    public bool WasDropped { get; }

    /// <summary>How long the drop takes in total (0 for one that started on the roof)</summary>
    public float FallSeconds { get; }

    /// <summary>Seconds since it spawned</summary>
    public float Age { get; internal set; }

    /// <summary>0 when it starts falling, 1 when it lands (always 1 once it's on the roof)</summary>
    public float FallProgress => IsFalling ? Math.Clamp(Age / FallSeconds, 0f, 1f) : 1f;

    internal float StartY { get; }
    internal float Closest { get; set; } = float.MaxValue;

    /// <summary>
    /// True for the subway's stalactites: they hang from the tunnel roof until he gets close, drop,
    /// and smash into a heap of rubble on the track
    /// </summary>
    public bool Shatters { get; init; }

    /// <summary>True while a stalactite is still hanging from the tunnel roof (deadly to swing into)</summary>
    public bool IsHanging { get; internal set; }

    /// <summary>A stalactite's height (hanging or falling), and the rubble heap it leaves (jump it)</summary>
    public const float StalactiteHeight = 96f;
    public const float RubbleHeight = 46f;

    /// <summary>How tall it is right now</summary>
    /// <summary>How many pylons are stacked here (1 or 2: two is a taller jump)</summary>
    public int Stack { get; init; } = 1;

    /// <summary>What it looks like (a boss's own obstacle, or the task force's)</summary>
    public ObstacleSkin Skin { get; init; }

    /// <summary>A boss obstacle's own height, instead of a pylon's</summary>
    public float? CustomHeight { get; init; }

    public float BodyHeight => CustomHeight ?? (!Shatters ? Height * Stack : IsFalling || IsHanging ? StalactiteHeight : RubbleHeight);

    /// <summary>Lets go of the tunnel roof</summary>
    internal void Drop()
    {
        IsHanging = false;
        IsFalling = true;
        Age = 0;
    }

    public HitBox Box => HitBox.Standing(X, Y, HalfWidth, BodyHeight);

    /// <summary>Y of its top (what he stands on)</summary>
    public float Top => Y - BodyHeight;
}

/// <summary>
/// A pumpkin bomb. Appears at the right edge of the screen at the height of his chest, hangs there
/// with its fuse lit and its flight line shown for a moment, then launches straight left along that
/// line (it doesn't follow him), fast. Blows up if he touches it. Blows up on whatever it hits (including you).
/// </summary>
public sealed class PumpkinBomb
{
    /// <summary>Radius of the bomb itself</summary>
    public const float Radius = 11f;

    /// <summary>How far the explosion reaches (from the bomb's center)</summary>
    public const float BlastRadius = 40f;

    internal PumpkinBomb(double x, float y, float vx)
    {
        X = x;
        Y = y;
        BaseY = y;
        VelocityX = vx;
    }

    /// <summary>The height of its flight line</summary>
    public float BaseY { get; }

    /// <summary>A bomb that hangs at the edge for <paramref name="warnSeconds"/>, then launches at <paramref name="speed"/></summary>
    internal static PumpkinBomb Hovering(double x, float y, float speed, float warnSeconds)
        => new(x, y, 0) { WarnSeconds = warnSeconds, LaunchSpeed = speed, IsLaunched = false };

    /// <summary>How long it hangs before launching</summary>
    public float WarnSeconds { get; private init; }

    /// <summary>False while it's hanging at the edge of the screen (the warning)</summary>
    public bool IsLaunched { get; private set; } = true;

    private float LaunchSpeed { get; init; }

    internal void Launch()
    {
        IsLaunched = true;
        VelocityX = -LaunchSpeed;
    }

    /// <summary>Track x of its center</summary>
    public double X { get; internal set; }
    public float Y { get; internal set; }

    /// <summary>Speed on screen (negative = moving left, toward him; 0 while it hangs at the edge)</summary>
    public float VelocityX { get; private set; }

    public float Age { get; internal set; }

    /// <summary>Closest it got to blowing him up (distance minus the blast radius), for close calls</summary>
    internal float Closest { get; set; } = float.MaxValue;
}

/// <summary>
/// A subway train coming down the track at him (the subway's big obstacle). The roof of the train
/// is solid, so he can jump onto it and ride it out while it passes under him; running into the
/// front of it ends the run.
/// </summary>
/// <remarks>
/// Position is track space: <see cref="X"/> is the front (left end), and it moves left at
/// <see cref="Speed"/> on top of the scrolling. It's an engine followed by <see cref="Cars"/> cars.
/// </remarks>
public sealed class Train
{
    /// <summary>Length of the engine (its 39px sprite at 5x)</summary>
    public const float EngineLength = 195f;

    /// <summary>Length of each car (51px at 5x)</summary>
    public const float CarLength = 255f;

    /// <summary>
    /// From the rails to the roof of the cars (20px at 5x). A jump from the track clears it with a
    /// little room; the engine's cab sticks up above it
    /// </summary>
    public const float Height = 100f;

    /// <summary>How long a train with this many cars is</summary>
    public static float LengthFor(int cars) => EngineLength + CarLength * cars;

    internal Train(int id, double x, float groundY, int cars, float speed)
    {
        Id = id;
        X = x;
        GroundY = groundY;
        Cars = cars;
        Speed = speed;
    }

    /// <summary>Different for every train (so the view can vary how each one looks)</summary>
    public int Id { get; }

    /// <summary>Track x of the front of the engine</summary>
    public double X { get; internal set; }

    /// <summary>Y of the track it runs on</summary>
    public float GroundY { get; }

    /// <summary>Cars behind the engine</summary>
    public int Cars { get; }

    /// <summary>How fast it comes at him on top of the scrolling (units/sec)</summary>
    public float Speed { get; }

    /// <summary>Total length, engine plus cars</summary>
    public float Length => LengthFor(Cars);

    /// <summary>Y of its roof (solid)</summary>
    public float Top => GroundY - Height;

    /// <summary>Seconds since it showed up</summary>
    public float Age { get; internal set; }

    /// <summary>The whole train (the box around it; the nose slopes, see <see cref="TopAt"/>)</summary>
    public HitBox Box => new(X, Top, X + Length, GroundY);

    /// <summary>How long the engine's sloping nose is, from its front to where it's full height</summary>
    public const float NoseLength = 75f;

    // the nose's height every 5 units back from the front (its sprite, a pixel at a time, at 5x)
    private static readonly float[] NoseHeights = { 20, 20, 20, 40, 55, 60, 60, 65, 70, 75, 80, 85, 90, 90, 95, 100 };

    /// <summary>
    /// Y of the train's top at a track x: the roof, except along the engine's nose, which slopes up
    /// from the bumper like a staircase
    /// </summary>
    public float TopAt(double x)
    {
        double along = x - X;
        if (along >= NoseLength)
            return Top;
        if (along <= 0)
            return GroundY - NoseHeights[0];
        float f = (float)(along / 5);
        int i = Math.Min((int)f, NoseHeights.Length - 2);
        float h = NoseHeights[i] + (NoseHeights[i + 1] - NoseHeights[i]) * (f - i);
        return GroundY - h;
    }

    internal bool Sensed { get; set; }
    internal bool Passed { get; set; }
    internal float Closest { get; set; } = float.MaxValue;
}

/// <summary>
/// A lightning beam (the Grid's version of the pumpkin bomb). Its line across the screen is shown
/// first, at his chest height when it appears (with the spider sense going off), for
/// <see cref="WarnSeconds"/>; then a bolt of lightning shoots across the whole screen along it from
/// the right, crackles for <see cref="FireSeconds"/>, and is gone. Being on the line while it's
/// there ends the run. It moves with the screen, not the city.
/// </summary>
/// <summary>
/// A charged pit in the Grid. Something down in it crackles red, so you can see it's charged. The
/// rule: cross it on a web. Over it on a web line he's safe (the lightning can't reach up a web);
/// coming down over it without one (a plain jump, or letting go too soon) for more than a moment,
/// it fires straight up and gets him. Going up (the start of a jump, flying off a swing) doesn't
/// count, and nor does just coming off a web or just hitting something (see
/// HazardField.WebCarrySeconds): that's the time to get the next web out
/// </summary>
public sealed class PitBeam
{
    /// <summary>How long the lightning shows when it fires</summary>
    public const float FireSeconds = 0.7f;

    /// <summary>The deadly column is this much narrower than the pit on each side</summary>
    public const float EdgeMargin = 6f;

    /// <summary>
    /// How long he can be coming down over it without a web before it fires (time to press for
    /// the next web)
    /// </summary>
    public const float GraceSeconds = 0.1f;

    internal PitBeam(double left, double right)
    {
        Left = left;
        Right = right;
    }

    /// <summary>Track x of the pit's left and right edges</summary>
    public double Left { get; }
    public double Right { get; }

    public double Width => Right - Left;

    /// <summary>True once he's close (it shows its warning, and the spider sense goes off)</summary>
    public bool IsArmed { get; internal set; }

    /// <summary>True while he's over it on a web (it crackles under him, harmlessly)</summary>
    public bool IsHeldOff { get; internal set; }

    /// <summary>How long he's been over it without a web</summary>
    public float Exposed { get; internal set; }

    /// <summary>True once it's fired (it got him)</summary>
    public bool HasFired { get; internal set; }

    /// <summary>Seconds since it fired</summary>
    public float SinceFired { get; internal set; }

    public bool IsFiring => HasFired && SinceFired < FireSeconds;

    /// <summary>True if it went off after he'd made it past (behind him)</summary>
    public bool Harmless { get; internal set; }
}

public sealed class Beam
{
    /// <summary>Half the height of the deadly band</summary>
    public const float HalfHeight = 9f;

    /// <summary>How long the bolt takes to shoot across the screen from the right</summary>
    public const float ExtendSeconds = 0.12f;

    /// <summary>How long it crackles across the whole screen</summary>
    public const float FireSeconds = 0.5f;

    internal Beam(float y, float warnSeconds)
    {
        Y = y;
        WarnSeconds = warnSeconds;
    }

    /// <summary>Height of its line</summary>
    public float Y { get; }

    /// <summary>How long its line shows before it fires</summary>
    public float WarnSeconds { get; }

    public float Age { get; internal set; }

    /// <summary>True once it's fired</summary>
    public bool IsFiring => Age >= WarnSeconds;

    /// <summary>True when it's done (gone)</summary>
    public bool IsOver => Age >= WarnSeconds + FireSeconds;

    /// <summary>How far across the screen (from the right) the bolt has reached, 0 to 1</summary>
    public float Reach => Math.Clamp((Age - WarnSeconds) / ExtendSeconds, 0f, 1f);

    /// <summary>Closest it got to him while firing (for a close call)</summary>
    internal float Closest { get; set; } = float.MaxValue;
}

/// <summary>
/// A floating task force pylon: a bar of 1 to 4 capsules hanging in the air, standing up or lying
/// flat. Doesn't move, can't be punched, kills on touch. Always placed so there's a way past: run
/// under it, jump over it, or swing over it (see HazardField.TrySpawnAerialPylon)
/// </summary>
public sealed class AerialPylon
{
    /// <summary>One capsule's length along the bar (the 32px art at 1.5x)</summary>
    public const float Segment = 48f;

    /// <summary>How thick the deadly part is (the art is a bit wider: a graze isn't a death)</summary>
    public const float Thickness = 16f;

    /// <summary>The rounded ends of the bar don't count, so a near miss stays a near miss</summary>
    public const float EndInset = 5f;

    internal AerialPylon(double x, float y, int segments, bool vertical)
    {
        X = x;
        Y = y;
        Segments = segments;
        Vertical = vertical;
    }

    /// <summary>Middle of the bar (track x, y)</summary>
    public double X { get; }
    public float Y { get; }

    public int Segments { get; }

    /// <summary>Standing up (true) or lying flat</summary>
    public bool Vertical { get; }

    public float Length => Segments * Segment;

    /// <summary>What it looks like (the Goblin's pumpkin mines are floating obstacles too)</summary>
    public ObstacleSkin Skin { get; init; }

    public float Age { get; internal set; }

    /// <summary>Closest he got to it (for the near-miss bonus)</summary>
    internal float Closest { get; set; } = float.MaxValue;
    internal bool Passed { get; set; }

    public HitBox Box => Vertical
        ? HitBox.Around(X, Y, Thickness / 2, Length / 2 - EndInset)
        : HitBox.Around(X, Y, Length / 2 - EndInset, Thickness / 2);

    public float Top => Box.Top;
    public float Bottom => Box.Bottom;
    public double Right => Box.Right;

    /// <summary>Its top is solid: he can land on it, and run along a flat one (a pumpkin mine is a bomb: no)</summary>
    public bool IsStandable => Skin != ObstacleSkin.PumpkinMine;
}

/// <summary>
/// What an obstacle looks like. The task force's pylons are the usual; bosses drop their own
/// (see BossFight.UpdateObstacles): same rules, their own look and size
/// </summary>
public enum ObstacleSkin
{
    TaskForce,
    /// <summary>Rhino: a pile of rock torn out of the roof (jump it)</summary>
    RockPile,
    /// <summary>Green Goblin: a pumpkin bomb left hanging in the air, a mine (under or over it)</summary>
    PumpkinMine,
    /// <summary>Electro: a pylon he's charged up, crackling (jump it)</summary>
    ChargedPylon,
    /// <summary>Doctor Octopus: a tentacle punched up through the roof (a tall jump: hold it)</summary>
    Tentacle,
    /// <summary>Venom: a symbiote tendril up through the roof (a tall jump: hold it)</summary>
    SymbioteTentacle,
    /// <summary>Venom: a low patch of goo (a small hop)</summary>
    Goo,
    /// <summary>
    /// Venom: a symbiote pod he throws onto the roof ahead (VenomWorld's pods; one to jump, or two
    /// stacked: a tall jump, hold it)
    /// </summary>
    VenomPod,
    /// <summary>Sandman: a mound of sand (jump it)</summary>
    SandMound,
    /// <summary>The final boss: the stage's pylon, branded with his dark spider (one: jump it; two stacked: hold it)</summary>
    DarkSpiderPylon,
    /// <summary>The final boss: a pylon bar left in the air with his dark spider on it (low: jump it; high: run under)</summary>
    DarkSpiderBar,
}
