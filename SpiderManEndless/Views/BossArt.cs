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

    public SheetLayout(string texture, int cellWidth, int cellHeight, int columns, int anchorX, int anchorY, float scale,
        Point idleFace, Point hurtFace, int faceHeight)
    {
        IdleFace = idleFace;
        HurtFace = hurtFace;
        FaceHeight = faceHeight;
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

    /// <summary>The middle of his face in the cell of his first idle frame, and of his first hurt frame</summary>
    public Point IdleFace { get; }
    public Point HurtFace { get; }

    /// <summary>How tall a piece of his face the health bar's portrait shows (sheet pixels)</summary>
    public int FaceHeight { get; }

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
        BossId.FinalBoss => DarkSpider,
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
    private readonly Dictionary<BossId, int[]> _bodyBottoms = new();
    private readonly Dictionary<BossId, Point[]> _tops = new();

    /// <summary>
    /// The highest point of a frame (in its cell): Venom's raised hand when he's swinging, where his
    /// web goes
    /// </summary>
    public Point Top(BossId boss, int frame)
        => _tops.TryGetValue(boss, out var tops) && frame < tops.Length ? tops[frame] : new Point(0, 0);

    private static Point[] FindTops(Texture2D sheet, SheetLayout layout)
    {
        var pixels = new Color[sheet.Width * sheet.Height];
        sheet.GetData(pixels);
        int count = sheet.Width / layout.CellWidth * (sheet.Height / layout.CellHeight);
        var tops = new Point[count];
        for (int frame = 0; frame < count; frame++)
        {
            var cell = layout.Cell(frame);
            tops[frame] = new Point((int)layout.Anchor.X, 0);
            for (int y = 0, found = 0; y < cell.Height && found == 0; y++)
                for (int x = 0; x < cell.Width; x++)
                    if (pixels[(cell.Y + y) * sheet.Width + cell.X + x].A > 128)
                    {
                        tops[frame] = new Point(x, y);
                        found = 1;
                        break;
                    }
        }
        return tops;
    }

    public BossArt(ContentManager content)
    {
        foreach (var boss in Bosses.SinisterSix)
        {
            var sheet = content.Load<Texture2D>(BossSheets.For(boss).Texture);
            _sheets[boss] = sheet;
            _silhouettes[boss] = HazardSprites.Silhouette(sheet);
        }
        // the final boss (his sheet is made from the dark suit's by build_dark_spider.py)
        try
        {
            var dark = content.Load<Texture2D>(BossSheets.DarkSpider.Texture);
            _sheets[BossId.FinalBoss] = dark;
            _silhouettes[BossId.FinalBoss] = HazardSprites.Silhouette(dark);
            _tops[BossId.FinalBoss] = FindTops(dark, BossSheets.DarkSpider);
        }
        catch (ContentLoadException)
        {
            // (not built yet: he's drawn as Rhino rather than crashing the game)
            _sheets[BossId.FinalBoss] = _sheets[BossId.Rhino];
            _silhouettes[BossId.FinalBoss] = _silhouettes[BossId.Rhino];
        }
        _bodyBottoms[BossId.DocOck] = FindBodyBottoms(_sheets[BossId.DocOck], BossSheets.DoctorOctopus);
        _tops[BossId.Venom] = FindTops(_sheets[BossId.Venom], BossSheets.Venom);
        DarkLogo = TryLoad(content, "Textures/dark_spider_logo");
        MechParts = TryLoad(content, "Textures/Bosses/spider_mech");
        PeterUnmasked = TryLoad(content, "Textures/Bosses/peter_unmasked");
        BarFrame = content.Load<Texture2D>("Textures/Bosses/boss_bar_frame");
        BarFill = content.Load<Texture2D>("Textures/Bosses/boss_bar_fill");
        ElectroBeam = content.Load<Texture2D>("Textures/Bosses/electro_beam");
        RockPile = content.Load<Texture2D>("Textures/Bosses/rock_pile");
        SandTiles = content.Load<Texture2D>("Textures/Bosses/sand_tiles");
    }

    public Texture2D Sheet(BossId boss) => _sheets[boss];

    /// <summary>The final boss's dark spider logo (dark_spider_logo.png, 32x64), branding his obstacles and 2099; null if it's missing</summary>
    public Texture2D DarkLogo { get; }

    /// <summary>His spider mech's parts (Bosses/spider_mech.png: head, body, shin, thigh, 32x32 each); null if missing</summary>
    public Texture2D MechParts { get; }

    /// <summary>Peter Parker, the moment the suit comes off and he's punched away (Bosses/peter_unmasked.png); null if missing</summary>
    public Texture2D PeterUnmasked { get; }

    private static Texture2D TryLoad(ContentManager content, string name)
    {
        try
        {
            return content.Load<Texture2D>(name);
        }
        catch (ContentLoadException)
        {
            return null;
        }
    }

    /// <summary>The chunk of rubble Rhino throws (rock_pile.png)</summary>
    public Texture2D RockPile { get; }

    /// <summary>
    /// Sandman's sand, a 3x3 sheet of 16x16 tiles (1 pixel apart): the mounds, walls and his column
    /// get built out of these (see WorldView.DrawSandBlock)
    /// </summary>
    public Texture2D SandTiles { get; }

    /// <summary>
    /// The bottom of his body (his boots) in a frame's cell, above his tentacles: Doc Ock's body is
    /// drawn up on his long tentacles from here
    /// </summary>
    public int BodyBottom(BossId boss, int frame)
        => _bodyBottoms.TryGetValue(boss, out var rows) && frame < rows.Length ? rows[frame] : (int)BossSheets.For(boss).Anchor.Y;

    /// <summary>
    /// For each frame, the lowest row with any of his suit in it (colored pixels; his metal
    /// tentacles are grey)
    /// </summary>
    private static int[] FindBodyBottoms(Texture2D sheet, SheetLayout layout)
    {
        var pixels = new Color[sheet.Width * sheet.Height];
        sheet.GetData(pixels);
        int count = sheet.Width / layout.CellWidth * (sheet.Height / layout.CellHeight);
        var rows = new int[count];
        for (int frame = 0; frame < count; frame++)
        {
            var cell = layout.Cell(frame);
            int bottom = (int)layout.Anchor.Y;
            for (int y = cell.Height - 1; y >= 0 && bottom == (int)layout.Anchor.Y; y--)
                for (int x = 0; x < cell.Width; x++)
                {
                    var c = pixels[(cell.Y + y) * sheet.Width + cell.X + x];
                    if (c.A < 128)
                        continue;
                    int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
                    if (max > 64 && max - min > 0.45f * max)
                    {
                        bottom = y;
                        break;
                    }
                }
            rows[frame] = bottom;
        }
        return rows;
    }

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

        // worn out after a run of attacks (open to a hit)
        (BossId.Rhino or BossId.Sandman or BossId.Venom, BossPose.Tired) => "crouch",
        (BossId.Electro, BossPose.Tired) => "taunt",
        (_, BossPose.Tired) => "idle",
        (_, BossPose.Down) => "down",

        (BossId.GreenGoblin, BossPose.Throw) => "throw",
        (BossId.GreenGoblin, BossPose.Charge) => "zap",
        (BossId.GreenGoblin, BossPose.Dive) => "dive",
        (BossId.GreenGoblin, BossPose.Windup) => "throw",
        (BossId.GreenGoblin, BossPose.Attack) => "zap",

        (BossId.Rhino, BossPose.Move) => "run",
        (BossId.Rhino, BossPose.Windup) => "windup",
        (BossId.Rhino, BossPose.Taunt) => "crouch",

        (BossId.Sandman, BossPose.Throw) => "throw",
        (BossId.Sandman, BossPose.Windup) => "windup",
        (BossId.Sandman, BossPose.Attack) => "sand_fist",
        (BossId.Sandman, BossPose.ArmsUp) => "reform",
        (BossId.Sandman, BossPose.Extended) => "reform",
        (BossId.Sandman, BossPose.Taunt) => "crouch",

        (BossId.Electro, BossPose.Move) => "fly",
        (BossId.Electro, BossPose.Charge) => "charge",
        (BossId.Electro, BossPose.Windup) => "charge",
        (BossId.Electro, BossPose.Attack) => move == BossMove.Approach ? "discharge" : "shoot",
        (BossId.Electro, BossPose.ArmsUp) => "arms_up",
        (BossId.Electro, BossPose.Energy) => "energy",
        (BossId.Electro, BossPose.Taunt) => "taunt",

        (BossId.Venom, BossPose.Move) => "leap",
        (BossId.Venom, BossPose.Crouch) => "crouch",
        (BossId.Venom, BossPose.Swing) => "swing",
        (BossId.Venom, BossPose.Windup) => "lunge",
        (BossId.Venom, BossPose.Attack) => move == BossMove.WebBlast ? "fling" : "punch",
        (BossId.Venom, BossPose.Leap) => "leap",
        (BossId.Venom, BossPose.Spread) => "spread",
        (BossId.Venom, BossPose.Blob) => "curl",
        (BossId.Venom, BossPose.Taunt) => "taunt",

        (BossId.DocOck, BossPose.Move) => "walk",
        (BossId.DocOck, BossPose.Throw) => "reach_up",
        (BossId.DocOck, BossPose.Windup) => "reach_up",
        (BossId.DocOck, BossPose.Attack) => "lunge",
        (BossId.DocOck, BossPose.Spread) => "spread",
        (BossId.DocOck, BossPose.Taunt) => "taunt",

        // the final boss: Spider-Man's own moves (see BossSheets.DarkSpider)
        (BossId.FinalBoss, BossPose.Move) => "swing",
        (BossId.FinalBoss, BossPose.Swing) => "swing",
        (BossId.FinalBoss, BossPose.Dive) => "kick",
        (BossId.FinalBoss, BossPose.Crouch) => "crouch",
        (BossId.FinalBoss, BossPose.Leap) => "leap",
        (BossId.FinalBoss, BossPose.Windup) => move is BossMove.SwingKick ? "swing" : "crouch",
        (BossId.FinalBoss, BossPose.Attack) => move switch
        {
            BossMove.Uppercut => "uppercut",
            BossMove.DarkWebShot or BossMove.GunShot => "shoot",
            _ => "punch",
        },
        (BossId.FinalBoss, BossPose.Charge) => move == BossMove.WebLines ? "upshoot" : "shoot",
        (BossId.FinalBoss, BossPose.Throw) => "shoot",
        (BossId.FinalBoss, BossPose.ArmsUp) => "upshoot",
        (BossId.FinalBoss, BossPose.Taunt) => "crouch",

        _ => "idle",
    };

    /// <summary>
    /// True when he's hanging from a web in this animation (the view draws the web up from his hand):
    /// Venom up in the air
    /// </summary>
    public static bool OnWeb(BossId boss, string animation) => boss is BossId.Venom or BossId.FinalBoss && animation is "idle" or "hang" or "swing";

    /// <summary>How fast an animation plays (frames per second)</summary>
    public static float FramesPerSecond(string animation) => animation switch
    {
        "run" or "walk" => 11,
        "idle" => 6,
        "blob" or "tendrils" or "spread" or "discharge" => 10,
        "charge" or "flash" or "energy" => 12,
        _ => 8,
    };

    /// <summary>True for animations that play once and hold on their last frame</summary>
    public static bool Holds(string animation) => animation is "down" or "throw" or "punch" or "lunge" or "pounce" or "fling"
        or "reform" or "windup" or "hurt" or "reach_up" or "uppercut" or "upshoot" or "tumble" or "kneel";

    /// <summary>
    /// The middle of his face in a cell of his idle frame and his hurt frame (sheet pixels), and how
    /// tall a piece of his face the portrait shows. Set in build_boss_art.py
    /// </summary>
    public static (Point Idle, Point Hurt, int Height) FaceFor(BossId boss)
    {
        var layout = BossSheets.For(boss);
        return (layout.IdleFace, layout.HurtFace, layout.FaceHeight);
    }
}
