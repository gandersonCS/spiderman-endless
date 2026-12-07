using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The powerups: the pickups floating in the city (the icon on the spider badge), the shield
/// around him, the Web Shooters' webs, and the HUD showing what's on and how long it has left
/// </summary>
public partial class WorldView
{
    /// <summary>Pickups and HUD icons are drawn this much bigger than the sprites</summary>
    private const float PowerupScale = 1.5f;

    /// <summary>The badge's shine moves this many frames a second</summary>
    private const float BadgeFps = 10f;

    /// <summary>How far a pickup bobs up and down</summary>
    private const float PickupBob = 4f;

    /// <summary>The timer bar starts blinking with this many seconds left</summary>
    private const float RunningOutSeconds = 1.5f;

    private static readonly Color PowerupGlow = new(60, 110, 255);
    private static readonly Color PowerupShieldColor = new(120, 200, 255);
    private static readonly Color WebColor = new(240, 240, 250);
    private static readonly Color MagnetColor = new(70, 150, 255);
    private static readonly Color TimerBack = new(20, 20, 40);

    // where the HUD goes (bottom left, out of the way of the distance, essence and combo)
    private static readonly Vector2 PowerupHudCenter = new(30, World.Height - 30);
    private const float TimerWidth = 90f;
    private const float TimerHeight = 8f;

    private static readonly string[] SmashWords = { "POW!", "WHAM!", "SMASH!", "KRAK!", "THWIP-POW!", "BAM!" };
    private static readonly Color SmashColor = new(255, 220, 60);
    private int _smashCount;

    /// <summary>How far in front of him the Web Fists icon rides (screen units, from his feet)</summary>
    private static readonly Vector2 FistsOffset = new(34, -32);

    /// <summary>The name shown when he grabs one</summary>
    private static string PowerupName(PowerUpType type) => type switch
    {
        PowerUpType.WebFists => "WEB FISTS!",
        PowerUpType.Shield => "SHIELD!",
        PowerUpType.WebShooters => "WEB SHOOTERS!",
        _ => "MAGNET!",
    };

    /// <summary>Popups and bursts for the powerup events</summary>
    private void OnPowerupEvent(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case PowerupCollected collected:
                _bursts.Add(new Burst(collected.X, collected.Y, _clock));
                _popups.Add(new Popup(PowerupName(collected.Type), collected.X, collected.Y - 30, _clock, PowerupShieldColor));
                break;
            case FistsSmashed smashed:
                _effects.Add(new HazardEffect(EffectKind.HitFlash, smashed.X, smashed.Y, _clock, 0.16f));
                if (smashed.Kind is SmashKind.Pylon or SmashKind.AerialPylon)
                    _effects.Add(new HazardEffect(EffectKind.RockShatter, smashed.X, smashed.Y, _clock, 0.8f));
                // a comic-book sound word, a different one each time
                _popups.Add(new Popup(SmashWords[_smashCount++ % SmashWords.Length], smashed.X, smashed.Y - 24, _clock,
                    SmashColor));
                break;
            case ShieldBroken broken:
                var runner = _session.World.Runner;
                _popups.Add(new Popup("SHIELD SAVED YOU!", _session.World.Track.RunnerTrackX,
                    runner.FeetY - HazardField.RunnerHeight - 20, _clock, PowerupShieldColor));
                break;
        }
    }

    /// <summary>The pickups out in the city: the spider badge with its shine, and the icon on top</summary>
    private void DrawPowerupPickups(Camera2D camera, RooftopTrack track, float left, float right)
    {
        var sprites = _hazardSprites;
        var pickups = _session.World.Powerups.Pickups;
        if (sprites == null || pickups.Count == 0)
            return;

        // a soft blue glow behind each so they stand out from the orbs
        if (_essenceArt != null)
        {
            Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
            var glow = _essenceArt.Glow;
            var glowOrigin = new Vector2(glow.Width / 2f, glow.Height / 2f);
            foreach (var pickup in pickups)
            {
                var at = PickupOnScreen(track, pickup);
                if (at.X < left - 40 || at.X > right + 40)
                    continue;
                float pulse = 0.8f + 0.2f * MathF.Sin(_clock * 6 + pickup.Id);
                SpriteBatch.Draw(glow, at, null, PowerupGlow * (0.6f * pulse), 0, glowOrigin,
                    36 * pulse / (glow.Width / 2f), SpriteEffects.None, 0);
            }
        }

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
        foreach (var pickup in pickups)
        {
            var at = PickupOnScreen(track, pickup);
            if (at.X < left - 40 || at.X > right + 40)
                continue;
            DrawPowerupIcon(pickup.Type, at, PowerupScale, (int)(_clock * BadgeFps) + pickup.Id, 1f);
        }
    }

    private Vector2 PickupOnScreen(RooftopTrack track, PowerupPickup pickup)
        => new((float)(pickup.X - track.ScrollX), pickup.Y + PickupBob * MathF.Sin(_clock * 3 + pickup.Id * 1.7f));

    /// <summary>The badge (on the given shine frame) with a powerup's icon on it</summary>
    private void DrawPowerupIcon(PowerUpType type, Vector2 center, float scale, int frame, float alpha)
    {
        var sprites = _hazardSprites;
        SpriteBatch.Draw(sprites.PowerupBadge, center, HazardSprites.PowerupBadgeFrame(frame), Color.White * alpha, 0,
            HazardSprites.PowerupCenter, scale, SpriteEffects.None, 0);
        // the icon a little smaller so the badge's legs show around it
        SpriteBatch.Draw(sprites.PowerupIcons, center, HazardSprites.PowerupIcon(type), Color.White * alpha, 0,
            HazardSprites.PowerupCenter, scale * 0.75f, SpriteEffects.None, 0);
    }

    /// <summary>
    /// What's on him: the Web Fists out in front of him (jabbing), and a bubble while he has a
    /// shield. (The fists also get the invulnerable glow the hazards already draw.) Drawn over Spider-Man
    /// </summary>
    private void DrawPowerupsOnHim(Camera2D camera, Runner runner)
    {
        var powerups = _session.World.Powerups;
        if (_hazardSprites == null || runner.State == RunnerState.Dead)
            return;

        if (powerups.Active == PowerUpType.WebFists && _session.World.ReadySeconds <= 0)
        {
            float fistShift = _session.World.Boss?.RunnerShiftX ?? 0;
            // jabbing forward and back, faster while he's actually punching something
            float rate = runner.IsAttacking ? 40 : 14;
            float jab = MathF.Max(0, MathF.Sin(_clock * rate)) * (runner.IsAttacking ? 10 : 4);
            var fists = new Vector2(RooftopTrack.RunnerX + fistShift + FistsOffset.X + jab, runner.FeetY + FistsOffset.Y);
            // blinking as it runs out, like the HUD
            float alpha = powerups.SecondsLeft < RunningOutSeconds && (int)(_clock * 8) % 2 == 0 ? 0.4f : 1f;
            Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
            SpriteBatch.Draw(_hazardSprites.PowerupIcons, fists, HazardSprites.PowerupIcon(PowerUpType.WebFists),
                Color.White * alpha, 0, HazardSprites.PowerupCenter, 1.1f, SpriteEffects.None, 0);
        }

        if (powerups.Active == PowerUpType.Magnet && _session.World.ReadySeconds <= 0)
            DrawMagnetRing(camera, runner, powerups);

        if (!powerups.HasShield || _essenceArt == null)
            return;

        float shift = _session.World.Boss?.RunnerShiftX ?? 0;
        var middle = new Vector2(RooftopTrack.RunnerX + shift, runner.FeetY - HazardField.RunnerHeight / 2);
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 5);

        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        var glow = _essenceArt.Glow;
        var origin = new Vector2(glow.Width / 2f, glow.Height / 2f);
        SpriteBatch.Draw(glow, middle, null, PowerupShieldColor * (0.35f * pulse), 0, origin, 46 / (glow.Width / 2f),
            SpriteEffects.None, 0);

        // the shield icon floating over his head
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
        var aboveHead = middle + new Vector2(0, -HazardField.RunnerHeight / 2 - 16 + 2 * MathF.Sin(_clock * 4));
        SpriteBatch.Draw(_hazardSprites.PowerupIcons, aboveHead, HazardSprites.PowerupIcon(PowerUpType.Shield),
            Color.White * 0.9f, 0, HazardSprites.PowerupCenter, 0.75f, SpriteEffects.None, 0);
    }

    /// <summary>
    /// The Magnet: the pulsing ring (the same one that points out what got him, but blue) around
    /// him, drawn at <see cref="Powerups.MagnetRadius"/> so you can see exactly what it'll pull in.
    /// It snaps in from bigger when he grabs it, and blinks as it runs out
    /// </summary>
    private void DrawMagnetRing(Camera2D camera, Runner runner, Powerups powerups)
    {
        if (_essenceArt == null)
            return;
        float shift = _session.World.Boss?.RunnerShiftX ?? 0;
        // the middle of the pull (his chest, the same spot the essence flies to)
        var center = new Vector2(RooftopTrack.RunnerX + shift, runner.FeetY - Runner.HandHeight / 2);
        float age = Powerups.ActiveTime - powerups.SecondsLeft;
        float pulse = 0.5f + 0.5f * MathF.Sin(_clock * 8);
        float strength = powerups.SecondsLeft < RunningOutSeconds && (int)(_clock * 8) % 2 == 0 ? 0.35f : 1f;

        // a soft glow on him, so it reads as "on him"
        Rebegin(camera, BlendState.Additive, SamplerState.LinearClamp);
        var glow = _essenceArt.Glow;
        SpriteBatch.Draw(glow, center, null, MagnetColor * (0.45f * strength), 0, new Vector2(glow.Width / 2f, glow.Height / 2f),
            (30 + 6 * pulse) / (glow.Width / 2f), SpriteEffects.None, 0);
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);

        // the ring: snaps in onto the range, then pulses just inside it
        float radius = MathHelper.Lerp(Powerups.MagnetRadius * 1.6f, Powerups.MagnetRadius, MathF.Min(1, age / 0.25f))
                       - 6 * pulse;
        const int segments = 48;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * MathHelper.TwoPi / segments, a1 = (i + 1) * MathHelper.TwoPi / segments;
            var p0 = center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
            var p1 = center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
            DrawLine(p0, p1, Color.Black * (0.4f * strength), 5f);
            DrawLine(p0, p1, MagnetColor * ((0.7f + 0.3f * pulse) * strength), 3f);
        }
    }

    /// <summary>The Web Shooters' webs: a white blob with a streak behind it</summary>
    private void DrawWebs(Camera2D camera, RooftopTrack track)
    {
        var webs = _session.World.Powerups.Webs;
        if (webs.Count == 0)
            return;

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.LinearClamp);
        foreach (var web in webs)
        {
            var at = new Vector2((float)(web.X - track.ScrollX), web.Y);
            var velocity = new Vector2(web.VelocityX, web.VelocityY);
            var back = velocity.LengthSquared() > 1 ? Vector2.Normalize(velocity) : Vector2.UnitX;
            DrawLine(at - back * 18, at, WebColor * 0.6f, 2f);
            if (_essenceArt != null)
            {
                var disc = _essenceArt.Disc;
                SpriteBatch.Draw(disc, at, null, WebColor, 0, new Vector2(disc.Width / 2f, disc.Height / 2f),
                    5f / (disc.Width / 2f), SpriteEffects.None, 0);
            }
        }
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    /// <summary>
    /// Bottom left: the timed powerup that's on with a bar of how long it has left (blinking as it
    /// runs out), and the shield next to it if he has one
    /// </summary>
    private void DrawPowerupHud(Camera2D camera)
    {
        var powerups = _session.World.Powerups;
        if (_hazardSprites == null || (powerups.Active == null && !powerups.HasShield))
            return;

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
        var at = PowerupHudCenter;
        int frame = (int)(_clock * BadgeFps);

        if (powerups.Active is PowerUpType type)
        {
            bool runningOut = powerups.SecondsLeft < RunningOutSeconds;
            float alpha = runningOut && (int)(_clock * 8) % 2 == 0 ? 0.4f : 1f;
            DrawPowerupIcon(type, at, PowerupScale, frame, alpha);

            // the timer bar beside it
            float barLeft = at.X + HazardSprites.PowerupFrameSize * PowerupScale / 2 + 6;
            var back = new RectangleF(barLeft - 1, at.Y - TimerHeight / 2 - 1, TimerWidth + 2, TimerHeight + 2);
            Fill(back, TimerBack * 0.8f);
            Fill(new RectangleF(barLeft, at.Y - TimerHeight / 2, TimerWidth * powerups.FractionLeft, TimerHeight),
                (runningOut ? Color.OrangeRed : PowerupShieldColor) * alpha);
            at.X = barLeft + TimerWidth + 6 + HazardSprites.PowerupFrameSize * PowerupScale / 2;
        }

        if (powerups.HasShield)
            DrawPowerupIcon(PowerUpType.Shield, at, PowerupScale, frame + 3, 1f);
    }
}
