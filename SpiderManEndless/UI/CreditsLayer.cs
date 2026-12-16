using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// The end of the game: the credits, after the final boss. On black:
/// <list type="bullet">
/// <item>on the right, the credits scroll up (made from ASSETS.md, built into the game), timed to
/// end with the credits' song (Mothership In)</item>
/// <item>on the left, a little ending plays in a window: Spider-Man going round every place in the
/// game, tearing down the final boss's branded pylons and scrubbing his dark spider off the walls,
/// then locking up that place's boss (and, in 2099, Peter Parker)</item>
/// <item>under it, pictures: everything in Textures/Credits/ (sprites, comics,
/// concept art: drop a .png in that folder and it's in)</item>
/// </list>
/// Hold any button to speed it up; Esc (or Back) skips to the end. At the end: THE END, the outro
/// (Mothership Out), and Continue Run or Main Menu.
/// </summary>
public sealed class CreditsLayer : Layer
{
    private const int ScreenWidth = SpiderManEndlessGame.CanvasWidth;
    private const int ScreenHeight = SpiderManEndlessGame.CanvasHeight;

    // the ending's window (a little 800x480 scene, scaled down) and the pictures under it
    private static readonly RectangleF ScenePanel = new(20, 34, 360, 216);
    private const float SceneScale = 360f / 800f;
    private static readonly RectangleF PicturePanel = new(20, 284, 360, 178);

    // the credits
    private const float TextLeft = 410, TextWidth = 370;
    private const float BodyScale = 0.42f, HeadingScale = 0.6f, TitleScale = 0.85f;

    /// <summary>How long each picture shows (they cross-fade)</summary>
    private const float PictureSeconds = 5.5f;

    /// <summary>The credits take this long if the song's missing</summary>
    private const float DefaultLength = 70f;

    private static readonly Color Gold = new(255, 214, 80);
    private static readonly Color Red = new(232, 60, 60);
    private static readonly Color Body = new(225, 225, 232);
    private static readonly Color Dim = new(150, 150, 165);
    private static readonly Color SkyBlue = new(120, 195, 255);
    private static readonly Color WebWhite = new(235, 240, 245);

    /// <summary>Every place in the game, in the order he cleans them up (2099 last: where it ended)</summary>
    private static readonly StageId[] Places =
    {
        StageId.NewYork, StageId.VenomWorld, StageId.Subway, StageId.Oscorp, StageId.Grid, StageId.Underwater, StageId.Future,
    };

    private readonly float _length;
    private readonly Texture2D _spidey;
    private readonly IReadOnlyDictionary<StageId, StageArt> _stageArt;
    private readonly BossArt _bossArt;
    private readonly Action _onFinished;
    private readonly Action _onContinue;
    private readonly Action _onMenu;
    private readonly string _continueText;
    private readonly string _menuText;

    private KeyIcons _keys;     // the scroll hint's buttons
    private SpriteFont _font;
    private SpriteFont _titleFont;
    private Texture2D _webnet;           // his web net (Textures/webnet.png), shot over each boss in the ending
    private readonly List<Texture2D> _pictures = new();
    private readonly List<(string Text, SpriteFont Font, float Scale, Color Color, float Y)> _lines = new();
    private float _textHeight;

    private float _time;
    private bool _ended;
    private float _endedAt;
    private int _selected;

    /// <param name="musicLength">How long the credits' song is (the credits end with it)</param>
    /// <param name="spidey">His suit's sprite sheet</param>
    /// <param name="stageArt">How each place looks</param>
    /// <param name="bossArt">The bosses' sprites</param>
    /// <param name="onFinished">The credits are over (the outro starts and the buttons come up)</param>
    /// <param name="onContinue">Continue Run was picked</param>
    /// <param name="onMenu">Main Menu was picked</param>
    public CreditsLayer(TimeSpan musicLength, Texture2D spidey, IReadOnlyDictionary<StageId, StageArt> stageArt, BossArt bossArt,
        Action onFinished, Action onContinue, Action onMenu, string continueText = null, string menuText = null)
    {
        _length = musicLength > TimeSpan.FromSeconds(5) ? (float)musicLength.TotalSeconds : DefaultLength;
        _spidey = spidey;
        _stageArt = stageArt;
        _bossArt = bossArt;
        _onFinished = onFinished;
        _onContinue = onContinue;
        _onMenu = onMenu;
        _continueText = continueText ?? "Continue Run";
        _menuText = menuText ?? "Main Menu";
    }

    protected override void Load()
    {
        Transition.OnDuration = TimeSpan.FromSeconds(1.0);
        Transition.OffDuration = TimeSpan.FromSeconds(0.5);
        var content = Game.Content;
        _font = content.Load<SpriteFont>("Fonts/gamefont");
        _keys = new KeyIcons(content);
        _titleFont = content.Load<SpriteFont>("Fonts/titlefont");
        try
        {
            _webnet = content.Load<Texture2D>("Textures/webnet");
        }
        catch (ContentLoadException)
        {
            _webnet = null;
        }
        _lastWheel = Input.Current.Mouse.ScrollWheelValue;
        LoadPictures(content);
        LayOutCredits(ReadCredits());
    }

    // ================================================================================
    // the pictures
    // ================================================================================

    private void LoadPictures(ContentManager content)
    {
        // everything dropped in Textures/Credits (built to Content/Textures/Credits/*.xnb); only if
        // that's empty, the suits' cards instead
        var names = new List<string>();
        try
        {
            string folder = Path.Combine(content.RootDirectory, "Textures", "Credits");
            if (Directory.Exists(folder))
                names.AddRange(Directory.GetFiles(folder, "*.xnb").OrderBy(f => f)
                    .Select(f => "Textures/Credits/" + Path.GetFileNameWithoutExtension(f)));
        }
        catch (Exception)
        {
            // (no folder: the suits, below)
        }
        if (names.Count == 0)
            names.AddRange(new[] { "Textures/suit_classic", "Textures/suit_symbiote", "Textures/suit_ironspider", "Textures/suit_darkspider" });
        foreach (var name in names)
        {
            try
            {
                _pictures.Add(content.Load<Texture2D>(name));
            }
            catch (Exception)
            {
                // a missing picture is just skipped
            }
        }
        // a different order every time
        var random = new Random();
        for (int i = _pictures.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (_pictures[i], _pictures[j]) = (_pictures[j], _pictures[i]);
        }
    }

    // ================================================================================
    // the credits text (ASSETS.md)
    // ================================================================================

    private enum LineKind { Title, Heading, Subheading, Body, Gap, Closing }

    /// <summary>ASSETS.md, built into the game (see SpiderManEndless.csproj), as (kind, text) lines</summary>
    private static List<(LineKind Kind, string Text)> ReadCredits()
    {
        string markdown = null;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ASSETS.md");
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                markdown = reader.ReadToEnd();
            }
        }
        catch (Exception)
        {
            markdown = null;
        }
        markdown ??= "# Endless Web\n\nA game by Gheran\n\nSpider-Man and all related characters belong to Marvel.";

        var items = new List<(LineKind, string)>();
        string paragraph = null;
        void Flush()
        {
            if (!string.IsNullOrWhiteSpace(paragraph))
                items.Add((LineKind.Body, Clean(paragraph)));
            paragraph = null;
        }

        foreach (string raw in markdown.Replace("\r", "").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("#"))
            {
                Flush();
                int level = line.TakeWhile(c => c == '#').Count();
                string text = Clean(line[level..]);
                items.Add((LineKind.Gap, ""));
                items.Add((level == 1 ? LineKind.Title : level == 2 ? LineKind.Heading : LineKind.Subheading, text.ToUpperInvariant()));
            }
            else if (line.TrimStart().StartsWith("|"))
            {
                Flush();
                // a table row: its cells, joined (the line under the header is skipped)
                var cells = line.Trim().Trim('|').Split('|').Select(c => Clean(c)).Where(c => c.Length > 0).ToArray();
                if (cells.Length > 0 && !cells.All(c => c.Trim(':', '-', ' ').Length == 0))
                    items.Add((LineKind.Body, string.Join(" - ", cells)));
            }
            else if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
            {
                Flush();
                paragraph = line.TrimStart()[2..];
            }
            else if (line.Trim().Length == 0)
                Flush();
            else
                paragraph = paragraph == null ? line.Trim() : paragraph + " " + line.Trim();
        }
        Flush();
        items.Add((LineKind.Gap, ""));
        items.Add((LineKind.Gap, ""));
        items.Add((LineKind.Heading, "THANKS FOR PLAYING"));
        items.Add((LineKind.Closing, "New York is safe. For now."));
        return items;
    }

    /// <summary>Markdown to plain text: no links' addresses, bold, code marks or bare URLs</summary>
    private static string Clean(string text)
    {
        text = Regex.Replace(text, @"\[([^\]]*)\]\([^)]*\)", "$1");     // [text](url) -> text
        text = Regex.Replace(text, @"<https?://[^>]*>", "");             // <url>
        text = Regex.Replace(text, @"https?://\S+", "");                 // bare urls
        text = text.Replace("**", "").Replace("`", "").Replace("/*.", "/\u0001.").Replace("*", "").Replace("\u0001", "*");
        text = Regex.Replace(text, @"\(\s*\)", "");                     // what's left of a removed link
        text = Regex.Replace(text, @"\s+([.,;)])", "$1");
        text = Regex.Replace(text, @"[:,]\s*\.", ".");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        text = text.TrimEnd(',', ':', ';').Trim();
        // characters the font might not have
        return new string(text.Select(c => c is >= ' ' and <= '~' ? c : c is '—' or '–' ? '-' : c is '’' or '‘' ? '\'' : ' ').ToArray());
    }

    private void LayOutCredits(List<(LineKind Kind, string Text)> items)
    {
        _lines.Clear();
        float y = 0;
        foreach (var (kind, text) in items)
        {
            switch (kind)
            {
                case LineKind.Gap:
                    y += 22;
                    continue;
                case LineKind.Title:
                    y = AddWrapped(text, _titleFont, TitleScale, Red, y) + 14;
                    break;
                case LineKind.Heading:
                    y = AddWrapped(text, _font, HeadingScale, Gold, y) + 8;
                    break;
                case LineKind.Closing:
                    // the last line, in blue so it stands out on the black
                    y = AddWrapped(text, _font, HeadingScale * 0.9f, SkyBlue, y) + 8;
                    break;
                case LineKind.Subheading:
                    y = AddWrapped(text, _font, HeadingScale * 0.8f, Red, y) + 4;
                    break;
                default:
                    y = AddWrapped(text, _font, BodyScale, Body, y) + 8;
                    break;
            }
        }
        _textHeight = y;
    }

    /// <summary>Adds a paragraph, broken into lines that fit, centered; returns the y under it</summary>
    private float AddWrapped(string text, SpriteFont font, float scale, Color color, float y)
    {
        float lineHeight = font.LineSpacing * scale;
        string line = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string tryLine = line.Length == 0 ? word : line + " " + word;
            if (Measure(font, tryLine) * scale > TextWidth && line.Length > 0)
            {
                _lines.Add((line, font, scale, color, y));
                y += lineHeight;
                line = word;
            }
            else
                line = tryLine;
        }
        if (line.Length > 0)
        {
            _lines.Add((line, font, scale, color, y));
            y += lineHeight;
        }
        return y;
    }

    /// <summary>A string's width, skipping characters the font doesn't have</summary>
    private static float Measure(SpriteFont font, string text)
    {
        try
        {
            return font.MeasureString(text).X;
        }
        catch (ArgumentException)
        {
            return font.MeasureString(new string(text.Where(c => font.Characters.Contains(c)).ToArray())).X;
        }
    }

    // ================================================================================
    // update and input
    // ================================================================================

    /// <summary>
    /// Where the credits are scrolled to: how far the text has moved up from just under the bottom
    /// of the screen. It moves on its own, timed to end with the song (with "THE END" in the
    /// middle of the right side), until the player scrolls it themselves (mouse wheel, up/down,
    /// the stick): then it's theirs, to read at their own pace
    /// </summary>
    private float _scroll;

    /// <summary>True once the player has scrolled: it stops moving on its own</summary>
    private bool _manual;

    /// <summary>
    /// True from when the buttons come up until it's glided down to the end (THANKS FOR PLAYING,
    /// New York is safe and THE END over the buttons), wherever the player had scrolled it to.
    /// Scrolling again takes it back
    /// </summary>
    private bool _settling;

    private int _lastWheel;

    /// <summary>
    /// How far the credits travel: from under the bottom until "THE END" sits just above where the
    /// buttons come up, with THANKS FOR PLAYING and New York is safe right over it
    /// </summary>
    private float Travel => _textHeight + 40 + 110;

    /// <summary>How far one notch of the mouse wheel, and holding up/down for a second, scroll</summary>
    private const float WheelStep = 60f, HoldSpeed = 360f;

    /// <summary>True while confirm / space / A is held (the credits go faster)</summary>
    private bool FastForwarding()
    {
        var keys = Input.Current.Keyboard;
        if (keys.IsKeyDown(Keys.Space) || keys.IsKeyDown(Keys.Enter))
            return true;
        for (int pad = 0; pad < InputState.MaxGamePads; pad++)
        {
            var state = Input.Current.GamePad(pad);
            if (state.IsConnected && state.IsButtonDown(Buttons.A))
                return true;
        }
        return false;
    }

    /// <summary>Up/down held right now: -1 (scroll back up), +1 (on down), or 0</summary>
    private float HeldScroll()
    {
        var keys = Input.Current.Keyboard;
        float held = 0;
        if (keys.IsKeyDown(Keys.Up) || keys.IsKeyDown(Keys.W) || keys.IsKeyDown(Keys.PageUp))
            held -= keys.IsKeyDown(Keys.PageUp) ? 3 : 1;
        if (keys.IsKeyDown(Keys.Down) || keys.IsKeyDown(Keys.S) || keys.IsKeyDown(Keys.PageDown))
            held += keys.IsKeyDown(Keys.PageDown) ? 3 : 1;
        for (int pad = 0; pad < InputState.MaxGamePads; pad++)
        {
            var state = Input.Current.GamePad(pad);
            if (!state.IsConnected)
                continue;
            if (state.IsButtonDown(Buttons.DPadUp))
                held -= 1;
            if (state.IsButtonDown(Buttons.DPadDown))
                held += 1;
            float stick = -state.ThumbSticks.Left.Y;
            if (MathF.Abs(stick) > 0.25f)
                held += stick;
        }
        return held;
    }

    public override void Update(GameTime gameTime)
    {
        float dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        bool fast = !_ended && FastForwarding() && _time > 1;
        _time += dt * (fast ? 5 : 1);

        // the player scrolling it themselves
        int wheel = Input.Current.Mouse.ScrollWheelValue;
        int notches = (_lastWheel - wheel) / 120;
        if (_time > 0.2f && wheel != _lastWheel)
        {
            _scroll += (_lastWheel - wheel) / 120f * WheelStep;
            _manual = true;
            _settling = false;
        }
        _lastWheel = wheel;
        _ = notches;
        float held = HeldScroll();
        if (held != 0)
        {
            _scroll += held * HoldSpeed * dt;
            _manual = true;
            _settling = false;
        }

        // or on its own, timed to the song
        if (_settling)
        {
            // gliding down to the end once the buttons are up
            _scroll += (Travel - _scroll) * (1 - MathF.Exp(-5 * dt));
            if (Travel - _scroll < 0.5f)
            {
                _scroll = Travel;
                _settling = false;
            }
        }
        else if (!_manual)
            _scroll = Math.Clamp(_time / _length, 0f, 1f) * Travel;
        _scroll = Math.Clamp(_scroll, 0, Travel);

        if (!_ended && _time >= _length)
            End();
    }

    private void End()
    {
        if (_ended)
            return;
        _ended = true;
        _settling = true;
        _time = MathF.Max(_time, _length);
        _endedAt = _time;
        _selected = 0;
        _onFinished?.Invoke();
    }

    /// <summary>The buttons at the end: Continue Run and Main Menu after the final boss, just Back from the menu</summary>
    private (Rectangle Bounds, string Text, Action Pressed)[] EndButtons()
    {
        float center = TextLeft + TextWidth / 2;
        if (_onContinue == null)
            return new[] { (new Rectangle((int)(center - 75), ScreenHeight - 58, 150, 40), "Back", _onMenu) };
        return new[]
        {
            (new Rectangle((int)(center - 160), ScreenHeight - 58, 150, 40), _continueText, _onContinue),
            (new Rectangle((int)(center + 10), ScreenHeight - 58, 150, 40), _menuText, _onMenu),
        };
    }

    public override void HandleInput(GameTime gameTime)
    {
        if (Ui.WasPressed(UiControl.Cancel))
        {
            if (_onContinue == null)
            {
                // from the menu: Back, any time
                Theme.Sounds.Play(UiSound.Cancel);
                _onMenu?.Invoke();
                return;
            }
            if (!_ended)
            {
                Theme.Sounds.Play(UiSound.Cancel);
                End();
                return;
            }
        }
        if (!_ended || _time - _endedAt < 0.8f)
            return;     // (so a held button doesn't pick something the moment they show up)

        var buttons = EndButtons();
        if (Ui.WasPressed(UiControl.Left))
        {
            _selected = Math.Max(0, _selected - 1);
            Theme.Sounds.Play(UiSound.Move);
        }
        if (Ui.WasPressed(UiControl.Right))
        {
            _selected = Math.Min(buttons.Length - 1, _selected + 1);
            Theme.Sounds.Play(UiSound.Move);
        }

        var mouse = Input.MousePosition;
        int over = Array.FindIndex(buttons, b => b.Bounds.Contains(mouse));
        if (over >= 0)
        {
            Stack.RequestHandCursor();
            if (Input.MouseMoved)
                _selected = over;
        }

        if (Ui.WasPressed(UiControl.Confirm) || (over >= 0 && Input.WasLeftClicked))
        {
            if (over >= 0 && Input.WasLeftClicked)
                _selected = over;
            Theme.Sounds.Play(UiSound.Confirm);
            buttons[Math.Clamp(_selected, 0, buttons.Length - 1)].Pressed?.Invoke();
        }
    }

    // ================================================================================
    // drawing
    // ================================================================================

    public override void Draw(GameTime gameTime)
    {
        Stack.FillScreen(Color.Black);
        float alpha = Transition.Alpha;

        DrawEnding(alpha);
        DrawPictures(alpha);
        DrawCredits(alpha);
        if (_ended)
            DrawButtons(alpha);
    }

    // ---- the credits scrolling up on the right (ending with THE END) ----

    private void DrawCredits(float alpha)
    {
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        float center = TextLeft + TextWidth / 2;
        // leave room at the bottom for the buttons once they're up
        float bottom = _ended ? ScreenHeight - 70 : ScreenHeight;
        foreach (var (text, font, scale, color, y) in _lines)
        {
            float screenY = ScreenHeight - _scroll + y;
            if (screenY < -40 || screenY > bottom + 10)
                continue;
            // fading in at the bottom, out at the top
            float edge = Math.Clamp(MathF.Min(screenY / 40f, (bottom - screenY) / 40f), 0f, 1f);
            float width = Measure(font, text) * scale;
            try
            {
                SpriteBatch.DrawString(font, text, new Vector2(MathF.Round(center - width / 2), MathF.Round(screenY)),
                    color * (alpha * edge), 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            }
            catch (ArgumentException)
            {
                // (a character the font doesn't have: skip the line rather than crash)
            }
        }

        // THE END, after the last line
        {
            float screenY = ScreenHeight - _scroll + _textHeight + 40;
            const string end = "THE END";
            var size = _titleFont.MeasureString(end);
            if (screenY > -60 && screenY < bottom + 40)
                SpriteBatch.DrawString(_titleFont, end, new Vector2(center, screenY), Red * alpha, 0, size / 2, 1.3f, SpriteEffects.None, 0);
        }

        // how to scroll, until they have (and a little bar showing where they are)
        float progress = Travel > 0 ? _scroll / Travel : 0;
        Fill(new RectangleF(ScreenWidth - 8, 20 + (ScreenHeight - 120) * progress, 3, 60), Dim * (0.5f * alpha));
        if (!_manual && _time < 8)
        {
            // (with the buttons drawn: the keyboard's, or the gamepad's if that's what's in use)
            string hint = SpiderManEndless.Input.InputGlyphs.UsingGamePad
                ? "{PAD_DPAD} scroll at your own pace     hold {PAD_A} faster"
                : "Mouse wheel / {UP} {DOWN} scroll at your own pace     hold {SPACE} faster";
            float hintAlpha = Math.Clamp(MathF.Min(_time - 0.5f, 8 - _time), 0f, 1f);
            float hintWidth = _keys.Measure(_font, hint, 0.32f);
            _keys.DrawLine(SpriteBatch, _font, hint, new Vector2(MathF.Round(center - hintWidth / 2), 8), 0.32f,
                Dim * (alpha * hintAlpha));
        }
        SpriteBatch.End();
    }

    // ---- the buttons at the end ----

    private void DrawButtons(float alpha)
    {
        float t = _time - _endedAt;
        float show = Math.Clamp((t - 0.3f) / 0.5f, 0f, 1f) * alpha;
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        var buttons = EndButtons();
        for (int i = 0; i < buttons.Length; i++)
            DrawButton(buttons[i].Bounds, buttons[i].Text, i == _selected, show);
        SpriteBatch.End();
    }

    private void DrawButton(Rectangle bounds, string text, bool selected, float alpha)
    {
        float pulse = selected ? 0.75f + 0.25f * MathF.Sin(_time * 6) : 0;
        Fill(new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            Color.Lerp(new Color(40, 14, 18), new Color(170, 30, 36), selected ? 0.6f + 0.4f * pulse : 0.15f) * alpha);
        var edge = (selected ? Color.White : Dim) * alpha;
        Fill(new RectangleF(bounds.X, bounds.Y, bounds.Width, 2), edge);
        Fill(new RectangleF(bounds.X, bounds.Bottom - 2, bounds.Width, 2), edge);
        Fill(new RectangleF(bounds.X, bounds.Y, 2, bounds.Height), edge);
        Fill(new RectangleF(bounds.Right - 2, bounds.Y, 2, bounds.Height), edge);
        var size = _font.MeasureString(text) * 0.5f;
        SpriteBatch.DrawString(_font, text, new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2),
            (selected ? Color.White : Body) * alpha, 0, Vector2.Zero, 0.5f, SpriteEffects.None, 0);
    }

    // ---- the pictures, under the ending ----

    private void DrawPictures(float alpha)
    {
        if (_pictures.Count == 0)
            return;
        float k = _time / PictureSeconds;
        int index = (int)k % _pictures.Count;
        float within = k - MathF.Floor(k);
        // fade in and out
        float fade = Math.Clamp(MathF.Min(within / 0.12f, (1 - within) / 0.12f), 0f, 1f);

        SpriteBatch.Begin(samplerState: SamplerState.PointClamp);
        DrawFrame(PicturePanel, alpha * 0.8f);
        var picture = _pictures[index];
        // as big as fits in the panel (whole pixels where it can, so pixel art stays sharp)
        float scale = MathF.Min((PicturePanel.Width - 12) / picture.Width, (PicturePanel.Height - 12) / picture.Height);
        if (scale >= 1)
            scale = MathF.Floor(scale);
        var size = new Vector2(picture.Width, picture.Height) * scale;
        var at = new Vector2(PicturePanel.X + (PicturePanel.Width - size.X) / 2, PicturePanel.Y + (PicturePanel.Height - size.Y) / 2);
        // a slow drift, like a documentary
        at += new Vector2(0, 3 * MathF.Sin(_time * 0.7f));
        SpriteBatch.Draw(picture, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), null, Color.White * (alpha * fade), 0,
            Vector2.Zero, scale, SpriteEffects.None, 0);
        SpriteBatch.End();
    }

    private void DrawFrame(RectangleF panel, float alpha)
    {
        var edge = new Color(70, 20, 26) * alpha;
        Fill(new RectangleF(panel.X - 2, panel.Y - 2, panel.Width + 4, 2), edge);
        Fill(new RectangleF(panel.X - 2, panel.Y + panel.Height, panel.Width + 4, 2), edge);
        Fill(new RectangleF(panel.X - 2, panel.Y, 2, panel.Height), edge);
        Fill(new RectangleF(panel.X + panel.Width, panel.Y, 2, panel.Height), edge);
    }

    // ---- the ending, in its window: one place after another ----

    private void DrawEnding(float alpha)
    {
        float each = _length / Places.Length;
        float time = MathF.Min(_time, _length - 0.001f);
        int index = Math.Clamp((int)(time / each), 0, Places.Length - 1);
        float t = (time - index * each) / each;         // 0 to 1 through this place
        var place = Places[index];

        // the scene: an 800x480 stage, shrunk into the window
        var view = Matrix.CreateScale(SceneScale) * Matrix.CreateTranslation(ScenePanel.X, ScenePanel.Y, 0);
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: view);
        DrawPlace(place, t, time);
        // fade between places
        float fade = Math.Clamp(MathF.Min(t / 0.06f, (1 - t) / 0.06f), 0f, 1f);
        if (_ended)
            fade = 0;
        Fill(new RectangleF(0, 0, 800, 480), Color.Black * (1 - fade * alpha));
        SpriteBatch.End();

        // the frame and the place's name under it
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        // black over everything outside the box: the scene is only seen through it
        var p = ScenePanel;
        Fill(new RectangleF(-2000, -2000, 2000 + p.X, 6000), Color.Black);
        Fill(new RectangleF(p.X + p.Width, -2000, 4000, 6000), Color.Black);
        Fill(new RectangleF(p.X, -2000, p.Width, 2000 + p.Y), Color.Black);
        Fill(new RectangleF(p.X, p.Y + p.Height, p.Width, 4000), Color.Black);
        DrawFrame(ScenePanel, alpha);
        string name = StageDirector.ProfileFor(place).Name;
        var size = _font.MeasureString(name) * 0.45f;
        SpriteBatch.DrawString(_font, name, new Vector2(ScenePanel.X + 4, ScenePanel.Y + ScenePanel.Height + 6), Gold * (alpha * fade),
            0, Vector2.Zero, 0.45f, SpriteEffects.None, 0);
        string job = t < 0.45f ? "Cleaning up" : "Locking up";
        var jobSize = _font.MeasureString(job) * 0.38f;
        SpriteBatch.DrawString(_font, job, new Vector2(ScenePanel.X + ScenePanel.Width - jobSize.X - 4, ScenePanel.Y + ScenePanel.Height + 8),
            Dim * (alpha * fade), 0, Vector2.Zero, 0.38f, SpriteEffects.None, 0);
        _ = size;
        SpriteBatch.End();
    }

    private const float Floor = 380;

    /// <summary>One place: his pylons torn down and his marks scrubbed off, then its boss locked up</summary>
    private void DrawPlace(StageId place, float t, float time)
    {
        StageArt art = null;
        _stageArt?.TryGetValue(place, out art);
        double scroll = time * 20;      // the city drifting by slowly behind

        // the place's skyline, and a roof along the bottom
        if (art?.Backdrop != null)
            art.Backdrop.Draw(SpriteBatch, scroll, 0, 0, 800);
        else
            Fill(new RectangleF(0, 0, 800, 480), new Color(20, 22, 44));
        Fill(new RectangleF(0, Floor, 800, 100), new Color(26, 26, 34));
        Fill(new RectangleF(0, Floor, 800, 4), new Color(90, 90, 110));
        for (float x = 20; x < 800; x += 64)
            Fill(new RectangleF(x, Floor + 24, 26, 18), new Color(255, 214, 120) * 0.25f);

        if (t < 0.45f)
            DrawCleanup(art, t / 0.45f);
        else
            DrawLockup(place, (t - 0.45f) / 0.55f);
    }

    /// <summary>
    /// The clean-up: his dark spider glowing on the skyline and two of his pylons on the roof.
    /// Spider-Man swings in, webs each pylon away, and the marks fade as he passes
    /// </summary>
    private void DrawCleanup(StageArt art, float k)
    {
        var logo = _bossArt?.DarkLogo;
        // the marks in the sky, gone one after another
        if (logo != null)
        {
            for (int i = 0; i < 3; i++)
            {
                float gone = Math.Clamp((k - (0.35f + i * 0.18f)) / 0.12f, 0f, 1f);
                var at = new Vector2(180 + i * 220, 120 + 30 * (i % 2));
                if (gone < 1)
                    SpriteBatch.Draw(logo, at, null, Color.White * (0.8f * (1 - gone)), 0, new Vector2(16, 32), 2.4f, SpriteEffects.None, 0);
                if (gone > 0 && gone < 1)
                    Sparkle(at, 50 * gone, 1 - gone);
            }
        }

        // his pylons on the roof, yanked off one at a time
        var pylon = art?.Pylon;
        for (int i = 0; i < 2; i++)
        {
            float pull = Math.Clamp((k - (0.45f + i * 0.22f)) / 0.18f, 0f, 1f);
            var at = new Vector2(430 + i * 190, Floor) + new Vector2(260 * pull, -420 * pull * pull);
            float spin = pull * 9;
            if (pull >= 1)
                continue;
            if (pylon != null)
                SpriteBatch.Draw(pylon.Texture, at, pylon.Frame(0), new Color(150, 120, 130), spin, pylon.Bottom, pylon.Scale,
                    SpriteEffects.None, 0);
            else
                Fill(new RectangleF(at.X - 17, at.Y - 62, 34, 62), new Color(90, 70, 80));
            if (logo != null)
                SpriteBatch.Draw(logo, at - new Vector2(0, 31), null, Color.White, spin, new Vector2(16, 32), 0.7f, SpriteEffects.None, 0);
            // the web pulling it
            if (pull > 0)
                Line(SpideyHand(k), at - new Vector2(0, 40), WebWhite, 3);
        }

        // Spider-Man: swings in, lands, and webs the pylons away
        if (_spidey == null)
            return;
        if (k < 0.3f)
        {
            float s = k / 0.3f;
            var hand = new Vector2(-60 + 330 * s, 150 + 110 * MathF.Sin(s * MathF.PI));
            var frame = SpiderFrames.SwingFor(40 - 80 * s);
            Line(hand, new Vector2(hand.X + 120 - 160 * s, -10), WebWhite, 3);
            Sprite(frame, hand);
        }
        else
        {
            var feet = new Vector2(270, Floor);
            bool shooting = k > 0.42f && k < 0.95f;
            Sprite(shooting ? SpiderFrames.WebShoot[^1] : SpiderFrames.Standing, feet);
        }
    }

    /// <summary>Where his hand is while he webs the pylons away (where the webs come from)</summary>
    private static Vector2 SpideyHand(float k) => new(300, Floor - 40);

    /// <summary>
    /// The lock-up: the place's boss (2099: Peter Parker) webbed up on the roof, and a cell drops
    /// down over him. Spider-Man stands by
    /// </summary>
    private void DrawLockup(StageId place, float k)
    {
        var boss = Bosses.ForStage(place) ?? BossId.Rhino;
        var feet = new Vector2(540, Floor);

        if (_bossArt != null)
        {
            var layout = BossSheets.For(boss);
            string animation = boss == BossId.FinalBoss ? "peter" : layout.Has("hurt") ? "hurt" : "idle";
            int frame = layout[animation][0];
            var sheet = _bossArt.Sheet(boss);
            // squeezed down a little if he's huge (Doc Ock), so he fits in his cell
            float fit = MathF.Min(1, 240 / (layout.CellHeight * layout.Scale));
            SpriteBatch.Draw(sheet, feet, layout.Cell(frame), Color.White, 0, layout.Anchor, layout.Scale * fit, SpriteEffects.None, 0);
        }

        // webbed up: Spider-Man shoots a web net at him, and it pins him there
        var hand = new Vector2(330, Floor - 52);
        var body = new Vector2(feet.X, Floor - 70);
        const float shot = 0.22f;
        if (k < shot)
        {
            float s = Math.Clamp((k - 0.04f) / (shot - 0.04f), 0f, 1f);
            if (s > 0)
            {
                var at = Vector2.Lerp(hand, body, s) - new Vector2(0, 40 * MathF.Sin(s * MathF.PI));
                Line(hand, at, WebWhite * 0.8f, 2);
                WebNet(at, 1.4f + 1.6f * s, s * 10, 1);
            }
        }
        else
        {
            // stuck over him, settling with a little wobble
            float settle = Math.Clamp((k - shot) / 0.08f, 0f, 1f);
            float wobble = (1 - settle) * 0.15f * MathF.Sin(k * 120);
            WebNet(body, 4.2f + wobble, 0.1f, 1);
        }

        // the cell coming down over him
        float drop = Math.Clamp((k - 0.35f) / 0.2f, 0f, 1f);
        drop = 1 - (1 - drop) * (1 - drop);
        float top = Floor - 280 - 400 * (1 - drop);
        var bars = new Color(120, 124, 136);
        var barsDark = new Color(50, 52, 60);
        Fill(new RectangleF(feet.X - 110, top, 220, 14), barsDark);
        Fill(new RectangleF(feet.X - 110, top + 266, 220, 14), barsDark);
        for (float x = feet.X - 104; x <= feet.X + 104; x += 26)
        {
            Fill(new RectangleF(x - 1, top + 10, 8, 262), barsDark);
            Fill(new RectangleF(x, top + 10, 4, 262), bars);
        }
        if (drop >= 1 && k < 0.62f)
            Sparkle(new Vector2(feet.X, Floor - 4), 90 * (k - 0.55f) / 0.07f, 1);

        // Spider-Man beside it
        if (_spidey != null)
            Sprite(k < 0.35f ? SpiderFrames.WebShoot[^1] : SpiderFrames.Standing, new Vector2(300, Floor));
    }

    // ---- drawing helpers (in the scene's own 800x480 units) ----

    private void Sprite(SpiderFrames.Frame frame, Vector2 at)
        => SpriteBatch.Draw(_spidey, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), frame.Source, Color.White, 0, frame.Origin, 2f,
            SpriteEffects.None, 0);

    /// <summary>His web net (or, if the picture's missing, a web drawn with lines)</summary>
    private void WebNet(Vector2 center, float scale, float rotation, float alpha)
    {
        if (_webnet != null)
        {
            SpriteBatch.Draw(_webnet, center, null, Color.White * alpha, rotation, new Vector2(_webnet.Width / 2f, _webnet.Height / 2f),
                scale, SpriteEffects.None, 0);
            return;
        }
        float r = 16 * scale;
        for (int i = 0; i < 8; i++)
        {
            float a = rotation + i * MathF.PI / 4;
            Line(center, center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, WebWhite * alpha, 2);
        }
    }

    /// <summary>A little burst of white lines, for something being scrubbed off or slamming down</summary>
    private void Sparkle(Vector2 at, float radius, float alpha)
    {
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.PI / 4 + 0.3f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            Line(at + dir * radius * 0.5f, at + dir * radius, Color.White * alpha, 3);
        }
    }

    private void Fill(RectangleF area, Color color)
        => SpriteBatch.Draw(Stack.BlankTexture, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero,
            new Vector2(area.Width, area.Height), SpriteEffects.None, 0);

    private void Line(Vector2 from, Vector2 to, Color color, float width)
    {
        var d = to - from;
        if (d.LengthSquared() < 0.01f)
            return;
        SpriteBatch.Draw(Stack.BlankTexture, from, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f),
            new Vector2(d.Length(), width), SpriteEffects.None, 0);
    }
}
