using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// 2099 taken over by the final boss: once he shows up the city goes dark and red, his dark
/// spider glowing in the sky and painted on every building. It lifts a little once he's beaten
/// (when the suit comes off), and fades away once he's gone
/// </summary>
public partial class WorldView
{
    /// <summary>How dark the world is right now (0 = normal, 1 = all his)</summary>
    private float _darkWorld;

    private static readonly Color DarkSky = new(18, 2, 6);
    private static readonly Color DarkGlow = new(255, 30, 40);

    /// <summary>Eases the darkness in or out (call every frame)</summary>
    private void UpdateDarkWorld(float dt)
    {
        var boss = _session.World.Boss;
        float target = boss is { Id: BossId.FinalBoss } && boss.Mode != BossMode.Gone ? boss.Unmasked ? 0.35f : 1f : 0f;
        // in fast (it's him), out slow
        float rate = target > _darkWorld ? 1.4f : 0.5f;
        _darkWorld += Math.Clamp(target - _darkWorld, -rate * dt, rate * dt);
    }

    /// <summary>The sky going dark red behind the buildings, his dark spider glowing up in it</summary>
    private void DrawDarkSky(RooftopTrack track, float left, float right, float top, float bottom)
    {
        if (_darkWorld <= 0.001f)
            return;
        float d = _darkWorld;
        Fill(new RectangleF(left, top, right - left, bottom - top), DarkSky * (0.62f * d));
        var logo = _bossArt?.DarkLogo;
        if (logo == null)
            return;
        var origin = new Vector2(logo.Width / 2f, logo.Height / 2f);
        float pulse = 0.75f + 0.25f * MathF.Sin(_clock * 2.2f);

        // far off: huge ones hanging over the skyline, drifting by slowly
        const float farEvery = 420;
        float far = (float)(track.ScrollX * 0.12 % farEvery);
        for (float x = -far - farEvery; x < right + farEvery; x += farEvery)
        {
            var at = new Vector2(MathF.Round(x + farEvery / 2), 120);
            SpriteBatch.Draw(logo, at, null, DarkGlow * (0.10f * d * pulse), 0, origin, 4.4f, SpriteEffects.None, 0);
            SpriteBatch.Draw(logo, at, null, Color.White * (0.32f * d * pulse), 0, origin, 3.6f, SpriteEffects.None, 0);
        }

        // nearer: smaller ones on the towers in between
        const float nearEvery = 230;
        float near = (float)(track.ScrollX * 0.3 % nearEvery);
        for (float x = -near - nearEvery; x < right + nearEvery; x += nearEvery)
        {
            float bob = 10 * MathF.Sin((x + (float)track.ScrollX * 0.3f) * 0.01f);
            var at = new Vector2(MathF.Round(x + nearEvery * 0.25f), 210 + bob);
            float flicker = (int)((_clock + x * 0.01f) * 9) % 23 == 0 ? 0.3f : 1f;     // a sign on the blink now and then
            SpriteBatch.Draw(logo, at, null, Color.White * (0.42f * d * flicker), 0, origin, 1.6f, SpriteEffects.None, 0);
        }
    }

    /// <summary>
    /// The buildings in front, darkened and branded: his dark spider painted down the front of
    /// every building, and the edges of the screen closing in dark
    /// </summary>
    private void DrawDarkStreets(RooftopTrack track, float left, float right, float top, float bottom)
    {
        if (_darkWorld <= 0.001f)
            return;
        float d = _darkWorld;
        Fill(new RectangleF(left, top, right - left, bottom - top), Color.Black * (0.28f * d));

        var logo = _bossArt?.DarkLogo;
        if (logo != null)
        {
            var origin = new Vector2(logo.Width / 2f, 0);
            foreach (var building in track.Buildings)
            {
                float x0 = building.StartColumn * RooftopTrack.TileSize - (float)track.ScrollX;
                float x1 = building.EndColumn * RooftopTrack.TileSize - (float)track.ScrollX;
                if (x1 < left - 40 || x0 > right + 40 || building.WidthTiles < 4)
                    continue;
                float roof = building.TopRow * RooftopTrack.TileSize;
                // one down the middle of a narrow building, more along a wide one
                int count = Math.Max(1, building.WidthTiles / 9);
                for (int i = 0; i < count; i++)
                {
                    float x = MathF.Round(x0 + (x1 - x0) * (i + 0.5f) / count);
                    var at = new Vector2(x, roof + 26);
                    SpriteBatch.Draw(logo, at + new Vector2(2, 2), null, Color.Black * (0.5f * d), 0, origin, 1.25f,
                        SpriteEffects.None, 0);
                    SpriteBatch.Draw(logo, at, null, Color.White * (0.8f * d), 0, origin, 1.25f, SpriteEffects.None, 0);
                }
            }
        }

        // the edges closing in, a red tinge at the bottom
        for (int i = 0; i < 6; i++)
        {
            float w = 70 - i * 11;
            float a = 0.12f * d;
            Fill(new RectangleF(left, top, w, bottom - top), Color.Black * a);
            Fill(new RectangleF(right - w, top, w, bottom - top), Color.Black * a);
            Fill(new RectangleF(left, top, right - left, w * 0.6f), Color.Black * a);
        }
        Fill(new RectangleF(left, bottom - 60, right - left, 60), DarkGlow * (0.06f * d));
    }

    /// <summary>The color outside the world, darkened with it</summary>
    private Color DarkenFill(Color fill) => Color.Lerp(fill, DarkSky, 0.8f * _darkWorld);
}
