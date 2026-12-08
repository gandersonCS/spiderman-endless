using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The stages half of the world view: which stage's art to draw (the change from one stage to the
/// next is a cutscene, see WorldView.Cutscene.cs), and the stage-only extras: symbiote goo on the
/// roofs, the live rail in the subway's gaps, and the trains.
/// </summary>
/// <remarks>
/// Everything here goes by the distance run (like the day/night cycle), so it pauses with the game
/// and plays out the same every time. The simulation decides when stages change
/// (<see cref="StageDirector"/>); this only draws it.
/// </remarks>
public partial class WorldView
{
    private IReadOnlyDictionary<StageId, StageArt> _stageArt;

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
        var cutscene = _session.World.Cutscene;
        var current = stages.Current;
        if (cutscene != null)
        {
            // the scenery changes over during the cutscene (hidden, or faded for the subway sinking)
            return (_stageArt[cutscene.From], _stageArt[cutscene.To], CutsceneFade(cutscene), current);
        }
        var art = _stageArt[current.Stage];
        return (art, art, 1, current);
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
            from.Backdrop.Draw(SpriteBatch, track.ScrollX, track.DistanceMeters, left, right, 1, BetweenLayers(from.Stage, track));
        if (fade > 0)
            to.Backdrop.Draw(SpriteBatch, track.ScrollX, track.DistanceMeters, left, right, fade, BetweenLayers(to.Stage, track));
    }

    /// <summary>What a stage draws in between its backdrop layers, if anything</summary>
    private Action<int, float> BetweenLayers(StageId stage, RooftopTrack track) => stage switch
    {
        // the missile: in front of the little mines far back, behind the big ones
        StageId.Underwater => (layer, alpha) =>
        {
            // (not in the last chapter: Doc Ock launched it the chapter before)
            if (layer == MissileBehindLayer - 1 && Chapter?.Boss != BossId.FinalBoss)
                DrawBayMissile(track, alpha);
        },
        StageId.Oscorp => (layer, alpha) =>
        {
            if (layer == GasBehindLayer - 1)
                DrawLabGas(alpha);
        },
        _ => null,
    };

    // ---- the missile under the bay ----

    private const int MissileFrameWidth = 19, MissileFrameHeight = 72;

    /// <summary>A nuke: taller than the screen's top half, standing over the whole bay</summary>
    private const float MissileScale = 5.5f;

    /// <summary>The underwater backdrop layer the missile goes behind (the big mines)</summary>
    private const int MissileBehindLayer = 3;

    /// <summary>How far the missile drifts left per meter run (so a whole stage moves it about 300 pixels)</summary>
    private const float MissileDriftPerMeter = 0.2f;

    private static readonly Color MissileTint = new(170, 200, 205);

    /// <summary>
    /// The missile on its launch gantry in the middle of the bay. It's dormant for now (it's what a
    /// boss will one day launch, with a timer on it). It drifts very slowly, like something far
    /// off, but never so far it leaves the screen
    /// </summary>
    private bool _bayMissileGone;

    private void DrawBayMissile(RooftopTrack track, float alpha)
    {
        var sheet = StageArt.Missile;
        if (sheet == null)
            return;
        var visit = _session.World.Stages.Current;
        double into = visit.Stage == StageId.Underwater ? track.DistanceMeters - visit.StartMeters : 0;
        float x = BossFight.BayMissileScreenX(into);

        // Doc Ock launches it: it lifts off out of the bay (with him on its nose), engines lit, and
        // once it's gone it's gone (for the rest of the stage)
        var boss = _session.World.Boss;
        float rise = 0;
        bool firing = false;
        if (boss?.Id == BossId.DocOck && boss.LaunchCinematic)
        {
            float k = boss.LaunchRise;
            rise = BossFight.BayMissileRise(k);
            firing = boss.ModeSeconds > BossFight.LaunchAlarmSeconds - 0.5f;
            if (k >= 1)
                _bayMissileGone = true;
        }
        if (visit.Stage != StageId.Underwater)
            _bayMissileGone = false;
        if (_bayMissileGone && !(boss?.LaunchCinematic ?? false))
            rise = float.MaxValue;
        const float baseY = World.Height - 20;
        float width = MissileFrameWidth * MissileScale, height = MissileFrameHeight * MissileScale;
        float top = baseY - height;
        var steel = new Color(30, 46, 52) * alpha;
        var lit = new Color(58, 80, 86) * alpha;

        // the gantry: two lattice towers either side, a bit taller than it, with arms reaching in
        float half = width / 2 + 34;
        foreach (float side in new[] { -1f, 1f })
        {
            float tx = x + side * half;
            Fill(new RectangleF(tx - 9, top - 40, 6, height + 40), steel);
            Fill(new RectangleF(tx + 3, top - 40, 6, height + 40), steel);
            for (float y = top - 30; y < baseY; y += 28)
            {
                DrawLine(new Vector2(tx - 6, y), new Vector2(tx + 6, y + 28), steel, 2);
                DrawLine(new Vector2(tx + 6, y), new Vector2(tx - 6, y + 28), steel, 2);
            }
            // service arms out to the missile
            for (float y = top + 60; y < baseY - 40; y += 110)
                Fill(new RectangleF(side < 0 ? tx : x + width / 2 - 4, y, half - width / 2 + 4, 6), lit);
        }
        Fill(new RectangleF(x - half - 40, baseY - 10, half * 2 + 80, 30), steel);

        // the missile itself: its engine cold, or lit and lifting off
        if (rise < World.Height + 600)
        {
            int frame = firing ? 4 + (int)(_clock * 16) % 4 : 0;     // the last frames: the engine at full burn
            if (firing)
            {
                // smoke billowing out of the bay under it
                var glow = _essenceArt?.Glow;
                if (glow != null)
                    for (int i = 0; i < 10; i++)
                    {
                        float age = (_clock * 1.5f + i / 10f) % 1;
                        SpriteBatch.Draw(glow, new Vector2(x + (i - 5) * 18 * age, baseY - rise * 0.2f - 20 * age), null,
                            new Color(200, 200, 205) * (0.5f * (1 - age) * alpha), 0, new Vector2(glow.Width / 2f, glow.Height / 2f),
                            (60 + 120 * age) / glow.Width, SpriteEffects.None, 0);
                    }
            }
            SpriteBatch.Draw(sheet, new Vector2(x, baseY - 6 - rise), new Rectangle(frame * MissileFrameWidth, 0, MissileFrameWidth,
                MissileFrameHeight), (firing ? Color.White : MissileTint) * alpha, 0,
                new Vector2(MissileFrameWidth / 2f, MissileFrameHeight - 6), MissileScale, SpriteEffects.None, 0);
        }

        // a red warning light blinking on top of each tower
        if ((int)(_clock * 1.5f) % 2 == 0)
        {
            Fill(new RectangleF(x - half - 5, top - 50, 10, 10), new Color(255, 60, 50) * alpha);
            Fill(new RectangleF(x + half - 5, top - 50, 10, 10), new Color(255, 60, 50) * alpha);
        }
    }

    // ---- Oscorp's lab: green gas rising ----

    /// <summary>The Oscorp backdrop layer the gas goes behind (the near tanks)</summary>
    private const int GasBehindLayer = 2;

    private static readonly Color GasColor = new(120, 220, 110);

    /// <summary>Puffs of green gas drifting up out of the vats, slowly, fading as they rise</summary>
    private void DrawLabGas(float alpha)
    {
        var puff = _essenceArt?.Glow;
        if (puff == null)
            return;
        for (int i = 0; i < 14; i++)
        {
            uint hash = (uint)((i + 3) * 2654435761u);
            float life = 5 + (hash >> 6) % 400 / 100f;               // 5-9 s to rise
            float age = (_clock + (hash >> 14) % 1000 / 100f) % life / life;
            float x = (hash % 1000) / 1000f * (World.Width + 200) - 100 + 30 * MathF.Sin(_clock * 0.6f + i);
            float y = World.Height - 60 - age * 380;
            float size = 26 + age * 70;
            float a = MathF.Sin(MathF.PI * age) * 0.35f * alpha;
            var origin = new Vector2(puff.Width / 2f, puff.Height / 2f);
            SpriteBatch.Draw(puff, new Vector2(x, y), null, GasColor * a, 0, origin,
                new Vector2(size * 1.4f, size) / puff.Width * 2, SpriteEffects.None, 0);
            SpriteBatch.Draw(puff, new Vector2(x + size * 0.35f, y - size * 0.3f), null, GasColor * (a * 0.8f), 0, origin,
                new Vector2(size, size * 0.8f) / puff.Width * 2, SpriteEffects.None, 0);
        }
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
}
