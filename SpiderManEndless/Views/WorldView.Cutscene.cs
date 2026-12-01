using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The stage-change cutscenes, and the moment after a continue where he stands and looks around.
/// </summary>
/// <remarks>
/// <para>
/// A cutscene is scripted like the intro (<see cref="UI.IntroLayer"/>): everything is worked out
/// from how far into it the simulation is (<see cref="Cutscene.Seconds"/>), so it plays the same
/// every time and pauses with the game. The HUD is hidden while it plays. The simulation keeps the
/// real runner jogging along flat ground out of sight; the Spider-Man drawn here is the scripted
/// one, and he's back exactly where the real one is when control comes back.
/// </para>
/// <para>
/// The change of scenery happens at <see cref="Cutscene.SwitchSeconds"/> and is always hidden: he's
/// off screen and the view whips after him, or the portal flares, or the wall bursts in a flash.
/// </para>
/// <para>
/// The web zip is Insomniac's slingshot: two webs fired out ahead, he pulls back against them
/// until they're taut, then lets the web fling him.
/// </para>
/// </remarks>
public partial class WorldView
{
    // ---- extra poses from the sheet (Textures/spiderman.png) ----

    /// <summary>"Halting": braking hard, leaning back (pulling against the webs)</summary>
    private static readonly SpiderFrames.Frame HaltPose = SpiderFrames.Frame.Feet(6, 414, 48, 31);

    /// <summary>The jab's full reach: an arm straight out in front, firing the webs ahead</summary>
    private static SpiderFrames.Frame ShootPose => SpiderFrames.JabPunch[2];

    /// <summary>"Upward Shoot": arm straight up</summary>
    private static readonly SpiderFrames.Frame ShootUpPose = SpiderFrames.Frame.Feet(437, 1752, 29, 52);

    /// <summary>"Lowering to Ground": crouched (pulling down on the webs, and landing)</summary>
    private static readonly SpiderFrames.Frame CrouchPose = SpiderFrames.Frame.Feet(9, 626, 44, 31);

    /// <summary>Where his hands are relative to his feet in the shooting poses (screen units)</summary>
    private static readonly Vector2 HandsForward = new(66, -46);
    private static readonly Vector2 HandsUp = new(7, -100);
    private static readonly Vector2 HandsBack = new(34, -18);

    // where the scripted Spider-Man is this frame, for the effects drawn around him
    private Vector2 _cutsceneSpidey;

    /// <summary>Where the portal stands (screen x), going in and coming out</summary>
    private const float PortalInX = 590, PortalOutX = 92;
    private const int PortalCell = 150;

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private static float Phase(float t, float start, float end) => Math.Clamp((t - start) / (end - start), 0f, 1f);

    /// <summary>
    /// How far the change between stages has got for the backdrop and the tiles: 0 = the old stage,
    /// 1 = the new. It snaps over at the cutscene's change of scenery (which is hidden), except
    /// sinking from the subway under the bay, which fades across while he runs
    /// </summary>
    private static float CutsceneFade(Cutscene cutscene)
        => cutscene.Kind == TransitionKind.TileBlend
            ? Smooth((cutscene.Seconds - cutscene.SwitchSeconds + 0.6f) / 1.2f)
            : cutscene.Switched ? 1 : 0;

    /// <summary>Draws one of his frames, scaled and faded (for the cutscenes)</summary>
    private void DrawPose(SpiderFrames.Frame frame, Vector2 feet, float scale = 1, float rotation = 0, float alpha = 1,
        SpriteEffects effects = SpriteEffects.None)
    {
        var origin = effects == SpriteEffects.FlipHorizontally
            ? new Vector2(frame.Source.Width - frame.Origin.X, frame.Origin.Y)
            : frame.Origin;
        SpriteBatch.Draw(_spidey, new Vector2(MathF.Round(feet.X), MathF.Round(feet.Y)), frame.Source, _spideyTint * alpha,
            rotation, origin, PixelScale * scale, effects, 0);
    }

    private void DrawWeb(Vector2 from, Vector2 to, float alpha = 1)
    {
        DrawLine(from, to, Color.Black * (0.35f * alpha), 5);
        DrawLine(from, to, RopeColor * alpha, 2.5f);
    }

    /// <summary>A web shooting out from his hand toward its anchor, then holding</summary>
    private void DrawShootingWeb(Vector2 hand, Vector2 anchor, float shot)
    {
        if (shot <= 0)
            return;
        DrawWeb(hand, Vector2.Lerp(hand, anchor, shot));
    }

    private SpiderFrames.Frame FlipFrame(float t) => SpiderFrames.Flip[(int)(t / 0.06f) % SpiderFrames.Flip.Length];

    private SpiderFrames.Frame RunFrame(RooftopTrack track)
        => SpiderFrames.Running[(int)(track.ScrollX / 30) % SpiderFrames.Running.Length];

    /// <summary>
    /// The scripted Spider-Man for the cutscene playing now (drawn instead of the normal one)
    /// </summary>
    private void DrawCutscene(RooftopTrack track, Runner runner, Cutscene cutscene)
    {
        _spideyTint = Color.White;
        _drawnSpidey.Clear();
        float t = cutscene.Seconds;
        var ground = new Vector2(RooftopTrack.RunnerX, MathF.Round(runner.FeetY));
        switch (cutscene.Kind)
        {
            case TransitionKind.ZipUp:
            case TransitionKind.ZipDown:
            case TransitionKind.ZipAcross:
            case TransitionKind.ZipIntoBuilding:
                DrawWebZip(track, cutscene, ground, t);
                break;
            case TransitionKind.Portal:
                DrawPortalScene(track, cutscene, ground, t);
                break;
            case TransitionKind.BreakWall:
                DrawWallScene(track, cutscene, ground, t);
                break;
            default:
                // he just keeps running while it all changes around him
                DrawPose(RunFrame(track), ground);
                _cutsceneSpidey = ground;
                break;
        }
    }

    // ================================================================================
    // the web zip
    // ================================================================================

    // the timeline every web zip shares
    private const float PlantEnd = 0.12f;       // plants his feet
    private const float ShootEnd = 0.3f;        // two webs out
    private const float PullEnd = 0.85f;        // pulls back until they're taut
    // ...then the launch, until the change of scenery, then he arrives in the new stage

    private void DrawWebZip(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        var kind = cutscene.Kind;
        float S = cutscene.SwitchSeconds, D = cutscene.Duration;
        bool up = kind == TransitionKind.ZipUp;
        bool down = kind == TransitionKind.ZipDown;
        bool far = kind is TransitionKind.ZipAcross or TransitionKind.ZipIntoBuilding;

        // where the two webs stick: up high for a zip up, high behind him to dive down from,
        // far off ahead for a zip into the distance
        Vector2 anchorA, anchorB, pullTo;
        if (up)
        {
            anchorA = new Vector2(ground.X - 60, -30);
            anchorB = new Vector2(ground.X + 90, -30);
            pullTo = ground + new Vector2(0, 8);
        }
        else if (down)
        {
            anchorA = new Vector2(ground.X + 170, ground.Y + 6);
            anchorB = new Vector2(ground.X + 250, ground.Y + 6);
            pullTo = ground + new Vector2(-70, -150);
        }
        else
        {
            anchorA = new Vector2(World.Width + 40, ground.Y - 200);
            anchorB = new Vector2(World.Width + 40, ground.Y - 110);
            pullTo = ground + new Vector2(-80, 0);
        }
        var vanish = kind == TransitionKind.ZipIntoBuilding ? new Vector2(610, 175) : new Vector2(660, 150);

        if (t < S)
        {
            if (kind == TransitionKind.ZipIntoBuilding)
                DrawDistantTower(vanish, Phase(t, 0.2f, 0.9f), t >= S - 0.12f);

            if (t < PlantEnd)
            {
                DrawPose(HaltPose, ground);
                _cutsceneSpidey = ground;
                return;
            }
            if (t < PullEnd)
            {
                // fire the two webs, then pull back against them (a down zip hops up and back first)
                float pull = Smooth(Phase(t, ShootEnd, PullEnd));
                var feet = Vector2.Lerp(ground, pullTo, pull);
                if (pull > 0.85f)
                    feet += new Vector2((float)Math.Sin(t * 90) * 1.5f, 0);    // straining
                var pose = t < ShootEnd ? (up ? ShootUpPose : ShootPose) : (down ? SpiderFrames.Apex : CrouchPose);
                var hands = feet + (t < ShootEnd ? (up ? HandsUp : HandsForward) : down ? new Vector2(12, -48) : HandsBack);
                float shot = Phase(t, PlantEnd, ShootEnd);
                DrawShootingWeb(hands, anchorA, shot);
                DrawShootingWeb(hands + new Vector2(0, 4), anchorB, Phase(t, PlantEnd + 0.04f, ShootEnd + 0.04f));
                DrawPose(pose, feet);
                _cutsceneSpidey = feet;
                return;
            }

            // let go: flung off
            float fly = Phase(t, PullEnd, S);
            Vector2 at;
            float scale = 1;
            if (up)
                at = Vector2.Lerp(pullTo, new Vector2(ground.X + 40, -140), fly * fly);
            else if (down)
                at = Vector2.Lerp(pullTo, new Vector2(ground.X + 260, World.Height + 160), fly * fly);
            else
            {
                at = Vector2.Lerp(pullTo, vanish, Smooth(fly));
                scale = MathHelper.Lerp(1f, 0.12f, Smooth(fly));
            }

            // the webs snap back for a moment
            if (fly < 0.2f)
            {
                float a = 1 - fly / 0.2f;
                DrawWeb(at + HandsBack * scale, Vector2.Lerp(at, anchorA, 0.5f), a);
                DrawWeb(at + HandsBack * scale, Vector2.Lerp(at, anchorB, 0.5f), a);
            }
            DrawZipTrail(at, up ? new Vector2(0, 1) : down ? new Vector2(-0.6f, -1) : new Vector2(-1, 0.2f), scale, fly);
            DrawPose(FlipFrame(t), at, scale);
            _cutsceneSpidey = at;
            return;
        }

        // ---- arriving in the new stage ----
        float land = D - 0.35f;
        if (t >= land)
        {
            // touchdown: a crouch, then he's off running (and the player has him back)
            DrawPose(t < land + 0.16f ? CrouchPose : RunFrame(track), ground);
            _cutsceneSpidey = ground;
            return;
        }

        float a2 = Phase(t, S, land);
        Vector2 pos;
        float s2 = 1;
        SpiderFrames.Frame frame;
        if (up)
        {
            // shoots up from below, tops out, drops onto the roof
            float peak = 110;
            float rise = 0.55f;
            if (a2 < rise)
                pos = new Vector2(ground.X - 30 + 30 * a2, MathHelper.Lerp(World.Height + 100, peak, Smooth(a2 / rise)));
            else
                pos = new Vector2(ground.X, MathHelper.Lerp(peak, ground.Y, Phase(a2, rise, 1) * Phase(a2, rise, 1)));
            frame = a2 < rise * 0.8f ? FlipFrame(t) : a2 < rise + 0.1f ? SpiderFrames.Apex : SpiderFrames.Falling;
        }
        else if (down)
        {
            // drops in from the top (down through a vent into the tunnel)
            pos = new Vector2(ground.X + 20 * (1 - a2), MathHelper.Lerp(-80, ground.Y, a2 * a2));
            frame = a2 < 0.3f ? FlipFrame(t) : SpiderFrames.Falling;
        }
        else
        {
            // flies in out of the distance, growing, and comes down on the roof
            var from = kind == TransitionKind.ZipIntoBuilding ? new Vector2(140, -60) : new Vector2(640, 140);
            float e = Smooth(a2);
            pos = Vector2.Lerp(from, ground, e) + new Vector2(0, -90 * MathF.Sin(MathF.PI * e) * (kind == TransitionKind.ZipIntoBuilding ? 0 : 1));
            s2 = kind == TransitionKind.ZipIntoBuilding ? 1 : MathHelper.Lerp(0.12f, 1f, e);
            frame = a2 < 0.75f ? FlipFrame(t) : SpiderFrames.Falling;
            if (kind == TransitionKind.ZipIntoBuilding)
                DrawGlassShards(t - S);
        }
        DrawPose(frame, pos, s2);
        _cutsceneSpidey = pos;
    }

    /// <summary>Streaks left behind him as he's flung</summary>
    private void DrawZipTrail(Vector2 at, Vector2 back, float scale, float progress)
    {
        back.Normalize();
        float alpha = 0.6f * (1 - progress * 0.5f);
        for (int i = 0; i < 5; i++)
        {
            var side = new Vector2(-back.Y, back.X) * ((i - 2) * 7 * scale);
            var start = at + side + back * (10 * scale) + new Vector2(0, -24 * scale);
            DrawLine(start, start + back * ((60 + 25 * (i % 3)) * scale), Color.White * alpha, 2);
        }
    }

    /// <summary>The Oscorp tower off in the distance he zips toward (it lights up as he arrives)</summary>
    private void DrawDistantTower(Vector2 at, float appear, bool impact)
    {
        float alpha = Smooth(appear);
        if (alpha <= 0)
            return;
        var body = new Color(26, 34, 46) * alpha;
        Fill(new RectangleF(at.X - 26, at.Y - 40, 52, 380), body);
        Fill(new RectangleF(at.X - 18, at.Y - 62, 36, 24), body);
        Fill(new RectangleF(at.X - 2, at.Y - 90, 4, 30), body);
        // rows of lit windows, and the big green sign
        for (int row = 0; row < 14; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                if ((row * 7 + col * 3) % 5 == 0)
                    continue;
                Fill(new RectangleF(at.X - 20 + col * 11, at.Y - 30 + row * 16, 6, 8), new Color(120, 210, 255) * (0.5f * alpha));
            }
        }
        Fill(new RectangleF(at.X - 22, at.Y - 34, 44, 6), new Color(110, 230, 80) * alpha);
        if (impact)
            Fill(new RectangleF(at.X - 30, at.Y - 50, 60, 60), Color.White * 0.9f);
    }

    /// <summary>Broken glass raining down after he crashes in through Oscorp's window</summary>
    private void DrawGlassShards(float since)
    {
        for (int i = 0; i < 18; i++)
        {
            uint hash = (uint)(i * 2654435761u);
            float x = 90 + (hash % 160);
            float vy = 260 + (hash >> 8) % 200;
            float y = -20 + vy * since + 300 * since * since - (hash >> 16) % 60;
            if (y > World.Height)
                continue;
            float size = 3 + (hash >> 20) % 5;
            Fill(new RectangleF(x + since * ((hash >> 4) % 80 - 40), y, size, size * 0.6f),
                new Color(190, 235, 255) * (0.85f * (1 - Phase(since, 0.6f, 1.2f))));
        }
    }

    // ================================================================================
    // the portal
    // ================================================================================

    private void DrawPortal(Texture2D sheet, float x, float groundY, float scale, float t, float alpha = 1)
    {
        if (sheet == null || scale <= 0.01f)
            return;
        int frame = (int)(t * 20) % 16;
        var source = new Rectangle(frame % 8 * PortalCell, frame / 8 * PortalCell, PortalCell, PortalCell);
        SpriteBatch.Draw(sheet, new Vector2(MathF.Round(x), MathF.Round(groundY + 2)), source, Color.White * alpha, 0,
            new Vector2(PortalCell / 2f, PortalCell), scale, SpriteEffects.None, 0);
    }

    /// <summary>The middle of the portal's window, for him to leap into or fly out of</summary>
    private static Vector2 PortalMouth(float x, float groundY) => new(x, groundY - 80);

    private void DrawPortalScene(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        float S = cutscene.SwitchSeconds, D = cutscene.Duration;
        var sheet = StageArt.Portal;
        if (t < S)
        {
            // the portal builds itself up on the roof ahead
            float open = Smooth(Phase(t, 0, 0.5f));
            DrawPortal(sheet, PortalInX, ground.Y, open, t);

            Vector2 feet;
            SpiderFrames.Frame frame;
            float scale = 1, alpha = 1;
            if (t < 0.5f)
            {
                feet = ground;
                frame = RunFrame(track);
            }
            else if (t < 1.0f)
            {
                // runs up to it
                feet = new Vector2(MathHelper.Lerp(ground.X, 430, Smooth(Phase(t, 0.5f, 1.0f))), ground.Y);
                frame = RunFrame(track);
            }
            else
            {
                // and leaps in, shrinking into the light
                float leap = Phase(t, 1.0f, 1.35f);
                var mouth = PortalMouth(PortalInX, ground.Y) + new Vector2(0, 30);
                feet = Vector2.Lerp(new Vector2(430, ground.Y), mouth, Smooth(leap)) + new Vector2(0, -40 * MathF.Sin(MathF.PI * leap));
                frame = FlipFrame(t);
                scale = MathHelper.Lerp(1, 0.25f, leap * leap);
                alpha = 1 - Phase(leap, 0.75f, 1);
            }
            DrawPose(frame, feet, scale, 0, alpha);
            _cutsceneSpidey = feet;
            return;
        }

        // the other side: a portal stands behind him and he comes flying out of it
        float close = Phase(t, D - 0.45f, D);
        DrawPortal(sheet, PortalOutX, ground.Y, 1 - Smooth(close), t);
        float land = D - 0.45f;
        if (t >= land)
        {
            DrawPose(t < land + 0.16f ? CrouchPose : RunFrame(track), ground);
            _cutsceneSpidey = ground;
            return;
        }
        float a = Phase(t, S + 0.15f, land);
        var start = PortalMouth(PortalOutX, ground.Y) + new Vector2(0, 30);
        var pos = Vector2.Lerp(start, ground, Smooth(a)) + new Vector2(0, -70 * MathF.Sin(MathF.PI * a));
        if (t < S + 0.15f)
            return;     // still inside
        DrawPose(a < 0.7f ? FlipFrame(t) : SpiderFrames.Falling, pos, MathHelper.Lerp(0.3f, 1, Smooth(a * 2)));
        _cutsceneSpidey = pos;
    }

    // ================================================================================
    // smashing through the wall (out of Oscorp)
    // ================================================================================

    private const float WallWidth = 74;
    private const float WallHitAt = 0.8f;

    /// <summary>Where the wall's left side is (screen x) as it comes up on him</summary>
    private static float WallX(float t) => MathHelper.Lerp(World.Width + 20, RooftopTrack.RunnerX + 26, Smooth(Phase(t, 0, WallHitAt)));

    private void DrawWallScene(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        float S = cutscene.SwitchSeconds;
        if (t < WallHitAt)
            DrawLabWall(WallX(t), 1);

        // runs at it, then a flying punch through
        SpiderFrames.Frame frame;
        if (t < 0.55f)
            frame = RunFrame(track);
        else if (t < 1.25f)
        {
            float punch = Phase(t, 0.55f, 1.25f);
            frame = SpiderFrames.JabPunch[Math.Min(SpiderFrames.JabPunch.Length - 1, (int)(punch * SpiderFrames.JabPunch.Length))];
        }
        else
            frame = RunFrame(track);
        DrawPose(frame, ground);
        _cutsceneSpidey = ground;

        if (t >= WallHitAt)
            DrawWallDebris(t - WallHitAt, WallX(WallHitAt), ground.Y, t < S);
    }

    private static readonly Color WallSteel = new(78, 88, 98);
    private static readonly Color WallDark = new(40, 46, 54);
    private static readonly Color WallStripe = new(240, 190, 40);

    /// <summary>A slab of Oscorp's steel wall, floor to ceiling, with a hazard stripe and rivets</summary>
    private void DrawLabWall(float x, float alpha)
    {
        Fill(new RectangleF(x, 0, WallWidth, World.Height), WallSteel * alpha);
        Fill(new RectangleF(x, 0, 4, World.Height), WallDark * alpha);
        Fill(new RectangleF(x + WallWidth - 4, 0, 4, World.Height), WallDark * alpha);
        for (float y = 20; y < World.Height; y += 60)
        {
            Fill(new RectangleF(x + 10, y, 6, 6), WallDark * alpha);
            Fill(new RectangleF(x + WallWidth - 16, y, 6, 6), WallDark * alpha);
        }
        // the yellow and black stripe across the middle
        for (int i = 0; i < 6; i++)
        {
            Fill(new RectangleF(x + 4 + i * 12, 300, 6, 18), WallStripe * alpha);
            Fill(new RectangleF(x + 10 + i * 12, 300, 6, 18), WallDark * alpha);
        }
    }

    /// <summary>The wall bursting: chunks of it flying off ahead of him (the old stage's, then they keep going)</summary>
    private void DrawWallDebris(float since, float wallX, float groundY, bool before)
    {
        for (int i = 0; i < 26; i++)
        {
            uint hash = (uint)((i + 3) * 2654435761u);
            float y0 = 40 + hash % 400;
            float vx = 380 + (hash >> 6) % 520;
            float vy = -260 + (float)((hash >> 12) % 360);
            float x = wallX + (hash >> 3) % (int)WallWidth + vx * since;
            float y = y0 + vy * since + 520 * since * since;
            if (y > World.Height + 20 || x > World.Width + 40)
                continue;
            float size = 8 + (hash >> 18) % 16;
            float spin = (hash & 1) == 0 ? 1 : -1;
            var color = (hash >> 22) % 5 == 0 ? WallStripe : (hash >> 22) % 2 == 0 ? WallSteel : WallDark;
            SpriteBatch.Draw(Stack.BlankTexture, new Vector2(x, y), null, color, spin * since * 9 + i,
                new Vector2(0.5f), new Vector2(size, size * 0.7f), SpriteEffects.None, 0);
        }
    }

    // ================================================================================
    // covers: hiding the change of scenery
    // ================================================================================

    /// <summary>
    /// Whatever hides the moment the scenery changes over, drawn over everything: the view whipping
    /// after him (a zip), the portal's light, the flash of the wall breaking
    /// </summary>
    private void DrawCutsceneCover(Cutscene cutscene, float left, float right, float top, float bottom)
    {
        float t = cutscene.Seconds, S = cutscene.SwitchSeconds;
        var screen = new RectangleF(left, top, right - left, bottom - top);
        switch (cutscene.Kind)
        {
            case TransitionKind.ZipUp:
            case TransitionKind.ZipDown:
            {
                // a whip of motion streaks, up or down after him
                float a = 1 - Math.Abs(t - S) / 0.22f;
                if (a <= 0)
                    return;
                Fill(screen, new Color(235, 245, 255) * (0.85f * Smooth(a)));
                int dir = cutscene.Kind == TransitionKind.ZipUp ? 1 : -1;
                for (int i = 0; i < 26; i++)
                {
                    uint hash = (uint)(i * 2654435761u);
                    float x = left + (hash % 1000) / 1000f * (right - left);
                    float length = 120 + (hash >> 10) % 220;
                    float y = top + ((hash >> 20) % 480 + dir * (t - S) * 2400) % (bottom - top + length) - length;
                    Fill(new RectangleF(x, y, 3, length), Color.White * Smooth(a));
                }
                break;
            }
            case TransitionKind.ZipAcross:
            case TransitionKind.ZipIntoBuilding:
            {
                // he disappears into the distance in a white burst
                float a = 1 - Math.Abs(t - S) / 0.2f;
                if (a > 0)
                    Fill(screen, Color.White * Smooth(a));
                break;
            }
            case TransitionKind.Portal:
            {
                // the portal floods the screen with light
                float a = 1 - Math.Abs(t - S) / 0.3f;
                if (a > 0)
                {
                    Fill(screen, new Color(120, 190, 255) * (0.9f * Smooth(a)));
                    Fill(screen, Color.White * (0.8f * Smooth(a * 1.4f - 0.4f)));
                }
                break;
            }
            case TransitionKind.BreakWall:
            {
                // the flash of the impact, held while the scenery changes
                float a = t < WallHitAt ? 0 : t < S ? Phase(t, WallHitAt, WallHitAt + 0.06f) : 1 - Phase(t, S + 0.05f, S + 0.4f);
                if (a > 0)
                    Fill(screen, Color.White * (0.95f * a));
                break;
            }
            case TransitionKind.TileBlend:
            {
                // bubbles rising as the tunnel sinks under the bay
                float a = Phase(t, S - 0.6f, S) * (1 - Phase(t, S + 0.6f, cutscene.Duration));
                if (a <= 0)
                    return;
                for (int i = 0; i < 40; i++)
                {
                    uint hash = (uint)(i * 2654435761u);
                    float x = left + (hash % 1000) / 1000f * (right - left);
                    float speed = 120 + (hash >> 10) % 160;
                    float y = bottom - ((hash >> 20) % 480 + t * speed) % (bottom - top + 20);
                    float size = 3 + (hash >> 16) % 6;
                    Fill(new RectangleF(x + 6 * MathF.Sin(t * 5 + i), y, size, size), new Color(170, 230, 255) * (0.6f * a));
                }
                break;
            }
        }
    }

    // ================================================================================
    // after a continue: he gets his bearings
    // ================================================================================

    /// <summary>
    /// Standing on the roof, looking back over his shoulder, then ahead, before the city starts
    /// moving again (see <see cref="World.ReadySeconds"/>)
    /// </summary>
    private void DrawLookingAround(Runner runner, float readySeconds)
    {
        _spideyTint = SpideyTint(_session.World.Hazards);
        _drawnSpidey.Clear();
        float elapsed = World.ReadyAfterContinueSeconds - readySeconds;
        var frames = UI.MenuSpiderFrames.Standing;
        var frame = frames[(int)(elapsed / 0.12f) % frames.Length];
        // ahead, back over his shoulder, ahead again
        bool lookingBack = elapsed > 0.35f && elapsed < 0.95f;
        var feet = new Vector2(RooftopTrack.RunnerX, MathF.Round(runner.FeetY));
        DrawPose(frame, feet, 1, 0, 1, lookingBack ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        _drawnSpidey.Add((frame, feet, 0));
    }
}
