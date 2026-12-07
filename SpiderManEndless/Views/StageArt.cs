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
    public PylonArt(Texture2D texture, int frameWidth, int frameHeight, float scale, bool variants = false)
    {
        Variants = variants;
        Texture = texture;
        Silhouette = HazardSprites.Silhouette(texture);
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Scale = scale;
    }

    public Texture2D Texture { get; }

    /// <summary>
    /// True if the 6 frames are 6 different things (Oscorp's lab equipment) rather than an
    /// animation: each pylon shows one of them, picked from where it is, and keeps it
    /// </summary>
    public bool Variants { get; }

    /// <summary>The frame to draw for a pylon, animated (faster while it falls) or its own variant</summary>
    public int FrameFor(Pylon pylon)
    {
        if (Variants)
            return (int)((uint)(pylon.X * 0.37) * 2654435761u >> 16) % HazardSprites.PylonFrames;
        float rate = pylon.IsFalling ? 20 : 7;
        return (int)(pylon.Age * rate + pylon.X * 0.01) % HazardSprites.PylonFrames;
    }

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
/// A soldier sprite sheet and where its frames are. New York's task force (and its recolors) use
/// one layout; the Oscorp guards, cut from the SNES sheets, use another with bigger cells and a
/// punch
/// </summary>
public sealed class SoldierArt
{
    public Texture2D Texture { get; init; }
    public int CellWidth { get; init; } = HazardSprites.SoldierCell;
    public int CellHeight { get; init; } = HazardSprites.SoldierCell;
    public int Columns { get; init; } = 8;

    /// <summary>Bottom center of the figure in a cell (his feet)</summary>
    public Vector2 Feet { get; init; }

    /// <summary>Middle of the figure in a cell, for turning him (knocked away, or a flyer aiming)</summary>
    public Vector2 Middle { get; init; }

    public float Scale { get; init; }

    public int RunFrames { get; init; }
    public int Stand { get; init; }
    public int Duck { get; init; }
    public int Jump { get; init; }
    public int Hurt { get; init; }
    public int AimLevel { get; init; }
    public int AimUp { get; init; }
    public int AimDown { get; init; }

    /// <summary>Wind-up and fist-out frames, or -1 if this sheet has no punch</summary>
    public int PunchWindup { get; init; } = -1;
    public int Punch { get; init; } = -1;

    /// <summary>Muzzle flash and just-after frames for a moment after he fires, or -1 if it has none</summary>
    public int Fire { get; init; } = -1;
    public int AfterFire { get; init; } = -1;

    /// <summary>Where a flyer's jetpack flame comes out, relative to his feet (world units)</summary>
    public Vector2 Jet { get; init; } = new(5, 4);

    public Rectangle Frame(int index)
        => new(index % Columns * CellWidth, index / Columns * CellHeight, CellWidth, CellHeight);

    /// <summary>How far above his feet his middle is, in world units</summary>
    public float MiddleHeight => (Feet.Y - Middle.Y) * Scale;

    /// <summary>The task force soldier's layout (task_force_soldier.png and its recolors)</summary>
    public static SoldierArt TaskForce(Texture2D texture) => new()
    {
        Texture = texture,
        Feet = HazardSprites.SoldierFeet,
        Middle = HazardSprites.SoldierMiddle,
        Scale = HazardSprites.SoldierScale,
        RunFrames = HazardSprites.RunFrames,
        Stand = HazardSprites.StandFrame,
        Duck = HazardSprites.DuckFrame,
        Jump = HazardSprites.JumpFrame,
        Hurt = HazardSprites.HurtFrame,
        AimLevel = HazardSprites.StandFrame,
        AimUp = HazardSprites.AimUpFrame,
        AimDown = HazardSprites.AimDownFrame,
    };

    /// <summary>
    /// A flying Oscorp guard with his bazooka (oscorp_guard_flyer.png, oscorp_guard_beta_flyer.png):
    /// 72x72 cells, 4 across: hovering with the gun lowered, aiming, firing, just after
    /// </summary>
    public static SoldierArt GuardFlyer(Texture2D texture) => new()
    {
        Texture = texture,
        CellWidth = 72,
        CellHeight = 72,
        Columns = 4,
        Feet = new Vector2(36, 70),
        Middle = new Vector2(36, 40),
        Scale = 1.1f,
        RunFrames = 1,
        Stand = 1,
        Duck = 0,
        Jump = 0,
        Hurt = 0,
        AimLevel = 1,
        AimUp = 1,
        AimDown = 1,
        Fire = 2,
        AfterFire = 3,
        Jet = new Vector2(13, -47),      // the jetpack's on his back
    };

    /// <summary>
    /// An Oscorp guard sheet (oscorp_guard.png, oscorp_guard_beta.png): 112x72 cells, 8 across,
    /// each frame lined up by its helmet (see guards() in build_stage_art.py). Drawn at 1.1x so
    /// he's the task force's size. His aim frames are him charging a fire punch
    /// </summary>
    public static SoldierArt Guard(Texture2D texture) => new()
    {
        Texture = texture,
        CellWidth = 112,
        CellHeight = 72,
        Feet = new Vector2(66, 72),
        Middle = new Vector2(66, 42),
        Scale = 1.1f,
        RunFrames = 6,
        Stand = 6,
        Duck = 7,
        Jump = 8,
        Hurt = 9,
        AimLevel = 10,
        AimUp = 11,
        AimDown = 12,
        PunchWindup = 13,
        Punch = 14,
    };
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

    /// <summary>Its soldiers on the roofs</summary>
    public SoldierArt Soldier { get; init; }

    /// <summary>Its flying soldiers, if they aren't the same as <see cref="Soldier"/> (the guards' flyers carry bazookas)</summary>
    public SoldierArt Flyer { get; init; }

    /// <summary>What its soldiers' bullets look like, if not the usual glowing pixel (VenomWorld's goo): 4 frames of 32x25</summary>
    public Texture2D Bullet { get; init; }

    /// <summary>White version of <see cref="Bullet"/>, for its outline</summary>
    public Texture2D BulletSilhouette { get; init; }

    public const int BulletFrameWidth = 32;
    public const int BulletFrameHeight = 25;
    public const int BulletFrames = 4;

    /// <summary>Things standing on the roofs (and dropped pylons, unless <see cref="DroppedPylon"/> is set)</summary>
    public PylonArt Pylon { get; init; }

    /// <summary>What drops from above, if it isn't the same as <see cref="Pylon"/> (the subway's stalactites)</summary>
    public PylonArt DroppedPylon { get; init; }

    /// <summary>What a dropped one looks like once it has landed, if that's different (stalactites smash into rubble)</summary>
    public PylonArt LandedPylon { get; init; }

    /// <summary>
    /// The floating pylon, recolored for the stage (the city one's red lights in the stage's
    /// color, its metal tinted to fit). Null = the city one
    /// </summary>
    public Texture2D AerialPylon { get; init; }

    /// <summary>The title card's color</summary>
    public Color Theme { get; init; } = Color.White;

    /// <summary>The faint outline on things you mustn't touch, picked to show up against this stage's backdrop</summary>
    public Color DangerOutline { get; init; } = new(255, 60, 55);

    /// <summary>The faint outline on soldiers you can punch</summary>
    public Color SafeOutline { get; init; } = new(250, 250, 255);

    /// <summary>
    /// Black symbiote goo over the buildings (VenomWorld): a strip of 32x48 pieces cut from one
    /// slime, the first three a long mass that covers the roofs, the rest splats for the walls
    /// </summary>
    public Texture2D Goo { get; init; }

    /// <summary>
    /// What its pumpkin bombs look like instead, if not pumpkins (VenomWorld's flying goo): a strip
    /// of <see cref="PumpkinFrameWidth"/> wide frames it wobbles through
    /// </summary>
    public Texture2D Pumpkin { get; init; }

    /// <summary>White version of <see cref="Pumpkin"/>, for its outline</summary>
    public Texture2D PumpkinSilhouette { get; init; }

    public const int PumpkinFrameWidth = 32;
    public const int PumpkinFrameHeight = 16;
    public const int PumpkinFrames = 2;

    /// <summary>Electricity crackling down in the gaps (the subway's third rail)</summary>
    public bool LiveRail { get; init; }

    /// <summary>The subway train: engine, passenger car, cargo car side by side (see build_stage_art.py)</summary>
    public Texture2D Train { get; init; }

    public PylonArt PylonFor(Pylon pylon)
    {
        if (!pylon.WasDropped)
            return Pylon;
        if (!pylon.IsFalling && !pylon.IsHanging && LandedPylon != null)
            return LandedPylon;
        return DroppedPylon ?? Pylon;
    }

    // ---- the train strip's parts (sheet pixels, each bottom-aligned on a 26px tall strip) ----

    public static readonly Rectangle TrainEngine = new(0, 0, 39, 26);
    public static readonly Rectangle PassengerCar = new(40, 0, 51, 26);
    public static readonly Rectangle CargoCar = new(92, 0, 51, 26);
    public const float TrainScale = 5f;

    /// <summary>White version of the train, for its outline</summary>
    public Texture2D TrainSilhouette { get; init; }


    /// <summary>The portal the stage-change cutscenes use (16 frames of 150x150, 8 across)</summary>
    public static Texture2D Portal { get; private set; }

    /// <summary>The Grid's lightning beam bolts (see WorldView.Beams.cs)</summary>
    public static Texture2D Beam { get; private set; }

    /// <summary>The brick wall at the end of the subway he breaks through into the base under the bay (144x240, drawn at 2x)</summary>
    public static Texture2D BreakInWall { get; private set; }

    /// <summary>The portal to VenomWorld: the same machine, glowing red</summary>
    public static Texture2D PortalRed { get; private set; }

    /// <summary>Black symbiote tentacles that drag him into VenomWorld (5 of them, 120x96 cells, base at the bottom)</summary>
    public static Texture2D SymbioteTentacles { get; private set; }

    /// <summary>Robotic blue spider legs that drag him into 2099 (same layout)</summary>
    public static Texture2D TechTentacles { get; private set; }

    /// <summary>The missile in the bay (8 frames of 19x72, nose up, its engine lighting)</summary>
    public static Texture2D Missile { get; private set; }

    /// <summary>Loads the art for every stage</summary>
    public static Dictionary<StageId, StageArt> LoadAll(ContentManager content, Texture2D cityTileset,
        CityBackdrop cityBackdrop, HazardSprites hazards)
    {
        const string dir = "Textures/Stages/";
        Texture2D Load(string name) => content.Load<Texture2D>(dir + name);
        Portal = Load("portal");
        Beam = Load("grid_beam");
        BreakInWall = Load("underwater_breakwall");
        PortalRed = Load("portal_red");
        SymbioteTentacles = Load("tentacles_symbiote");
        TechTentacles = Load("tentacles_tech");
        Missile = Load("missile");
        var cityPylon = new PylonArt(hazards.Pylon, HazardSprites.PylonFrameSize, HazardSprites.PylonFrameSize,
            HazardSprites.PylonScale);
        PylonArt Pylon32(string name) => new(Load(name), 32, 32, 2f);
        Texture2D Aerial(Color light, Vector3 metal) => RecolorAerial(hazards.AerialPylon, light, metal);
        var taskForce = SoldierArt.TaskForce(hazards.Soldier);

        var art = new Dictionary<StageId, StageArt>
        {
            [StageId.NewYork] = new()
            {
                Stage = StageId.NewYork,
                DangerOutline = new Color(255, 60, 55),
                Tileset = cityTileset,
                Backdrop = cityBackdrop,
                Soldier = taskForce,
                Pylon = cityPylon,
                Theme = new Color(235, 60, 55),
            },

            [StageId.VenomWorld] = new()
            {
                Stage = StageId.VenomWorld,
                DangerOutline = new Color(255, 50, 50),
                SafeOutline = new Color(235, 235, 245),
                Tileset = Load("venom_tiles"),
                // the same city, taken over: a gray overcast day, a red dusk, a dark night, with
                // the symbiote task force swarming far off in the sky
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "venom_day", 6, new Color(70, 70, 74)),
                    new CityBackdrop.SetSpec(TimeOfDay.Dusk, dir + "venom_dusk", 6, new Color(60, 10, 12)),
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "venom_night", 5, new Color(12, 12, 18))),
                Soldier = SoldierArt.TaskForce(Load("venom_soldier")),
                Bullet = Load("venom_bullet"),
                BulletSilhouette = HazardSprites.Silhouette(Load("venom_bullet")),
                Pylon = Pylon32("venom_pod"),
                AerialPylon = Aerial(new Color(235, 235, 250), new Vector3(0.55f, 0.55f, 0.62f)),
                Theme = new Color(225, 225, 240),
                Goo = Load("venom_goo"),
                Pumpkin = Load("venom_flying_goo"),
                PumpkinSilhouette = HazardSprites.Silhouette(Load("venom_flying_goo")),
            },

            [StageId.Subway] = new()
            {
                Stage = StageId.Subway,
                DangerOutline = new Color(255, 100, 40),
                SafeOutline = new Color(255, 240, 205),
                Tileset = Load("subway_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "subway", 3, new Color(14, 14, 22)))
                {
                    ParallaxScale = 1.9f,
                },
                Soldier = taskForce,
                Pylon = Pylon32("subway_turnstile"),
                AerialPylon = Aerial(new Color(255, 205, 40), new Vector3(1.05f, 0.95f, 0.78f)),
                DroppedPylon = new PylonArt(Load("subway_stalactite"), 32, 64, 1.5f),
                LandedPylon = new PylonArt(Load("subway_rubble"), 40, 32, 1.5f),
                Theme = new Color(255, 210, 40),
                LiveRail = true,
                Train = Load("subway_train"),
                TrainSilhouette = HazardSprites.Silhouette(Load("subway_train")),
            },

            [StageId.Oscorp] = new()
            {
                Stage = StageId.Oscorp,
                DangerOutline = new Color(255, 60, 95),
                SafeOutline = new Color(215, 255, 210),
                Tileset = Load("oscorp_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "oscorp", 3, new Color(30, 36, 44))),
                Soldier = SoldierArt.Guard(Load("oscorp_guard_beta")),
                Flyer = SoldierArt.GuardFlyer(Load("oscorp_guard_beta_flyer")),
                Pylon = new PylonArt(Load("oscorp_tank"), 48, 66, 1f, variants: true),
                AerialPylon = Aerial(new Color(110, 235, 80), new Vector3(0.9f, 1.05f, 0.95f)),
                Theme = new Color(110, 230, 80),
            },

            [StageId.Grid] = new()
            {
                Stage = StageId.Grid,
                DangerOutline = new Color(255, 80, 125),
                SafeOutline = new Color(215, 245, 255),
                Tileset = Load("grid_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "grid_day", 5, new Color(60, 80, 120)),
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "grid_night", 5, new Color(10, 14, 36))),
                Soldier = taskForce,
                Pylon = Pylon32("grid_pylon"),
                AerialPylon = Aerial(new Color(60, 215, 255), new Vector3(0.8f, 0.92f, 1.15f)),
                Theme = new Color(60, 210, 255),
            },

            [StageId.Underwater] = new()
            {
                Stage = StageId.Underwater,
                DangerOutline = new Color(255, 115, 80),
                SafeOutline = new Color(220, 255, 248),
                Tileset = Load("underwater_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "underwater", 5, new Color(18, 44, 46)))
                {
                    ParallaxScale = 0.55f,
                },
                Soldier = SoldierArt.Guard(Load("oscorp_guard")),
                Flyer = SoldierArt.GuardFlyer(Load("oscorp_guard_flyer")),
                Pylon = Pylon32("underwater_pylon"),
                AerialPylon = Aerial(new Color(70, 230, 200), new Vector3(0.78f, 1.02f, 0.98f)),
                Theme = new Color(70, 225, 200),
            },

            [StageId.Future] = new()
            {
                Stage = StageId.Future,
                DangerOutline = new Color(255, 65, 80),
                SafeOutline = new Color(215, 220, 255),
                Tileset = Load("future_tiles"),
                Backdrop = new CityBackdrop(content,
                    new CityBackdrop.SetSpec(TimeOfDay.Day, dir + "future_day", 8, new Color(60, 120, 220)),
                    new CityBackdrop.SetSpec(TimeOfDay.Night, dir + "future_night", 10, new Color(40, 24, 70))),
                Soldier = SoldierArt.TaskForce(Load("future_soldier")),
                Pylon = Pylon32("future_pylon"),
                AerialPylon = Aerial(new Color(160, 120, 255), new Vector3(0.9f, 0.85f, 1.15f)),
                Theme = new Color(150, 120, 255),
            },
        };
        return art;
    }

    /// <summary>
    /// Makes a stage's floating pylon from the city one: the red lights become <paramref name="light"/>
    /// (keeping how bright each red pixel was) and the gray metal gets multiplied by <paramref name="metal"/>
    /// </summary>
    private static Texture2D RecolorAerial(Texture2D source, Color light, Vector3 metal)
    {
        var pixels = new Color[source.Width * source.Height];
        source.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if (p.A == 0)
                continue;
            if (p.R > 0 && p.G == 0 && p.B == 0)
            {
                // a light: same brightness, new color
                float bright = p.R / 255f;
                pixels[i] = new Color((int)(light.R * bright), (int)(light.G * bright), (int)(light.B * bright), p.A);
            }
            else
            {
                pixels[i] = new Color(
                    (int)MathHelper.Clamp(p.R * metal.X, 0, 255),
                    (int)MathHelper.Clamp(p.G * metal.Y, 0, 255),
                    (int)MathHelper.Clamp(p.B * metal.Z, 0, 255), p.A);
            }
        }
        var texture = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        texture.SetData(pixels);
        return texture;
    }
}
