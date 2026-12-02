using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// Where the frames are on a packed boss sheet: same-sized cells, every frame lined up so his feet
/// (and the middle of his body) are on <see cref="Anchor"/>. Made by build_boss_art.py (see
/// BossSheets.Generated.cs); the animations are added like a dictionary
/// </summary>
public sealed class SheetLayout : IEnumerable<KeyValuePair<string, int[]>>
{
    private readonly Dictionary<string, int[]> _animations = new();

    public SheetLayout(string texture, int cellWidth, int cellHeight, int columns, int anchorX, int anchorY, float scale)
    {
        Texture = texture;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        Columns = columns;
        Anchor = new Vector2(anchorX, anchorY);
        Scale = scale;
    }

    /// <summary>Content path of the sheet</summary>
    public string Texture { get; }
    public int CellWidth { get; }
    public int CellHeight { get; }
    public int Columns { get; }

    /// <summary>His feet (bottom middle of his body) in a cell</summary>
    public Vector2 Anchor { get; }

    /// <summary>World units per sheet pixel</summary>
    public float Scale { get; }

    public int[] this[string animation]
    {
        get => _animations.TryGetValue(animation, out var frames) ? frames : _animations["idle"];
        set => _animations[animation] = value;
    }

    public bool Has(string animation) => _animations.ContainsKey(animation);

    public Rectangle Cell(int frame) => new(frame % Columns * CellWidth, frame / Columns * CellHeight, CellWidth, CellHeight);

    public IEnumerator<KeyValuePair<string, int[]>> GetEnumerator() => _animations.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Layouts for all the bosses (the rest of this class is generated, see BossSheets.Generated.cs)</summary>
public static partial class BossSheets
{
    public static SheetLayout For(BossId boss) => boss switch
    {
        BossId.GreenGoblin => GreenGoblin,
        BossId.Rhino => Rhino,
        BossId.Sandman => Sandman,
        BossId.Electro => Electro,
        BossId.Venom => Venom,
        BossId.DocOck => DoctorOctopus,
        _ => Rhino,
    };
}

/// <summary>
/// How the bosses look: their sheets, which animation goes with what they're doing, and where their
/// faces are (for the health bar's portrait)
/// </summary>
public sealed class BossArt
{
    private readonly Dictionary<BossId, Texture2D> _sheets = new();
    private readonly Dictionary<BossId, Texture2D> _silhouettes = new();

    public BossArt(ContentManager content)
    {
        foreach (var boss in Bosses.SinisterSix)
        {
            var sheet = content.Load<Texture2D>(BossSheets.For(boss).Texture);
            _sheets[boss] = sheet;
            _silhouettes[boss] = HazardSprites.Silhouette(sheet);
        }
        BarFrame = content.Load<Texture2D>("Textures/Bosses/boss_bar_frame");
        BarFill = content.Load<Texture2D>("Textures/Bosses/boss_bar_fill");
        ElectroBeam = content.Load<Texture2D>("Textures/Bosses/electro_beam");
    }

    public Texture2D Sheet(BossId boss) => _sheets[boss];

    /// <summary>The sheet in plain white, for flashes and outlines</summary>
    public Texture2D Silhouette(BossId boss) => _silhouettes[boss];

    /// <summary>The health bar's frame (with the box on the left emptied for his face)</summary>
    public Texture2D BarFrame { get; }

    /// <summary>The health bar's red fill</summary>
    public Texture2D BarFill { get; }

    /// <summary>Electro's yellow beams (laid out like the Grid's cyan ones)</summary>
    public Texture2D ElectroBeam { get; }

    /// <summary>The animation (on his sheet) for what he's doing</summary>
    public static string AnimationFor(BossId boss, BossPose pose, BossMove move) => (boss, pose) switch
    {
        (_, BossPose.Hurt) => "hurt",
        (_, BossPose.Down) => "down",

        (BossId.GreenGoblin, BossPose.Throw) => "throw",
        (BossId.GreenGoblin, BossPose.Charge) => "zap",
        (BossId.GreenGoblin, BossPose.Dive) => "dive",
        (BossId.GreenGoblin, BossPose.Windup) => "throw",

        (BossId.Rhino, BossPose.Move) => "run",
        (BossId.Rhino, BossPose.Windup) => "windup",
        (BossId.Rhino, BossPose.Taunt) => "crouch",

        (BossId.Sandman, BossPose.Throw) => "throw",
        (BossId.Sandman, BossPose.Windup) => "windup",
        (BossId.Sandman, BossPose.Attack) => "sand_fist",
        (BossId.Sandman, BossPose.ArmsUp) => "reform",
        (BossId.Sandman, BossPose.Extended) => "reform",
        (BossId.Sandman, BossPose.Taunt) => "crouch",

        (BossId.Electro, BossPose.Charge) => "charge",
        (BossId.Electro, BossPose.Attack) => "shoot",
        (BossId.Electro, BossPose.ArmsUp) => "arms_up",
        (BossId.Electro, BossPose.Energy) => "energy",
        (BossId.Electro, BossPose.Taunt) => "flash",

        (BossId.Venom, BossPose.Crouch) => "crouch",
        (BossId.Venom, BossPose.Swing) => "uppercut",
        (BossId.Venom, BossPose.Windup) => "lunge",
        (BossId.Venom, BossPose.Attack) => move == BossMove.GooBlast ? "tendrils" : "punch",
        (BossId.Venom, BossPose.Leap) => "pounce",
        (BossId.Venom, BossPose.Spread) => "tendrils",
        (BossId.Venom, BossPose.Blob) => "blob",
        (BossId.Venom, BossPose.Taunt) => "taunt",

        (BossId.DocOck, BossPose.Move) => "walk",
        (BossId.DocOck, BossPose.Throw) => "reach_up",
        (BossId.DocOck, BossPose.Windup) => "reach_up",
        (BossId.DocOck, BossPose.Attack) => "lunge",
        (BossId.DocOck, BossPose.Spread) => "spread",
        (BossId.DocOck, BossPose.Taunt) => "taunt",

        _ => "idle",
    };

    /// <summary>How fast an animation plays (frames per second)</summary>
    public static float FramesPerSecond(string animation) => animation switch
    {
        "run" or "walk" => 11,
        "idle" => 6,
        "blob" or "tendrils" or "spread" => 10,
        "charge" or "flash" or "energy" => 12,
        _ => 8,
    };

    /// <summary>True for animations that play once and hold on their last frame</summary>
    public static bool Holds(string animation) => animation is "down" or "throw" or "punch" or "lunge" or "pounce"
        or "reform" or "windup" or "hurt" or "reach_up";

    /// <summary>
    /// The middle of his face in a cell of his idle frame and his hurt frame (sheet pixels), and how
    /// tall a piece of his face the portrait shows. Picked by eye from the packed sheets
    /// </summary>
    public static (Point Idle, Point Hurt, int Height) FaceFor(BossId boss) => boss switch
    {
        BossId.Rhino => (new Point(32, 15), new Point(39, 12), 22),
        BossId.GreenGoblin => (new Point(33, 28), new Point(48, 38), 20),
        BossId.Electro => (new Point(55, 73), new Point(54, 76), 14),
        BossId.Sandman => (new Point(62, 42), new Point(68, 38), 26),
        BossId.Venom => (new Point(73, 100), new Point(94, 95), 30),
        BossId.DocOck => (new Point(85, 110), new Point(83, 115), 20),
        _ => (Point.Zero, Point.Zero, 16),
    };
}
