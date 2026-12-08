using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.UI;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// Draws one chapter's two pages of the campaign comic into a render target, for
/// <see cref="CampaignBook"/> to lay over the open book's pages:
/// <list type="bullet">
/// <item>left page: a big panel of the place (its backdrop) with the boss in it, and a panel with the
/// suit beating him wins</item>
/// <item>right page: "CHAPTER N", its title, Peter's words in a yellow caption box, the objective,
/// and a stamp (NEW, CLEARED)</item>
/// </list>
/// A chapter that's still locked is inked over: black panels, a silhouette, and "???".
/// </summary>
public sealed class ComicPages : IDisposable
{
    /// <summary>Size of the picture of both pages (the shape of the open book's pages)</summary>
    public const int Height = 1000;
    public static int Width => (int)MathF.Round(Height * CampaignBook.PageAspect);

    private static readonly Color Paper = new(244, 236, 214);
    private static readonly Color PaperShade = new(226, 214, 186);
    private static readonly Color Ink = new(16, 14, 18);
    private static readonly Color CaptionYellow = new(255, 222, 74);
    private static readonly Color ComicRed = new(214, 34, 38);
    private static readonly Color ComicBlue = new(36, 84, 188);
    private static readonly Color ClearedGreen = new(40, 160, 70);

    private readonly GraphicsDevice _device;
    private readonly SpriteBatch _batch;
    private readonly Texture2D _blank;
    private readonly Texture2D _dots;
    private readonly SpriteFont _title;       // The Amazing Spider-Man (no digits)
    private readonly SpriteFont _caps;        // Action Comics Black (capitals and digits)
    private readonly SpriteFont _text;        // Komika Axis (everything)

    /// <summary>What a page needs to know about its chapter</summary>
    /// <param name="Chapter">The chapter</param>
    /// <param name="Unlocked">It can be played</param>
    /// <param name="Cleared">It's been won</param>
    /// <param name="Backdrop">The place's backdrop layers, back to front</param>
    /// <param name="BossSheet">The boss's sprite sheet, and the frame of it to show</param>
    /// <param name="BossSilhouette">His silhouette (for the mystery boss, and locked chapters)</param>
    /// <param name="Suit">The suit beating him wins</param>
    /// <param name="SuitPortrait">That suit's picture</param>
    public sealed record Page(CampaignChapter Chapter, bool Unlocked, bool Cleared, Texture2D[] Backdrop,
        Texture2D BossSheet, Rectangle BossFrame, Texture2D BossSilhouette, Costume Suit, Texture2D SuitPortrait);

    public ComicPages(GraphicsDevice device, SpriteFont title, SpriteFont caps, SpriteFont text)
    {
        _device = device;
        _batch = new SpriteBatch(device);
        _title = title;
        _caps = caps;
        _text = text;
        _blank = new Texture2D(device, 1, 1);
        _blank.SetData(new[] { Color.White });
        _dots = MakeDots(device);
    }

    /// <summary>A render target the right size for a spread (the caller owns it)</summary>
    public RenderTarget2D CreateTarget()
        => new(_device, Width, Height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

    /// <summary>
    /// Draws a chapter's two pages into <paramref name="target"/>. Call it outside Draw (in Update):
    /// switching render targets in the middle of drawing the screen can lose what's been drawn
    /// </summary>
    public void Paint(RenderTarget2D target, Page page)
    {
        var previous = _device.GetRenderTargets();
        _device.SetRenderTarget(target);
        _device.Clear(Paper);
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);

        int half = Width / 2;
        DrawPaper(new Rectangle(0, 0, half, Height), left: true);
        DrawPaper(new Rectangle(half, 0, Width - half, Height), left: false);

        if (page.Unlocked)
        {
            DrawLeftPage(new Rectangle(0, 0, half, Height), page);
            DrawRightPage(new Rectangle(half, 0, Width - half, Height), page);
        }
        else
        {
            DrawLockedLeft(new Rectangle(0, 0, half, Height), page);
            DrawLockedRight(new Rectangle(half, 0, Width - half, Height), page);
        }

        _batch.End();
        _device.SetRenderTargets(previous);
    }

    /// <summary>The cover art on its own, for the cover as it swings open</summary>
    public void PaintCover(RenderTarget2D target, Texture2D cover)
    {
        var previous = _device.GetRenderTargets();
        _device.SetRenderTarget(target);
        _device.Clear(ComicRed);
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        // fills the whole picture (the leaf maps all of it onto the cover)
        _batch.Draw(cover, new Rectangle(0, 0, Width, Height), Color.White);
        _batch.End();
        _device.SetRenderTargets(previous);
    }

    // ---------------------------------------------------------------- the pages

    private void DrawPaper(Rectangle area, bool left)
    {
        // a faint halftone over the paper, and the page darkening into the spine
        for (int y = area.Top; y < area.Bottom; y += _dots.Height)
            for (int x = area.Left; x < area.Right; x += _dots.Width)
                _batch.Draw(_dots, new Vector2(x, y), PaperShade * 0.35f);
        const int steps = 16;
        for (int i = 0; i < steps; i++)
        {
            float a = 0.22f * (1 - i / (float)steps);
            int w = 4;
            int x = left ? area.Right - (i + 1) * w : area.Left + i * w;
            Fill(new Rectangle(x, area.Top, w, area.Height), Color.Black * a);
        }
    }

    private void DrawLeftPage(Rectangle page, Page p)
    {
        var inner = Inset(page, 44, 44, 52, 44);
        var big = new Rectangle(inner.X, inner.Y, inner.Width, (int)(inner.Height * 0.62f));
        var small = new Rectangle(inner.X, big.Bottom + 26, inner.Width, inner.Bottom - big.Bottom - 26);

        // the place, with the boss in it
        Panel(big, () =>
        {
            DrawBackdrop(big, p.Backdrop);
            bool mystery = p.Chapter.Boss == BossId.FinalBoss && !p.Cleared;
            DrawBoss(big, p, silhouette: mystery);
            Caption(new Rectangle(big.X + 14, big.Y + 14, 0, 0), StageName(p.Chapter.Stage), _caps, 30);
        });

        // the suit that's the prize
        Panel(small, () =>
        {
            Fill(small, p.Cleared ? new Color(30, 40, 70) : new Color(70, 18, 22));
            DrawSpeedLines(small, p.Cleared ? new Color(70, 110, 200) : new Color(150, 40, 40));
            if (p.SuitPortrait != null)
            {
                var room = Inset(small, 16, 16, 16, 16);
                room.Width = (int)(room.Width * 0.5f);
                DrawFitted(p.SuitPortrait, room, Color.White);
            }
            var text = new Rectangle(small.X + small.Width / 2, small.Y + 24, small.Width / 2 - 24, small.Height - 48);
            float y = DrawWrapped(_caps, p.Cleared ? "SUIT WON!" : "PRIZE SUIT", text.X, text.Y, text.Width, 30, p.Cleared ? CaptionYellow : Color.White, outline: true);
            DrawWrapped(_caps, (p.Suit?.Name ?? "A NEW SUIT").ToUpperInvariant(), text.X, y + 8, text.Width, 30, CaptionYellow, outline: true);
        });
    }

    private void DrawRightPage(Rectangle page, Page p)
    {
        var inner = Inset(page, 52, 44, 44, 44);
        float y = inner.Y;

        // CHAPTER (comic logo font) + the number (that font has no digits)
        float size = 92;
        DrawOutlinedText(_title, "CHAPTER", new Vector2(inner.X, y), size, ComicRed, Ink, 5);
        float width = MeasureWidth(_title, "CHAPTER", size);
        DrawOutlinedText(_caps, p.Chapter.Number.ToString(), new Vector2(inner.X + width + 22, y + 6), 96, CaptionYellow, Ink, 5);
        y += size * 1.12f;

        // the title: "OSCORP" over "VS THE GREEN GOBLIN"
        var (place, versus) = SplitTitle(p.Chapter.Title);
        y = DrawWrapped(_caps, place.ToUpperInvariant(), inner.X, y, inner.Width, 54, Ink);
        y = DrawWrapped(_caps, versus.ToUpperInvariant(), inner.X, y + 2, inner.Width, 40, ComicBlue);
        y += 26;

        // Peter's words, in a yellow caption box
        var box = new Rectangle(inner.X, (int)y, inner.Width, 0);
        string words = p.Chapter.Description;
        float textHeight = WrappedHeight(_text, words, box.Width - 40, 31);
        box.Height = (int)(textHeight + 40);
        Fill(new Rectangle(box.X + 8, box.Y + 8, box.Width, box.Height), Ink * 0.35f);
        Fill(box, CaptionYellow);
        Border(box, Ink, 5);
        DrawWrapped(_text, words, box.X + 20, box.Y + 18, box.Width - 40, 31, Ink);
        y = box.Bottom + 34;

        // the objective
        var objective = new Rectangle(inner.X, (int)y, inner.Width, 0);
        float objectiveHeight = WrappedHeight(_text, p.Chapter.Objective, objective.Width - 40, 30);
        objective.Height = (int)(objectiveHeight + 74);
        Fill(objective, Color.White);
        Border(objective, Ink, 5);
        Fill(new Rectangle(objective.X, objective.Y, objective.Width, 44), ComicRed);
        DrawOutlinedText(_caps, "OBJECTIVE", new Vector2(objective.X + 16, objective.Y + 4), 34, Color.White, Ink, 3);
        DrawWrapped(_text, p.Chapter.Objective, objective.X + 20, objective.Y + 56, objective.Width - 40, 30, Ink);

        // the villain's file: how dangerous he is (one more star a chapter)
        var file = new Rectangle(inner.X, objective.Bottom + 34, inner.Width - 150, 0);
        file.Height = Math.Min(170, inner.Bottom - file.Y);
        if (file.Height > 80)
        {
            Fill(file, new Color(30, 34, 52));
            Border(file, Ink, 5);
            bool mystery = p.Chapter.Boss == BossId.FinalBoss && !p.Cleared;
            string name = mystery ? "???" : Bosses.InfoFor(p.Chapter.Boss).Name;
            DrawOutlinedText(_caps, "VILLAIN FILE", new Vector2(file.X + 16, file.Y + 14), 22, CaptionYellow, Ink, 2);
            DrawOutlinedText(_caps, name, new Vector2(file.X + 16, file.Y + 56), 34, Color.White, Ink, 3);
            int stars = Math.Min(5, (p.Chapter.Number + 1) / 2 + (p.Chapter.Number == Campaign.Count ? 1 : 0));
            DrawOutlinedText(_caps, "THREAT", new Vector2(file.X + 16, file.Y + 116), 22, new Color(180, 190, 220), Ink, 2);
            for (int i = 0; i < 5; i++)
                DrawStar(new Vector2(file.X + 190 + i * 40, file.Y + 132), 15, i < stars ? ComicRed : new Color(70, 74, 96));
        }

        // a stamp in the corner
        if (p.Cleared)
            Stamp("CLEARED!", new Vector2(page.Right - 170, page.Bottom - 120), ClearedGreen, -0.18f);
        else
            Stamp("NEW!", new Vector2(page.Right - 140, page.Bottom - 120), ComicRed, -0.18f);
    }

    private void DrawLockedLeft(Rectangle page, Page p)
    {
        var inner = Inset(page, 44, 44, 52, 44);
        var big = new Rectangle(inner.X, inner.Y, inner.Width, (int)(inner.Height * 0.62f));
        var small = new Rectangle(inner.X, big.Bottom + 26, inner.Width, inner.Bottom - big.Bottom - 26);
        Panel(big, () =>
        {
            Fill(big, new Color(24, 22, 28));
            DrawSpeedLines(big, new Color(48, 44, 56));
            DrawBoss(big, p, silhouette: true);
        });
        Panel(small, () =>
        {
            Fill(small, new Color(24, 22, 28));
            var text = "???";
            float w = MeasureWidth(_caps, text, 120);
            DrawOutlinedText(_caps, text, new Vector2(small.Center.X - w / 2, small.Center.Y - 70), 120, new Color(70, 66, 80), Ink, 4);
        });
    }

    private void DrawLockedRight(Rectangle page, Page p)
    {
        var inner = Inset(page, 52, 44, 44, 44);
        float y = inner.Y;
        float size = 92;
        DrawOutlinedText(_title, "CHAPTER", new Vector2(inner.X, y), size, new Color(90, 84, 96), Ink, 5);
        float width = MeasureWidth(_title, "CHAPTER", size);
        DrawOutlinedText(_caps, p.Chapter.Number.ToString(), new Vector2(inner.X + width + 22, y + 6), 96, new Color(120, 112, 128), Ink, 5);
        y += size * 1.12f;
        y = DrawWrapped(_caps, "???", inner.X, y, inner.Width, 54, Ink);
        y += 40;

        var box = new Rectangle(inner.X, (int)y, inner.Width, 0);
        string words = p.Chapter.Number > 1
            ? $"This page is still blank. Win chapter {p.Chapter.Number - 1} to find out what happens next."
            : "This page is still blank.";
        box.Height = (int)(WrappedHeight(_text, words, box.Width - 40, 31) + 40);
        Fill(box, new Color(200, 194, 180));
        Border(box, Ink, 5);
        DrawWrapped(_text, words, box.X + 20, box.Y + 18, box.Width - 40, 31, Ink);

        Stamp("LOCKED", new Vector2(page.Right - 210, page.Bottom - 140), new Color(60, 56, 66), -0.18f);
    }

    // ---------------------------------------------------------------- pieces

    /// <summary>"Oscorp vs The Green Goblin" -> ("Oscorp", "vs The Green Goblin")</summary>
    private static (string Place, string Versus) SplitTitle(string title)
    {
        int at = title.IndexOf(" vs ", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? (title, "") : (title[..at], title[(at + 1)..]);
    }

    private static string StageName(StageId stage) => stage switch
    {
        StageId.NewYork => "NEW YORK CITY",
        StageId.Subway => "THE SUBWAY",
        StageId.Oscorp => "OSCORP LABS",
        StageId.Grid => "THE GRID",
        StageId.VenomWorld => "VENOMWORLD",
        StageId.Underwater => "UNDER THE BAY",
        StageId.Future => "NUEVA YORK 2099",
        _ => stage.ToString().ToUpperInvariant(),
    };

    /// <summary>A comic panel: whatever's drawn in it, clipped to it, then a thick black border</summary>
    private void Panel(Rectangle area, Action draw)
    {
        // a drop shadow first, then the contents clipped with a scissor
        Fill(new Rectangle(area.X + 10, area.Y + 10, area.Width, area.Height), Ink * 0.3f);
        _batch.End();
        var scissor = _device.ScissorRectangle;
        _device.ScissorRectangle = area;
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null,
            new RasterizerState { ScissorTestEnable = true });
        draw();
        _batch.End();
        _device.ScissorRectangle = scissor;
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        Border(area, Ink, 7);
    }

    /// <summary>The place's backdrop layers stacked up, filling the panel (cropped to its shape)</summary>
    private void DrawBackdrop(Rectangle area, Texture2D[] layers)
    {
        if (layers == null || layers.Length == 0)
        {
            Fill(area, new Color(40, 50, 80));
            return;
        }
        var first = layers[0];
        float scale = MathF.Max(area.Width / (float)first.Width, area.Height / (float)first.Height);
        var size = new Vector2(first.Width, first.Height) * scale;
        var at = new Vector2(area.Center.X - size.X / 2, area.Bottom - size.Y);
        foreach (var layer in layers)
            _batch.Draw(layer, at, null, Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    /// <summary>The boss standing in the bottom right of a panel (or just his shape, inked in)</summary>
    private void DrawBoss(Rectangle area, Page p, bool silhouette)
    {
        var sheet = silhouette ? p.BossSilhouette ?? p.BossSheet : p.BossSheet;
        if (sheet == null)
            return;
        var frame = p.BossFrame;
        float scale = MathF.Min(area.Height * 0.78f / frame.Height, area.Width * 0.62f / frame.Width);
        scale = MathF.Max(1, MathF.Floor(scale * 2) / 2);
        var at = new Vector2(area.Right - area.Width * 0.08f - frame.Width * scale, area.Bottom - frame.Height * scale - 6);
        var tint = silhouette ? new Color(10, 8, 12) : Color.White;
        _batch.Draw(sheet, at, frame, tint, 0, Vector2.Zero, scale, SpriteEffects.FlipHorizontally, 0);
    }

    /// <summary>Lines bursting out from the middle, like a comic's action background</summary>
    private void DrawSpeedLines(Rectangle area, Color color)
    {
        var center = new Vector2(area.Center.X, area.Center.Y);
        float length = MathF.Sqrt(area.Width * area.Width + area.Height * area.Height);
        for (int i = 0; i < 36; i++)
        {
            float angle = i * MathF.Tau / 36;
            _batch.Draw(_blank, center, null, color * 0.6f, angle, new Vector2(0, 0.5f), new Vector2(length, i % 2 == 0 ? 10 : 4),
                SpriteEffects.None, 0);
        }
    }

    private void Caption(Rectangle at, string text, SpriteFont font, float size)
    {
        float width = MeasureWidth(font, text, size);
        var box = new Rectangle(at.X, at.Y, (int)(width + 28), (int)(size * 1.15f + 12));
        Fill(box, CaptionYellow);
        Border(box, Ink, 4);
        DrawText(font, text, new Vector2(box.X + 14, box.Y + 6), size, Ink);
    }

    private void Stamp(string text, Vector2 at, Color color, float rotation)
    {
        float size = 58;
        float width = MeasureWidth(_caps, text, size);
        // a rubber stamp: the word in a box, both slightly rotated
        var box = new Vector2(width + 36, size * 1.35f);
        DrawRotatedBorder(at, box, rotation, color, 6);
        var (font, ratio) = Sharp(_caps);
        var origin = font.MeasureString(text) / 2;
        _batch.DrawString(font, text, at, color, rotation, origin, ScaleFor(_caps, size) / ratio, SpriteEffects.None, 0);
    }

    /// <summary>A five-pointed star (as two overlapping triangles of lines, filled)</summary>
    private void DrawStar(Vector2 center, float radius, Color color)
    {
        // filled with thin spokes from the middle out to the outline
        var points = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -MathF.PI / 2 + i * MathF.PI / 5;
            float r = i % 2 == 0 ? radius : radius * 0.45f;
            points[i] = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
        }
        for (int i = 0; i < 10; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % 10];
            for (float t = 0; t <= 1; t += 0.08f)
            {
                var p = Vector2.Lerp(a, b, t);
                var d = p - center;
                _batch.Draw(_blank, center, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f), new Vector2(d.Length(), 2.2f),
                    SpriteEffects.None, 0);
            }
        }
    }

    private void DrawRotatedBorder(Vector2 center, Vector2 size, float rotation, Color color, float thickness)
    {
        var half = size / 2;
        var corners = new[] { new Vector2(-half.X, -half.Y), new Vector2(half.X, -half.Y), new Vector2(half.X, half.Y), new Vector2(-half.X, half.Y) };
        var rot = Matrix.CreateRotationZ(rotation);
        for (int i = 0; i < 4; i++)
        {
            var a = center + Vector2.Transform(corners[i], rot);
            var b = center + Vector2.Transform(corners[(i + 1) % 4], rot);
            var d = b - a;
            _batch.Draw(_blank, a, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f), new Vector2(d.Length(), thickness),
                SpriteEffects.None, 0);
        }
    }

    // ---------------------------------------------------------------- text and boxes

    /// <summary>A font's sharp copy if it has one, and how much bigger it is</summary>
    private static (SpriteFont Font, float Ratio) Sharp(SpriteFont font)
        => SharpFonts.TryGet(font, out var sharp, out float ratio) ? (sharp, ratio) : (font, 1f);

    /// <summary>The scale that makes a line of this font <paramref name="size"/> pixels tall</summary>
    private static float ScaleFor(SpriteFont font, float size) => size / font.LineSpacing;

    private static float MeasureWidth(SpriteFont font, string text, float size) => font.MeasureString(text).X * ScaleFor(font, size);

    private void DrawText(SpriteFont font, string text, Vector2 at, float size, Color color)
    {
        var (sharp, ratio) = Sharp(font);
        _batch.DrawString(sharp, text, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), color, 0, Vector2.Zero,
            ScaleFor(font, size) / ratio, SpriteEffects.None, 0);
    }

    private void DrawOutlinedText(SpriteFont font, string text, Vector2 at, float size, Color color, Color outline, float thickness)
    {
        for (int i = 0; i < 12; i++)
        {
            float a = i * MathF.Tau / 12;
            DrawText(font, text, at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * thickness, size, outline);
        }
        DrawText(font, text, at, size, color);
    }

    /// <summary>Word-wrapped text; returns the y under it</summary>
    private float DrawWrapped(SpriteFont font, string text, float x, float y, float width, float size, Color color, bool outline = false)
    {
        size = FitWords(font, text, width, size);
        foreach (var line in Wrap(font, text, width, size))
        {
            if (outline)
                DrawOutlinedText(font, line, new Vector2(x, y), size, color, Ink, 3);
            else
                DrawText(font, line, new Vector2(x, y), size, color);
            y += size * LineFactor(font);
        }
        return y;
    }

    private float WrappedHeight(SpriteFont font, string text, float width, float size)
    {
        size = FitWords(font, text, width, size);
        return Wrap(font, text, width, size).Count * size * LineFactor(font);
    }

    /// <summary>Smaller, if a word is wider than the box on its own ("SPIDER-ARMOR" in a narrow panel)</summary>
    private static float FitWords(SpriteFont font, string text, float width, float size)
    {
        float widest = 0;
        foreach (var word in text.Split(' '))
            widest = MathF.Max(widest, MeasureWidth(font, word, size));
        return widest > width ? size * width / widest * 0.97f : size;
    }

    /// <summary>How far apart lines go (Action Comics' capitals stand taller than its line height)</summary>
    private float LineFactor(SpriteFont font) => font == _caps ? 1.32f : 1.08f;

    private static List<string> Wrap(SpriteFont font, string text, float width, float size)
    {
        var lines = new List<string>();
        string line = "";
        foreach (var word in text.Split(' '))
        {
            string tryLine = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && MeasureWidth(font, tryLine, size) > width)
            {
                lines.Add(line);
                line = word;
            }
            else
                line = tryLine;
        }
        if (line.Length > 0)
            lines.Add(line);
        return lines;
    }

    private void DrawFitted(Texture2D texture, Rectangle area, Color color)
    {
        float scale = MathF.Min(area.Width / (float)texture.Width, area.Height / (float)texture.Height);
        var size = new Vector2(texture.Width, texture.Height) * scale;
        _batch.Draw(texture, new Vector2(area.Center.X - size.X / 2, area.Center.Y - size.Y / 2), null, color, 0, Vector2.Zero,
            scale, SpriteEffects.None, 0);
    }

    private void Fill(Rectangle area, Color color) => _batch.Draw(_blank, area, color);

    private void Border(Rectangle area, Color color, int thickness)
    {
        Fill(new Rectangle(area.X, area.Y, area.Width, thickness), color);
        Fill(new Rectangle(area.X, area.Bottom - thickness, area.Width, thickness), color);
        Fill(new Rectangle(area.X, area.Y, thickness, area.Height), color);
        Fill(new Rectangle(area.Right - thickness, area.Y, thickness, area.Height), color);
    }

    private static Rectangle Inset(Rectangle r, int left, int top, int right, int bottom)
        => new(r.X + left, r.Y + top, r.Width - left - right, r.Height - top - bottom);

    /// <summary>A tile of halftone dots (premultiplied, drawn tinted over the paper)</summary>
    private static Texture2D MakeDots(GraphicsDevice device)
    {
        const int size = 16;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // two dots per tile, offset like a halftone screen
                float d1 = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(4, 4));
                float d2 = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(12, 12));
                float a = MathF.Max(Math.Clamp(2.6f - d1, 0, 1), Math.Clamp(2.6f - d2, 0, 1));
                pixels[y * size + x] = Color.White * a;
            }
        var texture = new Texture2D(device, size, size);
        texture.SetData(pixels);
        return texture;
    }

    public void Dispose()
    {
        _batch.Dispose();
        _blank.Dispose();
        _dots.Dispose();
    }
}
