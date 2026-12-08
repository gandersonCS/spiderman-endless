using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Audio;
using SpiderManEndless.Settings;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// The opening cutscene. Timed to the intro music (Audio/Music/Intro, about 8.9 seconds):
/// <list type="number">
/// <item>Spider-Man flips into frame and lands on a rooftop, under "A GAME BY GHERAN" floating
/// in the sky among the distant buildings, then runs for the edge</item>
/// <item>he leaps the gap and crawls straight up the side of a tall building, past the Marvel
/// disclaimer spray-painted on its wall as graffiti, while the camera follows him up</item>
/// <item>at the top he vaults onto the roof, sprints, leaps off and web-swings past a giant
/// Bugle billboard that says "SPIDER-MAN in...", lets go and flies off the top of the screen</item>
/// <item>fade to black, and the title screen takes over (where he's hanging from his web)</item>
/// </list>
/// Any button skips it.
/// </summary>
/// <remarks>
/// <para>
/// It doesn't start (or start the music) the moment it's created: it waits, on black, until the
/// window is really up and running smoothly. See <see cref="UpdateWaiting"/> for why.
/// </para>
/// <para>
/// The whole thing is scripted: everything is worked out from the time since it started, so it
/// plays the same way every time. Positions are in "scene" units, which match the 800x480
/// screen pixels (the camera only moves, it doesn't zoom). The rooftops use the same tiles as
/// the runner, and Spider-Man the same frames as the game and the main menu.
/// </para>
/// </remarks>
public sealed class IntroLayer : Layer
{
    // ======================= timeline (seconds) =======================

    private const float EnterEnd = 0.6f;        // flips in from the left onto the first roof
    private const float LandEnd = 0.9f;         // landing crouch
    private const float RunEnd = 2.0f;          // runs to the edge
    private const float GapJumpEnd = 2.4f;      // leaps the gap onto the tall building's wall
    private const float ClimbEnd = 5.1f;        // crawls up the wall, past the disclaimer
    private const float VaultEnd = 5.4f;        // flips up over the ledge onto the roof
    private const float RoofRunEnd = 5.95f;     // sprints across the roof
    private const float LeapEnd = 6.2f;         // leaps off; the web fires at the end of this
    private const float SwingEnd = 7.3f;        // swings past the Bugle sign, then lets go
    private const float Length = 8.85f;         // the end of the music

    /// <summary>How long the fade in from black at the start takes</summary>
    private const float FadeInSeconds = 0.35f;

    /// <summary>How long the fade to black at the end takes</summary>
    private const float FadeOutSeconds = 0.45f;

    /// <summary>Presses in the first moment are ignored, so a button held from launching doesn't skip it</summary>
    private const float SkipDelay = 0.25f;

    // camera (the top-left of the screen, in scene units) at each moment; it eases between them
    private static readonly (float Time, Vector2 Position)[] CameraKeys =
    {
        (0.0f, new Vector2(0, 0)),
        (1.3f, new Vector2(0, 0)),
        (2.3f, new Vector2(250, -20)),
        (3.3f, new Vector2(330, -300)),
        (4.4f, new Vector2(340, -380)),
        (5.2f, new Vector2(420, -640)),
        (6.0f, new Vector2(760, -760)),
        (7.0f, new Vector2(1088, -740)),
    };

    // ======================= the scene =======================

    private const int ScreenWidth = SpiderManEndlessGame.CanvasWidth;
    private const int ScreenHeight = SpiderManEndlessGame.CanvasHeight;

    /// <summary>Size of a rooftop tile, same as in the game (16px tiles drawn 2x)</summary>
    private const int Tile = 32;

    /// <summary>Spider-Man's size: 2 scene units per sprite sheet pixel, same as in the game</summary>
    private const float SpideyScale = 2f;

    // buildings, by tile: left column, width, roof row, and style (the game's 3 tile panels)
    private readonly record struct Building(int Column, int Width, int RoofRow, int Style)
    {
        public float Left => Column * Tile;
        public float Right => (Column + Width) * Tile;
        public float Roof => RoofRow * Tile;
    }

    private static readonly Building First = new(-2, 19, 10, 0);     // x -64..544, roof at 320 (blue)
    private static readonly Building Tall = new(19, 15, -14, 2);     // x 608..1088, roof at -448 (red)
    private static readonly Building Last = new(38, 22, -10, 1);     // x 1216..1920, roof at -320 (green)

    // each building style is a 3-column panel in the tileset: roof row, row under the roof, body row
    // (same as WorldView)
    private static readonly (int FirstColumn, int RoofRow, int SecondRow, int BodyRow)[] Panels =
    {
        (2, 1, 2, 2),       // blue
        (8, 1, 2, 5),       // green
        (12, 1, 2, 5),      // red
    };

    private static readonly Rectangle WindowSource = new(32, 160, 32, 32);
    private static readonly Color BuildingOutline = new(8, 8, 14);
    private static readonly Color RoofRim = new Color(255, 225, 200) * 0.45f;
    private static readonly Color NightFill = new(18, 18, 40);
    private static readonly Color WebColor = new(235, 240, 245);

    // ---- Daily Bugle billboards (Textures/daily_bugle_board: 3 frames of 50x60, lights flickering) ----
    private const int BoardFrameWidth = 50, BoardFrameHeight = 60, BoardFrames = 3;
    private static readonly Rectangle BoardScreen = new(1, 10, 48, 19);     // the white face, on a frame

    private static readonly Color BoardInk = new(6, 0, 74);          // same navy as the legs
    private static readonly Color BoardRed = new(214, 24, 24);

    private readonly record struct Board(float X, float Top, float Scale)
    {
        public RectangleF Face => new(X + BoardScreen.X * Scale, Top + BoardScreen.Y * Scale,
            BoardScreen.Width * Scale, BoardScreen.Height * Scale);
    }

    private static readonly Board TitleBoard = new(1288, -620, 8);         // on the last roof

    // ---- "A GAME BY GHERAN", floating in the sky ----
    // It's drawn in among the skyline layers (in front of the far buildings, behind the near ones)
    // and slides with them, so it looks like it's out there over the city. It fades away before
    // the camera has moved far enough for it to peek out from behind the tall building
    private const int CreditLayer = 2;                       // drawn just after this skyline layer
    private static readonly Vector2 CreditCenter = new(310, 118);    // on screen, before the camera moves
    private const float CreditFadeFrom = 2.3f, CreditFadeTo = 2.8f;
    private static readonly Color CreditOrange = new(255, 136, 20);
    private static readonly Color CreditOutline = new(12, 8, 24);

    // ---- the disclaimer, spray-painted on the tall building ----
    // the buttonfont only has capitals, numbers and a little punctuation (no &, no (c))
    private readonly record struct Tag(string Text, float HeightShare, Color Fill, float Degrees);

    private static readonly RectangleF GraffitiArea = new(630, -312, 436, 262);     // on the wall, scene units
    private static readonly Tag[] GraffitiLines =
    {
        new("SPIDER-MAN AND ALL RELATED", 0.13f, new Color(245, 245, 235), -4),
        new("CHARACTERS ARE PROPERTY OF", 0.13f, new Color(245, 245, 235), -3),
        new("MARVEL", 0.27f, new Color(235, 30, 40), -5),
        new("UNOFFICIAL FAN GAME - NOT AFFILIATED", 0.1f, new Color(255, 214, 40), -2),
        new("WITH OR ENDORSED BY MARVEL", 0.1f, new Color(90, 220, 255), -3),
    };
    private static readonly Color GraffitiOutline = new(10, 10, 16);

    // ---- the swing ----
    private static readonly Vector2 Anchor = new(1460, -1020);      // where the web sticks (off the top of the screen)
    private const float RopeLength = 600;
    private const float SwingFromDegrees = -40, SwingToDegrees = 40;     // he lets go at the far side
    private const float SwingAmplitudeDegrees = 62;     // the full pendulum swing these are part of
    private const float Gravity = 1100;                 // after letting go (scene units/s^2)

    // ---- crawling up the wall: the "Crawling (any surface)" row, turned on its side ----
    private const int CrawlBaseline = 844;
    private static SpiderFrames.Frame Crawl(int x, int width, int height)
        => new(new Rectangle(x, 826, width, height), new Vector2(width / 2f, CrawlBaseline - 826));

    private static readonly SpiderFrames.Frame[] Crawling =
    {
        Crawl(11, 58, 18), Crawl(87, 44, 18), Crawl(145, 49, 18),
        Crawl(212, 55, 19), Crawl(286, 46, 20), Crawl(352, 52, 19),
    };

    // where he is at the key moments (his feet, unless it says otherwise)
    private static readonly Vector2 EnterFrom = new(-60, 180);
    private static readonly Vector2 LandAt = new(140, First.Roof);
    private static readonly Vector2 RunTo = new(First.Right - 32, First.Roof);
    private const float ClimbFromY = 262, ClimbToY = -420;      // his middle, on the wall
    private static readonly Vector2 VaultTo = new(Tall.Left + 68, Tall.Roof);
    private static readonly Vector2 RoofRunTo = new(1010, Tall.Roof);

    // every gamepad button, for "press any button to skip"
    private static readonly Buttons[] AllButtons = Enum.GetValues<Buttons>();

    private readonly GameAudio _audio;
    private readonly Action _onStarted;
    private readonly Action _onFinished;
    private Texture2D _tileset;
    private Texture2D _boardSheet;
    private Texture2D _spidey;
    private Texture2D[] _skyline;
    private SpriteFont _bigButtonFont;     // the button and title fonts at a big size, so big text
    private SpriteFont _bigTitleFont;      // is drawn near its real size (scaling small text up blurs it)
    private float _time;
    private float _previousTime;
    private bool _finished;

    // ---- waiting for the window (see UpdateWaiting) ----
    private bool _started;
    private double _startedAt;
    private readonly System.Diagnostics.Stopwatch _realClock = new();
    private double _lastDrawSeconds = -1;
    private int _framesDrawn;
    private float _smoothFor;          // how long frames have been arriving smoothly, in real seconds
    private float _waited;             // how long we've waited altogether

    /// <summary>The window must have been running smoothly this long before the cutscene starts</summary>
    private const float SmoothSecondsNeeded = 0.25f;

    /// <summary>A frame taking longer than this (real time) means things aren't running smoothly yet</summary>
    private const double SmoothFrameSeconds = 1.0 / 20;

    /// <summary>Start anyway after this long, so it can never get stuck on a black screen</summary>
    private const float MaxWaitSeconds = 1.5f;

    /// <param name="audio">Plays the sound effects</param>
    /// <param name="onStarted">Called once the window is up and the cutscene actually starts (start the music here)</param>
    /// <param name="onFinished">Called once, when the cutscene ends or someone skips it</param>
    public IntroLayer(GameAudio audio, Action onStarted, Action onFinished)
    {
        _audio = audio;
        _onStarted = onStarted;
        _onFinished = onFinished;
    }

    protected override void Load()
    {
        Transition.OnDuration = TimeSpan.FromSeconds(0.35);
        Transition.OffDuration = TimeSpan.FromSeconds(0.5);

        var content = Game.Content;
        _tileset = content.Load<Texture2D>("Textures/tileset_city_free");
        _boardSheet = content.Load<Texture2D>("Textures/daily_bugle_board");
        _bigButtonFont = content.Load<SpriteFont>("Fonts/buttonfont_large");
        _bigTitleFont = content.Load<SpriteFont>("Fonts/titlefont_large");
        _skyline = Enumerable.Range(1, 5).Select(i => content.Load<Texture2D>($"Textures/night{i}")).ToArray();

        // in whichever suit he's wearing
        var costume = Costumes.Equipped(Game.Services.GetService<SaveFile>());
        _spidey = content.Load<Texture2D>(costume.SpriteSheet);
    }

    public override void Update(GameTime gameTime)
    {
        if (!_started)
            return;     // still waiting for the window (Draw keeps an eye on it)

        // capped, so a slow frame (e.g. while loading) doesn't jump the scene ahead of the music
        float dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        _previousTime = _time;
        // kept to the real clock, like the music: on a slow machine the game's own clock falls behind,
        // and the scene ran on well past the end of the song
        _time = MathF.Max(_time + dt, (float)(_realClock.Elapsed.TotalSeconds - _startedAt));

        // sound effects, as each moment passes
        if (Passed(EnterEnd) || Passed(RunEnd) || Passed(ClimbEnd) || Passed(RoofRunEnd))
            _audio?.PlayJump();
        if (Passed(LeapEnd))
            _audio?.PlayWebShoot();

        if (_time >= Length)
            Finish();
    }

    /// <summary>
    /// Decides when the cutscene can start. Called every time a frame is drawn, until it has.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The problem: the game "starts" (Initialize, LoadContent, the first Update) before you can
    /// actually see anything. The window still has to appear, and in fullscreen the monitor
    /// switches modes, which can leave the screen black for a second or two. Sound doesn't wait
    /// for any of that, so the music would start playing over a window you can't see yet.
    /// </para>
    /// <para>
    /// So we wait until three things are true, for half a second straight:
    /// </para>
    /// <list type="bullet">
    /// <item>the window has focus (<c>Game.IsActive</c>): it's open and in front</item>
    /// <item>frames are actually being drawn (this is called from Draw, and counts them)</item>
    /// <item>they're arriving smoothly: less than 1/20 of a second apart in REAL time</item>
    /// </list>
    /// <para>
    /// The last one needs a real clock (a Stopwatch), not GameTime: MonoGame uses a fixed time
    /// step by default, so GameTime.ElapsedGameTime always says 1/60 of a second, even when a frame
    /// really took two seconds (e.g. during the fullscreen switch). While the window is opening,
    /// frames stall and stutter; once they've been steady for a moment, it's really on screen.
    /// </para>
    /// </remarks>
    private void UpdateWaiting()
    {
        if (!_realClock.IsRunning)
            _realClock.Start();

        double now = _realClock.Elapsed.TotalSeconds;
        float frameSeconds = _lastDrawSeconds < 0 ? 0 : (float)(now - _lastDrawSeconds);
        _lastDrawSeconds = now;
        _framesDrawn++;
        _waited += frameSeconds;

        bool smooth = Game.IsActive && _framesDrawn > 2 && frameSeconds < SmoothFrameSeconds;
        _smoothFor = smooth ? _smoothFor + frameSeconds : 0;     // any hiccup starts the count over

        if (_smoothFor >= SmoothSecondsNeeded || _waited >= MaxWaitSeconds)
        {
            _started = true;
            _startedAt = _realClock.Elapsed.TotalSeconds;
            _onStarted?.Invoke();       // the music starts on the same frame as the picture
        }
    }

    public override void HandleInput(GameTime gameTime)
    {
        if (_started && _time > SkipDelay && AnyButtonPressed())
        {
            Theme.Sounds.Play(UiSound.Confirm);
            Finish();
        }
    }

    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        _onFinished?.Invoke();
    }

    /// <summary>Whether the cutscene just went past this moment (this frame)</summary>
    private bool Passed(float moment) => _previousTime < moment && _time >= moment;

    /// <summary>True if any key, mouse button or gamepad button was pressed this frame</summary>
    private bool AnyButtonPressed()
    {
        var now = Input.Current;
        var before = Input.Previous;

        if (now.Keyboard.GetPressedKeys().Any(key => before.Keyboard.IsKeyUp(key)))
            return true;

        if (Game.IsActive && (Input.WasLeftClicked || Input.WasRightClicked))
            return true;

        for (int pad = 0; pad < InputState.MaxGamePads; pad++)
        {
            if (!now.GamePad(pad).IsConnected)
                continue;
            foreach (var button in AllButtons)
            {
                if (Input.WasButtonPressed(button, pad))
                    return true;
            }
        }
        return false;
    }

    // ======================= drawing =======================

    public override void Draw(GameTime gameTime)
    {
        if (!_started)
        {
            UpdateWaiting();
            Stack.FillScreen(Color.Black);
            return;
        }

        var camera = CameraAt(_time);
        var view = Matrix.CreateTranslation(-camera.X, -camera.Y, 0);
        float bottom = camera.Y + ScreenHeight;

        DrawSkyline(camera);

        // the Bugle billboard: its legs go down behind the roof
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: view);
        DrawBoard(TitleBoard, legsDownTo: Last.Roof + Tile);
        SpriteBatch.End();

        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: view);
        DrawTitleText(TitleBoard.Face);
        SpriteBatch.End();

        SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: view);
        DrawBuilding(First, bottom);
        DrawBuilding(Tall, bottom);
        DrawBuilding(Last, bottom);
        SpriteBatch.End();

        // the disclaimer, sprayed on the tall building's wall
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: view);
        DrawGraffiti();
        SpriteBatch.End();

        // Spider-Man (and his web) in front of everything
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: view);
        DrawSpiderMan();
        SpriteBatch.End();

        // fades in from black at the start, out to black at the end (and out if it's skipped)
        float fadeIn = Math.Clamp(_time / FadeInSeconds, 0f, 1f);
        float fadeOut = Math.Clamp((Length - _time) / FadeOutSeconds, 0f, 1f);
        float shown = Transition.Alpha * fadeIn * fadeOut;
        if (shown < 1f)
            Stack.FillScreen(Color.Black * (1f - shown));
    }

    /// <summary>Where the camera is (the top-left of the screen) at a moment, easing between the keys</summary>
    private static Vector2 CameraAt(float time)
    {
        if (time <= CameraKeys[0].Time)
            return CameraKeys[0].Position;
        for (int i = 1; i < CameraKeys.Length; i++)
        {
            var (endTime, endPosition) = CameraKeys[i];
            if (time < endTime)
            {
                var (startTime, startPosition) = CameraKeys[i - 1];
                return Vector2.Lerp(startPosition, endPosition, SmoothStep((time - startTime) / (endTime - startTime)));
            }
        }
        return CameraKeys[^1].Position;
    }

    /// <summary>
    /// The night skyline from the game: the sky stays put, and the building layers slide by
    /// (further ones slower) as the camera moves, sideways and up
    /// </summary>
    private void DrawSkyline(Vector2 camera)
    {
        Stack.FillScreen(NightFill);
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp);
        for (int i = 0; i < _skyline.Length; i++)
        {
            var texture = _skyline[i];
            float scale = ScreenHeight / (float)texture.Height;
            float width = texture.Width * scale;
            float parallax = i == 0 ? 0.02f : MathHelper.Lerp(0.06f, 0.4f, (i - 1) / (float)(_skyline.Length - 2));
            float y = i == 0 ? 0 : MathF.Round(-camera.Y * parallax);     // the sky doesn't move up and down

            float x = -(camera.X * parallax % width);
            if (x > 0)
                x -= width;
            for (; x < ScreenWidth; x += width)
                SpriteBatch.Draw(texture, new Vector2(MathF.Round(x), y), null, Color.White, 0, Vector2.Zero, scale,
                    SpriteEffects.None, 0);

            if (i == CreditLayer)
            {
                // the credit moves exactly like this layer does
                SpriteBatch.End();
                DrawCredit(new Vector2(-camera.X * parallax, -camera.Y * parallax));
                SpriteBatch.Begin(samplerState: SamplerState.PointClamp);
            }
        }
        SpriteBatch.End();
    }

    /// <summary>"A GAME BY" over a big orange "GHERAN", floating (gently bobbing) over the city</summary>
    private void DrawCredit(Vector2 layerOffset)
    {
        float alpha = 1 - SmoothStep((_time - CreditFadeFrom) / (CreditFadeTo - CreditFadeFrom));
        if (alpha <= 0)
            return;

        var center = CreditCenter + layerOffset + new Vector2(0, 4 * MathF.Sin(_time * 2.2f));
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        DrawFitted(_bigButtonFont, "Gheran Presents", center + new Vector2(0, -44), 220, 22,
            CreditOrange * alpha, CreditOutline * alpha, 3);
        SpriteBatch.End();
    }

    /// <summary>A building from the game's rooftop tiles, down to the bottom of the screen</summary>
    private void DrawBuilding(Building building, float bottom)
    {
        var panel = Panels[building.Style];
        int lastRow = (int)MathF.Ceiling(bottom / Tile);

        for (int column = 0; column < building.Width; column++)
        {
            int panelColumn = panel.FirstColumn + (column == 0 ? 0 : column == building.Width - 1 ? 2 : 1);
            for (int row = building.RoofRow; row <= lastRow; row++)
            {
                int panelRow = row == building.RoofRow ? panel.RoofRow
                             : row == building.RoofRow + 1 ? panel.SecondRow
                             : panel.BodyRow;
                var destination = new Rectangle((building.Column + column) * Tile, row * Tile, Tile, Tile);
                SpriteBatch.Draw(_tileset, destination, new Rectangle(panelColumn * 16, panelRow * 16, 16, 16), Color.White);
            }
        }

        // windows: a grid, leaving a bare stretch of wall for the graffiti
        for (int row = building.RoofRow + 2; row <= lastRow; row += 3)
        {
            for (int column = 1; column + 2 < building.Width; column += 3)
            {
                var window = new Rectangle((building.Column + column) * Tile, row * Tile, Tile * 2, Tile * 2);
                if (building == Tall && window.Bottom > GraffitiArea.Y - 8
                    && window.Top < GraffitiArea.Y + GraffitiArea.Height + 8)
                    continue;
                SpriteBatch.Draw(_tileset, window, WindowSource, Color.White);
            }
        }

        // same heavy outline and lit roof edge as the rooftops in the game
        float x = building.Left, width = building.Right - building.Left, roof = building.Roof;
        float height = (lastRow + 1) * Tile - roof;
        Fill(new RectangleF(x - 1, roof - 1, width + 2, 3), BuildingOutline);
        Fill(new RectangleF(x - 1, roof - 1, 3, height + 1), BuildingOutline);
        Fill(new RectangleF(x + width - 2, roof - 1, 3, height + 1), BuildingOutline);
        Fill(new RectangleF(x + 2, roof + 2, width - 4, 2), RoofRim);
    }

    /// <summary>
    /// A Daily Bugle billboard, lights flickering like the ones in the game. Its legs are
    /// stretched down to <paramref name="legsDownTo"/> (behind the roof)
    /// </summary>
    private void DrawBoard(Board board, float legsDownTo)
    {
        int frame = (int)(_time * 6) % BoardFrames;
        var source = new Rectangle(frame % 2 * BoardFrameWidth, frame / 2 * BoardFrameHeight, BoardFrameWidth, BoardFrameHeight);

        float spriteBottom = board.Top + BoardFrameHeight * board.Scale;
        if (legsDownTo > spriteBottom)
        {
            var legs = new Rectangle(source.X, source.Bottom - 1, BoardFrameWidth, 1);
            SpriteBatch.Draw(_boardSheet, new Rectangle((int)board.X, (int)spriteBottom,
                (int)(BoardFrameWidth * board.Scale), (int)MathF.Ceiling(legsDownTo - spriteBottom)), legs, Color.White);
        }

        SpriteBatch.Draw(_boardSheet, new Vector2(board.X, board.Top), source, Color.White, 0, Vector2.Zero,
            board.Scale, SpriteEffects.None, 0);
    }

    /// <summary>"SPIDER-MAN" in the Amazing Spider-Man font, with a boldly outlined "IN..." under it</summary>
    private void DrawTitleText(RectangleF face)
    {
        var font = _bigTitleFont;
        float centerX = face.X + face.Width / 2;
        DrawFitted(font, "SPIDER-MAN", new Vector2(centerX, face.Y + face.Height * 0.37f),
            face.Width * 0.9f, face.Height * 0.44f, BoardRed, BoardInk, 3);
        // in the bold comic font (the Spider-Man font's lowercase is too thin to hold an outline),
        // with a heavy solid black outline and a drop shadow so it really pops off the white board
        DrawFitted(_bigButtonFont, "IN...", new Vector2(centerX, face.Y + face.Height * 0.8f),
            face.Width * 0.3f, face.Height * 0.26f, Color.White, Color.Black, 3.5f, shadow: 3);
    }

    /// <summary>
    /// The disclaimer as graffiti: each line sprayed at its own slight tilt, with a soft halo of
    /// overspray, a thick dark outline, and paint dripping down from the letters
    /// </summary>
    private void DrawGraffiti()
    {
        var font = _bigButtonFont;
        var area = GraffitiArea;
        float totalShare = GraffitiLines.Sum(line => line.HeightShare);
        float gap = area.Height * (1 - totalShare) / GraffitiLines.Length;
        float y = area.Y + gap / 2;

        for (int i = 0; i < GraffitiLines.Length; i++)
        {
            var line = GraffitiLines[i];
            float lineHeight = area.Height * line.HeightShare;
            // each line a little off-center, like it was sprayed by hand
            float wobble = (i % 2 == 0 ? -1 : 1) * 6;
            var center = new Vector2(area.X + area.Width / 2 + wobble, y + lineHeight / 2);
            float rotation = MathHelper.ToRadians(line.Degrees);

            var size = font.MeasureString(line.Text);
            var (inkTop, inkBottom) = TextLayout.InkExtent(font, line.Text);
            float scale = MathF.Min(area.Width * 0.97f / size.X, lineHeight / MathF.Max(1, inkBottom - inkTop));
            var origin = new Vector2(size.X / 2, (inkTop + inkBottom) / 2);

            // overspray: the paint's soft fuzzy edge
            for (int ring = 0; ring < 8; ring++)
            {
                float angle = ring * MathF.Tau / 8;
                var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (3.5f + scale * 2);
                SpriteBatch.DrawString(font, line.Text, center + offset, line.Fill * 0.12f, rotation, origin, scale,
                    SpriteEffects.None, 0);
            }

            DrawDrips(line, i, center, rotation, size.X * scale, (inkBottom - origin.Y) * scale);
            DrawOutlined(font, line.Text, center, origin, scale, rotation, line.Fill, GraffitiOutline,
                MathF.Max(2, scale * 3), shadow: 0);

            y += lineHeight + gap;
        }
    }

    /// <summary>Paint running down from the bottom of a line of graffiti (always the same drips for the same line)</summary>
    private void DrawDrips(Tag line, int seed, Vector2 center, float rotation, float width, float halfHeight)
    {
        var random = new Random(seed * 7919 + 17);
        int count = 2 + random.Next(3);
        var down = new Vector2(-MathF.Sin(rotation), MathF.Cos(rotation));      // "down" along the tilted line
        var along = new Vector2(MathF.Cos(rotation), MathF.Sin(rotation));

        for (int i = 0; i < count; i++)
        {
            float x = ((float)random.NextDouble() - 0.5f) * width * 0.9f;
            float length = 6 + (float)random.NextDouble() * 18;
            // drips run slowly down the wall as the cutscene goes on
            length *= MathF.Min(1, 0.4f + _time * 0.15f);
            var start = center + along * x + down * (halfHeight - 3);
            SpriteBatch.Draw(Stack.BlankTexture, start, null, GraffitiOutline, rotation, new Vector2(0.5f, 0),
                new Vector2(5, length + 2), SpriteEffects.None, 0);
            SpriteBatch.Draw(Stack.BlankTexture, start, null, line.Fill, rotation, new Vector2(0.5f, 0),
                new Vector2(3, length), SpriteEffects.None, 0);
            // a round blob at the end of the drip
            SpriteBatch.Draw(Stack.BlankTexture, start + down * length, null, line.Fill, rotation, new Vector2(0.5f, 0.5f),
                new Vector2(4, 4), SpriteEffects.None, 0);
        }
    }

    /// <summary>
    /// Draws text as big as fits in the given width and height (by its visible pixels), centered
    /// on a point, with an outline
    /// </summary>
    private void DrawFitted(SpriteFont font, string text, Vector2 center, float maxWidth, float maxInkHeight,
        Color color, Color outline, float outlineThickness, float shadow = 0)
    {
        var size = font.MeasureString(text);
        var (inkTop, inkBottom) = TextLayout.InkExtent(font, text);
        float scale = MathF.Min(maxWidth / size.X, maxInkHeight / MathF.Max(1, inkBottom - inkTop));
        var origin = new Vector2(size.X / 2, (inkTop + inkBottom) / 2);
        DrawOutlined(font, text, new Vector2(MathF.Round(center.X), MathF.Round(center.Y)), origin, scale, 0,
            color, outline, outlineThickness, shadow);
    }

    /// <summary>
    /// Draws text with a solid outline: copies of it in the outline color, in rings around it out
    /// to the given thickness (a single ring of 8 copies leaves gaps once the outline gets thick),
    /// and optionally a drop shadow down and to the right
    /// </summary>
    private void DrawOutlined(SpriteFont font, string text, Vector2 position, Vector2 origin, float scale,
        float rotation, Color color, Color outline, float thickness, float shadow)
    {
        if (shadow > 0)
        {
            var shadowAt = position + new Vector2(shadow, shadow);
            for (float r = 1; r <= thickness; r += 1.5f)
                for (int k = 0; k < 16; k++)
                {
                    float angle = k * MathF.Tau / 16;
                    SpriteBatch.DrawString(font, text, shadowAt + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r,
                        outline * 0.6f, rotation, origin, scale, SpriteEffects.None, 0);
                }
        }

        for (float r = 1; r <= thickness; r += 1.5f)
        {
            int steps = r < 2 ? 8 : 16;
            for (int k = 0; k < steps; k++)
            {
                float angle = k * MathF.Tau / steps;
                SpriteBatch.DrawString(font, text, position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r,
                    outline, rotation, origin, scale, SpriteEffects.None, 0);
            }
        }
        // make sure the outer edge is reached exactly
        for (int k = 0; k < 16; k++)
        {
            float angle = k * MathF.Tau / 16;
            SpriteBatch.DrawString(font, text, position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * thickness,
                outline, rotation, origin, scale, SpriteEffects.None, 0);
        }

        SpriteBatch.DrawString(font, text, position, color, rotation, origin, scale, SpriteEffects.None, 0);
    }

    // ======================= Spider-Man =======================

    private void DrawSpiderMan()
    {
        float t = _time;

        if (t < EnterEnd)
        {
            // flips in from off the left side, coming down onto the roof
            float u = t / EnterEnd;
            var feet = Arc(EnterFrom, LandAt, u, 100);
            DrawFrame(u < 0.55f ? Flipping(t) : u < 0.75f ? SpiderFrames.Apex : SpiderFrames.Falling, feet);
        }
        else if (t < LandEnd)
        {
            // landing crouch, then up
            var frames = MenuSpiderFrames.Landing;
            int index = Math.Min(frames.Length - 1, (int)((t - EnterEnd) / 0.06f));
            DrawFrame(frames[index], LandAt);
        }
        else if (t < RunEnd)
        {
            var feet = Vector2.Lerp(LandAt, RunTo, (t - LandEnd) / (RunEnd - LandEnd));
            DrawFrame(RunningAt(feet.X - LandAt.X), feet);
        }
        else if (t < GapJumpEnd)
        {
            // over the gap to the wall
            float u = (t - RunEnd) / (GapJumpEnd - RunEnd);
            var feet = Arc(RunTo, new Vector2(Tall.Left - 22, ClimbFromY), u, 60);
            DrawFrame(SpiderFrames.Apex, feet);
        }
        else if (t < ClimbEnd)
        {
            // crawling straight up the wall: the crawl turned a quarter turn, so his hands and feet
            // are on the wall and his head points up
            float u = (t - GapJumpEnd) / (ClimbEnd - GapJumpEnd);
            float y = MathHelper.Lerp(ClimbFromY, ClimbToY, u);
            int index = (int)((ClimbFromY - y) / 22) % Crawling.Length;
            DrawFrame(Crawling[index], new Vector2(Tall.Left, y), -MathHelper.PiOver2);
        }
        else if (t < VaultEnd)
        {
            // flips up over the ledge
            float u = (t - ClimbEnd) / (VaultEnd - ClimbEnd);
            var feet = Arc(new Vector2(Tall.Left - 8, ClimbToY - 20), VaultTo, u, 70);
            DrawFrame(u < 0.7f ? Flipping(t) : SpiderFrames.Falling, feet);
        }
        else if (t < RoofRunEnd)
        {
            var feet = Vector2.Lerp(VaultTo, RoofRunTo, (t - VaultEnd) / (RoofRunEnd - VaultEnd));
            DrawFrame(RunningAt(feet.X - VaultTo.X), feet);
        }
        else if (t < LeapEnd)
        {
            // jumps off the roof, up toward where the swing starts
            float u = (t - RoofRunEnd) / (LeapEnd - RoofRunEnd);
            var hand = HandAt(SwingFromDegrees);
            DrawFrame(SpiderFrames.Apex, Arc(RoofRunTo, hand + new Vector2(0, 70), u, 50));
        }
        else if (t < SwingEnd)
        {
            // the web shoots up to the anchor, then he swings past the sign
            float swingTime = t - LeapEnd;
            float degrees = SwingDegreesAt(swingTime / (SwingEnd - LeapEnd));
            var hand = HandAt(degrees);
            var tip = Vector2.Lerp(hand, Anchor, MathF.Min(1f, swingTime / 0.07f));
            DrawWeb(hand, tip);
            // the game's swing poses go by the rope's angle from straight up (positive = anchor ahead)
            DrawFrame(SpiderFrames.SwingFor(-degrees), hand);
        }
        else
        {
            // lets go at the top of the swing and flips off the top of the screen
            float flying = t - SwingEnd;
            var position = HandAt(SwingToDegrees) + ReleaseVelocity * flying + new Vector2(0, Gravity / 2 * flying * flying);
            DrawFrame(Flipping(t), position);
        }
    }

    /// <summary>The flip frames, cycling</summary>
    private static SpiderFrames.Frame Flipping(float time) => SpiderFrames.Flip[(int)(time / 0.07f) % SpiderFrames.Flip.Length];

    /// <summary>The run frame for how far he's run (a new frame every so many units, like in the game)</summary>
    private static SpiderFrames.Frame RunningAt(float distance)
        => SpiderFrames.Running[(int)(MathF.Max(0, distance) / 28) % SpiderFrames.Running.Length];

    /// <summary>A jump: a straight line from one point to another, plus a hop of the given height</summary>
    private static Vector2 Arc(Vector2 from, Vector2 to, float u, float height)
    {
        u = Math.Clamp(u, 0f, 1f);
        return Vector2.Lerp(from, to, u) - new Vector2(0, height * 4 * u * (1 - u));
    }

    // the swing is part of a pendulum swinging SwingAmplitudeDegrees each way: it goes fastest at the
    // bottom, and still has speed when he lets go (so he flies on from there)
    private static float SwingPhaseLimit => MathF.Asin(SwingToDegrees / SwingAmplitudeDegrees);

    /// <summary>The web's angle from straight down (degrees, negative = he's left of the anchor), 0 to 1 through the swing</summary>
    private static float SwingDegreesAt(float u)
    {
        float phase = MathHelper.Lerp(-SwingPhaseLimit, SwingPhaseLimit, Math.Clamp(u, 0f, 1f));
        return SwingAmplitudeDegrees * MathF.Sin(phase);
    }

    /// <summary>Where his hand (the end of the web) is, for a web at this angle</summary>
    private static Vector2 HandAt(float degrees)
    {
        float angle = MathHelper.ToRadians(degrees);
        return Anchor + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * RopeLength;
    }

    /// <summary>How fast (and which way) he's going when he lets go of the web</summary>
    private static Vector2 ReleaseVelocity
    {
        get
        {
            float limit = SwingPhaseLimit;
            float phaseSpeed = 2 * limit / (SwingEnd - LeapEnd);
            float angleSpeed = MathHelper.ToRadians(SwingAmplitudeDegrees) * MathF.Cos(limit) * phaseSpeed;
            float angle = MathHelper.ToRadians(SwingToDegrees);
            return new Vector2(MathF.Cos(angle), -MathF.Sin(angle)) * (RopeLength * angleSpeed);
        }
    }

    private void DrawFrame(SpiderFrames.Frame frame, Vector2 position, float rotation = 0)
        => SpriteBatch.Draw(_spidey, new Vector2(MathF.Round(position.X), MathF.Round(position.Y)), frame.Source,
            Color.White, rotation, frame.Origin, SpideyScale, SpriteEffects.None, 0);

    private void DrawWeb(Vector2 from, Vector2 to)
    {
        DrawLine(from, to, Color.Black * 0.35f, 5);
        DrawLine(from, to, WebColor, 2.5f);
    }

    private void DrawLine(Vector2 from, Vector2 to, Color color, float width)
    {
        var d = to - from;
        if (d.LengthSquared() < 0.01f)
            return;
        SpriteBatch.Draw(Stack.BlankTexture, from, null, color, MathF.Atan2(d.Y, d.X),
            new Vector2(0, 0.5f), new Vector2(d.Length(), width), SpriteEffects.None, 0);
    }

    private void Fill(RectangleF area, Color color)
        => SpriteBatch.Draw(Stack.BlankTexture, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero,
            new Vector2(area.Width, area.Height), SpriteEffects.None, 0);

    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
