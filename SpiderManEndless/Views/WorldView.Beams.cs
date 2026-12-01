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
                // the warning: a dashed line across the screen, flickering faster as it's about to go
                float ready = Math.Clamp(beam.Age / beam.WarnSeconds, 0f, 1f);
                float flicker = 0.55f + 0.45f * MathF.Sin(_clock * (14 + 30 * ready));
                var color = BeamColor * ((0.25f + 0.5f * ready) * flicker);
                for (float x = left; x < right; x += 22)
                    Fill(new RectangleF(x, y - 1, 12, 2), color);
                Fill(new RectangleF(left, y - Beam.HalfHeight, right - left, Beam.HalfHeight * 2), BeamColor * (0.06f + 0.1f * ready));
                // the emitter at the right edge, charging
                Fill(new RectangleF(right - 10, y - 8, 10, 16), Color.Lerp(BeamColor, Color.White, ready) * (0.6f + 0.4f * flicker));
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
