using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Simulation;
using SpiderManEndless.Feedback;

namespace SpiderManEndless.Views;

/// <summary>
/// The hazards half of the world view: soldiers, pylons, pumpkin bombs, bullets, the shadows
/// under falling things, essence flying to him, the spider sense over his head, the combo
/// counter, and the little effects (explosions, dust, popups) that the simulation's events set off.
/// </summary>
public partial class WorldView
{
    private static readonly Color BulletCore = new(255, 236, 90);
    private static readonly Color BulletOutline = new(235, 30, 30);
    private static readonly Color AimColor = new(255, 40, 40);
    private static readonly Color ComboColor = new(255, 210, 60);
    private static readonly Color CloseCallColor = new(120, 230, 255);
    private static readonly Color JetColor = new(255, 150, 40);
    private static readonly Color BlastColor = new(255, 140, 30);
    private static readonly Color HoverGlow = new(90, 255, 120);

    /// <summary>The outline around pylons and pumpkin bombs: red means don't touch, you can't punch it</summary>
    private static readonly Color DangerOutline = new(255, 45, 45);

    /// <summary>Spider-Man's tint while he's invulnerable (after beating a soldier or a close call)</summary>
    private static readonly Color InvulnerableTint = new(140, 225, 255);
    private static readonly Color InvulnerableGlow = new(110, 210, 255);

    /// <summary>What Spider-Man is drawn tinted with this frame</summary>
    private Color _spideyTint = Color.White;

    // short-lived effects started by events. Times are on the view's clock (_clock)
    private enum EffectKind { HitFlash, MuzzleFlash, EssencePop, PumpkinBlast, PylonDust, RockShatter }
    private readonly record struct HazardEffect(EffectKind Kind, double X, float Y, float Start, float Seconds);
    private readonly List<HazardEffect> _effects = new();

    // text that floats up and fades ("CLOSE CALL! +3", "x3 COMBO!")
    private readonly record struct Popup(string Text, double X, float Y, float Start, Color Color);
    private readonly List<Popup> _popups = new();
    private const float PopupSeconds = 0.9f;
    private const float PopupScale = 0.42f;

    private static readonly Color RockLight = new(150, 140, 128);
    private static readonly Color RockDark = new(92, 84, 78);

    // the "task force adapting" callout
    private string _adaptText;
    private float _adaptStart = -10;
    private const float AdaptSeconds = 2.2f;
    private static readonly Color AdaptColor = new(255, 90, 70);

    /// <summary>Reacts to the hazard events with effects and popups</summary>
    private void OnHazardEvent(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case EnemyDefeated defeated:
                _effects.Add(new HazardEffect(EffectKind.HitFlash, defeated.X, defeated.Y, _clock, 0.16f));
                if (defeated.ShieldBroken)
                    _popups.Add(new Popup("SHIELD BREAK!", defeated.X, defeated.Y - 26, _clock, ShieldBreakColor));
                if (defeated.Multiplier >= 2)
                    _popups.Add(new Popup($"x{defeated.Multiplier} COMBO!", defeated.X, defeated.Y - 46, _clock, ComboColor));
                break;
            case AttackBlocked blocked:
                // a spark off the shield: that didn't work, come down on him from above
                _effects.Add(new HazardEffect(EffectKind.HitFlash, blocked.X, blocked.Y, _clock, 0.1f));
                _popups.Add(new Popup("BLOCKED!", blocked.X, blocked.Y - 40, _clock, BlockedColor));
                break;
            case EnemyExploded exploded:
                _effects.Add(new HazardEffect(EffectKind.EssencePop, exploded.X, exploded.Y, _clock, 0.35f));
                break;
            case BulletFired fired:
                _effects.Add(new HazardEffect(EffectKind.MuzzleFlash, fired.X, fired.Y, _clock, 0.09f));
                break;
            case PumpkinExploded blast:
                _effects.Add(new HazardEffect(EffectKind.PumpkinBlast, blast.X, blast.Y, _clock, 0.55f));
                break;
            case PylonLanded landed:
                _effects.Add(new HazardEffect(EffectKind.PylonDust, landed.X, landed.Y, _clock, 0.4f));
                if (landed.Shattered)
                    _effects.Add(new HazardEffect(EffectKind.RockShatter, landed.X, landed.Y, _clock, 0.8f));
                break;
            case RunEnded:
                PickDeathLine();
                break;
            case TaskForceAdapted adapted:
                string more = adapted.Level > 1 ? "MORE " : "";
                _adaptText = adapted.Focus == TaskForceFocus.Air
                    ? $"TASK FORCE: {more}AIR UNITS INBOUND"
                    : $"TASK FORCE: {more}GROUND UNITS INBOUND";
                _adaptStart = _clock;
                break;
            case NewsBoardRaised raised:
                PostBoard(raised.Board);
                break;
            case NearMiss miss:
                _popups.Add(new Popup($"CLOSE CALL! +{miss.Essence}", miss.X, miss.Y - 20, _clock, CloseCallColor));
                break;
        }
    }

    private void UpdateHazardEffects()
    {
        _effects.RemoveAll(e => _clock - e.Start > e.Seconds);
        _popups.RemoveAll(p => _clock - p.Start > PopupSeconds);
    }

    /// <summary>
    /// Shadows on the roofs under falling pylons. They grow and darken as the thing
    /// gets closer, so you can see where it's going to land
    /// </summary>
    private void DrawDropShadows(HazardField hazards, RooftopTrack track)
    {
        if (_essenceArt == null)
            return;

        foreach (var pylon in hazards.Pylons)
        {
            if (!pylon.IsFalling)
                continue;

            // a red warning column from the top of the screen down to where it'll land, so it's
            // obvious where it's coming down from the moment it starts
            float x = (float)(pylon.X - track.ScrollX);
            float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 14);
            float alpha = (0.12f + 0.1f * pulse) * (1 - 0.5f * pylon.FallProgress);
            Fill(new RectangleF(x - Pylon.HalfWidth, 0, Pylon.HalfWidth * 2, pylon.RoofY), AimColor * alpha);
            Fill(new RectangleF(x - Pylon.HalfWidth, 0, 2, pylon.RoofY), AimColor * (alpha * 2));
            Fill(new RectangleF(x + Pylon.HalfWidth - 2, 0, 2, pylon.RoofY), AimColor * (alpha * 2));

            DrawShadow(pylon.X - track.ScrollX, pylon.RoofY, pylon.FallProgress, 30, 60);
        }
    }

    private void DrawShadow(double screenX, float roofY, float progress, float smallWidth, float bigWidth)
    {
        float width = MathHelper.Lerp(smallWidth, bigWidth, progress);
        float height = width * 0.3f;
        float alpha = MathHelper.Lerp(0.4f, 0.75f, progress);
        var texture = _essenceArt.Disc;
        var origin = new Vector2(texture.Width / 2f, texture.Height / 2f);
        var scale = new Vector2(width / texture.Width, height / texture.Height);
        SpriteBatch.Draw(texture, new Vector2((float)screenX, roofY + 1), null, Color.Black * alpha, 0, origin, scale,
            SpriteEffects.None, 0);
    }

    /// <summary>
    /// Where each capsule of a floating pylon goes on screen (a bar is a row of them, standing up
    /// or lying flat), which frame it shows (the lights pulse down the bar, one after another) and
    /// how it's turned
    /// </summary>
    private static IEnumerable<(Vector2 At, int Frame, float Rotation)> AerialSegments(AerialPylon aerial, float screenX)
    {
        float start = -aerial.Length / 2 + AerialPylon.Segment / 2;
        for (int i = 0; i < aerial.Segments; i++)
        {
            float along = start + i * AerialPylon.Segment;
            var at = aerial.Vertical
                ? new Vector2(MathF.Round(screenX), MathF.Round(aerial.Y + along))
                : new Vector2(MathF.Round(screenX + along), MathF.Round(aerial.Y));
            int frame = (int)(aerial.Age * 8 + i * 2) % HazardSprites.PylonFrames;
            yield return (at, frame, aerial.Vertical ? 0 : MathF.PI / 2);
        }
    }

    // ---- the bosses' own obstacles (see BossFight.UpdateObstacles) ----

    private static readonly Color GooDark = new(18, 18, 30);
    private static readonly Color GooShine = new(120, 140, 220);

    private const float MineScale = 1.6f;
    private static Vector2 MineAt(AerialPylon mine, float x)
        => new(MathF.Round(x), MathF.Round(mine.Y + 2 * MathF.Sin(mine.Age * 3)));
    private static float MineSpin(AerialPylon mine) => 0.25f * MathF.Sin(mine.Age * 2);

    /// <summary>One of a boss's obstacles: his own look, the same footprint as a pylon (or his height)</summary>
    private void DrawBossObstacle(Pylon obstacle, float x, RooftopTrack track)
    {
        var foot = new Vector2(MathF.Round(x), MathF.Round(obstacle.Y));
        float height = obstacle.BodyHeight;
        switch (obstacle.Skin)
        {
            case ObstacleSkin.VenomPod when VenomPodArt is PylonArt pod:
            {
                // VenomWorld's symbiote pods, pulsing (still in Venom's throw: see DrawThrownPods)
                if (obstacle.Age < ThrownPodSeconds)
                    break;
                for (int k = 0; k < obstacle.Stack; k++)
                    SpriteBatch.Draw(pod.Texture, foot - new Vector2(0, k * Pylon.Height), pod.Frame(pod.FrameFor(obstacle)),
                        Color.White, 0, pod.Bottom, pod.Scale, SpriteEffects.None, 0);
                break;
            }
            case ObstacleSkin.DarkSpiderPylon:
            {
                // the stage's pylon (one, or two stacked), with the final boss's dark spider on it
                var art = PylonArtFor(obstacle, track);
                for (int k = 0; k < obstacle.Stack; k++)
                {
                    var at = foot - new Vector2(0, k * Pylon.Height);
                    SpriteBatch.Draw(art.Texture, at, art.Frame(art.FrameFor(obstacle)), Color.Lerp(Color.White, new Color(90, 70, 80), 0.45f),
                        0, art.Bottom, art.Scale, SpriteEffects.None, 0);
                    DrawDarkBrand(at - new Vector2(0, Pylon.Height * 0.5f), 0.7f);
                }
                break;
            }
            case ObstacleSkin.RockPile when _bossArt != null:
            {
                var rock = _bossArt.RockPile;
                float scale = (height + 8) / rock.Height;
                var origin = new Vector2(rock.Width / 2f, rock.Height * 0.95f);
                SpriteBatch.Draw(rock, foot, null, Color.White, 0, origin, scale, SpriteEffects.None, 0);
                break;
            }
            case ObstacleSkin.ChargedPylon:
            {
                // the task force's pylon, but Electro's: crackling yellow
                var art = PylonArtFor(obstacle, track);
                SpriteBatch.Draw(art.Texture, foot, art.Frame(art.FrameFor(obstacle)), Color.White, 0, art.Bottom, art.Scale,
                    SpriteEffects.None, 0);
                float flicker = 0.35f + 0.25f * MathF.Sin(_clock * 31 + x);
                SpriteBatch.Draw(art.Silhouette, foot, art.Frame(art.FrameFor(obstacle)), ElectricYellow * flicker, 0, art.Bottom,
                    art.Scale, SpriteEffects.None, 0);
                DrawCrackle(foot - new Vector2(0, height / 2), Pylon.HalfWidth + 6, height / 2 + 4);
                break;
            }
            case ObstacleSkin.SandMound:
            {
                // a heap of sand, the size of what you have to clear, grains sliding down it
                if (DrawSandBlock(foot.X - Pylon.HalfWidth, foot.Y - height, Pylon.HalfWidth * 2, height, Color.White))
                {
                    float slideBy = _clock * 40 % height;
                    Fill(new RectangleF(foot.X - 6, foot.Y - height + slideBy, 2, 2), SandDark * 0.8f);
                    break;
                }
                for (int i = 0; i < 4; i++)
                {
                    float k = i / 4f;
                    float w = (Pylon.HalfWidth + 14) * (1 - k * 0.7f);
                    Fill(new RectangleF(foot.X - w, foot.Y - height * (k + 0.25f), w * 2, height * 0.25f + 1),
                        i % 2 == 0 ? SandDark : SandLight);
                }
                float slide = _clock * 40 % height;
                Fill(new RectangleF(foot.X - 6, foot.Y - height + slide, 2, 2), Color.White * 0.6f);
                break;
            }
            case ObstacleSkin.Tentacle or ObstacleSkin.SymbioteTentacle:
            {
                // punched up through the roof, swaying
                var sheet = obstacle.Skin == ObstacleSkin.Tentacle ? StageArt.TechTentacles : StageArt.SymbioteTentacles;
                if (sheet == null)
                    break;
                float sway = 8 * MathF.Sin(_clock * 3 + x * 0.05f);
                var root = foot + new Vector2(0, 6);
                var tip = foot + new Vector2(sway, -height - 4);
                DrawTentacle(sheet, 1, root, tip, 1f);
                // the hole it came out of
                Fill(new RectangleF(foot.X - 16, foot.Y - 2, 32, 4), Color.Black * 0.7f);
                break;
            }
            case ObstacleSkin.Goo:
            {
                // a low, wide patch of black goo, glistening
                SpriteBatch.Draw(Disk, foot - new Vector2(0, height * 0.45f), null, GooDark, 0, new Vector2(16, 16),
                    new Vector2((Pylon.HalfWidth + 16) / 16f, height / 30f), SpriteEffects.None, 0);
                float shine = 0.5f + 0.4f * MathF.Sin(_clock * 4 + x);
                SpriteBatch.Draw(Disk, foot - new Vector2(6, height * 0.7f), null, GooShine * shine, 0, new Vector2(16, 16),
                    new Vector2(0.4f, 0.12f), SpriteEffects.None, 0);
                break;
            }
            default:
            {
                // (no art loaded): a plain block in its place
                Fill(new RectangleF(foot.X - Pylon.HalfWidth, foot.Y - height, Pylon.HalfWidth * 2, height), Color.DarkRed);
                break;
            }
        }
    }

    /// <summary>The final boss's dark spider stamped on something of his (glowing faintly red)</summary>
    private void DrawDarkBrand(Vector2 center, float scale)
    {
        var logo = _bossArt?.DarkLogo;
        if (logo == null)
            return;
        var origin = new Vector2(logo.Width / 2f, logo.Height / 2f);
        float glow = 0.35f + 0.2f * MathF.Sin(_clock * 5 + center.X * 0.02f);
        SpriteBatch.Draw(logo, MathF.Round(center.X) * Vector2.UnitX + MathF.Round(center.Y) * Vector2.UnitY, null,
            new Color(255, 60, 60) * glow, 0, origin, scale * 1.25f, SpriteEffects.None, 0);
        SpriteBatch.Draw(logo, new Vector2(MathF.Round(center.X), MathF.Round(center.Y)), null, Color.White, 0, origin, scale,
            SpriteEffects.None, 0);
    }

    /// <summary>The red "don't touch" outline on a boss's obstacle (a band round its box: the art varies too much for a silhouette)</summary>
    private void DrawBossObstacleOutline(Pylon obstacle, float x, Color color)
    {
        if (obstacle.Skin == ObstacleSkin.ChargedPylon || obstacle.Skin == ObstacleSkin.TaskForce)
            return;     // (the charged pylon has its yellow glow)
        if (obstacle.Skin == ObstacleSkin.DarkSpiderPylon)
        {
            var art = PylonArtFor(obstacle, track: _session.World.Track);
            for (int k = 0; k < obstacle.Stack; k++)
                DrawSpriteOutline(art.Silhouette, new Vector2(MathF.Round(x), MathF.Round(obstacle.Y - k * Pylon.Height)),
                    art.Frame(art.FrameFor(obstacle)), 0, art.Bottom, art.Scale, SpriteEffects.None, color);
            return;
        }
        if (obstacle.Skin == ObstacleSkin.VenomPod && VenomPodArt is PylonArt pod)
        {
            if (obstacle.Age < ThrownPodSeconds)
                return;
            for (int k = 0; k < obstacle.Stack; k++)
                DrawSpriteOutline(pod.Silhouette, new Vector2(MathF.Round(x), MathF.Round(obstacle.Y - k * Pylon.Height)),
                    pod.Frame(pod.FrameFor(obstacle)), 0, pod.Bottom, pod.Scale, SpriteEffects.None, color);
            return;
        }
        var box = obstacle.Box;
        float left = x - (float)(obstacle.X - box.Left) - 3, width = (float)(box.Right - box.Left) + 6;
        float top = box.Top - 3, h = box.Bottom - box.Top + 3;
        var c = color * OutlineAlpha;
        Fill(new RectangleF(left, top, width, 2), c);
        Fill(new RectangleF(left, top, 2, h), c);
        Fill(new RectangleF(left + width - 2, top, 2, h), c);
    }

    /// <summary>Pylons, pumpkin bombs and soldiers (pixel art batch)</summary>
    private void DrawHazards(Camera2D camera, HazardField hazards, RooftopTrack track, float left, float right)
    {
        if (_hazardSprites == null)
            return;

        DrawDangerOutlines(camera, hazards, track, left, right);

        foreach (var pylon in hazards.Pylons)
        {
            float x = (float)(pylon.X - track.ScrollX);
            if (x < left - 40 || x > right + 40)
                continue;

            if (pylon.Skin != ObstacleSkin.TaskForce)
            {
                DrawBossObstacle(pylon, x, track);
                continue;
            }

            // the light pulses; faster while it's falling at you. A stack is two, one on the other.
            // As the story goes on, more of them carry the dark spider (whoever's behind the task force)
            var art = PylonArtFor(pylon, track);
            bool storyBranded = IsStoryBranded(pylon.X, 3);
            for (int k = 0; k < pylon.Stack; k++)
            {
                var at = new Vector2(MathF.Round(x), MathF.Round(pylon.Y - k * Pylon.Height));
                SpriteBatch.Draw(art.Texture, at, art.Frame(art.FrameFor(pylon)), Color.White, 0, art.Bottom, art.Scale,
                    SpriteEffects.None, 0);
                if (storyBranded)
                    DrawDarkBrand(at - new Vector2(0, Pylon.Height * 0.5f), 0.5f);
            }
        }

        foreach (var aerial in hazards.AerialPylons)
        {
            float x = (float)(aerial.X - track.ScrollX);
            if (x < left - aerial.Length || x > right + aerial.Length)
                continue;
            if (aerial.Skin == ObstacleSkin.PumpkinMine)
            {
                // the Goblin's mine: a pumpkin bomb hanging in the air, turning slowly, light blinking
                var at = MineAt(aerial, x);
                SpriteBatch.Draw(_hazardSprites.Pumpkin, at, null, Color.White, MineSpin(aerial), HazardSprites.PumpkinCenter,
                    MineScale, SpriteEffects.None, 0);
                if ((int)(aerial.Age * 4) % 2 == 0)
                    SpriteBatch.Draw(Disk, at + new Vector2(0, -14), null, new Color(255, 60, 40), 0, new Vector2(16, 16),
                        0.16f, SpriteEffects.None, 0);
                continue;
            }
            var aerialArt = ArtAt(track.MetersAt(aerial.X))?.AerialPylon ?? _hazardSprites.AerialPylon;
            bool branded = aerial.Skin == ObstacleSkin.DarkSpiderBar;
            // (the story's branding: just one logo in the middle of the barrier, it isn't his own obstacle)
            bool storyBranded = !branded && IsStoryBranded(aerial.X, 5);
            int segment = 0, middleSegment = -1;
            if (storyBranded)
            {
                foreach (var _ in AerialSegments(aerial, x))
                    middleSegment++;
                middleSegment /= 2;
            }
            foreach (var (at, frame, rotation) in AerialSegments(aerial, x))
            {
                SpriteBatch.Draw(aerialArt, at, HazardSprites.PylonFrame(frame), branded ? new Color(150, 120, 130) : Color.White, rotation,
                    HazardSprites.AerialPylonCenter, HazardSprites.AerialPylonScale, SpriteEffects.None, 0);
                if (branded || (storyBranded && segment == middleSegment))
                    DrawDarkBrand(at, 0.55f);
                segment++;
            }
        }

        foreach (var bomb in hazards.Pumpkins)
        {
            float x = (float)(bomb.X - track.ScrollX);
            if (x < left - 30 || x > right + 30)
                continue;

            // tumbles toward you (VenomWorld's flying goo wobbles instead)
            var stageArt = ArtAt(track.MetersAt(bomb.X));
            if (stageArt?.Pumpkin is Texture2D goo)
            {
                SpriteBatch.Draw(goo, new Vector2(x, bomb.Y), GooFrame(bomb), Color.White, GooRotation, GooCenter, GooScale,
                    SpriteEffects.None, 0);
                continue;
            }
            float rotation = -bomb.Age * 9;
            SpriteBatch.Draw(_hazardSprites.Pumpkin, new Vector2(x, bomb.Y), null, Color.White, rotation,
                HazardSprites.PumpkinCenter, HazardSprites.PumpkinScale, SpriteEffects.None, 0);
        }

        foreach (var enemy in hazards.Enemies)
        {
            float x = (float)(enemy.X - track.ScrollX);
            if (x < left - 60 || x > right + 60)
                continue;
            DrawEnemy(enemy, x, SoldierArtFor(enemy, track));
        }
    }

    // the flying goo's frames (wobbling as it flies), drawn about the size of a pumpkin bomb
    private static Rectangle GooFrame(PumpkinBomb bomb)
        => new((int)(bomb.Age * 6 + bomb.X * 0.01) % StageArt.PumpkinFrames * StageArt.PumpkinFrameWidth, 0,
            StageArt.PumpkinFrameWidth, StageArt.PumpkinFrameHeight);
    private static readonly Vector2 GooCenter = new(StageArt.PumpkinFrameWidth / 2f, StageArt.PumpkinFrameHeight * 0.6f);
    private const float GooScale = 1f;

    // the slime sits flat on its base; turned a quarter left its round top leads, like a glob
    // thrown at the player
    private const float GooRotation = -MathF.PI / 2;

    /// <summary>The pylon art for the stage a pylon is in</summary>
    private PylonArt PylonArtFor(Pylon pylon, RooftopTrack track)
    {
        var art = ArtAt(track.MetersAt(pylon.X));
        if (art != null)
            return art.PylonFor(pylon);
        _cityPylon ??= new PylonArt(_hazardSprites.Pylon, HazardSprites.PylonFrameSize, HazardSprites.PylonFrameSize,
            HazardSprites.PylonScale);
        return _cityPylon;
    }

    private PylonArt _cityPylon;

    /// <summary>
    /// The look for the stage a soldier is in (symbiotes in VenomWorld, Oscorp guards on their
    /// roofs, and so on)
    /// </summary>
    private SoldierArt SoldierArtFor(Enemy enemy, RooftopTrack track)
    {
        var art = ArtAt(track.MetersAt(enemy.X));
        var soldier = enemy.Kind == EnemyKind.Flyer ? art?.Flyer ?? art?.Soldier : art?.Soldier;
        return soldier ?? (_taskForce ??= SoldierArt.TaskForce(_hazardSprites.Soldier));
    }

    private SoldierArt _taskForce;

    /// <summary>
    /// Where to draw a soldier from and how he's turned: by his feet normally; a flyer taking aim
    /// turns his whole body about his middle to point at you
    /// </summary>
    private static (Vector2 At, Vector2 Origin, float Rotation) Placement(Enemy enemy, float x, SoldierArt art)
    {
        var feet = new Vector2(MathF.Round(x), MathF.Round(enemy.Y));
        if (!IsTurned(enemy))
            return (feet, art.Feet, 0);
        return (feet - new Vector2(0, art.MiddleHeight), art.Middle, enemy.AimRotation);
    }

    /// <summary>How long a flyer shows his muzzle flash, then the frame after it, once he fires</summary>
    private const float FlashSeconds = 0.1f;
    private const float AfterFireSeconds = 0.25f;

    /// <summary>True while a flyer is turned toward you: aiming, and for the kick of the shot after</summary>
    private static bool IsTurned(Enemy enemy)
        => enemy.Kind == EnemyKind.Flyer && enemy.AimRotation != 0 && (enemy.IsAiming || enemy.JustFired(AfterFireSeconds));

    /// <summary>A point on a soldier (relative to his feet), turned with him if he's a flyer taking aim</summary>
    private static Vector2 OnSoldier(Enemy enemy, float x, Vector2 offset)
    {
        if (IsTurned(enemy))
        {
            var pivot = new Vector2(0, Enemy.FlyerPivotY);
            offset = pivot + Vector2.Transform(offset - pivot, Matrix.CreateRotationZ(enemy.AimRotation));
        }
        return new Vector2(x, enemy.Y) + offset;
    }

    /// <summary>The outline around soldiers you can punch: white means go ahead</summary>
    private static readonly Color PunchableOutline = new(250, 250, 255);

    // white silhouettes of each soldier sheet (one per stage's look), made the first time they're needed
    private readonly Dictionary<Texture2D, Texture2D> _silhouettes = new();

    private Texture2D SilhouetteOf(Texture2D texture)
    {
        if (!_silhouettes.TryGetValue(texture, out var silhouette))
        {
            silhouette = HazardSprites.Silhouette(texture);
            _silhouettes[texture] = silhouette;
        }
        return silhouette;
    }

    /// <summary>
    /// A faint 1px ring around a sprite: its white silhouette drawn a pixel off in each of the four
    /// directions, under the sprite, so only the edge shows. Just enough to pick hazards out at
    /// speed without drawing attention to itself
    /// </summary>
    private void DrawSpriteOutline(Texture2D silhouette, Vector2 at, Rectangle? source, float rotation, Vector2 origin,
        float scale, SpriteEffects effects, Color color, float strength = 1f)
    {
        var ring = color * (OutlineAlpha * strength);
        foreach (var direction in RingOffsets)
            SpriteBatch.Draw(silhouette, at + direction, source, ring, rotation, origin, scale, effects, 0);
    }

    private const float OutlineAlpha = 0.5f;
    private static readonly Vector2[] RingOffsets = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>
    /// Outlines on everything you can run into, so you can read the screen at a glance even going
    /// fast: red on what you mustn't touch (pylons, pumpkin bombs and goo, shielded soldiers, a guard
    /// mid-punch), white on soldiers to attack (running into any soldier without attacking still
    /// ends the run). Drawn under the sprites, which then cover the middle
    /// </summary>
    private void DrawDangerOutlines(Camera2D camera, HazardField hazards, RooftopTrack track, float left, float right)
    {
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 5);
        // each stage has its own pair of colors, picked to show up against its backdrop
        Color Danger(double x) => (ArtAt(track.MetersAt(x))?.DangerOutline ?? DangerOutline) * pulse;
        Color Safe(double x) => ArtAt(track.MetersAt(x))?.SafeOutline ?? PunchableOutline;

        foreach (var pylon in hazards.Pylons)
        {
            float x = (float)(pylon.X - track.ScrollX);
            if (x < left - 40 || x > right + 40)
                continue;
            if (pylon.Skin != ObstacleSkin.TaskForce)
            {
                DrawBossObstacleOutline(pylon, x, Danger(pylon.X));
                continue;
            }
            var art = PylonArtFor(pylon, track);
            for (int k = 0; k < pylon.Stack; k++)
                DrawSpriteOutline(art.Silhouette, new Vector2(MathF.Round(x), MathF.Round(pylon.Y - k * Pylon.Height)),
                    art.Frame(art.FrameFor(pylon)), 0, art.Bottom, art.Scale, SpriteEffects.None, Danger(pylon.X));
        }

        foreach (var aerial in hazards.AerialPylons)
        {
            float x = (float)(aerial.X - track.ScrollX);
            if (x < left - aerial.Length || x > right + aerial.Length)
                continue;
            if (aerial.Skin == ObstacleSkin.PumpkinMine)
            {
                DrawSpriteOutline(_hazardSprites.PumpkinSilhouette, MineAt(aerial, x), null, MineSpin(aerial),
                    HazardSprites.PumpkinCenter, MineScale, SpriteEffects.None, Danger(aerial.X));
                continue;
            }
            foreach (var (at, frame, rotation) in AerialSegments(aerial, x))
                DrawSpriteOutline(_hazardSprites.AerialPylonSilhouette, at, HazardSprites.PylonFrame(frame), rotation,
                    HazardSprites.AerialPylonCenter, HazardSprites.AerialPylonScale, SpriteEffects.None, Danger(aerial.X));
        }

        foreach (var bomb in hazards.Pumpkins)
        {
            float x = (float)(bomb.X - track.ScrollX);
            if (x < left - 30 || x > right + 30)
                continue;
            if (ArtAt(track.MetersAt(bomb.X))?.PumpkinSilhouette is Texture2D goo)
                DrawSpriteOutline(goo, new Vector2(x, bomb.Y), GooFrame(bomb), GooRotation, GooCenter, GooScale,
                    SpriteEffects.None, Danger(bomb.X));
            else
                DrawSpriteOutline(_hazardSprites.PumpkinSilhouette, new Vector2(x, bomb.Y), null, -bomb.Age * 9,
                    HazardSprites.PumpkinCenter, HazardSprites.PumpkinScale, SpriteEffects.None, Danger(bomb.X));
        }

        foreach (var enemy in hazards.Enemies)
        {
            if (enemy.IsKnocked)
                continue;
            float x = (float)(enemy.X - track.ScrollX);
            if (x < left - 60 || x > right + 60)
                continue;
            var soldier = SoldierArtFor(enemy, track);
            var silhouette = SilhouetteOf(soldier.Texture);
            // a guard throwing a punch is a danger too, until it's over
            bool danger = enemy.IsShielded || enemy.IsPunching;
            var color = danger ? Danger(enemy.X) : Safe(enemy.X);
            var (at, origin, rotation) = Placement(enemy, x, soldier);
            DrawSpriteOutline(silhouette, at, soldier.Frame(SoldierFrameFor(enemy, soldier)), rotation, origin,
                soldier.Scale, SpriteEffects.None, color, danger ? 1f : 0.85f);
        }
    }

    private void DrawEnemy(Enemy enemy, float x, SoldierArt art)
    {
        if (enemy.IsKnocked)
        {
            // spinning away from the hit, flashing red
            var middle = new Vector2(x, enemy.Y - art.MiddleHeight);
            var tint = (int)(enemy.KnockedSeconds * 30) % 2 == 0 ? Color.White : new Color(255, 120, 120);
            SpriteBatch.Draw(art.Texture, middle, art.Frame(art.Hurt), tint, enemy.Spin, art.Middle, art.Scale,
                SpriteEffects.None, 0);
            return;
        }

        var (at, origin, rotation) = Placement(enemy, x, art);
        SpriteBatch.Draw(art.Texture, at, art.Frame(SoldierFrameFor(enemy, art)), Color.White, rotation, origin, art.Scale,
            SpriteEffects.None, 0);

        if (enemy.IsShielded)
            DrawShield(new Vector2(MathF.Round(x), MathF.Round(enemy.Y)), enemy);
    }

    /// <summary>Which frame of his sheet a (not knocked) soldier shows</summary>
    private static int SoldierFrameFor(Enemy enemy, SoldierArt art)
    {
        if (enemy.IsPunching && art.Punch >= 0)
        {
            // crouch, lunge with the fist out, then straighten back up
            if (enemy.PunchSeconds < enemy.PunchWindup)
                return art.PunchWindup;
            return enemy.IsFistOut || enemy.PunchSeconds < enemy.PunchWindup + HazardField.PunchStrikeSeconds + 0.1f
                ? art.Punch : art.Stand;
        }
        if (enemy.Kind == EnemyKind.Flyer && art.Fire >= 0 && enemy.JustFired(AfterFireSeconds))
            return enemy.JustFired(FlashSeconds) ? art.Fire : art.AfterFire;
        if (enemy.IsAiming)
        {
            // flyers point the level frame at you (turned, see Placement)
            if (enemy.Kind == EnemyKind.Flyer)
                return art.AimLevel;
            return enemy.Pose switch
            {
                AimPose.Up => art.AimUp,
                AimPose.Down => art.AimDown,
                _ => art.AimLevel,
            };
        }
        if (enemy.Kind == EnemyKind.Flyer)
            return art.Jump;
        if (enemy.IsRunning)
            return (int)(enemy.Age * 12) % art.RunFrames;
        return art.Stand;
    }

    private static readonly Color ShieldColor = new(95, 40, 48);
    private static readonly Color ShieldEdge = new(255, 70, 60);
    private static readonly Color BlockedColor = new(200, 210, 225);
    private static readonly Color ShieldBreakColor = new(255, 200, 40);

    /// <summary>How long the shield flashes white after blocking an attack</summary>
    private const float BlockFlashSeconds = 0.18f;

    /// <summary>How often a glint runs along the top of a shield (its weak spot: come down on it)</summary>
    private const float ShieldGlintPeriod = 1.3f;

    /// <summary>
    /// A riot shield held out in front of him (drawn in code): a tall glassy panel with a bright
    /// edge and a "can't touch this" stripe, so you can spot shielded soldiers from across the screen.
    /// A glint keeps running along its top edge (the way past it is from above), and it flashes
    /// white when it blocks an attack
    /// </summary>
    private void DrawShield(Vector2 feet, Enemy enemy)
    {
        var panel = new RectangleF(feet.X - 30, feet.Y - Enemy.BodyHeight + 2, 14, Enemy.BodyHeight - 4);
        float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 5);
        Fill(new RectangleF(panel.X - 2, panel.Y - 2, panel.Width + 4, panel.Height + 4), Color.Black * 0.6f);
        Fill(panel, ShieldColor * 0.9f);
        Fill(new RectangleF(panel.X, panel.Y, 2, panel.Height), ShieldEdge * (0.6f + 0.4f * pulse));
        Fill(new RectangleF(panel.X + panel.Width - 2, panel.Y, 2, panel.Height), ShieldEdge * 0.5f);
        Fill(new RectangleF(panel.X, panel.Y, panel.Width, 2), ShieldEdge);
        Fill(new RectangleF(panel.X + 3, panel.Y + 8, panel.Width - 6, 4), Color.White * 0.35f);       // glare
        Fill(new RectangleF(panel.X, panel.Y + panel.Height * 0.55f, panel.Width, 5), new Color(255, 200, 40));  // stripe
        Fill(new RectangleF(panel.X, panel.Y + panel.Height * 0.55f + 5, panel.Width, 3), Color.Black * 0.7f);

        // the glint: a bright spot sliding across the top edge, then a pause
        float glint = ((_clock + enemy.Id * 0.37f) % ShieldGlintPeriod) / 0.35f;
        if (glint < 1)
        {
            float gx = panel.X - 3 + (panel.Width + 2) * glint;
            Fill(new RectangleF(gx, panel.Y - 2, 5, 4), Color.White);
            Fill(new RectangleF(gx + 1, panel.Y - 4, 3, 8), Color.White * 0.6f);
        }

        // just blocked an attack: the whole panel flashes white
        if (enemy.LastBlockAge >= 0 && enemy.Age - enemy.LastBlockAge < BlockFlashSeconds)
        {
            float t = (enemy.Age - enemy.LastBlockAge) / BlockFlashSeconds;
            Fill(panel, Color.White * (0.8f * (1 - t)));
        }
    }

    /// <summary>
    /// Glowy bits that go over the sprites (additive): jetpack flames, a red visor glow on the
    /// shooters (so you can tell them apart before they aim), aim lasers, bomb fuses, homing essence
    /// </summary>
    private void DrawHazardGlows(Camera2D camera, HazardField hazards, RooftopTrack track, float left, float right)
    {
        if (_essenceArt == null)
            return;

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        var glow = _essenceArt.Glow;
        var glowOrigin = new Vector2(glow.Width / 2f, glow.Height / 2f);

        void Glow(Vector2 at, float radius, Color color)
            => SpriteBatch.Draw(glow, at, null, color, 0, glowOrigin, radius / (glow.Width / 2f), SpriteEffects.None, 0);

        foreach (var enemy in hazards.Enemies)
        {
            if (enemy.IsKnocked)
                continue;
            float x = (float)(enemy.X - track.ScrollX);
            if (x < left - 60 || x > right + 60)
                continue;

            if (enemy.Kind == EnemyKind.Flyer)
            {
                // jetpack: two flickering flames under his feet
                float flicker = 0.75f + 0.25f * MathF.Sin(_clock * 45 + enemy.Id);
                var jet = SoldierArtFor(enemy, track).Jet;
                Glow(OnSoldier(enemy, x, jet), 13 * flicker, JetColor * 0.9f);
                Glow(OnSoldier(enemy, x, jet + new Vector2(0, 8)), 7 * flicker, Color.White * 0.6f);
            }

            if (enemy.IsShielded)
            {
                // a pulsing red glow around the shield: don't touch
                float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 6 + enemy.Id);
                var shield = new Vector2(x - 23, enemy.Y - Enemy.BodyHeight / 2);
                Glow(shield, 34 + 6 * pulse, AimColor * (0.45f + 0.3f * pulse));
                Glow(shield + new Vector2(0, -18), 18, AimColor * 0.35f);
                Glow(shield + new Vector2(0, 18), 18, AimColor * 0.35f);
            }

            if (enemy.IsShooter)
            {
                // red visor glow: this one shoots
                var head = OnSoldier(enemy, x, new Vector2(2, -58));
                Glow(head, 9 + 2 * MathF.Sin(_clock * 6 + enemy.Id), AimColor * 0.55f);
            }

            if (enemy.IsAiming)
            {
                // laser sight from the gun toward him. fades in during the aim; once it locks it
                // flashes, which is the last chance to get out of the way
                var muzzle = enemy.Muzzle;
                var from = new Vector2((float)(muzzle.X - track.ScrollX), muzzle.Y);
                var to = from + new Vector2(enemy.AimX, enemy.AimY) * 900;
                float progress = MathHelper.Clamp(enemy.AimSeconds / enemy.AimDuration, 0, 1);
                float alpha = enemy.AimLocked ? ((int)(_clock * 30) % 2 == 0 ? 0.95f : 0.35f) : 0.15f + 0.45f * progress;
                DrawLine(from, to, AimColor * alpha, enemy.AimLocked ? 2.5f : 1.5f);
                Glow(from, 6 + 6 * progress, AimColor * alpha);
            }
        }

        foreach (var bomb in hazards.Pumpkins)
        {
            // once launched, its line stays drawn ahead of it until it's gone by, so you never
            // lose track of where it's going
            if (bomb.IsLaunched)
            {
                float lx0 = (float)(bomb.X - track.ScrollX) - 20;
                for (float lx = lx0; lx > -20; lx -= 26)
                    DrawLine(new Vector2(lx, bomb.BaseY), new Vector2(lx - 14, bomb.BaseY), BlastColor * 0.45f, 2.5f);
            }

            // while it hangs at the edge: its flight line across the screen, pulsing faster as
            // the launch gets close
            if (!bomb.IsLaunched)
            {
                float progress = MathHelper.Clamp(bomb.Age / bomb.WarnSeconds, 0, 1);
                float blink = 0.5f + 0.5f * MathF.Sin(_clock * (10 + 30 * progress));
                float bx = (float)(bomb.X - track.ScrollX);
                for (float lx = bx - 20; lx > -20; lx -= 26)
                    DrawLine(new Vector2(lx, bomb.BaseY), new Vector2(lx - 14, bomb.BaseY), BlastColor * (0.25f + 0.45f * blink), 2.5f);
                Glow(new Vector2(bx, bomb.Y), 22 + 10 * progress, BlastColor * (0.35f + 0.4f * blink));
            }

            // lit fuse (flying goo has none)
            if (ArtAt(track.MetersAt(bomb.X))?.Pumpkin != null)
                continue;
            float x = (float)(bomb.X - track.ScrollX);
            float rotation = -bomb.Age * 9;
            var fuse = new Vector2(x, bomb.Y) + Vector2.Transform(HazardSprites.PumpkinFuse * HazardSprites.PumpkinScale,
                Matrix.CreateRotationZ(rotation));
            float flicker = 0.6f + 0.4f * MathF.Sin(_clock * 50 + (float)bomb.X);
            Glow(fuse, 7 * flicker, new Color(255, 230, 120));
        }

        // hovering pylons ride on a green anti-gravity glow
        foreach (var pylon in hazards.Pylons)
        {
            if (!pylon.IsHovering)
                continue;
            float px = (float)(pylon.X - track.ScrollX);
            if (px < left - 40 || px > right + 40)
                continue;
            float hum = 0.75f + 0.25f * MathF.Sin(_clock * 12 + (float)pylon.X);
            Glow(new Vector2(px, pylon.Y + 6), 26 * hum, HoverGlow * 0.6f);
            Glow(new Vector2(px, pylon.Y + 14), 12 * hum, Color.White * 0.35f);
        }

        DrawHomingEssence(camera, track, glowOrigin);

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    /// <summary>
    /// Essence flying to him (off a beaten enemy, a smashed obstacle, a close call, the magnet):
    /// the same spinning red and blue pair as the orbs on the roofs, fully lit, with a short
    /// trail, so you see it fly out of the enemy and over to you. It pops when it reaches him (the
    /// collect burst in <see cref="DrawEssence"/>), like Web of Shadows
    /// </summary>
    /// <remarks>
    /// It used to be just a few faint glows, which read like essence that had already popped
    /// </remarks>
    private void DrawHomingEssence(Camera2D camera, RooftopTrack track, Vector2 glowOrigin)
    {
        var homing = _session.World.Essence.Homing;
        if (homing.Count == 0)
            return;

        // glows and trails (we're in the additive batch here)
        var glow = _essenceArt.Glow;
        for (int i = 0; i < homing.Count; i++)
        {
            var spark = homing[i];
            var at = HomingCenter(spark, track);
            float radius = HomingOrbRadius(spark);
            float spin = HomingSpin(spark, i);
            _essenceArt.DrawGlow(SpriteBatch, at, radius, spin, pulse: 1 + 0.12f * MathF.Sin(_clock * 6 + i));

            // a short red and blue trail behind it, so it reads as flying to him
            var velocity = new Vector2(spark.VelocityX, spark.VelocityY);
            for (int t = 1; t <= HomingTrail; t++)
            {
                var trail = at - velocity * (HomingTrailStep * t);
                var color = t % 2 == 0 ? EssenceArt.Blue : EssenceArt.Red;
                float fade = 1f - t / (HomingTrail + 1f);
                SpriteBatch.Draw(glow, trail, null, color * (0.45f * fade), 0, glowOrigin,
                    radius * (1.4f * fade + 0.3f) / (glow.Width / 2f), SpriteEffects.None, 0);
            }
        }

        // then the solid cores on top, smooth (the caller switches back to pixel art after)
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.LinearClamp);
        for (int i = 0; i < homing.Count; i++)
        {
            var spark = homing[i];
            _essenceArt.DrawCores(SpriteBatch, HomingCenter(spark, track), HomingOrbRadius(spark), HomingSpin(spark, i));
        }
    }

    /// <summary>How many trail puffs behind flying essence, and how far apart (seconds of its velocity)</summary>
    private const int HomingTrail = 4;
    private const float HomingTrailStep = 0.012f;

    /// <summary>Flying essence pops out a little bigger than the orbs on the roofs, then settles</summary>
    private const float HomingPopScale = 1.35f;
    private const float HomingPopSeconds = 0.2f;

    private static Vector2 HomingCenter(HomingEssence spark, RooftopTrack track)
        => new((float)(spark.X - track.ScrollX), spark.Y);

    private static float HomingOrbRadius(HomingEssence spark)
    {
        float t = MathF.Min(1f, spark.Age / HomingPopSeconds);
        return OrbRadius * (HomingPopScale + (1f - HomingPopScale) * t);
    }

    private float HomingSpin(HomingEssence spark, int index) => _clock * 9 + index * 1.7f + spark.Age * 4;

    /// <summary>
    /// Bullets: a yellow glowing pixel with a red outline that pulses. The glow goes on with an
    /// additive batch, then the hard pixels on top
    /// </summary>
    private void DrawBullets(Camera2D camera, HazardField hazards, RooftopTrack track)
    {
        if (hazards.Bullets.Count == 0 || _essenceArt == null)
            return;

        var glow = _essenceArt.Glow;
        var glowOrigin = new Vector2(glow.Width / 2f, glow.Height / 2f);

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        foreach (var bullet in hazards.Bullets)
        {
            var at = new Vector2((float)(bullet.X - track.ScrollX), bullet.Y);
            float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 28 + bullet.Age * 10);
            if (ArtAt(track.MetersAt(bullet.X))?.Bullet != null)
            {
                // a goo glob: just a faint sickly glow behind it
                SpriteBatch.Draw(glow, at, null, GooGlow * (0.3f + 0.2f * pulse), 0, glowOrigin,
                    (14 + 3 * pulse) / (glow.Width / 2f), SpriteEffects.None, 0);
                continue;
            }
            SpriteBatch.Draw(glow, at, null, BulletOutline * (0.35f + 0.35f * pulse), 0, glowOrigin,
                (12 + 4 * pulse) / (glow.Width / 2f), SpriteEffects.None, 0);
            SpriteBatch.Draw(glow, at, null, BulletCore * 0.8f, 0, glowOrigin, 7 / (glow.Width / 2f), SpriteEffects.None, 0);
        }

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
        foreach (var bullet in hazards.Bullets)
        {
            var at = new Vector2(MathF.Round((float)(bullet.X - track.ScrollX)), MathF.Round(bullet.Y));
            float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 28 + bullet.Age * 10);

            // a streak behind it so you can see which way it's going (and spot it among the essence)
            var direction = new Vector2(bullet.VelocityX, bullet.VelocityY);
            if (direction.LengthSquared() > 1)
                direction.Normalize();

            if (ArtAt(track.MetersAt(bullet.X)) is { Bullet: Texture2D goo } art)
            {
                // VenomWorld's soldiers spit goo: the blob slime shrunk to a bullet, wobbling,
                // turned to face where it's going, with a dark trail behind it
                DrawLine(at - direction * 30, at, Color.Black * 0.5f, 5f);
                var frame = new Rectangle((int)(bullet.Age * 12) % StageArt.BulletFrames * StageArt.BulletFrameWidth, 0,
                    StageArt.BulletFrameWidth, StageArt.BulletFrameHeight);
                float turn = MathF.Atan2(direction.Y, direction.X) - MathF.PI;
                DrawSpriteOutline(art.BulletSilhouette, at, frame, turn, BulletGooCenter, BulletGooScale,
                    SpriteEffects.None, art.DangerOutline * (0.75f + 0.25f * pulse), 1.6f);
                SpriteBatch.Draw(goo, at, frame, Color.White, turn, BulletGooCenter, BulletGooScale, SpriteEffects.None, 0);
                continue;
            }

            DrawLine(at - direction * 34, at, Color.Black * 0.45f, 6f);
            DrawLine(at - direction * 30, at, BulletCore * 0.85f, 2.5f);

            // dark backing, red outline (pulsing), then the yellow pixel
            Fill(new RectangleF(at.X - 9, at.Y - 9, 18, 18), Color.Black * 0.55f);
            float outline = pulse > 0.5f ? 14 : 12;
            Fill(new RectangleF(at.X - outline / 2, at.Y - outline / 2, outline, outline), BulletOutline * (0.7f + 0.3f * pulse));
            Fill(new RectangleF(at.X - 3, at.Y - 3, 6, 6), BulletCore);
        }
    }

    // the goo bullet's middle (its frames are 32x25) and size: about as big as a normal bullet
    private static readonly Vector2 BulletGooCenter = new(StageArt.BulletFrameWidth / 2f, StageArt.BulletFrameHeight * 0.6f);
    private const float BulletGooScale = 0.6f;
    private static readonly Color GooGlow = new(140, 90, 200);

    /// <summary>Hit flashes, essence pops, explosions and dust (additive, over everything in the world)</summary>
    private void DrawEffects(Camera2D camera, RooftopTrack track)
    {
        if (_effects.Count == 0 || _essenceArt == null)
            return;

        var glow = _essenceArt.Glow;
        var disc = _essenceArt.Disc;
        var glowOrigin = new Vector2(glow.Width / 2f, glow.Height / 2f);
        var discOrigin = new Vector2(disc.Width / 2f, disc.Height / 2f);

        // a stalactite breaking on the track: chunks of rock bursting out and falling
        foreach (var effect in _effects)
        {
            if (effect.Kind != EffectKind.RockShatter)
                continue;
            float since = _clock - effect.Start;
            float fade = 1 - MathHelper.Clamp((since - 0.5f) / 0.3f, 0, 1);
            var at = new Vector2((float)(effect.X - track.ScrollX), effect.Y - 14);
            for (int i = 0; i < 12; i++)
            {
                uint hash = (uint)((i + 5) * 2654435761u);
                float angle = -MathF.PI * (0.1f + 0.8f * ((hash >> 3) % 100 / 100f));    // up and out
                float speed = 140 + (hash >> 11) % 220;
                var p = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed * since + new Vector2(0, 900 * since * since);
                if (p.Y > effect.Y + 4)
                    continue;       // fallen back onto the track
                float size = 4 + (hash >> 19) % 7;
                var rock = (hash & 1) == 0 ? RockLight : RockDark;
                SpriteBatch.Draw(Stack.BlankTexture, p, null, rock * fade, since * 10 * ((hash & 2) == 0 ? 1 : -1) + i,
                    new Vector2(0.5f), new Vector2(size, size * 0.75f), SpriteEffects.None, 0);
            }
        }

        // dust first, with normal blending (it's darker than what's behind it)
        foreach (var effect in _effects)
        {
            if (effect.Kind != EffectKind.PylonDust && effect.Kind != EffectKind.PumpkinBlast)
                continue;
            float t = (_clock - effect.Start) / effect.Seconds;
            var at = new Vector2((float)(effect.X - track.ScrollX), effect.Y);
            var smoke = effect.Kind == EffectKind.PylonDust ? new Color(170, 165, 160) : new Color(60, 55, 55);
            for (int i = -2; i <= 2; i++)
            {
                var puff = at + new Vector2(i * 14 * (0.4f + t), -6 - 10 * t - (effect.Kind == EffectKind.PumpkinBlast ? 12 * t : 0));
                float radius = (effect.Kind == EffectKind.PylonDust ? 9 : 13) * (0.5f + t);
                SpriteBatch.Draw(disc, puff, null, smoke * (0.55f * (1 - t)), 0, discOrigin, radius / (disc.Width / 2f),
                    SpriteEffects.None, 0);
            }
        }

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        foreach (var effect in _effects)
        {
            float t = MathHelper.Clamp((_clock - effect.Start) / effect.Seconds, 0, 1);
            var at = new Vector2((float)(effect.X - track.ScrollX), effect.Y);
            switch (effect.Kind)
            {
                case EffectKind.HitFlash:
                    SpriteBatch.Draw(glow, at, null, Color.White * (1 - t), 0, glowOrigin, (20 + 30 * t) / (glow.Width / 2f),
                        SpriteEffects.None, 0);
                    break;
                case EffectKind.MuzzleFlash:
                    SpriteBatch.Draw(glow, at, null, BulletCore * (1 - t), 0, glowOrigin, 12 / (glow.Width / 2f),
                        SpriteEffects.None, 0);
                    break;
                case EffectKind.EssencePop:
                    _essenceArt.DrawGlow(SpriteBatch, at, 6 * (1 + 3 * t), _clock * 10, alpha: 1 - t);
                    break;
                case EffectKind.PumpkinBlast:
                    SpriteBatch.Draw(glow, at, null, BlastColor * (1 - t), 0, glowOrigin,
                        (PumpkinBomb.BlastRadius * (0.6f + 0.9f * t)) / (glow.Width / 2f), SpriteEffects.None, 0);
                    SpriteBatch.Draw(glow, at, null, new Color(255, 245, 200) * (1 - t * 2f), 0, glowOrigin,
                        (PumpkinBomb.BlastRadius * 0.6f) / (glow.Width / 2f), SpriteEffects.None, 0);
                    break;
            }
        }
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    /// <summary>
    /// The spider sense: the flashing warning over his head, plus a little arrow pointing at
    /// whatever's coming. Flashes faster the closer it is to hitting him
    /// </summary>
    private void DrawSpiderSense(HazardField hazards, Runner runner)
    {
        if (!hazards.SpiderSenseActive || _hazardSprites == null || runner.State == RunnerState.Dead)
            return;

        // his head: above his hands when swinging (he hangs from them), above his feet otherwise
        float headY = runner.State == RunnerState.Swinging ? runner.HandY - 12 : runner.FeetY - 72;
        float urgency = hazards.SpiderSenseUrgency;
        float seconds = hazards.SpiderSenseSeconds;

        // pops in, then pulses
        float popIn = MathF.Min(1, seconds / 0.08f);
        float pulse = 1 + 0.12f * MathF.Sin(seconds * (14 + 16 * urgency));
        float scale = 1.25f * popIn * pulse;
        int frame = (int)(seconds * (8 + 14 * urgency)) % HazardSprites.SenseFrames;
        var center = new Vector2(RooftopTrack.RunnerX, headY - 16);

        SpriteBatch.Draw(_hazardSprites.SpiderSense, center, HazardSprites.SenseFrame(frame), Color.White, 0,
            HazardSprites.SenseCenter, scale, SpriteEffects.None, 0);
         

        // arrow toward the threat
        var direction = new Vector2(hazards.SpiderSenseDirX, hazards.SpiderSenseDirY);
        if (direction.LengthSquared() < 0.5f)
            return;
        direction.Normalize();
        var tip = center + direction * (30 + 3 * pulse);
        var side = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * 10;
        var arrowColor = urgency > 0.7f && (int)(seconds * 16) % 2 == 0 ? Color.White : AimColor;
        DrawLine(back + side * 7, tip, Color.Black * 0.6f, 4f);
        DrawLine(back - side * 7, tip, Color.Black * 0.6f, 4f);
        DrawLine(back + side * 7, tip, arrowColor, 2f);
        DrawLine(back - side * 7, tip, arrowColor, 2f);
    }

    // ---- threat markers: where the eyes actually are (the right side, where things come from) ----

    private static readonly Color IncomingColor = new(255, 214, 80);

    /// <summary>
    /// Players watch the right side of the screen, not Spider-Man, so the spider sense shows up
    /// there too: a red glow along the right edge while it's going, a big pulsing chevron at the
    /// height of each threat that's still off screen (or at the edge), and brackets around each one
    /// that's already on screen. Things still off the right edge that the spider sense isn't
    /// worried about yet get a small yellow "incoming" chevron, so nothing ever arrives unannounced
    /// </summary>
    private void DrawThreatMarkers(HazardField hazards, RooftopTrack track, Runner runner, float right, float top, float bottom)
    {
        if (runner.State == RunnerState.Dead || _session.World.Cutscene != null)
            return;

        float edgeX = MathF.Min(right, World.Width);
        float minY = MathF.Max(top, 0) + 22, maxY = MathF.Min(bottom, World.Height) - 22;

        // incoming (yellow, small): fades in as it gets closer
        foreach (var incoming in hazards.Incoming)
        {
            float soon = Math.Clamp(1 - incoming.Seconds / HazardField.IncomingWarnSeconds, 0f, 1f);
            float y = Math.Clamp(incoming.Y, minY, maxY);
            DrawChevron(new Vector2(edgeX - 10, y), 7 + 3 * soon, IncomingColor * (0.35f + 0.6f * soon), 2.5f);
        }

        if (!hazards.SpiderSenseActive)
            return;

        float urgency = hazards.SpiderSenseUrgency;
        float t = hazards.SpiderSenseSeconds;
        float pulse = 0.5f + 0.5f * MathF.Sin(t * (10 + 14 * urgency));

        // the red glow down the right edge
        const int bands = 6;
        for (int i = 0; i < bands; i++)
        {
            float a = (0.10f + 0.22f * urgency) * (0.6f + 0.4f * pulse) * (1 - i / (float)bands);
            Fill(new RectangleF(edgeX - (i + 1) * 7, MathF.Max(top, 0), 7, MathF.Min(bottom, World.Height) - MathF.Max(top, 0)), AimColor * a);
        }

        foreach (var threat in hazards.SenseThreats)
        {
            float x = (float)(threat.X - track.ScrollX);
            float y = Math.Clamp(threat.Y, minY, maxY);
            bool flash = threat.Urgency > 0.7f && (int)(t * 14) % 2 == 0;
            var color = flash ? Color.White : AimColor;
            if (x > edgeX - 40)
            {
                // off screen (or just coming on): a big chevron at its height, and the spider sense
                // icon next to it
                float size = 11 + 7 * threat.Urgency + 2 * pulse;
                DrawChevron(new Vector2(edgeX - 12, y), size, color, 4f);
                DrawChevron(new Vector2(edgeX - 12 - size * 0.9f, y), size * 0.75f, color * 0.7f, 3f);
                if (_hazardSprites != null)
                {
                    int frame = (int)(t * (8 + 14 * threat.Urgency)) % HazardSprites.SenseFrames;
                    SpriteBatch.Draw(_hazardSprites.SpiderSense, new Vector2(edgeX - 30 - size * 1.6f, y),
                        HazardSprites.SenseFrame(frame), Color.White * (0.6f + 0.4f * threat.Urgency), 0,
                        HazardSprites.SenseCenter, 0.7f + 0.2f * pulse, SpriteEffects.None, 0);
                }
            }
            else if (x > 0)
            {
                // on screen: brackets closing in on it as it gets more urgent
                float r = 26 - 8 * threat.Urgency + 3 * pulse;
                DrawBrackets(new Vector2(x, threat.Y), r, color * (0.5f + 0.5f * threat.Urgency));
            }
        }
    }

    /// <summary>A "&lt;" pointing left, its tip at <paramref name="tip"/>, with a dark outline</summary>
    private void DrawChevron(Vector2 tip, float size, Color color, float width)
    {
        var upper = tip + new Vector2(size * 0.7f, -size);
        var lower = tip + new Vector2(size * 0.7f, size);
        DrawLine(upper, tip, Color.Black * 0.55f, width + 2.5f);
        DrawLine(lower, tip, Color.Black * 0.55f, width + 2.5f);
        DrawLine(upper, tip, color, width);
        DrawLine(lower, tip, color, width);
    }

    /// <summary>Four corner brackets around a point</summary>
    private void DrawBrackets(Vector2 center, float r, Color color)
    {
        float arm = r * 0.45f;
        for (int i = 0; i < 4; i++)
        {
            float sx = i % 2 == 0 ? -1 : 1, sy = i < 2 ? -1 : 1;
            var corner = center + new Vector2(sx * r, sy * r);
            DrawLine(corner, corner - new Vector2(sx * arm, 0), color, 2.5f);
            DrawLine(corner, corner - new Vector2(0, sy * arm), color, 2.5f);
        }
    }

    /// <summary>
    /// The combo counter under the essence count, with a bar showing how long is left to keep it
    /// going. Drawn in the text batch (linear sampling)
    /// </summary>
    // ---- how-to-beat-him hints ----

    /// <summary>
    /// The first few of each tricky soldier in a run get a little tag over his head with the keys
    /// that beat him, so the first one isn't a mystery death: a shielded soldier shows jump then
    /// attack (come down on him with a dive kick), an Oscorp guard shows attack (jab him before
    /// his punch lands). After that the player knows, and the tags stop
    /// </summary>
    private const int HintsPerKind = 3;

    private readonly HashSet<int> _hintedShielded = new();
    private readonly HashSet<int> _hintedPunchers = new();
    private HazardField _hintHazards;       // a new run's soldiers count from 0 again

    private void DrawEnemyHints(HazardField hazards, RooftopTrack track)
    {
        if (_hazardSprites?.Keys is not KeyIcons keys || _session.World.Runner.State == RunnerState.Dead)
            return;
        if (_hintHazards != hazards)
        {
            // only forget which soldiers they were: how many he's been shown carries over
            _hintHazards = hazards;
            _shieldedHintIds.Clear();
            _puncherHintIds.Clear();
        }

        double runnerX = track.RunnerTrackX;
        foreach (var enemy in hazards.Enemies)
        {
            if (enemy.IsKnocked || enemy.Kind != EnemyKind.Rooftop)
                continue;
            string hint;
            if (enemy.IsShielded)
                hint = Hinted(_hintedShielded, _shieldedHintIds, enemy.Id) ? "{JUMP} then {ATTACK}" : null;
            else if (enemy.IsPuncher)
                hint = Hinted(_hintedPunchers, _puncherHintIds, enemy.Id) ? "{ATTACK} first!" : null;
            else
                continue;
            if (hint == null)
                continue;

            // only while he's coming up ahead; fades in from the edge and out as he gets close
            double ahead = enemy.X - runnerX;
            if (ahead < 30 || ahead > World.Width)
                continue;
            float fadeIn = Math.Clamp((float)(World.Width - 20 - (enemy.X - track.ScrollX)) / 80f, 0, 1);
            float fadeOut = Math.Clamp((float)(ahead - 30) / 70f, 0, 1);
            float alpha = fadeIn * fadeOut;
            if (alpha <= 0)
                continue;

            const float scale = 0.42f;
            float width = keys.Measure(_font, hint, scale);
            float height = _font.LineSpacing * scale;
            float bob = MathF.Sin(_clock * 4 + enemy.Id) * 2;
            var center = new Vector2(MathF.Round((float)(enemy.X - track.ScrollX)), enemy.Y - Enemy.BodyHeight - 24 + bob);
            var pill = new RectangleF(center.X - width / 2 - 8, center.Y - height / 2 - 4, width + 16, height + 8);
            Fill(pill, Color.Black * (0.7f * alpha));
            Fill(new RectangleF(pill.X, pill.Y + pill.Height - 2, pill.Width, 2),
                (enemy.IsShielded ? new Color(255, 200, 40) : new Color(255, 120, 100)) * alpha);
            // a little pointer down at him
            Fill(new RectangleF(center.X - 3, pill.Y + pill.Height, 6, 3), Color.Black * (0.7f * alpha));
            keys.DrawLine(SpriteBatch, _font, hint, new Vector2(center.X - width / 2, center.Y - height / 2), scale,
                Color.White * alpha);
        }
    }

    // soldiers in this run that got a tag (so a tagged one keeps it until he's gone)
    private readonly HashSet<int> _shieldedHintIds = new();
    private readonly HashSet<int> _puncherHintIds = new();

    /// <summary>True if this soldier gets a tag: he already has one, or there are tags left for his kind</summary>
    private static bool Hinted(HashSet<int> shownEver, HashSet<int> thisRun, int id)
    {
        if (thisRun.Contains(id))
            return true;
        if (shownEver.Count >= HintsPerKind)
            return false;
        thisRun.Add(id);
        shownEver.Add(shownEver.Count);     // (just counts: ids repeat between runs)
        return true;
    }

    private void DrawCombo(HazardField hazards)
    {
        if (hazards.ComboMultiplier < 2 || hazards.ComboSecondsLeft <= 0)
            return;

        float pop = 1 + 0.15f * MathF.Max(0, 1 - (hazards.CurrentComboWindow - hazards.ComboSecondsLeft) / 0.2f);
        var position = new Vector2(16, 88);
        DrawOutlined($"x{hazards.ComboMultiplier} COMBO", position, Vector2.Zero, ComboColor, 0.5f * pop);

        float left = hazards.ComboSecondsLeft / hazards.CurrentComboWindow;
        var bar = new RectangleF(16, position.Y + _font.LineSpacing * 0.5f + 2, 110, 5);
        Fill(bar, Color.Black * 0.6f);
        Fill(new RectangleF(bar.X + 1, bar.Y + 1, (bar.Width - 2) * left, bar.Height - 2), ComboColor);
    }

    /// <summary>
    /// "TASK FORCE: AIR UNITS INBOUND" across the top when the task force adapts to how he plays
    /// (text batch)
    /// </summary>
    private void DrawAdaptCallout()
    {
        float t = _clock - _adaptStart;
        // (none during a boss fight, even one that went up just before he came in)
        if (_adaptText == null || t > AdaptSeconds || _session.World.Boss != null)
            return;

        float alpha = t < 0.15f ? t / 0.15f : t > AdaptSeconds - 0.4f ? (AdaptSeconds - t) / 0.4f : 1f;
        bool flash = t < 0.6f && (int)(t * 12) % 2 == 0;
        // under the Daily Bugle board while one is up, so it doesn't cover it
        var at = new Vector2(World.Width / 2, BoardShowing(_session.World.Track) ? BelowBoards : 112);
        Fill(new RectangleF(0, at.Y - 16, World.Width, 32), Color.Black * (0.45f * alpha));
        DrawCentered(_adaptText, at, (flash ? Color.White : AdaptColor) * alpha, 0.5f);
    }

    /// <summary>
    /// When he's above the top of the screen, an arrow at the top edge shows where he is (red
    /// while his spider sense is going)
    /// </summary>
    private void DrawOffscreenMarker(HazardField hazards, Runner runner)
    {
        if (runner.State == RunnerState.Dead || runner.FeetY - 60 > 0)
            return;

        var color = hazards.SpiderSenseActive ? AimColor : Color.White;
        float x = RooftopTrack.RunnerX;
        var tip = new Vector2(x, 4);
        DrawLine(new Vector2(x - 10, 20), tip, Color.Black * 0.6f, 5f);
        DrawLine(new Vector2(x + 10, 20), tip, Color.Black * 0.6f, 5f);
        DrawLine(new Vector2(x - 10, 20), tip, color, 3f);
        DrawLine(new Vector2(x + 10, 20), tip, color, 3f);
    }

    /// <summary>Floating text popups (text batch)</summary>
    private void DrawPopups(RooftopTrack track)
    {
        foreach (var popup in _popups)
        {
            float t = (_clock - popup.Start) / PopupSeconds;
            var at = new Vector2((float)(popup.X - track.ScrollX), popup.Y - 30 * t);
            float alpha = t < 0.7f ? 1 : 1 - (t - 0.7f) / 0.3f;
            float scale = PopupScale * (t < 0.1f ? 0.7f + 3 * t : 1);
            DrawCentered(popup.Text, at, popup.Color * alpha, scale);
        }
    }

    /// <summary>
    /// Light blue while he's invulnerable, flickering back to normal in the last moment so you can
    /// see it running out
    /// </summary>
    private Color SpideyTint(HazardField hazards)
    {
        if (!hazards.IsInvulnerable)
            return Color.White;
        bool endingSoon = hazards.InvulnerableSeconds < 0.2f;
        if (endingSoon && (int)(_clock * 20) % 2 == 0)
            return Color.White;
        return InvulnerableTint;
    }

    /// <summary>The frames Spider-Man was drawn with this frame (for tracing the invulnerable glow)</summary>
    private readonly List<(SpiderFrames.Frame Frame, Vector2 Position, float Rotation)> _drawnSpidey = new();

    /// <summary>
    /// While he's invulnerable he glows light blue so it really stands out: a big soft halo, a
    /// bright outline traced around his sprite, and his sprite itself lit up. It pulses, and
    /// flickers as it runs out
    /// </summary>
    private void DrawInvulnerableGlow(Camera2D camera, HazardField hazards, Runner runner)
    {
        if (!hazards.IsInvulnerable || _essenceArt == null || runner.State == RunnerState.Dead)
            return;

        float fade = MathF.Min(1f, hazards.InvulnerableSeconds / 0.2f);
        if (hazards.InvulnerableSeconds < 0.2f && (int)(_clock * 20) % 2 == 0)
            fade *= 0.3f;
        float pulse = 0.75f + 0.25f * MathF.Sin(_clock * 18);

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);

        // the halo
        var glow = _essenceArt.Glow;
        var origin = new Vector2(glow.Width / 2f, glow.Height / 2f);
        var middle = new Vector2(RooftopTrack.RunnerX, runner.FeetY - HazardField.RunnerHeight / 2);
        SpriteBatch.Draw(glow, middle, null, InvulnerableGlow * (0.75f * fade * pulse), 0, origin,
            (64 + 10 * pulse) / (glow.Width / 2f), SpriteEffects.None, 0);
        SpriteBatch.Draw(glow, middle, null, Color.White * (0.25f * fade), 0, origin, 30 / (glow.Width / 2f),
            SpriteEffects.None, 0);

        // an outline: his sprite added a few pixels off in each direction, then over himself
        Rebegin(camera, BlendState.Additive, SamplerState.PointClamp);
        var outline = InvulnerableGlow * (0.9f * fade * pulse);
        foreach (var (frame, position, rotation) in _drawnSpidey)
        {
            foreach (var offset in OutlineOffsets)
            {
                SpriteBatch.Draw(_spidey, position + offset, frame.Source, outline, rotation, frame.Origin,
                    PixelScale, SpriteEffects.None, 0);
            }
            SpriteBatch.Draw(_spidey, position, frame.Source, InvulnerableGlow * (0.45f * fade), rotation, frame.Origin,
                PixelScale, SpriteEffects.None, 0);
        }

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    private static readonly Vector2[] OutlineOffsets =
    {
        new(-3, 0), new(3, 0), new(0, -3), new(0, 3),
    };

    // ---- what got him ----

    /// <summary>
    /// After he dies, a pulsing red ring around whatever did it, so you can see why before the
    /// end screen comes up (and it stays, faintly, behind the end screen)
    /// </summary>
    private void DrawWhatGotHim(Camera2D camera, HazardField hazards, RooftopTrack track, Runner runner)
    {
        if (runner.State != RunnerState.Dead || hazards.KilledBy is not { } killer || _essenceArt == null)
            return;

        float t = runner.DeadSeconds;
        float strength = t < EndScreenDelay ? 1f : 0.45f;
        float pulse = 0.5f + 0.5f * MathF.Sin(t * 16);
        var at = new Vector2((float)(killer.X - track.ScrollX), killer.Y);

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        var glow = _essenceArt.Glow;
        SpriteBatch.Draw(glow, at, null, AimColor * (0.6f * strength), 0, new Vector2(glow.Width / 2f, glow.Height / 2f),
            (34 + 8 * pulse) / (glow.Width / 2f), SpriteEffects.None, 0);
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);

        // the ring shrinks in onto it, then pulses
        float radius = MathHelper.Lerp(80, 30, MathF.Min(1, t / 0.25f)) + 4 * pulse;
        const int segments = 20;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * MathHelper.TwoPi / segments, a1 = (i + 1) * MathHelper.TwoPi / segments;
            var p0 = at + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
            var p1 = at + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
            DrawLine(p0, p1, Color.Black * (0.5f * strength), 5f);
            DrawLine(p0, p1, AimColor * strength, 3f);
        }
    }

    // ---- death lines ----

    /// <summary>
    /// What the end screen says. Picked at random each death (every line comes up before any
    /// repeats, never the same one twice in a row), whatever got him: snarky Spider-Man one-liners,
    /// with a hint of the Peter Parker who's behind it all
    /// </summary>
    private static readonly string[] DeathLines =
    {
        "You got squashed!",
        "That was great power?",
        "Now your costume's ruined",
        "Tell MJ you'll be late",
        "Tell Uncle Ben I said hi",
        "Not so amazing now...",
        "Your spider sense tried to warn you",
        "With great power... comes a great fall",
        "Does anything a spider can't"
    };

    private readonly Random _deathLineRandom = new();
    private readonly List<string> _deathLineBag = new();
    private string _deathLine;

    /// <summary>Picks the next death line from a shuffled bag of all of them</summary>
    private void PickDeathLine()
    {
        if (_deathLineBag.Count == 0)
        {
            _deathLineBag.AddRange(DeathLines);
            for (int i = _deathLineBag.Count - 1; i > 0; i--)
            {
                int j = _deathLineRandom.Next(i + 1);
                (_deathLineBag[i], _deathLineBag[j]) = (_deathLineBag[j], _deathLineBag[i]);
            }
            if (_deathLineBag.Count > 1 && _deathLineBag[0] == _deathLine)
                (_deathLineBag[0], _deathLineBag[^1]) = (_deathLineBag[^1], _deathLineBag[0]);
        }

        _deathLine = _deathLineBag[0];
        _deathLineBag.RemoveAt(0);
    }
}
