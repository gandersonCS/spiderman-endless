using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The sprite sheets for the hazards, and where each frame is on them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>Textures/task_force_soldier</c>: 64x64 cells, 8 per row, feet on the bottom of the cell.
/// Cut out of the Open Gunner sheet (left-facing frames only, background removed).
/// Row 0 = run cycle; row 1 = stand, duck, jump, hurt, aim up, aim up (steep), aim down, aim down (steep).</item>
/// <item><c>Textures/task_force_pylon</c>: 32x32 frames, 2 across and 3 down, the light pulsing</item>
/// <item><c>Textures/pumpkin_bomb</c>: one 16x16 frame</item>
/// <item><c>Textures/spider_sense</c>: 32x32 frames, 2x2, the warning flashing</item>
/// </list>
/// </remarks>
public sealed class HazardSprites
{
    public HazardSprites(ContentManager content)
    {
        Soldier = content.Load<Texture2D>("Textures/task_force_soldier");
        Pylon = content.Load<Texture2D>("Textures/task_force_pylon");
        Pumpkin = content.Load<Texture2D>("Textures/pumpkin_bomb");
        SpiderSense = content.Load<Texture2D>("Textures/spider_sense");
        BugleBoard = content.Load<Texture2D>("Textures/daily_bugle_board");
        Keys = new KeyIcons(content);

        AerialPylon = content.Load<Texture2D>("Textures/aerial_task_force_pylon");
        PowerupIcons = content.Load<Texture2D>("Textures/powerup_icons");
        PowerupBadge = content.Load<Texture2D>("Textures/powerup_badge");
        PylonSilhouette = Silhouette(Pylon);
        AerialPylonSilhouette = Silhouette(AerialPylon);
        PumpkinSilhouette = Silhouette(Pumpkin);
    }

    /// <summary>The pylon sheet in plain white (same frames), for the red "can't punch this" outline</summary>
    public Texture2D PylonSilhouette { get; }

    /// <summary>The pumpkin bomb in plain white, for the red "can't punch this" outline</summary>
    public Texture2D PumpkinSilhouette { get; }

    /// <summary>
    /// A copy of a sprite with every pixel white, keeping its alpha, so it can be tinted any
    /// color. Falls back to the sprite itself if it isn't in a format we can read.
    /// </summary>
    internal static Texture2D Silhouette(Texture2D source)
    {
        if (source.Format != SurfaceFormat.Color)
            return source;

        var pixels = new Color[source.Width * source.Height];
        source.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            byte a = pixels[i].A;
            pixels[i] = new Color(a, a, a, a); // premultiplied white
        }

        var silhouette = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        silhouette.SetData(pixels);
        return silhouette;
    }

    /// <summary>
    /// <c>Textures/aerial_task_force_pylon</c>: one floating capsule, 32x32 frames, 2 across and 3
    /// down, the light pulsing (same layout as the ground pylon). Bars are drawn as several in a row
    /// </summary>
    public Texture2D AerialPylon { get; }

    /// <summary>The floating capsule in plain white, for its red outline</summary>
    public Texture2D AerialPylonSilhouette { get; }

    public const float AerialPylonScale = 1.5f;
    public static readonly Vector2 AerialPylonCenter = new(16, 16);

    public Texture2D Soldier { get; }
    public Texture2D Pylon { get; }
    public Texture2D Pumpkin { get; }
    public Texture2D SpiderSense { get; }

    /// <summary>
    /// The Daily Bugle news board (Textures/daily_bugle_board): 50x60 frames, 2 across, 3 frames
    /// of the lamp glinting. Not a hazard, but drawn by the same view (see WorldView.News.cs)
    /// </summary>
    public Texture2D BugleBoard { get; }

    /// <summary>The keys and the mouse, for the controls on the news boards</summary>
    public KeyIcons Keys { get; }

    // ---- soldier ----

    public const int SoldierCell = 64;

    /// <summary>Soldiers are drawn at 1.5x so they're about Spider-Man's size</summary>
    public const float SoldierScale = 1.5f;

    /// <summary>Bottom center of the figure in a cell (his feet)</summary>
    public static readonly Vector2 SoldierFeet = new(31, 64);

    /// <summary>Middle of the figure in a cell, for spinning him when he's knocked away</summary>
    public static readonly Vector2 SoldierMiddle = new(31, 42);

    public const int RunFrames = 8;
    public const int StandFrame = 8;
    public const int DuckFrame = 9;
    public const int JumpFrame = 10;
    public const int HurtFrame = 11;
    public const int AimUpFrame = 12;
    public const int AimDownFrame = 14;

    public static Rectangle SoldierFrame(int index)
        => new(index % 8 * SoldierCell, index / 8 * SoldierCell, SoldierCell, SoldierCell);

    // ---- pylon ----

    public const int PylonFrameSize = 32;
    public const int PylonFrames = 6;
    public const float PylonScale = 2f;
    public static readonly Vector2 PylonBottom = new(16, 32);

    public static Rectangle PylonFrame(int index)
        => new(index % 2 * PylonFrameSize, index / 2 * PylonFrameSize, PylonFrameSize, PylonFrameSize);

    // ---- pumpkin bomb ----

    public const float PumpkinScale = 2f;
    public static readonly Vector2 PumpkinCenter = new(7.5f, 7.5f);

    /// <summary>Where the fuse is, relative to the center (sprite pixels)</summary>
    public static readonly Vector2 PumpkinFuse = new(0, -6);

    // ---- powerups (not hazards, but drawn by the same view: see WorldView.Powerups.cs) ----

    /// <summary>
    /// <c>Textures/powerup_icons</c>: the four powerup icons, 32x32 each, 2 across and 2 down:
    /// web shooter, web fists / shield, magnet
    /// </summary>
    public Texture2D PowerupIcons { get; }

    /// <summary>
    /// <c>Textures/powerup_badge</c>: the spider-shaped badge the icons sit on, 32x32 frames,
    /// 2 across and 4 down (7 frames, the last cell is empty), a shine sweeping across it
    /// </summary>
    public Texture2D PowerupBadge { get; }

    public const int PowerupFrameSize = 32;
    public const int PowerupBadgeFrames = 7;
    public static readonly Vector2 PowerupCenter = new(16, 16);

    /// <summary>Where a powerup's icon is on the icon sheet</summary>
    public static Rectangle PowerupIcon(PowerUpType type)
    {
        int index = type switch
        {
            PowerUpType.WebShooters => 0,
            PowerUpType.WebFists => 1,
            PowerUpType.Shield => 2,
            _ => 3,     // magnet
        };
        return new(index % 2 * PowerupFrameSize, index / 2 * PowerupFrameSize, PowerupFrameSize, PowerupFrameSize);
    }

    /// <summary>A frame of the badge's shine (wraps around)</summary>
    public static Rectangle PowerupBadgeFrame(int index)
    {
        index = ((index % PowerupBadgeFrames) + PowerupBadgeFrames) % PowerupBadgeFrames;
        return new(index % 2 * PowerupFrameSize, index / 2 * PowerupFrameSize, PowerupFrameSize, PowerupFrameSize);
    }

    // ---- spider sense ----

    public const int SenseFrameSize = 32;
    public const int SenseFrames = 4;

    /// <summary>Middle of the drawing in a frame</summary>
    public static readonly Vector2 SenseCenter = new(16, 19);

    public static Rectangle SenseFrame(int index)
        => new(index % 2 * SenseFrameSize, index / 2 * SenseFrameSize, SenseFrameSize, SenseFrameSize);
}
