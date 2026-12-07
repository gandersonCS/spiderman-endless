using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The final boss's spider mech (the thing Electro was powering), walking slowly through 2099
/// behind the buildings while he fights: its eyes burn red lasers into the city, and buildings
/// blow up where they hit. Sometimes it turns them on Spider-Man (<see cref="BossMove.MechLaser"/>:
/// the beam comes from its eyes, then straight across along a warned line). When he's beaten it
/// goes up in a chain of explosions and falls apart.
/// </summary>
/// <remarks>
/// Built from Textures/Bosses/spider_mech.png, four 32x32 parts: the head (top left, facing left),
/// the body (top right), the bottom of a leg (bottom left, knee at its top right, foot at its bottom
/// left) and the top of a leg (bottom right, a bar from the hip to the knee). Eight legs, four on
/// each side, each placed by two-bone IK from its hip to where its foot is in a slow walk cycle
/// </remarks>
public partial class WorldView
{
    private Texture2D _mechParts => _bossArt?.MechParts;

    private static readonly Rectangle MechHead = new(0, 0, 32, 32);
    private static readonly Rectangle MechBody = new(32, 0, 32, 32);
    private static readonly Rectangle MechShin = new(0, 32, 32, 32);
    private static readonly Rectangle MechThigh = new(32, 32, 32, 32);

    /// <summary>How big it's drawn (2 = each 32x32 part is 64 units): small, so it reads as far off in the city</summary>
    private const float MechScale = 2f;

    /// <summary>Where its feet are on screen (they're behind the buildings in front)</summary>
    private const float MechGround = 345f;

    /// <summary>How fast it creeps along the background, and how long a step cycle takes</summary>
    private const float MechWalkSpeed = 5f, MechStepSeconds = 3.4f;

    /// <summary>Where its body walks between: far enough in that every leg and its head stay on screen</summary>
    private const float MechLeftX = 200f, MechRightX = 620f;

    /// <summary>
    /// How much it shows through the haze: it's background, so it's dimmed and darkened to sit
    /// behind the fight instead of competing with it
    /// </summary>
    private const float MechHaze = 0.55f;
    private static readonly Color MechShade = new(150, 135, 160);

    // the shin, in sheet pixels: from its knee to its foot
    private static readonly Vector2 ShinKnee = new(29, 6), ShinFoot = new(1, 31);

    private static readonly Color LaserCore = new(255, 230, 230);
    private static readonly Color LaserRed = new(255, 30, 40);
    private static readonly Color FireOrange = new(255, 140, 40);
    private static readonly Color FireYellow = new(255, 230, 120);

    private float _mechClock;          // seconds since it showed up (its walk)
    private bool _mechShowing;
    private Vector2 _mechEye;          // where its eyes are on screen right now (its lasers come from here)

    /// <summary>True while it's in the background: the final boss's fight (until it's blown up)</summary>
    private bool MechInFight => _session.World.Boss is { Id: BossId.FinalBoss } boss && boss.Mode != BossMode.Gone;

    private void UpdateMech(float dt)
    {
        if (MechInFight)
        {
            if (!_mechShowing)
                _mechClock = 0;
            _mechShowing = true;
            _mechClock += dt;
        }
        else
            _mechShowing = false;
    }

    /// <summary>
    /// Where it is: starting on the boss's side, creeping left, then back right, back and forth
    /// between <see cref="MechLeftX"/> and <see cref="MechRightX"/> so it's never off screen
    /// </summary>
    private Vector2 MechBodyAt()
    {
        float span = MechRightX - MechLeftX;
        float walked = (_mechClock * MechWalkSpeed) % (2 * span);
        float x = walked < span ? MechRightX - walked : MechLeftX + (walked - span);
        float bob = 3 * MathF.Sin(_mechClock * MathF.Tau * 2 / MechStepSeconds);
        return new Vector2(MathF.Round(x), MechGround - 87 + bob);
    }

    /// <summary>Which way it's creeping right now: -1 left, 1 right (its feet slide back the other way)</summary>
    private float MechHeading
    {
        get
        {
            float span = MechRightX - MechLeftX;
            return (_mechClock * MechWalkSpeed) % (2 * span) < span ? -1 : 1;
        }
    }

    /// <summary>The mech, behind the buildings in front, with its lasers at the city</summary>
    private void DrawMech(RooftopTrack track)
    {
        if (!_mechShowing || _mechParts == null || _darkWorld <= 0.01f)
            return;
        var boss = _session.World.Boss;
        float fade = _darkWorld * MechHaze;
        var body = MechBodyAt();

        // beaten: it blows up, a piece at a time, then all at once and falls apart
        float ending = boss is { EndingCinematic: true } ? boss.ModeSeconds : -1;
        const float firstBlast = BossFight.EndingFallSeconds, lastBlast = 3.0f;
        if (ending >= lastBlast)
        {
            DrawMechWreck(body, ending - lastBlast, fade);
            return;
        }
        if (ending >= firstBlast)
            body += new Vector2(MathF.Round(3 * MathF.Sin(_clock * 70)), (ending - firstBlast) * 10);

        var eye = body + new Vector2(-33, -12) * MechScale;
        _mechEye = eye;

        // its legs on the far side (darker), the near side, then its body and head over them
        for (int i = 0; i < 4; i++)
            DrawMechLeg(body, i, far: true, fade);
        for (int i = 0; i < 4; i++)
            DrawMechLeg(body, i, far: false, fade);
        var tint = MechShade * fade;
        SpriteBatch.Draw(_mechParts, body, MechBody, tint, 0, new Vector2(16, 16), MechScale, SpriteEffects.None, 0);
        SpriteBatch.Draw(_mechParts, body + new Vector2(-13, -3) * MechScale, MechHead, tint, 0, new Vector2(28, 16), MechScale,
            SpriteEffects.None, 0);

        // its eyes glow (brighter while it's charging at Spider-Man)
        bool aiming = false;
        if (boss != null)
            foreach (var strike in boss.Strikes)
                aiming |= strike.Kind == BossStrikeKind.MechLaser;
        float glow = (aiming ? 0.9f : 0.45f) + 0.2f * MathF.Sin(_clock * (aiming ? 30 : 4));
        SpriteBatch.Draw(Disk, eye, null, LaserRed * (0.35f * glow * fade), 0, new Vector2(16, 16), aiming ? 1.0f : 0.5f,
            SpriteEffects.None, 0);

        if (ending >= firstBlast)
        {
            // going up a piece at a time
            int pops = (int)((ending - firstBlast) / 0.16f);
            for (int n = Math.Max(0, pops - 5); n <= pops; n++)
            {
                float age = ending - firstBlast - n * 0.16f;
                var at = body + new Vector2(Hash(n, 1) * 180 - 100, Hash(n, 2) * 110 - 45);
                DrawExplosion(at, age, 0.55f + Hash(n, 3) * 0.45f, fade);
            }
            return;
        }

        if (boss != null)
        {
            // a thin red line from its eyes onto each line it's about to fire along
            foreach (var strike in boss.Strikes)
            {
                if (strike.Kind != BossStrikeKind.MechLaser || !strike.IsWarning)
                    continue;
                float flicker = (int)(_clock * 24) % 2 == 0 ? 0.7f : 0.35f;
                DrawLine(eye, new Vector2(World.Width, strike.Y), LaserRed * (flicker * _darkWorld), 1.5f);
            }
            if (!aiming)
                DrawCityLasers(body, eye, fade);
        }
    }

    /// <summary>
    /// Every so often its eyes burn a laser into a building out in the city, which blows up and
    /// burns for a while
    /// </summary>
    private void DrawCityLasers(Vector2 body, Vector2 eye, float fade)
    {
        const float every = 2.6f, beam = 0.55f, burn = 4.5f;
        int latest = (int)(_mechClock / every);
        for (int n = Math.Max(0, latest - 2); n <= latest; n++)
        {
            float age = _mechClock - n * every - 0.8f;
            if (age < 0)
                continue;
            // a building somewhere ahead of it (to its left), down among the skyline
            // (always somewhere on screen, so you see what it hits)
            float dir = Hash(n, 9) < 0.5f ? -1 : 1;
            float tx = body.X + dir * (110 + Hash(n, 7) * 260);
            if (tx < 40 || tx > World.Width - 40)
                tx = body.X - dir * (110 + Hash(n, 7) * 260);
            var target = new Vector2(Math.Clamp(tx, 40, World.Width - 40), 225 + Hash(n, 8) * 80);
            if (age < beam)
            {
                float sweep = age / beam;
                var hit = target + new Vector2(-30 + 60 * sweep, 0);
                DrawLine(eye, hit, LaserRed * (0.35f * fade), 4);
                DrawLine(eye, hit, LaserRed * (0.8f * fade), 1.8f);
                SpriteBatch.Draw(Disk, hit, null, FireYellow * (0.6f * fade), 0, new Vector2(16, 16), 0.22f, SpriteEffects.None, 0);
            }
            else if (age < beam + burn)
            {
                float since = age - beam;
                DrawExplosion(target, since, 0.7f, fade * 0.8f);
                // then it burns
                if (since > 0.6f)
                {
                    float flame = (1 - (since - 0.6f) / (burn - 0.6f)) * (0.6f + 0.2f * MathF.Sin(_clock * 17 + n));
                    SpriteBatch.Draw(Disk, target + new Vector2(0, 4), null, FireOrange * (0.3f * flame * fade), 0, new Vector2(16, 16),
                        new Vector2(1.0f, 0.55f), SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, target + new Vector2(2, 1), null, FireYellow * (0.25f * flame * fade), 0, new Vector2(16, 16),
                        new Vector2(0.5f, 0.4f), SpriteEffects.None, 0);
                }
            }
        }
    }

    /// <summary>A blast: a flash, a ball of fire swelling and going dark into smoke</summary>
    private void DrawExplosion(Vector2 at, float age, float size, float alpha)
    {
        if (age < 0 || age > 1.3f)
            return;
        float k = age / 1.3f;
        float radius = size * (0.6f + 1.6f * MathF.Sqrt(k));
        var origin = new Vector2(16, 16);
        // smoke
        SpriteBatch.Draw(Disk, at - new Vector2(0, 14 * k * size), null, new Color(30, 24, 28) * (0.55f * (1 - k) * alpha), 0, origin,
            radius * 1.15f, SpriteEffects.None, 0);
        // fire
        SpriteBatch.Draw(Disk, at, null, FireOrange * ((1 - k) * alpha), 0, origin, radius * 0.9f, SpriteEffects.None, 0);
        SpriteBatch.Draw(Disk, at, null, FireYellow * ((1 - k) * (1 - k) * alpha), 0, origin, radius * 0.55f, SpriteEffects.None, 0);
        if (age < 0.08f)
            SpriteBatch.Draw(Disk, at, null, Color.White * alpha, 0, origin, radius * 0.5f, SpriteEffects.None, 0);
    }

    /// <summary>
    /// One leg: from its hip on the body, up to the knee and down to the foot, where the foot is in
    /// its step (planted and sliding back as it walks, or lifted and swinging forward)
    /// </summary>
    private void DrawMechLeg(Vector2 body, int index, bool far, float fade)
    {
        float s = MechScale;
        // hips along the underside of the body; feet spread out front to back
        float[] hipX = { -11, -4, 4, 11 };
        float[] footX = { -70, -30, 30, 70 };
        var hip = body + new Vector2(hipX[index], 5) * s;

        // the step: legs alternate, the far side half a beat behind
        float phase = (_mechClock / MechStepSeconds + (index % 2) * 0.5f + (far ? 0.25f : 0)) % 1f;
        const float stride = 10f, stance = 0.7f;
        float heading = MechHeading;
        float slide, lift = 0;
        if (phase < stance)
            slide = -heading * (-stride / 2 + stride * (phase / stance));
        else
        {
            float k = (phase - stance) / (1 - stance);
            slide = -heading * (stride / 2 - stride * k);
            lift = 7 * MathF.Sin(k * MathF.PI);
        }
        var foot = new Vector2(body.X + (footX[index] + slide + (far ? 4 : 0)) * s, MechGround - lift * s);

        // the knee: up above the body, a little over half way out to the foot (a spider's leg),
        // rising a little more as the foot lifts. The thigh bar stretches to reach it, and the shin
        // is sized to reach from it down to the foot
        var knee = new Vector2(hip.X + (foot.X - hip.X) * 0.55f, body.Y - 10 * s - lift * s * 0.6f);
        float shinScale = Vector2.Distance(knee, foot) / Vector2.Distance(ShinKnee, ShinFoot);

        var tint = (far ? new Color(85, 75, 95) : MechShade) * fade;

        // the thigh: a bar from the hip to the knee (flipped over when it points left, so its red stays underneath)
        var thigh = knee - hip;
        float thighAngle = MathF.Atan2(thigh.Y, thigh.X);
        var thighFlip = thigh.X < 0 ? SpriteEffects.FlipVertically : SpriteEffects.None;
        SpriteBatch.Draw(_mechParts, hip, MechThigh, tint, thighAngle, new Vector2(0, 15.5f),
            new Vector2(thigh.Length() / MechThigh.Width, s), thighFlip, 0);

        // the shin: from the knee down to the foot (mirrored when the foot's to the right of the knee)
        var shin = foot - knee;
        bool mirror = shin.X > 0;
        var natural = mirror ? new Vector2(ShinKnee.X - ShinFoot.X, ShinFoot.Y - ShinKnee.Y) : ShinFoot - ShinKnee;
        float shinAngle = MathF.Atan2(shin.Y, shin.X) - MathF.Atan2(natural.Y, natural.X);
        var kneeOrigin = mirror ? new Vector2(31 - ShinKnee.X, ShinKnee.Y) : ShinKnee;
        SpriteBatch.Draw(_mechParts, knee, MechShin, tint, shinAngle, kneeOrigin, shinScale,
            mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }

    /// <summary>After the last blast: its pieces flying apart and falling, burning, gone in a couple of seconds</summary>
    private void DrawMechWreck(Vector2 body, float age, float fade)
    {
        if (age > 2.6f)
            return;
        float alpha = fade * Math.Clamp(1 - (age - 1.8f) / 0.8f, 0f, 1f);
        DrawExplosion(body, age, 3.2f, fade);
        var parts = new (Rectangle Part, Vector2 Velocity, float Spin)[]
        {
            (MechHead, new Vector2(-160, -320), -4),
            (MechBody, new Vector2(40, -120), 2),
            (MechThigh, new Vector2(-260, -200), 7),
            (MechThigh, new Vector2(240, -260), -6),
            (MechShin, new Vector2(-120, -380), 5),
            (MechShin, new Vector2(200, -300), -8),
            (MechShin, new Vector2(320, -160), 9),
            (MechThigh, new Vector2(-40, -420), -9),
        };
        foreach (var (part, velocity, spin) in parts)
        {
            var at = body + velocity * age + new Vector2(0, 520 * age * age);
            SpriteBatch.Draw(_mechParts, at, part, MechShade * alpha, spin * age, new Vector2(16, 16), MechScale * 0.9f,
                SpriteEffects.None, 0);
            SpriteBatch.Draw(Disk, at, null, FireOrange * (0.4f * alpha * (0.6f + 0.4f * MathF.Sin(_clock * 25 + spin))), 0,
                new Vector2(16, 16), 0.9f, SpriteEffects.None, 0);
        }
    }

    /// <summary>The mech's laser at Spider-Man, once it fires: from its eyes, then straight across along its line</summary>
    private void DrawMechLaserStrike(BossStrike strike)
    {
        float y = strike.Y, tip = strike.TipX;
        var start = new Vector2(World.Width + 10, y);
        var eye = _mechShowing ? _mechEye : new Vector2(World.Width + 60, 120);
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 50);
        // down from its eyes to the line
        DrawLine(eye, start, LaserRed * 0.45f, 9);
        DrawLine(eye, start, LaserRed, 4);
        DrawLine(eye, start, LaserCore, 1.5f);
        // and along it
        DrawLine(new Vector2(tip, y), start, LaserRed * (0.4f * pulse), 14);
        DrawLine(new Vector2(tip, y), start, LaserRed * pulse, 7);
        DrawLine(new Vector2(tip, y), start, LaserCore, 2.5f);
        SpriteBatch.Draw(Disk, new Vector2(tip, y), null, FireYellow * 0.9f, 0, new Vector2(16, 16), 0.45f, SpriteEffects.None, 0);
    }

    /// <summary>A steady pseudo-random number 0 to 1 for (n, salt): the same every frame</summary>
    private static float Hash(int n, int salt)
    {
        uint h = (uint)(n * 374761393 + salt * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFF) / 65535f;
    }
}
