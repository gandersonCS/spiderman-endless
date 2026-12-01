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
        var sheet = StageArt.Beam;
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
            Fill(new RectangleF(reachX, y - Beam.HalfHeight, right - reachX, Beam.HalfHeight * 2), BeamColor * (0.25f * fade));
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
}
