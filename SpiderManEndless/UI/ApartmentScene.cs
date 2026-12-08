using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.UI;

/// <summary>
/// Peter's apartment at night: the main menu's room. Each menu option is something in it: the desk
/// with the comic book on it (Campaign), the window out over the city (Run: blinds down until it's
/// unlocked), the wardrobe (The Closet), the bookshelf (Credits), the TV (Options) and the front
/// door (Exit). <see cref="MainMenuLayer"/> decides which one is selected and what happens; this
/// just draws the room (and the wardrobe's doors swinging open).
/// </summary>
/// <remarks>
/// Laid out on the 800x480 virtual screen. The furniture is the pixel art sheet
/// (Textures/Menu/furniture, Oblivion Studio's "Furniture" pack), drawn at 3x; the floor, rug,
/// window frame, clock and picture are cut from 2D!PIXX's indoor tileset (Textures/Menu/indoor_tiles).
/// </remarks>
public sealed class ApartmentScene
{
    /// <summary>The things in the room the menu points at</summary>
    public enum Spot { Campaign, Run, Closet, Options, Exit, Credits }

    /// <summary>Where the floor meets the wall (the furniture stands on this line)</summary>
    public const float FloorY = 392;

    /// <summary>The furniture's pixel art is drawn this many times bigger</summary>
    private const float Px = 3;

    // ---- pieces of the furniture sheet ----
    private static readonly Rectangle Desk = new(244, 42, 50, 23);
    private static readonly Rectangle Wardrobe = new(208, 79, 34, 50);
    private static readonly Rectangle Bookshelf = new(112, 79, 34, 50);
    private static readonly Rectangle LowCabinet = new(359, 99, 43, 30);
    private static readonly Rectangle Television = new(206, 271, 45, 33);
    private static readonly Rectangle Monitor = new(495, 283, 22, 22);
    private static readonly Rectangle Tower = new(463, 283, 16, 22);
    private static readonly Rectangle Armchair = new(272, 143, 49, 34);
    private static readonly Rectangle Speaker = new(95, 287, 13, 18);

    // ---- pieces of the indoor tileset ----
    private static readonly Rectangle WindowFrame = new(384, 384, 384, 356);
    private static readonly Rectangle WindowGlass = new(425, 425, 302, 275);     // the frame's inside
    private static readonly Rectangle FloorPlanks = new(476, 900, 292, 250);
    private static readonly Rectangle Rug = new(40, 815, 432, 292);
    private static readonly Rectangle Clock = new(287, 638, 62, 54);
    private static readonly Rectangle Picture = new(275, 486, 88, 70);

    // ---- colors ----
    private static readonly Color WallTop = new(46, 40, 58);
    private static readonly Color WallBottom = new(70, 58, 72);
    private static readonly Color WallStripe = new(255, 255, 255);
    private static readonly Color Baseboard = new(36, 28, 30);
    private static readonly Color NightSky = new(14, 18, 42);
    private static readonly Color Moonlight = new(150, 180, 255);
    private static readonly Color LampLight = new(255, 196, 120);
    private static readonly Color RoomTint = new(205, 196, 214);      // everything's a little dim: it's night
    private static readonly Color DoorWood = new(92, 58, 38);
    private static readonly Color DoorDark = new(58, 34, 22);

    private Texture2D _furniture;
    private Texture2D _tiles;
    private Texture2D _cover;
    private Texture2D _skyline;
    private Texture2D _darkLogo;
    private SpriteFont _font;
    private Texture2D _blank;
    private float _clock;

    /// <summary>How far open the wardrobe's doors are, 0 to 1 (the menu sets it)</summary>
    public float ClosetOpen { get; set; }

    /// <summary>True if endless runs are unlocked (otherwise the window's blinds are down, with a padlock)</summary>
    public bool RunUnlocked { get; set; } = true;

    /// <summary>How far the dark spider's spread (the story so far): his logo shows up on Peter's monitor</summary>
    public float StoryBrand { get; set; }

    /// <summary>The classic suit's picture, for the photo on the Bugle's front page</summary>
    private Texture2D _suit;

    public void Load(ContentManager content, Texture2D blank)
    {
        _furniture = content.Load<Texture2D>("Textures/Menu/furniture");
        _tiles = content.Load<Texture2D>("Textures/Menu/indoor_tiles");
        _cover = content.Load<Texture2D>("Textures/Menu/comic_cover");
        _skyline = content.Load<Texture2D>("Textures/background_tileset_city_free");
        try
        {
            _darkLogo = content.Load<Texture2D>("Textures/dark_spider_logo");
        }
        catch (ContentLoadException)
        {
            _darkLogo = null;
        }
        _font = content.Load<SpriteFont>("Fonts/buttonfont");
        try { _suit = content.Load<Texture2D>("Textures/suit_classic"); }
        catch (ContentLoadException) { _suit = null; }
        _blank = blank;
    }

    public void Update(float dt) => _clock += dt;

    // ---------------------------------------------------------------- where things are

    private static RectangleF Piece(Rectangle source, float left, float bottom)
        => new(left, bottom - source.Height * Px, source.Width * Px, source.Height * Px);

    private static readonly RectangleF DoorArea = new(14, FloorY - 186, 84, 186);
    private static readonly RectangleF DeskArea = Piece(Desk, 108, FloorY);
    private static readonly RectangleF BookArea = new(DeskArea.X + 92, DeskArea.Y - 48, 32, 48);
    private static readonly RectangleF MonitorArea = Piece(Monitor, DeskArea.X + 8, DeskArea.Y);
    private static readonly RectangleF WindowArea = new(276, 58, 164, 152);
    private static readonly RectangleF WardrobeArea = Piece(Wardrobe, 458, FloorY);
    private static readonly RectangleF BookshelfArea = Piece(Bookshelf, 566, FloorY);
    private static readonly RectangleF CabinetArea = Piece(LowCabinet, 672, FloorY);
    private static readonly RectangleF TelevisionArea = Piece(Television, 668, CabinetArea.Y + 6);

    /// <summary>The area of the screen that's the thing for a menu option (for the selection brackets and clicking)</summary>
    public static RectangleF AreaOf(Spot spot) => spot switch
    {
        Spot.Campaign => new RectangleF(DeskArea.X, BookArea.Y - 4, DeskArea.Width, Bottom(DeskArea) - BookArea.Y + 4),
        Spot.Run => WindowArea,
        Spot.Closet => WardrobeArea,
        Spot.Credits => BookshelfArea,
        Spot.Options => new RectangleF(TelevisionArea.X, TelevisionArea.Y, TelevisionArea.Width, Bottom(CabinetArea) - TelevisionArea.Y),
        Spot.Exit => DoorArea,
        _ => default,
    };

    /// <summary>Where Spider-Man stands to be at a spot (the middle of his feet)</summary>
    public static float StandX(Spot spot) => spot switch
    {
        Spot.Campaign => DeskArea.X + DeskArea.Width * 0.62f,
        Spot.Run => WindowArea.Center.X,
        Spot.Closet => WardrobeArea.Center.X,
        Spot.Credits => BookshelfArea.Center.X,
        Spot.Options => TelevisionArea.Center.X - 10,
        Spot.Exit => DoorArea.Center.X + 20,
        _ => 360,
    };

    /// <summary>The middle of the comic book on the desk (the campaign zooms in on it)</summary>
    public static Vector2 BookCenter => new(BookArea.Center.X, BookArea.Center.Y);

    /// <summary>The middle of the wardrobe (the Closet zooms in on it)</summary>
    public static Vector2 WardrobeCenter => new(WardrobeArea.Center.X, WardrobeArea.Center.Y);

    /// <summary>The middle of the window (an endless run zooms out through it)</summary>
    public static Vector2 WindowCenter => new(WindowArea.Center.X, WindowArea.Center.Y);

    // ---------------------------------------------------------------- drawing

    /// <summary>
    /// The room, back to front (but not Spider-Man, who the menu draws in front of it). Begin the
    /// batch with point sampling
    /// </summary>
    public void Draw(ScaledSpriteBatch batch, float width, float height, float alpha, Spot? highlighted)
    {
        DrawWall(batch, width, alpha);
        DrawWindow(batch, alpha, highlighted == Spot.Run);
        DrawWallDecor(batch, alpha);
        DrawFloor(batch, width, height, alpha);
        DrawDoor(batch, alpha, highlighted == Spot.Exit);
        DrawDesk(batch, alpha, highlighted == Spot.Campaign);
        DrawWardrobe(batch, alpha, highlighted == Spot.Closet);
        DrawPiece(batch, Bookshelf, BookshelfArea, alpha, highlighted == Spot.Credits);
        DrawTelevision(batch, alpha, highlighted == Spot.Options);
        DrawLight(batch, width, height, alpha);
    }

    private Color Lit(float alpha, bool highlighted) => (highlighted ? Color.White : RoomTint) * alpha;

    private void DrawPiece(ScaledSpriteBatch batch, Rectangle source, RectangleF area, float alpha, bool highlighted,
        SpriteEffects effects = SpriteEffects.None)
        => batch.Draw(_furniture, new Vector2(area.X, area.Y), source, Lit(alpha, highlighted), 0, Vector2.Zero, Px, effects, 0);

    private void DrawWall(ScaledSpriteBatch batch, float width, float alpha)
    {
        // a soft gradient down the wall, thin wallpaper stripes, crown molding and the baseboard
        const int bands = 12;
        for (int i = 0; i < bands; i++)
        {
            float y0 = FloorY * i / bands, y1 = FloorY * (i + 1) / bands;
            Fill(batch, new RectangleF(0, y0, width, y1 - y0 + 1), Color.Lerp(WallTop, WallBottom, i / (float)(bands - 1)) * alpha);
        }
        for (float x = 6; x < width; x += 24)
            Fill(batch, new RectangleF(x, 14, 2, FloorY - 30), WallStripe * (0.035f * alpha));
        Fill(batch, new RectangleF(0, 0, width, 10), new Color(30, 24, 36) * alpha);
        Fill(batch, new RectangleF(0, 10, width, 4), new Color(84, 72, 88) * alpha);
        Fill(batch, new RectangleF(0, FloorY - 14, width, 14), Baseboard * alpha);
        Fill(batch, new RectangleF(0, FloorY - 14, width, 2), new Color(80, 62, 58) * alpha);
    }

    private void DrawWindow(ScaledSpriteBatch batch, float alpha, bool highlighted)
    {
        var area = WindowArea;
        float scale = area.Width / WindowFrame.Width;
        var glass = new RectangleF(area.X + (WindowGlass.X - WindowFrame.X) * scale, area.Y + (WindowGlass.Y - WindowFrame.Y) * scale,
            WindowGlass.Width * scale, WindowGlass.Height * scale);

        // the city at night behind the glass: sky, the moon, the skyline (drifting very slowly)
        Fill(batch, glass, NightSky * alpha);
        float skyScale = glass.Height * 0.95f / _skyline.Height;
        float tile = _skyline.Width * skyScale;
        float drift = _clock * 3 % tile;
        var skyTint = new Color(120, 130, 190) * alpha;
        for (float x = glass.X - drift; x < Right(glass); x += tile)
        {
            // clipped to the glass by hand: just the part of the picture that's inside it
            float left = MathF.Max(x, glass.X), right = MathF.Min(x + tile, Right(glass));
            if (right <= left)
                continue;
            var source = new Rectangle((int)((left - x) / skyScale), 0, (int)MathF.Ceiling((right - left) / skyScale), _skyline.Height);
            batch.Draw(_skyline, new Vector2(left, Bottom(glass) - _skyline.Height * skyScale), source, skyTint, 0, Vector2.Zero,
                skyScale, SpriteEffects.None, 0);
        }

        // the night: darken the skyline's own sky, and put the moon up
        Fill(batch, glass, new Color(10, 14, 40) * (0.45f * alpha));
        var moon = new Vector2(glass.X + glass.Width * 0.76f, glass.Y + glass.Height * 0.2f);
        Fill(batch, new RectangleF(moon.X - 12, moon.Y - 7, 24, 14), new Color(240, 236, 210) * (0.2f * alpha));
        Fill(batch, new RectangleF(moon.X - 8, moon.Y - 8, 16, 16), new Color(240, 236, 210) * alpha);
        Fill(batch, new RectangleF(moon.X - 3, moon.Y - 4, 4, 4), new Color(200, 196, 170) * alpha);

        if (!RunUnlocked)
        {
            // blinds down, and a padlock on them
            for (float y = glass.Y; y < Bottom(glass); y += 7)
            {
                Fill(batch, new RectangleF(glass.X, y, glass.Width, 5), new Color(170, 160, 140) * alpha);
                Fill(batch, new RectangleF(glass.X, y + 5, glass.Width, 2), new Color(90, 82, 70) * alpha);
            }
        }

        // the frame, as four strips (the tileset's frame has a solid panel where the glass goes)
        var tint = Lit(alpha, highlighted);
        int frameLeft = WindowGlass.X - WindowFrame.X, frameTop = WindowGlass.Y - WindowFrame.Y;
        int frameRight = WindowFrame.Right - WindowGlass.Right, frameBottom = WindowFrame.Bottom - WindowGlass.Bottom;
        void Strip(Rectangle source) => batch.Draw(_tiles, new Vector2(area.X + (source.X - WindowFrame.X) * scale,
            area.Y + (source.Y - WindowFrame.Y) * scale), source, tint, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        Strip(new Rectangle(WindowFrame.X, WindowFrame.Y, WindowFrame.Width, frameTop));
        Strip(new Rectangle(WindowFrame.X, WindowGlass.Bottom, WindowFrame.Width, frameBottom));
        Strip(new Rectangle(WindowFrame.X, WindowGlass.Y, frameLeft, WindowGlass.Height));
        Strip(new Rectangle(WindowGlass.Right, WindowGlass.Y, frameRight, WindowGlass.Height));
        if (RunUnlocked)
        {
            // the cross bars
            Fill(batch, new RectangleF(glass.X + glass.Width / 2 - 2, glass.Y, 4, glass.Height), new Color(110, 92, 80) * alpha);
            Fill(batch, new RectangleF(glass.X, glass.Y + glass.Height * 0.45f, glass.Width, 4), new Color(110, 92, 80) * alpha);
        }
        else
            DrawPadlock(batch, new Vector2(glass.Center.X, glass.Center.Y + 6), alpha);
        // the sill
        Fill(batch, new RectangleF(area.X - 8, Bottom(area) - 4, area.Width + 16, 8), new Color(120, 98, 84) * alpha);
    }

    private void DrawClipping(ScaledSpriteBatch batch, RectangleF area, string paper, string headline, float alpha)
    {
        Fill(batch, new RectangleF(area.X + 3, area.Y + 3, area.Width, area.Height), Color.Black * (0.3f * alpha));
        Fill(batch, area, new Color(214, 206, 186) * alpha);
        if (_font != null)
        {
            float s1 = (area.Width - 8) / _font.MeasureString(paper).X;
            batch.DrawString(_font, paper, new Vector2(area.X + 4, area.Y + 3), new Color(30, 30, 30) * alpha, 0, Vector2.Zero, s1,
                SpriteEffects.None, 0);
            float s2 = (area.Width - 8) / _font.MeasureString(headline).X;
            batch.DrawString(_font, headline, new Vector2(area.X + 4, area.Y + 14), new Color(170, 20, 20) * alpha, 0, Vector2.Zero,
                s2, SpriteEffects.None, 0);
        }
        // the photo (Spider-Man, in the classic suit), and a column of text beside it
        var photo = new RectangleF(area.X + 5, area.Y + 32, area.Width * 0.58f, area.Height - 38);
        Fill(batch, photo, new Color(40, 42, 48) * alpha);
        if (_suit != null)
        {
            float fit = MathF.Min(photo.Width / _suit.Width, photo.Height / _suit.Height);
            var size = new Vector2(_suit.Width, _suit.Height) * fit;
            batch.Draw(_suit, new Vector2(photo.X + (photo.Width - size.X) / 2, photo.Y + (photo.Height - size.Y) / 2), null,
                Color.White * alpha, 0, Vector2.Zero, fit, SpriteEffects.None, 0);
        }
        for (int i = 0; i < 9; i++)
            Fill(batch, new RectangleF(photo.X + photo.Width + 4, photo.Y + 2 + i * 5, area.Width - photo.Width - 14, 2),
                new Color(90, 88, 84) * alpha);
        // the pin
        Fill(batch, new RectangleF(area.Center.X - 2, area.Y - 2, 5, 5), new Color(220, 40, 40) * alpha);
    }

    private void DrawCornerWeb(ScaledSpriteBatch batch, Vector2 corner, float alpha)
    {
        var color = new Color(220, 225, 235) * (0.35f * alpha);
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.PI / 2 + i * (MathF.PI / 2) / 5;
            Line(batch, corner, corner + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 90, color, 1);
        }
        for (int ring = 1; ring <= 4; ring++)
        {
            float r = ring * 20;
            for (int i = 0; i < 5; i++)
            {
                float a0 = MathF.PI / 2 + i * (MathF.PI / 2) / 5, a1 = MathF.PI / 2 + (i + 1) * (MathF.PI / 2) / 5;
                var p0 = corner + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * r;
                var p1 = corner + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * r;
                // sagging a little between the spokes
                var mid = (p0 + p1) / 2 + Vector2.Normalize(corner - (p0 + p1) / 2) * 3;
                Line(batch, p0, mid, color, 1);
                Line(batch, mid, p1, color, 1);
            }
        }
    }

    private void Line(ScaledSpriteBatch batch, Vector2 from, Vector2 to, Color color, float width)
    {
        var d = to - from;
        if (d.LengthSquared() < 0.01f)
            return;
        batch.Draw(_blank, from, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f), new Vector2(d.Length(), width),
            SpriteEffects.None, 0);
    }

    private void DrawPadlock(ScaledSpriteBatch batch, Vector2 at, float alpha)
    {
        var body = new RectangleF(at.X - 14, at.Y - 4, 28, 22);
        // the shackle (a thick upside-down U)
        Fill(batch, new RectangleF(at.X - 10, at.Y - 20, 4, 18), new Color(190, 190, 200) * alpha);
        Fill(batch, new RectangleF(at.X + 6, at.Y - 20, 4, 18), new Color(190, 190, 200) * alpha);
        Fill(batch, new RectangleF(at.X - 10, at.Y - 22, 20, 4), new Color(190, 190, 200) * alpha);
        Fill(batch, body, new Color(220, 170, 40) * alpha);
        Fill(batch, new RectangleF(body.X, Bottom(body) - 4, body.Width, 4), new Color(150, 110, 20) * alpha);
        Fill(batch, new RectangleF(at.X - 2, at.Y + 3, 4, 8), new Color(60, 40, 10) * alpha);
    }

    private void DrawWallDecor(ScaledSpriteBatch batch, float alpha)
    {
        // the clock over the desk, a picture over the bookshelf
        batch.Draw(_tiles, new Vector2(150, 150), Clock, RoomTint * alpha, 0, Vector2.Zero, 0.7f, SpriteEffects.None, 0);
        batch.Draw(_tiles, new Vector2(560, 150), Picture, RoomTint * alpha, 0, Vector2.Zero, 0.6f, SpriteEffects.None, 0);
        // a speaker up in the corner by the TV
        batch.Draw(_furniture, new Vector2(758, 128), Speaker, RoomTint * alpha, 0, Vector2.Zero, 2, SpriteEffects.None, 0);
        // a Daily Bugle front page pinned up over the wardrobe (he IS their photographer)
        DrawClipping(batch, new RectangleF(470, 138, 70, 86), "DAILY BUGLE", "MENACE!", alpha);
        // a web up in the top corner
        DrawCornerWeb(batch, new Vector2(800, 14), alpha);
    }

    private void DrawFloor(ScaledSpriteBatch batch, float width, float height, float alpha)
    {
        // wood planks, tiled across (darker toward the front), and the rug in the middle
        const float scale = 0.5f;
        float tileWidth = FloorPlanks.Width * scale;
        for (float x = 0; x < width; x += tileWidth)
        {
            int rows = (int)MathF.Ceiling((height - FloorY) / (FloorPlanks.Height * scale));
            for (int row = 0; row < rows; row++)
                batch.Draw(_tiles, new Vector2(x, FloorY + row * FloorPlanks.Height * scale), FloorPlanks,
                    new Color(170, 150, 150) * alpha, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
        // the rug, squashed flat (we're looking at the floor nearly edge-on)
        var rug = new RectangleF(250, FloorY + 14, 300, 52);
        batch.Draw(_tiles, new Vector2(rug.X, rug.Y), Rug, new Color(190, 170, 180) * alpha, 0, Vector2.Zero,
            new Vector2(rug.Width / Rug.Width, rug.Height / Rug.Height), SpriteEffects.None, 0);
        for (int i = 0; i < 8; i++)
            Fill(batch, new RectangleF(0, FloorY + i * 3, width, 3), Color.Black * (0.25f * (1 - i / 8f) * alpha));
    }

    private void DrawDoor(ScaledSpriteBatch batch, float alpha, bool highlighted)
    {
        // a plain apartment door (drawn in pixels at the furniture's 3x), with its peephole and knob
        var a = DoorArea;
        var tint = highlighted ? Color.White : RoomTint;
        Fill(batch, new RectangleF(a.X - 6, a.Y - 6, a.Width + 12, a.Height + 6), MultiplyColor(new Color(60, 44, 40), tint) * alpha);
        Fill(batch, a, MultiplyColor(DoorWood, tint) * alpha);
        Fill(batch, new RectangleF(a.X + 12, a.Y + 15, a.Width - 24, 66), MultiplyColor(DoorDark, tint) * alpha);
        Fill(batch, new RectangleF(a.X + 15, a.Y + 18, a.Width - 30, 60), MultiplyColor(DoorWood, tint) * alpha);
        Fill(batch, new RectangleF(a.X + 12, a.Y + 99, a.Width - 24, 72), MultiplyColor(DoorDark, tint) * alpha);
        Fill(batch, new RectangleF(a.X + 15, a.Y + 102, a.Width - 30, 66), MultiplyColor(DoorWood, tint) * alpha);
        Fill(batch, new RectangleF(Right(a) - 18, a.Y + 87, 9, 9), MultiplyColor(new Color(220, 190, 90), tint) * alpha);
        Fill(batch, new RectangleF(a.Center.X - 3, a.Y + 9, 6, 6), MultiplyColor(new Color(30, 30, 30), tint) * alpha);
        // light under the door from the hallway
        Fill(batch, new RectangleF(a.X, Bottom(a) - 3, a.Width, 3), new Color(255, 210, 140) * (0.5f * alpha));
    }

    private void DrawDesk(ScaledSpriteBatch batch, float alpha, bool highlighted)
    {
        DrawPiece(batch, Desk, DeskArea, alpha, highlighted);
        // the computer: its screen glowing (with his logo on it, once the story's far enough along)
        DrawPiece(batch, Monitor, MonitorArea, alpha, highlighted);
        var screen = new RectangleF(MonitorArea.X + 3 * Px, MonitorArea.Y + 3 * Px, 16 * Px, 11 * Px);
        float flicker = 0.85f + 0.15f * MathF.Sin(_clock * 7) * MathF.Sin(_clock * 2.3f);
        Fill(batch, screen, new Color(40, 90, 150) * (alpha * flicker));
        if (_darkLogo != null && StoryBrand > 0.3f)
        {
            float s = screen.Height * 0.8f / _darkLogo.Height;
            batch.Draw(_darkLogo, new Vector2(screen.Center.X, screen.Center.Y), null, Color.White * (alpha * 0.85f * flicker), 0,
                new Vector2(_darkLogo.Width / 2f, _darkLogo.Height / 2f), s, SpriteEffects.None, 0);
        }
        else
        {
            for (int i = 0; i < 4; i++)
                Fill(batch, new RectangleF(screen.X + 4, screen.Y + 5 + i * 7, screen.Width * (0.4f + 0.12f * ((i * 7) % 4)), 3),
                    new Color(140, 220, 255) * (0.6f * alpha * flicker));
        }
        DrawPiece(batch, Tower, Piece(Tower, Right(DeskArea) + 6, FloorY), alpha, highlighted);

        // the comic book, propped up on the desk: its cover facing out
        var book = BookArea;
        Fill(batch, new RectangleF(book.X - 2, book.Y - 2, book.Width + 4, book.Height + 4), Color.Black * alpha);
        batch.Draw(_cover, new Vector2(book.X, book.Y), null, (highlighted ? Color.White : RoomTint) * alpha, 0, Vector2.Zero,
            new Vector2(book.Width / _cover.Width, book.Height / _cover.Height), SpriteEffects.None, 0);
        Fill(batch, new RectangleF(book.X - 2, Bottom(book) - 1, book.Width + 10, 3), new Color(40, 24, 16) * alpha);
    }

    private void DrawWardrobe(ScaledSpriteBatch batch, float alpha, bool highlighted)
    {
        var area = WardrobeArea;
        if (ClosetOpen <= 0.001f)
        {
            DrawPiece(batch, Wardrobe, area, alpha, highlighted);
            return;
        }

        // open: the body, the dark inside with his suits hanging in it, and the two doors folding back
        DrawPiece(batch, Wardrobe, area, alpha, highlighted);
        var inside = new RectangleF(area.X + 3 * Px, area.Y + 3 * Px, area.Width - 6 * Px, area.Height - 12 * Px);
        Fill(batch, inside, new Color(16, 12, 16) * alpha);
        Fill(batch, new RectangleF(inside.X, inside.Y + 10, inside.Width, 3), new Color(150, 150, 160) * alpha);
        Color[] suits = { new(210, 30, 40), new(30, 30, 36), new(200, 160, 40), new(40, 60, 160), new(230, 230, 230) };
        for (int i = 0; i < suits.Length; i++)
        {
            float x = inside.X + 8 + i * (inside.Width - 16) / suits.Length;
            float sway = MathF.Sin(_clock * 2 + i) * 1.5f * ClosetOpen;
            Fill(batch, new RectangleF(x + 4 + sway, inside.Y + 14, 2, 6), new Color(150, 150, 160) * alpha);
            Fill(batch, new RectangleF(x + sway, inside.Y + 20, 12, 44), suits[i] * alpha);
            Fill(batch, new RectangleF(x + sway, inside.Y + 20, 12, 4), Color.Black * (0.3f * alpha));
        }

        // each door shrinks toward its hinge (they're swinging out toward us)
        float doorWidth = inside.Width / 2;
        float open = Math.Clamp(ClosetOpen, 0, 1);
        float shown = doorWidth * (1 - open) + 4;
        var leftSource = new Rectangle(Wardrobe.X + 3, Wardrobe.Y + 3, (Wardrobe.Width - 6) / 2, Wardrobe.Height - 12);
        var rightSource = new Rectangle(leftSource.Right, leftSource.Y, leftSource.Width, leftSource.Height);
        var tint = Lit(alpha, highlighted);
        batch.Draw(_furniture, new Vector2(inside.X - shown * open * 0.4f, inside.Y), leftSource, tint, 0, Vector2.Zero,
            new Vector2(shown / leftSource.Width, Px), SpriteEffects.None, 0);
        batch.Draw(_furniture, new Vector2(Right(inside) - shown + shown * open * 0.4f, inside.Y), rightSource, tint, 0, Vector2.Zero,
            new Vector2(shown / rightSource.Width, Px), SpriteEffects.None, 0);
    }

    private void DrawTelevision(ScaledSpriteBatch batch, float alpha, bool highlighted)
    {
        DrawPiece(batch, LowCabinet, CabinetArea, alpha, highlighted);
        DrawPiece(batch, Television, TelevisionArea, alpha, highlighted);
        // the screen: settings icons scrolling by (it's the Options menu after all)
        var screen = new RectangleF(TelevisionArea.X + 6 * Px, TelevisionArea.Y + 4 * Px, 32 * Px, 23 * Px);
        Fill(batch, screen, new Color(20, 30, 50) * alpha);
        float scan = _clock * 40 % screen.Height;
        Fill(batch, new RectangleF(screen.X, screen.Y + scan, screen.Width, 3), new Color(120, 200, 255) * (0.25f * alpha));
        for (int i = 0; i < 3; i++)
        {
            float y = screen.Y + 12 + i * 22;
            Fill(batch, new RectangleF(screen.X + 10, y, 50, 6), new Color(90, 200, 255) * (0.55f * alpha));
            float knob = 0.5f + 0.4f * MathF.Sin(_clock * (0.8f + i * 0.3f) + i);
            Fill(batch, new RectangleF(screen.X + 70, y + 2, 40, 2), new Color(90, 200, 255) * (0.4f * alpha));
            Fill(batch, new RectangleF(screen.X + 70 + 36 * knob, y - 1, 6, 8), Color.White * (0.8f * alpha));
        }
    }

    /// <summary>Moonlight through the window onto the floor, the desk lamp's warm pool, the corners in shadow</summary>
    private void DrawLight(ScaledSpriteBatch batch, float width, float height, float alpha)
    {
        // a pale beam from the window down to the floor (a slanted stack of thin strips)
        if (RunUnlocked)
        {
            for (int i = 0; i < 24; i++)
            {
                float t = i / 24f;
                float y = Bottom(WindowArea) + t * (FloorY + 40 - Bottom(WindowArea));
                float x = WindowArea.X + 10 + t * 70;
                Fill(batch, new RectangleF(x, y, WindowArea.Width - 20 + t * 40, (FloorY + 40 - Bottom(WindowArea)) / 24 + 1),
                    Moonlight * (0.05f * alpha));
            }
        }
        // the lamp's glow over the desk
        var lamp = new Vector2(DeskArea.Center.X + 20, DeskArea.Y - 30);
        for (int i = 0; i < 8; i++)
        {
            float r = 30 + i * 18;
            Fill(batch, new RectangleF(lamp.X - r, lamp.Y - r * 0.6f, r * 2, r * 1.2f), LampLight * (0.025f * alpha));
        }
        // shadowy corners
        for (int i = 0; i < 10; i++)
        {
            float w = 60 - i * 6;
            Fill(batch, new RectangleF(0, 0, w, height), Color.Black * (0.05f * alpha));
            Fill(batch, new RectangleF(width - w, 0, w, height), Color.Black * (0.05f * alpha));
            Fill(batch, new RectangleF(0, 0, width, w * 0.5f), Color.Black * (0.05f * alpha));
        }
    }

    private static float Right(RectangleF r) => r.X + r.Width;
    private static float Bottom(RectangleF r) => r.Y + r.Height;

    /// <summary>True if the point's inside the area</summary>
    public static bool Contains(RectangleF r, Point p) => p.X >= r.X && p.X < r.X + r.Width && p.Y >= r.Y && p.Y < r.Y + r.Height;

    private static Color MultiplyColor(Color a, Color b) => new(a.R * b.R / 255, a.G * b.G / 255, a.B * b.B / 255, a.A);

    private void Fill(ScaledSpriteBatch batch, RectangleF area, Color color)
        => batch.Draw(_blank, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero, new Vector2(area.Width, area.Height),
            SpriteEffects.None, 0);
}
