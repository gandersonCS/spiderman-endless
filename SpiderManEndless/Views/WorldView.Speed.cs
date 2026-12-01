using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// Showing how fast he's going, the way 2D games do it (Sonic, Jetpack Joyride): wind streaks
/// whipping past along the top and bottom of the screen, and a trail of fading afterimages behind
/// Spider-Man. None at the starting speed; both build up as he goes faster (a swing's burst, the
/// late game) and stop growing at <see cref="SpeedLinesFull"/>. No screen shake: it would make the
/// hazards harder to read, which is the opposite of the point.
/// </summary>
/// <remarks>
/// The streaks keep out of the middle of the screen, where he and most hazards are, except for a
/// few faint ones at the very top speeds
/// </remarks>
public partial class WorldView
{
    /// <summary>Speed (units/sec) where the first streaks show up: a little over the starting speed</summary>
    public const float SpeedLinesStart = 440f;

    /// <summary>Speed where they're at their strongest (they don't get any stronger past it)</summary>
    public const float SpeedLinesFull = 700f;

    private const int SpeedLineCount = 48;

    // how strong the effect is now (0 to 1): follows the speed smoothly so it doesn't flicker
    private float _speedLines;
    private float _lastSpeedLineClock;

    // where he was drawn lately, for the afterimages
    private readonly List<(float Time, List<(SpiderFrames.Frame Frame, Vector2 Position, float Rotation)> Poses)> _trail = new();
    private float _lastTrailClock;
    private const float TrailSpacing = 1 / 30f;
    private static readonly float[] TrailAges = { 0.045f, 0.09f, 0.135f };
    private static readonly Color TrailColor = new(150, 190, 255);

    private void UpdateSpeedFeel(RooftopTrack track, Runner runner)
    {
        float dt = Math.Clamp(_clock - _lastSpeedLineClock, 0f, 0.1f);
        _lastSpeedLineClock = _clock;

        float speed = runner.State == RunnerState.Dead || !track.IsScrolling ? 0 : track.Speed;
        float target = Math.Clamp((speed - SpeedLinesStart) / (SpeedLinesFull - SpeedLinesStart), 0f, 1f);
        // a web zip's launch: full speed lines while he's flung
        if (_session.World.Cutscene is { } cutscene && cutscene.Kind is not (TransitionKind.Portal
                or TransitionKind.BreakWall or TransitionKind.TileBlend)
            && cutscene.Seconds > PullEnd && cutscene.Seconds < cutscene.SwitchSeconds + 0.4f)
            target = 1;
        target = target * target * (3 - 2 * target);
        // come in quickly, fade out a little slower
        float rate = target > _speedLines ? 6f : 2.5f;
        _speedLines += (target - _speedLines) * MathF.Min(1f, rate * dt);
    }

    /// <summary>Fading copies of where he was a moment ago, trailing behind him. Draw just before him</summary>
    private void DrawAfterimages(RooftopTrack track, Runner runner)
    {
        if (_speedLines < 0.05f || runner.State == RunnerState.Dead)
        {
            _trail.Clear();
            return;
        }
        foreach (float age in TrailAges)
        {
            // the copy taken closest to that long ago
            int best = -1;
            float bestError = TrailSpacing;
            for (int i = 0; i < _trail.Count; i++)
            {
                float error = MathF.Abs(_clock - _trail[i].Time - age);
                if (error < bestError)
                {
                    best = i;
                    bestError = error;
                }
            }
            if (best < 0)
                continue;

            // he's fixed on screen and the city moves, so where he was is behind him by how far
            // the city has moved since
            float back = (_clock - _trail[best].Time) * track.Speed * 0.6f;
            float alpha = 0.32f * _speedLines * (1 - age / 0.18f);
            foreach (var (frame, position, rotation) in _trail[best].Poses)
            {
                SpriteBatch.Draw(_spidey, position - new Vector2(back, 0), frame.Source, TrailColor * alpha, rotation,
                    frame.Origin, PixelScale, SpriteEffects.None, 0);
            }
        }
    }

    /// <summary>Remembers where he was just drawn, for the afterimages. Call right after drawing him</summary>
    private void RecordAfterimage()
    {
        if (_clock - _lastTrailClock < TrailSpacing)
            return;
        _lastTrailClock = _clock;
        _trail.Add((_clock, new List<(SpiderFrames.Frame, Vector2, float)>(_drawnSpidey)));
        _trail.RemoveAll(t => _clock - t.Time > 0.2f);
    }

    private void DrawSpeedLines(RooftopTrack track, Runner runner, float left, float right, float top, float bottom)
    {
        if (_speedLines < 0.02f)
            return;

        float speed = MathF.Max(track.Speed, SpeedLinesStart);
        float height = bottom - top;
        float travel = right - left + 300;
        int shown = (int)MathF.Ceiling(_speedLines * SpeedLineCount);
        for (int i = 0; i < shown; i++)
        {
            // each line has its own lane, length and pace (picked from its number, so they're steady)
            uint hash = (uint)(i * 2654435761u);
            float r1 = (hash & 0xFFFF) / 65535f;
            float r2 = (hash >> 16) / 65535f;
            float r3 = ((uint)(i * 40503u + 7919u) & 0xFFFF) / 65535f;

            // mostly the top third and bottom quarter; the last few (only at top speed) anywhere
            bool middle = i >= SpeedLineCount * 0.8f;
            float y = middle ? top + height * (0.3f + 0.45f * r1)
                : r1 < 0.55f ? top + 6 + height * 0.3f * (r1 / 0.55f)
                : bottom - 6 - height * 0.25f * ((r1 - 0.55f) / 0.45f);
            float length = (60 + 160 * r2) * (0.6f + 0.7f * _speedLines);
            float pace = (2.2f + 1.6f * r3) * speed;
            float x = right + 150 - ((r2 * travel + _clock * pace) % travel);

            // the newest ones fade in as the speed builds
            float strength = Math.Clamp(_speedLines * SpeedLineCount - i, 0f, 1f);
            float alpha = (0.3f + 0.35f * r3) * strength * _speedLines * (middle ? 0.45f : 1f);
            float thickness = r3 > 0.7f ? 3 : 2;
            var color = Color.White * alpha;
            x = MathF.Round(x);
            y = MathF.Round(y);
            // a bright head and a tail that thins out behind it
            Fill(new RectangleF(x, y, MathF.Round(length * 0.55f), thickness), color);
            Fill(new RectangleF(x + MathF.Round(length * 0.55f), y, MathF.Round(length * 0.45f), thickness), color * 0.4f);
        }
    }
}
