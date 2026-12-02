using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The Grid's lightning beams: first their line (a dashed, flickering glow right across the
/// screen, brighter as it gets ready to fire), then a bolt of lightning shooting in from the right
/// along it and crackling for a moment (Textures/Stages/grid_beam.png, see build_stage_art.py)
/// </summary>
public partial class WorldView
{
    private const int BeamCellWidth = 175, BeamCellHeight = 100;

    /// <summary>Where the bolt's line runs through its cell (sheet pixels from the top)</summary>
    private const float BeamCellMiddle = 48;

    private static readonly Color BeamColor = new(120, 240, 255);
    private static readonly Color WarnColor = new(255, 40, 40);

    private void DrawBeams(HazardField hazards, float left, float right)
    {
        if (hazards.Beams.Count == 0)
            return;
        // Electro's are yellow
        bool electro = ElectroFight && _bossArt != null;
        var sheet = electro ? _bossArt.ElectroBeam : StageArt.Beam;
        var beamColor = electro ? ElectricYellow : BeamColor;
        foreach (var beam in hazards.Beams)
        {
            float y = MathF.Round(beam.Y);
            if (!beam.IsFiring)
            {
                // the warning: a red band right across the screen where the beam will be, with a
                // bold dashed line down its middle, flashing faster as it's about to fire
                float ready = Math.Clamp(beam.Age / beam.WarnSeconds, 0f, 1f);
                float flicker = 0.6f + 0.4f * MathF.Sin(_clock * (12 + 34 * ready));
                Fill(new RectangleF(left, y - Beam.HalfHeight - 4, right - left, Beam.HalfHeight * 2 + 8),
                    WarnColor * ((0.16f + 0.22f * ready) * flicker));
                Fill(new RectangleF(left, y - Beam.HalfHeight - 5, right - left, 2), WarnColor * (0.7f * flicker));
                Fill(new RectangleF(left, y + Beam.HalfHeight + 3, right - left, 2), WarnColor * (0.7f * flicker));
                float scroll = _clock * 160 % 30;
                for (float x = left - 30 + scroll; x < right; x += 30)
                    Fill(new RectangleF(MathF.Round(x), y - 2, 16, 4), Color.Lerp(WarnColor, Color.White, ready * 0.5f) * flicker);
                // the emitter at the right edge, charging
                Fill(new RectangleF(right - 14, y - 12, 14, 24), Color.Lerp(WarnColor, Color.White, ready) * (0.7f + 0.3f * flicker));
                continue;
            }

            // fired: the bolt reaches across from the right, then crackles and fades
            float reachX = right - (right - left) * beam.Reach;
            float fade = 1 - Math.Clamp((beam.Age - beam.WarnSeconds - (Beam.FireSeconds - 0.15f)) / 0.15f, 0f, 1f);
            Fill(new RectangleF(reachX, y - Beam.HalfHeight, right - reachX, Beam.HalfHeight * 2), beamColor * (0.25f * fade));
            Fill(new RectangleF(reachX, y - 2, right - reachX, 4), Color.White * (0.9f * fade));
            if (sheet == null)
                continue;

            // bolt pieces along it, flipping between the two bolts and upside down so it crackles
            int tick = (int)(_clock * 18);
            int index = 0;
            for (float x = right; x > reachX - BeamCellWidth; x -= BeamCellWidth - 8, index++)
            {
                uint hash = (uint)((tick + index * 7) * 2654435761u);
                int row = (int)(hash >> 7) & 1;
                // the piece at the tip grows in (the first frames); the rest are full bolts
                int frame = x - BeamCellWidth < reachX ? Math.Clamp((int)(beam.Reach * 6), 1, 5) : 5;
                var source = new Rectangle(frame * BeamCellWidth, row * BeamCellHeight, BeamCellWidth, BeamCellHeight);
                var effects = (hash >> 9 & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipVertically;
                SpriteBatch.Draw(sheet, new Vector2(MathF.Round(x), y), source, Color.White * fade, 0,
                    new Vector2(BeamCellWidth, BeamCellMiddle), 1f, effects, 0);
            }
        }
    }
    /// <summary>
    /// The Grid's charged pits: crackling red down at the bottom; once he's near, a red column
    /// with a web sign at the top (cross it on a web) and arrows rushing up it; lightning straight
    /// up out of it if it gets him
    /// </summary>
    private void DrawPitBeams(HazardField hazards, RooftopTrack track, Runner runner, float top, float bottom)
    {
        if (hazards.PitBeams.Count == 0)
            return;
        var sheet = StageArt.Beam;
        foreach (var pit in hazards.PitBeams)
        {
            float left = (float)(pit.Left - track.ScrollX) + PitBeam.EdgeMargin;
            float right = (float)(pit.Right - track.ScrollX) - PitBeam.EdgeMargin;
            if (right < -20 || left > World.Width + 20)
                continue;
            float width = right - left;
            float mid = (left + right) / 2;

            if (!pit.HasFired)
            {
                // charged: sparks and a red glow down in the pit
                float flicker = 0.6f + 0.4f * MathF.Sin(_clock * (pit.IsArmed ? 22 : 9) + (float)pit.Left);
                for (int k = 0; k < 4; k++)
                {
                    float h = 40 + 30 * k;
                    Fill(new RectangleF(left, bottom - h, width, h), WarnColor * (0.06f * flicker));
                }
                int spark = (int)(_clock * 14 + pit.Left);
                for (int k = 0; k < 6; k++)
                {
                    uint hash = (uint)((spark + k * 31) * 2654435761u);
                    float sx = left + (hash % 1000) / 1000f * width;
                    float sy = bottom - 6 - (hash >> 12) % 40;
                    Fill(new RectangleF(sx, sy, 3, 3), Color.Lerp(WarnColor, Color.White, 0.5f) * flicker);
                }
                if (!pit.IsArmed)
                    continue;

                // armed: the whole column red, edges flashing, arrows rushing up, and the web sign
                Fill(new RectangleF(left, top, width, bottom - top), WarnColor * (0.16f * flicker));
                Fill(new RectangleF(left, top, 3, bottom - top), WarnColor * (0.8f * flicker));
                Fill(new RectangleF(right - 3, top, 3, bottom - top), WarnColor * (0.8f * flicker));
                float rise = _clock * 260 % 60;
                for (float y = bottom + 60 - rise; y > top + 90; y -= 60)
                {
                    DrawLine(new Vector2(mid - 12, y + 10), new Vector2(mid, y), WarnColor * flicker, 3);
                    DrawLine(new Vector2(mid + 12, y + 10), new Vector2(mid, y), WarnColor * flicker, 3);
                }
                DrawWebSign(new Vector2(mid, top + 50), flicker);
                continue;
            }

            if (!pit.IsFiring)
                continue;

            // fired: lightning straight up the whole column
            float since = pit.SinceFired;
            float fade = 1 - Math.Clamp((since - (PitBeam.FireSeconds - 0.15f)) / 0.15f, 0f, 1f);
            float reach = Math.Clamp(since / 0.1f, 0f, 1f);       // shoots up from the bottom
            float reachTop = bottom - (bottom - top) * reach;
            Fill(new RectangleF(left, reachTop, width, bottom - reachTop), BeamColor * (0.3f * fade));
            if (sheet != null)
                DrawBolts(sheet, left, width, reachTop, bottom, fade);
        }
    }

    /// <summary>Lightning bolts straight up a column, from <paramref name="bottom"/> up to <paramref name="reachTop"/></summary>
    private void DrawBolts(Texture2D sheet, float left, float width, float reachTop, float bottom, float alpha)
    {
        if (reachTop >= bottom)
            return;
        int tick = (int)(_clock * 18);
        int bolts = Math.Max(1, (int)(width / 46));
        for (int b = 0; b < bolts; b++)
        {
            float x = left + width * (b + 0.5f) / bolts;
            int index = 0;
            // from the top of the bolt down, the top piece cut to where it reaches
            for (float y = reachTop; y < bottom; y += BeamCellWidth - 8, index++)
            {
                uint hash = (uint)((tick + index * 7 + b * 13) * 2654435761u);
                int row = (int)(hash >> 7) & 1;
                var source = new Rectangle(5 * BeamCellWidth, row * BeamCellHeight, BeamCellWidth, BeamCellHeight);
                var effects = (hash >> 9 & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipVertically;
                // turned a quarter: the piece runs down from (x, y)
                SpriteBatch.Draw(sheet, new Vector2(MathF.Round(x), MathF.Round(y)), source, Color.White * alpha, -MathF.PI / 2,
                    new Vector2(BeamCellWidth, BeamCellMiddle), 1f, effects, 0);
            }
        }
    }

    /// <summary>A little spider web in a circle: "cross this on a web"</summary>
    private void DrawWebSign(Vector2 center, float flicker)
    {
        const float radius = 22;
        var back = Color.Black * 0.55f;
        var line = Color.White * (0.7f + 0.3f * flicker);
        Fill(new RectangleF(center.X - radius - 3, center.Y - radius - 3, radius * 2 + 6, radius * 2 + 6), back);
        for (int k = 0; k < 8; k++)
        {
            float angle = MathF.PI * k / 4;
            DrawLine(center, center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius, line, 2);
        }
        foreach (float r in new[] { 8f, 15f, 21f })
        {
            for (int k = 0; k < 8; k++)
            {
                float a0 = MathF.PI * k / 4, a1 = MathF.PI * (k + 1) / 4;
                DrawLine(center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * r, center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * r * 0.92f,
                    line, 1.5f);
            }
        }
    }
}
