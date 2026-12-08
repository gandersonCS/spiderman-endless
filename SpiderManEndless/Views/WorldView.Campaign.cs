using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The campaign's bits of the world view: the chapter's objective at the top of the screen, and
/// the dark spider spreading over the city as the story goes on
/// </summary>
public partial class WorldView
{
    /// <summary>The campaign chapter being played (its objective is shown at the top), or null in an endless run</summary>
    public CampaignChapter Chapter { get; set; }

    /// <summary>
    /// How far the dark spider has spread through the city, 0 (nowhere) to 1 (everywhere): his logo
    /// on more and more of the task force's pylons and barriers, and painted on the buildings
    /// </summary>
    public float StoryBrand { get; set; }

    private static readonly Color ObjectivePanel = new(13, 19, 32);
    private static readonly Color ObjectiveFill = new(232, 72, 60);
    private static readonly Color ObjectiveDone = new(255, 214, 90);
    private const float ObjectiveWidth = 300;

    /// <summary>
    /// The chapter's objective, top middle: "SURVIVE 500 M" with a bar filling up, then "DEFEAT THE
    /// RHINO" once he's on his way. It gets out of the way during the fight (his health bar takes over)
    /// </summary>
    private void DrawObjective(RooftopTrack track)
    {
        var chapter = Chapter;
        var world = _session.World;
        if (chapter == null || _font == null || world.ChapterCleared)
            return;
        if (world.Boss != null && world.Boss.Mode != BossMode.Entering)
            return;

        double meters = track.DistanceMeters;
        float progress = (float)Math.Clamp(meters / chapter.BossAtMeters, 0, 1);
        bool bossTime = progress >= 1 || world.Boss != null;
        string bossName = BossShortName(chapter.Boss);
        string goal = bossTime ? $"DEFEAT {bossName}!" : $"SURVIVE {chapter.BossAtMeters:0} M";
        string title = $"CHAPTER {chapter.Number}";

        var panel = new RectangleF(MathF.Round((World.Width - ObjectiveWidth) / 2), 8, ObjectiveWidth, 46);
        Fill(panel, ObjectivePanel * 0.72f);
        Fill(new RectangleF(panel.X, panel.Y, panel.Width, 2), ObjectiveFill);

        // "CHAPTER 3" small over the goal, both centered
        const float small = 0.34f;
        float big = MathF.Min(0.52f, (panel.Width - 20) / _font.MeasureString(goal).X);
        float titleWidth = _font.MeasureString(title).X * small;
        DrawOutlined(title, new Vector2(MathF.Round(panel.X + (panel.Width - titleWidth) / 2), panel.Y + 2), Vector2.Zero,
            Color.White * 0.7f, small);
        float goalWidth = _font.MeasureString(goal).X * big;
        float pulse = bossTime ? 0.75f + 0.25f * MathF.Sin(_clock * 6) : 1f;
        DrawOutlined(goal, new Vector2(MathF.Round(panel.X + (panel.Width - goalWidth) / 2), panel.Y + 13), Vector2.Zero,
            (bossTime ? ObjectiveDone : Color.White) * pulse, big);

        // the bar along the bottom, with the boss's mark at the end
        var bar = new RectangleF(panel.X + 8, panel.Y + panel.Height - 11, panel.Width - 16, 5);
        Fill(bar, Color.Black * 0.6f);
        Fill(bar with { Width = MathF.Round(bar.Width * progress) }, bossTime ? ObjectiveDone : ObjectiveFill);
        Fill(new RectangleF(bar.X + bar.Width - 2, bar.Y - 3, 2, bar.Height + 6), Color.White * 0.8f);
    }

    /// <summary>"THE RHINO", "DOC OCK"... as the objective says it (the final boss stays a mystery)</summary>
    public static string BossShortName(BossId boss) => boss switch
    {
        BossId.Rhino => "THE RHINO",
        BossId.Sandman => "THE SANDMAN",
        BossId.GreenGoblin => "THE GOBLIN",
        BossId.Electro => "ELECTRO",
        BossId.Venom => "VENOM",
        BossId.DocOck => "DOC OCK",
        _ => "???",
    };

    // ---- the dark spider spreading over the city ----

    /// <summary>
    /// A steady number from 0 to 1 for a thing in the world (by where it is), so the same pylon or
    /// building is always branded or always not, without any randomness in the simulation
    /// </summary>
    private static float BrandRoll(double x, int salt)
    {
        unchecked
        {
            uint h = (uint)(long)Math.Floor(x) * 2654435761u ^ (uint)salt * 40503u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFF) / 65535f;
        }
    }

    /// <summary>True if a task force pylon or barrier at this x carries the dark spider (more of them as the story goes on)</summary>
    private bool IsStoryBranded(double x, int salt) => StoryBrand > 0 && BrandRoll(x, salt) < StoryBrand * 0.55f;

    /// <summary>
    /// His dark spider painted on some of the buildings (faint at first, more of them and bolder as
    /// the story goes on). Not while the dark world's up, which brands every building anyway
    /// </summary>
    private void DrawStoryBrandStreets(RooftopTrack track, float left, float right)
    {
        float brand = StoryBrand;
        var logo = _bossArt?.DarkLogo;
        if (brand <= 0 || logo == null || _darkWorld > 0.5f)
            return;

        var origin = new Vector2(logo.Width / 2f, 0);
        float alpha = (0.25f + 0.45f * brand) * (1 - _darkWorld);
        foreach (var building in track.Buildings)
        {
            if (building.WidthTiles < 4 || BrandRoll(building.StartColumn, 7) >= brand * 0.4f)
                continue;
            float x0 = building.StartColumn * RooftopTrack.TileSize - (float)track.ScrollX;
            float x1 = building.EndColumn * RooftopTrack.TileSize - (float)track.ScrollX;
            if (x1 < left - 40 || x0 > right + 40)
                continue;
            float roof = building.TopRow * RooftopTrack.TileSize;
            // off to one side, like a tag sprayed on the wall
            float side = BrandRoll(building.StartColumn, 11);
            var at = new Vector2(MathF.Round(x0 + (x1 - x0) * (0.25f + 0.5f * side)), roof + 30);
            SpriteBatch.Draw(logo, at + new Vector2(2, 2), null, Color.Black * (0.45f * alpha), 0, origin, 1.1f,
                SpriteEffects.None, 0);
            SpriteBatch.Draw(logo, at, null, Color.White * alpha, 0, origin, 1.1f, SpriteEffects.None, 0);
        }
    }
}
