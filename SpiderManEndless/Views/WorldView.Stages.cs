using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The stages half of the world view: which stage's art to draw, the change from one stage to the
/// next (the backdrop and the tiles fade across while he keeps running, then the title card zooms
/// through behind the roofs), and the stage-only extras: symbiote goo on the roofs, the live rail in
/// the subway's gaps, and the trains.
/// </summary>
/// <remarks>
/// Everything here goes by the distance run (like the day/night cycle), so it pauses with the game
/// and plays out the same every time. The simulation decides when stages change
/// (<see cref="StageDirector"/>); this only draws it.
/// </remarks>
public partial class WorldView
{
    private IReadOnlyDictionary<StageId, StageArt> _stageArt;

    /// <summary>The title card starts this far into a new stage (once the backdrop has mostly faded across)...</summary>
    private const double TitleStartMeters = 28;

    /// <summary>...and is gone this far in, before anything spawns again</summary>
    private const double TitleEndMeters = 122;

    /// <summary>How big the stage's name is on its title card</summary>
    private const float StageTitleScale = 1.2f;

    /// <summary>The stage art at a distance (New York if there's no stage art)</summary>
    private StageArt ArtAt(double meters)
        => _stageArt != null && _session.World.Stages is StageDirector stages
            ? _stageArt[stages.VisitAt(meters).Stage]
            : null;

    /// <summary>
    /// Where the change into the stage he's in is up to: the stage before it, the stage now, and
    /// how far the fade is (1 = all the new stage). The first stage of a run has nothing to fade from
    /// </summary>
    private (StageArt from, StageArt to, float fade, StageVisit visit) StageBlend(double meters)
    {
        var stages = _session.World.Stages;
        var visit = stages.VisitAt(meters);
        var to = _stageArt[visit.Stage];
        if (visit.Number == 0 || visit.Number - 1 >= stages.Visits.Count)
            return (to, to, 1, visit);

        var from = _stageArt[stages.Visits[visit.Number - 1].Stage];
        float t = (float)Math.Clamp((meters - visit.StartMeters) / StageDirector.FadeMeters, 0, 1);
        return (from, to, t * t * (3 - 2 * t), visit);
    }

    /// <summary>A new stage started: pick its time of day (VenomWorld keeps New York's, it's the same city)</summary>
    private void OnStageEvent(GameEvent gameEvent)
    {
        if (gameEvent is not StageChanged changed || _stageArt == null)
            return;
        var art = _stageArt[changed.To];
        var previous = _stageArt[changed.From];
        if (changed.To is (StageId.VenomWorld or StageId.NewYork) && changed.From is (StageId.VenomWorld or StageId.NewYork))
            art.Backdrop.Start = previous.Backdrop.ShowingAt(changed.StartMeters);
        else
            art.Backdrop.RandomizeStart();
    }

    /// <summary>The backdrop, fading from the last stage's into this one's after a stage change</summary>
    private void DrawStageBackdrop(RooftopTrack track, float left, float right)
    {
        if (_stageArt == null)
        {
            _backdrop?.Draw(SpriteBatch, track.ScrollX, track.DistanceMeters, left, right);
            return;
        }

        var (from, to, fade, _) = StageBlend(track.DistanceMeters);
        if (fade < 1)
            from.Backdrop.Draw(SpriteBatch, track.ScrollX, track.DistanceMeters, left, right);
        if (fade > 0)
            to.Backdrop.Draw(SpriteBatch, track.ScrollX, track.DistanceMeters, left, right, fade);
    }

    /// <summary>The color around the world, following the stage and its time of day</summary>
    private Color StageFillColor(double meters)
    {
        if (_stageArt == null)
            return _backdrop?.FillColor(meters) ?? Color.Black;
        var (from, to, fade, _) = StageBlend(meters);
        return Color.Lerp(from.Backdrop.FillColor(meters), to.Backdrop.FillColor(meters), fade);
    }

    /// <summary>The buildings in the stage's tiles, fading from the last stage's after a change</summary>
    private void DrawStageBuildings(RooftopTrack track, float left, float right, float bottom)
    {
        if (_stageArt == null)
        {
            DrawBuildings(track, left, right, bottom, _tileset, Color.White, outline: true);
            return;
        }

        var (from, to, fade, _) = StageBlend(track.DistanceMeters);
        if (fade < 1)
            DrawBuildings(track, left, right, bottom, from.Tileset, Color.White, outline: fade <= 0);
        if (fade > 0)
            DrawBuildings(track, left, right, bottom, to.Tileset, Color.White * fade, outline: true);

        if (from.LiveRail || to.LiveRail)
            DrawLiveRail(track, left, right, to.LiveRail ? fade : 1 - fade);
        if (from.Goo != null || to.Goo != null)
        {
            var goo = to.Goo ?? from.Goo;
            DrawGoo(track, left, right, bottom, goo, to.Goo != null ? fade : 1 - fade);
        }
    }

    /// <summary>
    /// Black symbiote goo all over the buildings: every roof buried and dripping over the edge, and
    /// the top few rows of wall splattered (4 tiles in 10). Which tiles get some is picked from the
    /// tile's place, so the same ones are gooey every time
    /// </summary>
    private void DrawGoo(RooftopTrack track, float left, float right, float bottom, Texture2D goo, float alpha)
    {
        if (alpha <= 0)
            return;
        const int size = RooftopTrack.TileSize;
        const int piece = 32;
        const int pieceHeight = 48;
        const int splatRows = 3;            // how far down the walls the splats go
        int lastRow = (int)(bottom / size);
        var color = Color.White * alpha;
        foreach (var building in track.Buildings)
        {
            float x0 = MathF.Round((float)(building.StartColumn * (double)size - track.ScrollX));
            if (x0 > right || x0 + building.WidthTiles * size < left)
                continue;
            for (int column = 0; column < building.WidthTiles; column++)
            {
                float x = x0 + column * size;
                if (x < left - size || x > right)
                    continue;
                int worldColumn = building.StartColumn + column;

                // the whole roof is buried under one long drippy mass (three pieces that follow
                // on from each other), hanging over the edge
                var roof = new Rectangle(worldColumn % 3 * piece, 0, piece, pieceHeight);
                SpriteBatch.Draw(goo, new Vector2(x, building.TopRow * size - 10), roof, color);

                // and the walls under it are splattered here and there
                for (int row = building.TopRow + 1; row <= Math.Min(lastRow, building.TopRow + splatRows); row++)
                {
                    uint hash = (uint)(worldColumn * 7919 + row * 104729) * 2654435761u;
                    if (hash % 100 >= 40u)
                        continue;
                    int index = 3 + (int)((hash >> 8) % 3u);
                    float dx = (hash >> 12) % 8 - 4;
                    float y = row * size + (hash >> 16) % 8 - 6;
                    SpriteBatch.Draw(goo, new Vector2(x + dx, y), new Rectangle(index * piece, 0, piece, pieceHeight),
                        color, 0, Vector2.Zero, 1f, (hash & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
                }
            }
        }
    }

    private static readonly Color RailGlow = new(90, 200, 255);

    /// <summary>The third rail at the bottom of every gap in the subway, crackling</summary>
    private void DrawLiveRail(RooftopTrack track, float left, float right, float alpha)
    {
        if (alpha <= 0)
            return;
        const int size = RooftopTrack.TileSize;
        var buildings = track.Buildings;
        float railY = World.Height - 26;
        for (int i = 1; i < buildings.Count; i++)
        {
            float gapLeft = (float)(buildings[i - 1].EndColumn * (double)size - track.ScrollX);
            float gapRight = (float)(buildings[i].StartColumn * (double)size - track.ScrollX);
            if (gapRight - gapLeft < 1 || gapRight < left || gapLeft > right)
                continue;

            // the rail, then a jagged arc that jumps around a few times a second
            Fill(new RectangleF(gapLeft, railY, gapRight - gapLeft, 5), new Color(70, 70, 80) * alpha);
            Fill(new RectangleF(gapLeft, railY - 2, gapRight - gapLeft, 2), RailGlow * (0.6f * alpha));
            int seed = (int)(_clock * 14) + buildings[i].StartColumn * 31;
            var random = new Random(seed);
            var from = new Vector2(gapLeft + 2, railY - 2);
            for (float x = gapLeft + 8; x < gapRight - 2; x += 8)
            {
                var to = new Vector2(x, railY - 4 - random.Next(0, 22));
                DrawLine(from, to, RailGlow * alpha, 2);
                DrawLine(from, to, Color.White * (0.8f * alpha), 1);
                from = to;
            }
        }
    }

    /// <summary>The subway trains: the engine at the front, then its cars</summary>
    private void DrawTrains(HazardField hazards, RooftopTrack track, float left, float right)
    {
        if (hazards.Trains.Count == 0 || _stageArt == null)
            return;
        var sheet = _stageArt[StageId.Subway].Train;
        const float scale = StageArt.TrainScale;
        foreach (var train in hazards.Trains)
        {
            float x = MathF.Round((float)(train.X - track.ScrollX));
            if (x > right + 20 || x + train.Length < left - 20)
                continue;

            // a headlight beam ahead of it on the track, so you can see it coming
            float beam = 0.25f + 0.1f * MathF.Sin(_clock * 18);
            Fill(new RectangleF(x - 90, train.GroundY - 26, 90, 14), new Color(255, 240, 170) * (beam * 0.5f));

            // red outline first (don't run into it), then the train over it
            var silhouette = _stageArt[StageId.Subway].TrainSilhouette;
            var bottom = new Vector2(0, 26);
            for (int pass = 0; pass < 2; pass++)
            {
                void Part(Rectangle source, float at)
                {
                    var position = new Vector2(at, train.GroundY);
                    if (pass == 0)
                        DrawSpriteOutline(silhouette, position, source, 0, bottom, scale, SpriteEffects.None, _stageArt[StageId.Subway].DangerOutline);
                    else
                        SpriteBatch.Draw(sheet, position, source, Color.White, 0, bottom, scale, SpriteEffects.None, 0);
                }

                Part(StageArt.TrainEngine, x);
                for (int car = 0; car < train.Cars; car++)
                {
                    float carX = x + Train.EngineLength + car * Train.CarLength;
                    if (carX > right + 20)
                        break;
                    if (carX + Train.CarLength < left - 20)
                        continue;
                    Part((train.Id + car) % 3 == 2 ? StageArt.CargoCar : StageArt.PassengerCar, carX);
                }
            }
        }
    }

    /// <summary>
    /// The stage's name in the middle distance, behind the roofs, in the stage's color: it fades
    /// in, stays while he runs under it, and fades out before the stage's first hazards show up.
    /// It stays the same size (nothing growing over the action)
    /// </summary>
    private void DrawTitleCard(Camera2D camera, RooftopTrack track)
    {
        if (_stageArt == null || _font == null)
            return;
        double meters = track.DistanceMeters;
        var (_, to, _, visit) = StageBlend(meters);
        if (visit.Number == 0)
            return;
        double into = meters - visit.StartMeters;
        if (into < TitleStartMeters || into > TitleEndMeters)
            return;
        float p = (float)((into - TitleStartMeters) / (TitleEndMeters - TitleStartMeters));

        // fade in over the first fifth, out over the last quarter
        float alpha = MathHelper.Clamp(MathF.Min(p / 0.2f, (1 - p) / 0.25f), 0, 1);
        alpha = alpha * alpha * (3 - 2 * alpha);

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.LinearClamp);
        var name = StageDirector.ProfileFor(to.Stage).Name;
        var center = new Vector2(World.Width / 2, 120);
        string over = $"STAGE {visit.Number + 1}";
        var nameSize = _font.MeasureString(name);
        float nameScale = StageTitleScale * MathF.Min(1f, (World.Width - 80) / (nameSize.X * StageTitleScale));

        // a soft dark band behind it so it reads over any backdrop
        float bandHeight = nameSize.Y * nameScale * 1.1f;
        Fill(new RectangleF(0, center.Y - bandHeight / 2, World.Width, bandHeight), Color.Black * (0.25f * alpha));
        Fill(new RectangleF(0, center.Y - bandHeight / 2, World.Width, 2), to.Theme * (0.7f * alpha));
        Fill(new RectangleF(0, center.Y + bandHeight / 2 - 2, World.Width, 2), to.Theme * (0.7f * alpha));

        DrawThickOutline(over, center - new Vector2(0, bandHeight / 2 + 10), Color.White * alpha, 0.5f, alpha);
        DrawThickOutline(name, center, to.Theme * alpha, nameScale, alpha);
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    private void DrawThickOutline(string text, Vector2 center, Color color, float scale, float alpha)
    {
        var origin = _font.MeasureString(text) / 2;
        float r = MathF.Max(2, 3 * scale);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4;
            SpriteBatch.DrawString(_font, text, center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r,
                Color.Black * (0.85f * alpha), 0, origin, scale, SpriteEffects.None, 0);
        }
        SpriteBatch.DrawString(_font, text, center, color, 0, origin, scale, SpriteEffects.None, 0);
    }

    /// <summary>The stage's name under the distance counter, e.g. "2 - VENOMWORLD"</summary>
    private void DrawStageLabel(RooftopTrack track)
    {
        if (_stageArt == null || _font == null)
            return;
        var visit = _session.World.Stages.VisitAt(track.DistanceMeters);
        var art = _stageArt[visit.Stage];
        string text = $"{visit.Number + 1} - {StageDirector.ProfileFor(visit.Stage).Name}";
        DrawOutlined(text, new Vector2(16, 88), Vector2.Zero, Color.Lerp(art.Theme, Color.White, 0.35f), 0.42f);
    }
}
