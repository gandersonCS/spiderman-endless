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
        DrawLine(from, to, _webColor * alpha, 2.5f);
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
            case TransitionKind.SkyDive:
                DrawSkyDive(track, cutscene, ground, t);
                break;
            case TransitionKind.BreakIn:
                DrawBreakIn(track, cutscene, ground, t);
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
            // up and ahead: he goes out diagonally
            anchorA = new Vector2(ground.X + 170, -30);
            anchorB = new Vector2(ground.X + 290, -20);
            pullTo = ground + new Vector2(-40, 8);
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
        var vanish = kind == TransitionKind.ZipIntoBuilding ? TowerWindow : new Vector2(660, 150);
        if (kind == TransitionKind.ZipIntoBuilding)
        {
            // webs up at the tower's face beside the window he's going through
            anchorA = TowerWindow + new Vector2(-24, -40);
            anchorB = TowerWindow + new Vector2(24, -50);
            pullTo = ground + new Vector2(-50, 4);
        }

        if (t < S)
        {
            if (kind == TransitionKind.ZipIntoBuilding)
                DrawOscorpTower(Phase(t, 0, 0.6f), t >= TowerCrashAt ? t - TowerCrashAt : -1);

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
                at = Vector2.Lerp(pullTo, new Vector2(ground.X + 460, -160), fly * fly);
            else if (down)
                at = Vector2.Lerp(pullTo, new Vector2(ground.X + 260, World.Height + 160), fly * fly);
            else if (kind == TransitionKind.ZipIntoBuilding)
            {
                // a swing up at the window, feet first: an arc, getting smaller as he gets there
                float e = Smooth(Phase(t, PullEnd, TowerCrashAt));
                at = Vector2.Lerp(pullTo, vanish, e) + new Vector2(-60 * MathF.Sin(MathF.PI * e), 40 * MathF.Sin(MathF.PI * e));
                scale = MathHelper.Lerp(1f, 0.55f, e);
                if (t >= TowerCrashAt)
                {
                    // through the glass and gone
                    _cutsceneSpidey = vanish;
                    return;
                }
            }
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
            DrawZipTrail(at, up ? new Vector2(-0.8f, 1) : down ? new Vector2(-0.6f, -1) : new Vector2(-1, 0.2f), scale, fly);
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
            // shoots up diagonally from below and behind, tops out, drops onto the roof
            float peak = 110;
            float rise = 0.55f;
            if (a2 < rise)
            {
                float r = Smooth(a2 / rise);
                pos = new Vector2(MathHelper.Lerp(ground.X - 260, ground.X - 20, r), MathHelper.Lerp(World.Height + 100, peak, r));
            }
            else
                pos = new Vector2(MathHelper.Lerp(ground.X - 20, ground.X, Phase(a2, rise, 1)),
                    MathHelper.Lerp(peak, ground.Y, Phase(a2, rise, 1) * Phase(a2, rise, 1)));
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
            var from = kind == TransitionKind.ZipIntoBuilding ? new Vector2(-40, 120) : new Vector2(640, 140);
            float e = Smooth(a2);
            pos = Vector2.Lerp(from, ground, e) + new Vector2(0, -90 * MathF.Sin(MathF.PI * e) * (kind == TransitionKind.ZipIntoBuilding ? 0 : 1));
            s2 = kind == TransitionKind.ZipIntoBuilding ? 1 : MathHelper.Lerp(0.12f, 1f, e);
            frame = a2 < 0.75f ? FlipFrame(t) : SpiderFrames.Falling;
            if (kind == TransitionKind.ZipIntoBuilding)
            {
                // in through the lab's window on the left, glass bursting in with him
                DrawGlassBurst(new Vector2(0, 150), new Vector2(1, 0.2f), t - S, 1);
            }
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

    // ---- Oscorp tower (NY -> Oscorp, like Spider-Man Unlimited: swing up and crash in a window) ----

    /// <summary>The window he goes through (screen), up on the tower's face</summary>
    private static readonly Vector2 TowerWindow = new(560, 150);

    /// <summary>When he hits the glass</summary>
    private const float TowerCrashAt = 1.32f;

    private static readonly Color TowerBody = new(30, 40, 54);
    private static readonly Color TowerGlass = new(96, 150, 190);

    /// <summary>
    /// The Oscorp tower rising up in the middle distance on the right: glass floors and a green
    /// sign, with the window he's aiming at. It shatters when he hits it (crash >= 0: seconds since)
    /// </summary>
    private void DrawOscorpTower(float appear, float crash)
    {
        float alpha = Smooth(appear);
        if (alpha <= 0)
            return;
        float rise = (1 - alpha) * 180;
        float x = TowerWindow.X - 110, top = 20 + rise, width = 230;
        Fill(new RectangleF(x, top, width, World.Height), TowerBody * alpha);
        Fill(new RectangleF(x + 40, top - 40, width - 80, 44), TowerBody * alpha);
        Fill(new RectangleF(x + width / 2 - 2, top - 90, 4, 52), TowerBody * alpha);
        // floors of glass
        for (float y = top + 30; y < World.Height; y += 46)
        {
            for (float wx = x + 10; wx < x + width - 10; wx += 36)
                Fill(new RectangleF(wx, y, 30, 34), TowerGlass * (0.55f * alpha));
        }
        // the green OSCORP sign
        Fill(new RectangleF(x + 30, top + 4, width - 60, 16), new Color(110, 230, 80) * alpha);

        // the target window: brighter, and then gone
        var window = new RectangleF(TowerWindow.X - 30, TowerWindow.Y + rise - 34, 60, 70);
        if (crash < 0)
            Fill(window, new Color(170, 220, 250) * (0.85f * alpha));
        else
        {
            Fill(window, new Color(10, 14, 20) * alpha);
            Fill(window, Color.White * (1 - Phase(crash, 0, 0.18f)));
            DrawGlassBurst(TowerWindow + new Vector2(0, rise), new Vector2(0.2f, 1), crash, 0.6f);
        }
    }

    /// <summary>A pane of glass bursting outward from where it broke, the pieces spinning and falling</summary>
    private void DrawGlassBurst(Vector2 at, Vector2 direction, float since, float scale)
    {
        if (since < 0)
            return;
        float fade = 1 - Phase(since, 0.7f, 1.4f);
        if (fade <= 0)
            return;
        for (int i = 0; i < 24; i++)
        {
            uint hash = (uint)((i + 7) * 2654435761u);
            float speed = (180 + (hash >> 4) % 320) * scale;
            float spread = ((hash >> 12) % 100 / 100f - 0.5f) * 1.6f;
            var dir = Vector2.Normalize(direction + new Vector2(-direction.Y, direction.X) * spread);
            var p = at + dir * speed * since + new Vector2(0, 420 * since * since * scale);
            float size = (4 + (hash >> 20) % 8) * scale;
            SpriteBatch.Draw(Stack.BlankTexture, p, null, new Color(200, 240, 255) * (0.9f * fade), since * 8 * ((hash & 1) == 0 ? 1 : -1) + i,
                new Vector2(0.5f), new Vector2(size, size * 0.55f), SpriteEffects.None, 0);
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
        bool venom = cutscene.To == StageId.VenomWorld;
        var inSheet = venom ? StageArt.PortalRed ?? StageArt.Portal : StageArt.Portal;
        if (t < S)
        {
            if (cutscene.HasTentacles)
                DrawDraggedIn(track, cutscene, ground, t, inSheet);
            else
                DrawJumpIn(track, ground, t, inSheet);
            return;
        }

        // the other side: a portal stands behind him and he comes flying out of it
        var outSheet = venom ? StageArt.PortalRed ?? StageArt.Portal : StageArt.Portal;
        float close = Phase(t, D - 0.45f, D);
        DrawPortal(outSheet, PortalOutX, ground.Y, 1 - Smooth(close), t);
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

    /// <summary>Anywhere ordinary: the portal opens ahead and he runs and dives in</summary>
    private void DrawJumpIn(RooftopTrack track, Vector2 ground, float t, Texture2D sheet)
    {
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
            feet = new Vector2(MathHelper.Lerp(ground.X, 430, Smooth(Phase(t, 0.5f, 1.0f))), ground.Y);
            frame = RunFrame(track);
        }
        else
        {
            float leap = Phase(t, 1.0f, 1.35f);
            var mouth = PortalMouth(PortalInX, ground.Y) + new Vector2(0, 30);
            feet = Vector2.Lerp(new Vector2(430, ground.Y), mouth, Smooth(leap)) + new Vector2(0, -40 * MathF.Sin(MathF.PI * leap));
            frame = FlipFrame(t);
            scale = MathHelper.Lerp(1, 0.25f, leap * leap);
            alpha = 1 - Phase(leap, 0.75f, 1);
        }
        DrawPose(frame, feet, scale, 0, alpha);
        _cutsceneSpidey = feet;
    }

    // the dragged-in timeline
    private const float SeePortalAt = 0.45f;   // he sees it and skids
    private const float TurnAt = 0.62f;        // and turns to run
    private const float ReachAt = 0.7f;        // the tentacles shoot out...
    private const float GrabAt = 0.95f;        // ...and catch him
    private const float YankAt = 1.15f;        // then haul him in
    private const float GoneAt = 1.5f;

    /// <summary>
    /// Into VenomWorld (black symbiote tentacles, a red portal) or Nueva York (robotic blue spider
    /// legs): the portal opens, he sees it and tries to run, and it grabs him and drags him in
    /// </summary>
    private void DrawDraggedIn(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t, Texture2D portal)
    {
        var tentacles = cutscene.To == StageId.VenomWorld ? StageArt.SymbioteTentacles : StageArt.TechTentacles;
        DrawPortal(portal, PortalInX, ground.Y, Smooth(Phase(t, 0, 0.4f)), t);
        var mouth = PortalMouth(PortalInX, ground.Y);

        // where he is: running, skidding, running away (back the way he came), then hauled off
        Vector2 feet = ground;
        SpiderFrames.Frame frame;
        var facing = SpriteEffects.None;
        float scale = 1, alpha = 1, rotation = 0;
        float away = 0;
        if (t < SeePortalAt)
            frame = RunFrame(track);
        else if (t < TurnAt)
        {
            frame = HaltPose;
            feet += new Vector2((float)Math.Sin(t * 80) * 1.5f, 0);
        }
        else if (t < GrabAt)
        {
            // running for it, the other way
            away = Smooth(Phase(t, TurnAt, GrabAt)) * 46;
            feet = ground + new Vector2(-away, 0);
            frame = RunFrame(track);
            facing = SpriteEffects.FlipHorizontally;
        }
        else if (t < YankAt)
        {
            // caught: lifted off his feet, struggling
            away = 46;
            float lift = Smooth(Phase(t, GrabAt, YankAt));
            feet = ground + new Vector2(-away + 10 * lift, -30 * lift + (float)Math.Sin(t * 60) * 2);
            frame = SpiderFrames.Falling;
            facing = SpriteEffects.FlipHorizontally;
            rotation = -0.3f * lift;
        }
        else
        {
            // dragged backwards through the air and into the light
            float yank = Phase(t, YankAt, GoneAt);
            var from = ground + new Vector2(-36, -30);
            feet = Vector2.Lerp(from, mouth + new Vector2(0, 30), yank * yank);
            frame = SpiderFrames.Falling;
            facing = SpriteEffects.FlipHorizontally;
            rotation = -0.3f - 1.2f * yank;
            scale = MathHelper.Lerp(1, 0.3f, yank * yank);
            alpha = 1 - Phase(yank, 0.8f, 1);
        }

        // the tentacles: out of the portal toward him, then wrapped round him and pulling
        if (t >= ReachAt && tentacles != null)
        {
            var body = feet + new Vector2(0, -26 * scale);
            float reach = Smooth(Phase(t, ReachAt, GrabAt));
            for (int i = 0; i < 3; i++)
            {
                var root = mouth + new Vector2(-18, -22 + i * 22);
                // spread around his middle, a little apart
                var target = body + new Vector2(-6 + 8 * i, -14 + 14 * i);
                var tip = Vector2.Lerp(root, target, reach);
                // a wriggle as they come, less once they've got him
                tip += new Vector2(0, MathF.Sin(t * 22 + i * 2.1f) * (t < GrabAt ? 10 : 3));
                DrawTentacle(tentacles, i == 1 ? 2 : i == 0 ? 1 : 3, root, tip, alpha);
            }
        }

        DrawPose(frame, feet, scale, rotation, alpha, facing);
        _cutsceneSpidey = feet;
    }

    private const int TentacleCell = 120, TentacleHeight = 96;

    /// <summary>One tentacle from the sheet, stretched from its root to its tip (the cell's bottom is the root)</summary>
    private void DrawTentacle(Texture2D sheet, int index, Vector2 root, Vector2 tip, float alpha)
    {
        var line = tip - root;
        float length = line.Length();
        if (length < 2)
            return;
        float rotation = MathF.Atan2(line.Y, line.X) + MathF.PI / 2;
        var source = new Rectangle(index * TentacleCell, 0, TentacleCell, TentacleHeight);
        SpriteBatch.Draw(sheet, root, source, Color.White * alpha, rotation, new Vector2(TentacleCell / 2f, TentacleHeight),
            new Vector2(1.3f, length / (TentacleHeight - 4)), SpriteEffects.None, 0);
    }

    // ================================================================================
    // smashing through the wall (out of Oscorp)
    // ================================================================================

    /// <summary>When his fist goes through the glass</summary>
    private const float WallHitAt = 0.8f;

    /// <summary>Where the lab's big window is (screen x of its left edge) as he runs up to it</summary>
    private static float WindowX(float t) => MathHelper.Lerp(World.Width + 20, RooftopTrack.RunnerX + 26, Smooth(Phase(t, 0, WallHitAt)));

    private const float WindowWidth = 60;

    /// <summary>
    /// Out of Oscorp (like Spider-Man Unlimited): he punches out through the lab's window, falls
    /// past the outside of the tower with the glass, and lands on a rooftop in the city
    /// </summary>
    private void DrawWallScene(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        float S = cutscene.SwitchSeconds, D = cutscene.Duration;
        if (t < S)
        {
            if (t < WallHitAt)
                DrawLabWindow(WindowX(t));
            SpiderFrames.Frame frame;
            if (t < 0.55f)
                frame = RunFrame(track);
            else
            {
                float punch = Phase(t, 0.55f, 1.05f);
                frame = SpiderFrames.JabPunch[Math.Min(SpiderFrames.JabPunch.Length - 1, (int)(punch * SpiderFrames.JabPunch.Length))];
            }
            DrawPose(frame, ground);
            _cutsceneSpidey = ground;
            if (t >= WallHitAt)
                DrawGlassBurst(new Vector2(WindowX(WallHitAt) + 10, ground.Y - 60), new Vector2(1, -0.2f), t - WallHitAt, 1.2f);
            return;
        }

        // outside: the tower's side sliding up past him on the left as he falls, then the roof
        float land = D - 0.35f;
        float since = t - S;
        float fall = Phase(t, S, land);
        DrawTowerSide(since, 1 - Phase(t, land - 0.4f, land));
        if (t >= land)
        {
            DrawPose(t < land + 0.16f ? CrouchPose : RunFrame(track), ground);
            _cutsceneSpidey = ground;
            return;
        }
        // drops in from the top of the screen, tumbling at first, and comes down on the roof
        var pos = new Vector2(MathHelper.Lerp(ground.X + 70, ground.X, Smooth(fall)), MathHelper.Lerp(-60, ground.Y, fall * fall));
        // the glass falls with him
        DrawGlassBurst(new Vector2(ground.X + 40, -40), new Vector2(0.1f, 1), since * 0.6f, 0.8f);
        DrawFallWind(pos, since);
        DrawPose(fall < 0.55f ? FlipFrame(t) : SpiderFrames.Falling, pos);
        _cutsceneSpidey = pos;
    }

    private static readonly Color WindowFrame = new(52, 60, 70);

    /// <summary>The lab's big floor-to-ceiling window coming up on him, the city lights beyond it</summary>
    private void DrawLabWindow(float x)
    {
        Fill(new RectangleF(x, 0, WindowWidth, World.Height), new Color(60, 110, 150) * 0.75f);
        for (float y = 30; y < World.Height; y += 50)
            Fill(new RectangleF(x + 12 + (y * 7 % 30), y, 3, 3), new Color(255, 230, 150) * 0.8f);
        Fill(new RectangleF(x + 6, 0, 4, World.Height), Color.White * 0.35f);
        Fill(new RectangleF(x, 0, 5, World.Height), WindowFrame);
        Fill(new RectangleF(x + WindowWidth - 5, 0, 5, World.Height), WindowFrame);
        for (float y = 100; y < World.Height; y += 130)
            Fill(new RectangleF(x, y, WindowWidth, 5), WindowFrame);
    }

    /// <summary>The outside of Oscorp tower he falls past (left of the screen), its floors rushing up</summary>
    private void DrawTowerSide(float since, float alpha)
    {
        if (alpha <= 0)
            return;
        const float width = 120;
        Fill(new RectangleF(0, 0, width, World.Height), TowerBody * alpha);
        float scroll = since * 900 % 46;
        for (float y = -46 + -scroll; y < World.Height; y += 46)
        {
            for (float wx = 8; wx < width - 10; wx += 36)
                Fill(new RectangleF(wx, y, 30, 34), TowerGlass * (0.55f * alpha));
        }
        // the hole he came out of, rushing up and away
        float holeY = 80 - since * 900;
        if (holeY > -80)
            Fill(new RectangleF(width - 44, holeY, 40, 70), new Color(10, 14, 20) * alpha);
    }

    // ================================================================================
    // the dive off Doc Ock's missile
    // ================================================================================

    /// <summary>How long his leap up off the missile takes, before he turns head down and drops</summary>
    private const float DiveLeapEnd = 0.45f;

    /// <summary>
    /// Doc Ock beaten up in the sky: Spider-Man leaps up off the missile, flips over head first, and
    /// dives down through the clouds (the missile roaring off above him); then he drops in from the
    /// top of the screen onto the new stage's roofs
    /// </summary>
    private void DrawSkyDive(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        float S = cutscene.SwitchSeconds, D = cutscene.Duration;
        if (t < S)
        {
            Vector2 at;
            if (t < DiveLeapEnd)
            {
                // up off the hull, flipping
                float k = t / DiveLeapEnd;
                at = ground + new Vector2(60 * k, -120 * MathF.Sin(MathF.PI * 0.5f * k));
                DrawPose(FlipFrame(t), at);
            }
            else
            {
                // head first, out to the middle of the screen, falling (the sky rushes up past him)
                float k = Smooth(Phase(t, DiveLeapEnd, DiveLeapEnd + 0.5f));
                var peak = ground + new Vector2(60, -120);
                at = Vector2.Lerp(peak, new Vector2(World.Width / 2f - 40, 230), k)
                    + new Vector2(6 * MathF.Sin(t * 9), 4 * MathF.Sin(t * 13));
                float turn = MathF.PI * 0.85f * k;
                DrawFallWind(at + new Vector2(0, -30), t);
                DrawPose(SpiderFrames.Falling, at + new Vector2(0, -60 * k), 1, turn);
            }
            _cutsceneSpidey = at;
            return;
        }

        // ---- arriving: he drops in from the top onto the new stage's roofs ----
        float land = D - 0.35f;
        if (t >= land)
        {
            DrawPose(t < land + 0.16f ? CrouchPose : RunFrame(track), ground);
            _cutsceneSpidey = ground;
            return;
        }
        float a = Phase(t, S, land);
        var pos = new Vector2(ground.X + 40 * (1 - a), MathHelper.Lerp(-90, ground.Y, a * a));
        if (a < 0.45f)
            DrawFallWind(pos + new Vector2(0, -30), t);
        DrawPose(a < 0.5f ? FlipFrame(t) : SpiderFrames.Falling, pos);
        _cutsceneSpidey = pos;
    }

    /// <summary>Wind streaking up past him as he falls</summary>
    private void DrawFallWind(Vector2 at, float since)
    {
        for (int i = 0; i < 7; i++)
        {
            uint hash = (uint)((i + 11) * 2654435761u);
            float x = at.X - 40 + hash % 80;
            float length = 30 + (hash >> 8) % 40;
            float y = at.Y - 40 + ((hash >> 16) % 120 - since * 700) % 120;
            DrawLine(new Vector2(x, y), new Vector2(x, y + length), Color.White * 0.55f, 2);
        }
    }

    // ================================================================================
    // breaking in under the bay (subway -> Doc Ock's base)
    // ================================================================================

    /// <summary>Where the wall's face stops, on screen, once it's come up (he's run up to it)</summary>
    private const float BreakWallX = 470;

    /// <summary>How wide the wall is on screen (its art at 2x)</summary>
    private const float BreakWallWidth = 288;

    /// <summary>How tall the crack is above his feet (chest height)</summary>
    private const float CrackHeight = 46;

    private static readonly Color BrickLight = new(104, 140, 108);
    private static readonly Color BrickDark = new(38, 56, 44);
    private static readonly Color BayWater = new(16, 58, 66);

    /// <summary>
    /// The end of the subway: a cracked brick wall comes up ahead. He stops, shoots two webs at the
    /// wall either side of the crack, pulls back like a slingshot and flings himself at it. It
    /// bursts, and on the other side he lands running in Doc Ock's base under the bay
    /// </summary>
    private void DrawBreakIn(RooftopTrack track, Cutscene cutscene, Vector2 ground, float t)
    {
        float S = cutscene.SwitchSeconds, D = cutscene.Duration, hit = Cutscene.BreakInImpactSeconds;
        var crack = new Vector2(BreakWallX + 30, ground.Y - CrackHeight);

        if (t < S)
        {
            // the wall slides up to him as he runs, then he's stopped in front of it
            float wallX = MathHelper.Lerp(World.Width + 40, BreakWallX, Smooth(Phase(t, 0, 0.35f)));
            DrawBreakWall(wallX, ground, t >= hit ? t - hit : -1);

            var anchorA = new Vector2(wallX + 6, crack.Y - 52);
            var anchorB = new Vector2(wallX + 6, crack.Y + 34);
            var pullTo = ground + new Vector2(-46, 2);
            Vector2 feet;
            SpiderFrames.Frame frame;
            if (t < PlantEnd)
            {
                feet = ground;
                frame = HaltPose;
            }
            else if (t < PullEnd)
            {
                // two webs out, then leaning back on them until they're taut
                float pull = Smooth(Phase(t, ShootEnd, PullEnd));
                feet = Vector2.Lerp(ground, pullTo, pull);
                frame = t < ShootEnd ? ShootPose : CrouchPose;
                var hands = feet + (t < ShootEnd ? HandsForward : HandsBack);
                float shot = Phase(t, PlantEnd, ShootEnd);
                DrawShootingWeb(hands, anchorA, shot);
                DrawShootingWeb(hands + new Vector2(0, 6), anchorB, shot);
            }
            else if (t < hit)
            {
                // flung at the crack, the webs going slack behind him
                float fly = Phase(t, PullEnd, hit);
                feet = Vector2.Lerp(pullTo, crack + new Vector2(-10, 24), fly * fly);
                frame = FlipFrame(t);
                DrawZipTrail(feet + new Vector2(0, -24), new Vector2(-1, 0), 1, fly);
                if (fly < 0.5f)
                {
                    DrawWeb(feet + HandsForward * 0.4f, anchorA, 1 - fly * 2);
                    DrawWeb(feet + HandsForward * 0.4f, anchorB, 1 - fly * 2);
                }
            }
            else
            {
                // through it
                _cutsceneSpidey = crack;
                return;
            }
            DrawPose(frame, feet);
            _cutsceneSpidey = feet;
            return;
        }

        // the other side: the back of the wall going by on the left with the hole in it, and him
        // tumbling out of the hole down onto the floor of the base
        float since = t - S;
        float backX = ground.X - BreakWallWidth - 10 - since * MathF.Max(200, track.Speed);
        DrawBreakWall(backX, ground, t - hit, holeOnRight: true);
        float land = D - 0.35f;
        if (t >= land)
        {
            DrawPose(t < land + 0.16f ? CrouchPose : RunFrame(track), ground);
            _cutsceneSpidey = ground;
            return;
        }
        float a = Phase(t, S, land);
        var hole = new Vector2(backX + BreakWallWidth - 30, ground.Y - CrackHeight);
        var from = hole + new Vector2(0, 20);
        var pos = Vector2.Lerp(from, ground + new Vector2(60, 0), Smooth(a)) + new Vector2(0, -60 * MathF.Sin(MathF.PI * a));
        if (t >= land - 0.2f)
            pos = Vector2.Lerp(pos, ground, Phase(t, land - 0.2f, land));
        DrawBrickBurst(hole, new Vector2(1, -0.2f), since + 0.15f, 0.8f);
        DrawPose(a < 0.75f ? FlipFrame(t) : SpiderFrames.Falling, pos);
        _cutsceneSpidey = pos;
    }

    /// <summary>
    /// The brick wall across the tunnel, its face at <paramref name="x"/>, with a crack at his chest
    /// height. Once he's hit it (<paramref name="broken"/> >= 0, seconds since), a hole with the
    /// water-green dark of the base through it, and the bricks bursting out
    /// </summary>
    private void DrawBreakWall(float x, Vector2 ground, float broken, bool holeOnRight = false)
    {
        var sheet = StageArt.BreakInWall;
        var crack = new Vector2(holeOnRight ? x + BreakWallWidth - 30 : x + 30, ground.Y - CrackHeight);
        if (sheet != null)
            SpriteBatch.Draw(sheet, new Vector2(MathF.Round(x), 0), null, Color.White, 0, Vector2.Zero, 2f, SpriteEffects.None, 0);
        else
            Fill(new RectangleF(x, 0, 288, World.Height), BrickDark);

        if (broken < 0)
        {
            // the crack: jagged lines out from a dark split
            var dark = new Color(10, 16, 12);
            DrawLine(crack + new Vector2(-8, -30), crack + new Vector2(2, -12), dark, 3);
            DrawLine(crack + new Vector2(2, -12), crack + new Vector2(-4, 2), dark, 3);
            DrawLine(crack + new Vector2(-4, 2), crack + new Vector2(6, 18), dark, 3);
            DrawLine(crack + new Vector2(6, 18), crack + new Vector2(-2, 34), dark, 3);
            DrawLine(crack + new Vector2(2, -12), crack + new Vector2(22, -20), dark, 2);
            DrawLine(crack + new Vector2(-4, 2), crack + new Vector2(-24, 8), dark, 2);
            DrawLine(crack + new Vector2(6, 18), crack + new Vector2(26, 26), dark, 2);
            return;
        }

        // the hole, opening out fast: the water-dark of the base through it, ragged at the edges
        float size = 58 * Smooth(Phase(broken, 0, 0.12f));
        for (float dy = -size; dy <= size; dy += 4)
        {
            float half = MathF.Sqrt(MathF.Max(0, size * size - dy * dy)) * 0.8f;
            uint hash = (uint)((int)(dy + 200) * 2654435761u);
            half += (hash % 9) - 4;
            if (half <= 0)
                continue;
            Fill(new RectangleF(crack.X - half, crack.Y + dy, half * 2, 4), BayWater);
        }
        if (broken < 0.8f && !holeOnRight)
            DrawBrickBurst(crack, new Vector2(1, -0.1f), broken, 1.2f);
    }

    /// <summary>Chunks of brick bursting out from where the wall broke, tumbling and falling</summary>
    private void DrawBrickBurst(Vector2 at, Vector2 direction, float since, float scale)
    {
        if (since < 0)
            return;
        float fade = 1 - Phase(since, 0.6f, 1.1f);
        if (fade <= 0)
            return;
        for (int i = 0; i < 22; i++)
        {
            uint hash = (uint)((i + 13) * 2654435761u);
            float speed = (160 + (hash >> 4) % 300) * scale;
            float spread = ((hash >> 12) % 100 / 100f - 0.5f) * 2.2f;
            var dir = Vector2.Normalize(direction + new Vector2(-direction.Y, direction.X) * spread);
            var p = at + dir * speed * since + new Vector2(0, 700 * since * since);
            float size = (6 + (hash >> 20) % 9) * scale;
            var color = (hash & 1) == 0 ? BrickLight : BrickDark;
            SpriteBatch.Draw(Stack.BlankTexture, p, null, color * fade, since * 7 * ((hash & 2) == 0 ? 1 : -1) + i,
                new Vector2(0.5f), new Vector2(size, size * 0.55f), SpriteEffects.None, 0);
        }
        // and a cloud of dust
        var puff = _essenceArt?.Glow;
        if (puff == null)
            return;
        for (int i = 0; i < 6; i++)
        {
            uint hash = (uint)((i + 3) * 2654435761u);
            var p = at + new Vector2((hash % 60) - 20f, ((hash >> 8) % 50) - 25f) + new Vector2(60, -20) * since;
            float r = (40 + 90 * since) * scale;
            SpriteBatch.Draw(puff, p, null, new Color(170, 180, 165) * (0.5f * fade), 0,
                new Vector2(puff.Width / 2f, puff.Height / 2f), r / puff.Width * 2, SpriteEffects.None, 0);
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
            case TransitionKind.SkyDive:
            {
                // a whip of motion streaks, up or down after him
                float a = 1 - Math.Abs(t - S) / 0.22f;
                if (a <= 0)
                    return;
                Fill(screen, new Color(235, 245, 255) * (0.85f * Smooth(a)));
                int dir = cutscene.Kind == TransitionKind.ZipUp ? 1 : -1;
                // the zip up goes off up and ahead, so its streaks lean
                float lean = cutscene.Kind == TransitionKind.ZipUp ? 0.8f : 0;
                for (int i = 0; i < 26; i++)
                {
                    uint hash = (uint)(i * 2654435761u);
                    float x = left + (hash % 1000) / 1000f * (right - left);
                    float length = 120 + (hash >> 10) % 220;
                    float y = top + ((hash >> 20) % 480 + dir * (t - S) * 2400) % (bottom - top + length) - length;
                    var from = new Vector2(x - lean * (y - top), y);
                    DrawLine(from, from + new Vector2(-lean * length, length), Color.White * Smooth(a), 3);
                }
                break;
            }
            case TransitionKind.ZipIntoBuilding:
            {
                // the crash through the window: a flash, then he's inside
                float a = t < TowerCrashAt ? 0 : t < S ? Phase(t, TowerCrashAt, S) : 1 - Phase(t, S, S + 0.25f);
                if (a > 0)
                    Fill(screen, Color.White * Smooth(a));
                break;
            }
            case TransitionKind.ZipAcross:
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
                    var glow = cutscene.To == StageId.VenomWorld ? new Color(230, 40, 50) : new Color(120, 190, 255);
                    Fill(screen, glow * (0.9f * Smooth(a)));
                    Fill(screen, Color.White * (0.8f * Smooth(a * 1.4f - 0.4f)));
                }
                break;
            }
            case TransitionKind.BreakWall:
            {
                // a flash as the glass goes, then a white-out while it changes to the sky outside
                float a = t < WallHitAt ? 0
                    : t < WallHitAt + 0.12f ? 0.7f * (1 - Phase(t, WallHitAt, WallHitAt + 0.12f))
                    : t < S ? Phase(t, S - 0.12f, S) : 1 - Phase(t, S + 0.05f, S + 0.35f);
                if (a > 0)
                    Fill(screen, Color.White * (0.95f * a));
                break;
            }
            case TransitionKind.BreakIn:
            {
                // the bricks going, in a flash and a cloud of dust, white while the scenery changes
                float hit = Cutscene.BreakInImpactSeconds;
                float a = t < hit ? 0
                    : t < S ? 0.55f + 0.45f * Phase(t, hit, S)
                    : 1 - Phase(t, S, S + 0.4f);
                if (a > 0)
                    Fill(screen, new Color(225, 240, 230) * (0.95f * Smooth(a)));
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
