using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// A pylon-like sprite sheet: 6 frames, 2 across and 3 down, each <see cref="FrameWidth"/> x
/// <see cref="FrameHeight"/> pixels, drawn at <see cref="Scale"/> with the bottom middle of the
/// frame on the pylon's position
/// </summary>
public sealed class PylonArt
{
    public PylonArt(Texture2D texture, int frameWidth, int frameHeight, float scale)
    {
        Texture = texture;
        Silhouette = HazardSprites.Silhouette(texture);
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Scale = scale;
    }

    public Texture2D Texture { get; }

    /// <summary>The same frames in plain white, for the red "can't punch this" outline</summary>
    public Texture2D Silhouette { get; }

    public int FrameWidth { get; }
    public int FrameHeight { get; }
    public float Scale { get; }

    public Vector2 Bottom => new(FrameWidth / 2f, FrameHeight);

    public Rectangle Frame(int index)
        => new(index % 2 * FrameWidth, index / 2 * FrameHeight, FrameWidth, FrameHeight);
}

/// <summary>
/// How one stage looks: its backdrop, the tiles the buildings are drawn with, its task force and
/// pylons, and the color of its title card. The gameplay side of a stage is its
/// <see cref="StageProfile"/>.
/// </summary>
/// <remarks>
/// The textures are made by Textures/Originals/build_stage_art.py from the asset packs, in the
/// same layouts as New York's, so drawing works the same for every stage.
/// </remarks>
public sealed class StageArt
{
    public StageId Stage { get; init; }

    /// <summary>Same layout as tileset_city_free.png</summary>
    public Texture2D Tileset { get; init; }

    public CityBackdrop Backdrop { get; init; }

    /// <summary>Same layout as task_force_soldier.png</summary>
    public Texture2D Soldier { get; init; }

    /// <summary>Things standing on the roofs (and dropped pylons, unless <see cref="DroppedPylon"/> is set)</summary>
    public PylonArt Pylon { get; init; }

    /// <summary>What drops from above, if it isn't the same as <see cref="Pylon"/> (the subway's stalactites)</summary>
    public PylonArt DroppedPylon { get; init; }

    /// <summary>What a dropped one looks like once it has landed, if that's different (stalactites stick up out of the track)</summary>
    public PylonArt LandedPylon { get; init; }

    /// <summary>The title card's color</summary>
    public Color Theme { get; init; } = Color.White;

    /// <summary>Black symbiote goo dripping off the roof edges (VenomWorld)</summary>
    public Texture2D RoofGoo { get; init; }

    /// <summary>Electricity crackling down in the gaps (the subway's third rail)</summary>
    public bool LiveRail { get; init; }

    /// <summary>The subway train: engine, passenger car, cargo car side by side (see build_stage_art.py)</summary>
    public Texture2D Train { get; init; }

    public PylonArt PylonFor(Pylon pylon)
    {
        if (!pylon.WasDropped)
            return Pylon;
        if (!pylon.IsFalling && LandedPylon != null)
            return LandedPylon;
        return DroppedPylon ?? Pylon;
    }

    // ---- the train strip's parts (sheet pixels, each bottom-aligned on a 26px tall strip) ----

    public static readonly Rectangle TrainEngine = new(0, 0, 39, 26);
    public static readonly Rectangle PassengerCar = new(40, 0, 51, 26);
    public static readonly Rectangle CargoCar = new(92, 0, 51, 26);
    public const float TrainScale = 3f;


    /// <summary>Loads the art for every stage</summary>
    public static Dictionary<StageId, StageArt> LoadAll(ContentManager content, Texture2D cityTileset,
        CityBackdrop cityBackdrop, HazardSprites hazards)
    {
        const string dir = "Textures/Stages/";
        Texture2D Load(string name) => content.Load<Texture2D>(dir + name);
        var cityPylon = new PylonArt(hazards.Pylon, HazardSprites.PylonFrameSize, HazardSprites.PylonFrameSize,
            HazardSprites.PylonScale);
        PylonArt Pylon32(string name) => new(Load(name), 32, 32, 2f);

        var art = new Dictionary<StageId, StageArt>
        {
            [StageId.NewYork] = new()
            {
                Stage = StageId.NewYork,
                Tileset = cityTileset,
                Backdrop = cityBackdrop,
                Soldier = hazards.Soldier,
                Pylon = cityPylon,
                Theme = new Color(235, 60, 55),
            },

            [StageId.VenomWorld] = new()
            {
                Stage = StageId.VenomWorld,
                Tileset = cityTileset,
                // the same city (and the same time of day cycle), taken over
                Backdrop = new CityBackdrop(content),
                Soldier = Load("venom_soldier"),
                Pylon = Pylon32("venom_pod"),
                Theme = new Color(225, 225, 240),
                RoofGoo = Load("venom_slime"),
            },

            [StageId.Subway] = new()
            {
                Stage = StageId.Subway,
                Tileset = Load("subway_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "subway", 3, new Color(14, 14, 22)))
                {
                    ParallaxScale = 1.9f,
                },
                Soldier = hazards.Soldier,
                Pylon = Pylon32("subway_turnstile"),
                DroppedPylon = new PylonArt(Load("subway_stalactite"), 32, 64, 1f),
                LandedPylon = new PylonArt(Load("subway_stalagmite"), 32, 64, 1f),
                Theme = new Color(255, 210, 40),
                LiveRail = true,
                Train = Load("subway_train"),
            },

            [StageId.Oscorp] = new()
            {
                Stage = StageId.Oscorp,
                Tileset = Load("oscorp_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "oscorp", 3, new Color(30, 36, 44))),
                Soldier = hazards.Soldier,
                Pylon = new PylonArt(Load("oscorp_tank"), 48, 66, 1f),
                Theme = new Color(110, 230, 80),
            },

            [StageId.Grid] = new()
            {
                Stage = StageId.Grid,
                Tileset = Load("grid_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "grid_day", 5, new Color(60, 80, 120)),
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "grid_night", 5, new Color(10, 14, 36))),
                Soldier = hazards.Soldier,
                Pylon = Pylon32("grid_pylon"),
                Theme = new Color(60, 210, 255),
            },

            [StageId.Underwater] = new()
            {
                Stage = StageId.Underwater,
                Tileset = Load("underwater_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "underwater", 5, new Color(18, 44, 46)))
                {
                    ParallaxScale = 0.55f,
                },
                Soldier = hazards.Soldier,
                Pylon = Pylon32("underwater_pylon"),
                Theme = new Color(70, 225, 200),
            },

            [StageId.Future] = new()
            {
                Stage = StageId.Future,
                Tileset = Load("future_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "future_day", 8, new Color(60, 120, 220)),
                    new CityBackdrop.SetSpec(TimeOfDay.Dusk, dir + "future_dusk", 5, new Color(110, 70, 70)),
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "future_night", 10, new Color(40, 24, 70))),
                Soldier = Load("future_soldier"),
                Pylon = Pylon32("future_pylon"),
                Theme = new Color(255, 70, 200),
            },
        };
        return art;
    }
}
