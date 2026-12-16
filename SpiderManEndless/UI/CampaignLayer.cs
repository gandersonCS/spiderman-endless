using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Input;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Audio;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// The campaign screen: a close-up of Peter's desk with the comic book on it, and the seven
/// chapters as nodes above it (each in its stage's color once unlocked, blacked out until then,
/// joined by a black path that turns red between unlocked chapters).
/// </summary>
/// <remarks>
/// <para>
/// Closed, the book hops over each time the chapter changes. Opened (Enter, or click it), the cover
/// swings over and the chapter's two pages show: the place and the boss, the suit he gives up,
/// Peter's words and the objective. Left/right (or clicking a page, or a node) turns the pages, one
/// chapter per page. Enter on an unlocked chapter plays it; Esc closes the book, then leaves.
/// </para>
/// <para>
/// The pages are drawn into render targets by <see cref="ComicPages"/> (in Update, never in the
/// middle of Draw), and the book itself is 3D: <see cref="CampaignBook"/>.
/// </para>
/// </remarks>
public sealed class CampaignLayer : Layer
{
    // ---- tech overlay colors (same family as the main menu's HUD) ----
    private static readonly Color Tech = new(90, 220, 255);
    private static readonly Color TechDim = new(40, 110, 150);
    private static readonly Color PathBlack = new(8, 8, 12);
    private static readonly Color PathRed = new(226, 36, 40);

    /// <summary>Each stage's color for its node's gem</summary>
    public static Color StageColor(StageId stage) => stage switch
    {
        StageId.NewYork => new Color(228, 48, 48),
        StageId.Subway => new Color(244, 160, 44),
        StageId.Oscorp => new Color(72, 208, 96),
        StageId.Grid => new Color(255, 230, 70),
        StageId.VenomWorld => new Color(150, 86, 236),
        StageId.Underwater => new Color(44, 196, 214),
        StageId.Future => new Color(240, 64, 176),
        _ => Color.White,
    };

    private enum Mode { Closed, Opening, Open, Closing, Leaving }

    private const float NodeY = 54;
    private const float NodeLeft = 150, NodeRight = 650;
    private const float NodeScale = 1.6f;
    private const float OpenSeconds = 0.75f;
    private const float FlipSeconds = 0.42f;
    private const float FastFlipSeconds = 0.2f;
    private const float HopSeconds = 0.38f;

    private readonly Action<CampaignChapter, InputSource> _onPlay;
    private readonly Action _onBack;
    private readonly int _justCleared;
    private ContentManager _content;
    private KeyIcons _keys;     // the hint's buttons, keyboard or gamepad (whichever's in use)
    private SaveFile _save;
    private GameAudio _audio;
    private CampaignBook _book;
    private ComicPages _pages;
    private RenderTarget2D[] _spreads;
    private RenderTarget2D _cover;
    private ComicPages.Page[] _pageInfo;
    private bool _spreadsDirty = true;
    private Texture2D _ring, _gem, _button, _buttonHover, _arrow, _arrowHover;
    private SpriteFont _caps;

    private int _selected;          // the chapter the book's on (1 to 7)
    private Mode _mode = Mode.Closed;
    private float _modeTime;
    private float _clock;
    private float _enterTime;

    // turning pages: from one chapter to the next, one page at a time
    private int _flipFrom, _flipTo;
    private float _flipTime;
    private int _flipTarget;        // where the pages are headed (several flips, if a far node was clicked)
    private bool Flipping => _flipTo != 0;

    // the closed book hopping over when the chapter changes
    private float _hopTime = 1;
    private int _hopDirection = 1;

    // a chapter just won: the path to the next one fills in red, and its node lights up
    private float _unlockTime = -1;
    private InputSource _playWith;

    // clickable bits (screen units)
    private readonly Rectangle[] _nodeBounds = new Rectangle[Campaign.Count];
    private Rectangle _bookBounds, _playButton, _backButton, _leftArrow, _rightArrow;

    /// <param name="openOn">The chapter the book starts on</param>
    /// <param name="justCleared">A chapter that was just won for the first time (its path to the next one fills in), or 0</param>
    /// <param name="onPlay">Plays a chapter, picked with this input source</param>
    /// <param name="onBack">Back to the main menu</param>
    public CampaignLayer(int openOn, int justCleared, Action<CampaignChapter, InputSource> onPlay, Action onBack)
    {
        _selected = Math.Clamp(openOn, 1, Campaign.Count);
        _justCleared = justCleared;
        _onPlay = onPlay;
        _onBack = onBack;
        Transition.OnDuration = TimeSpan.FromSeconds(0.6);
        Transition.OffDuration = TimeSpan.FromSeconds(0.45);
    }

    protected override void Load()
    {
        base.Load();
        _save = Game.Services.GetService<SaveFile>();
        _audio = Game.Services.GetService<GameAudio>();
        _content = new ContentManager(Game.Services, "Content");

        var device = Game.GraphicsDevice;
        string root = Game.Content.RootDirectory;
        _book = new CampaignBook(device,
            ObjModel.Load(root, "Models/closed_book.obj"),
            ObjModel.Load(root, "Models/open_book.obj"),
            _content.Load<Texture2D>("Textures/Menu/book_closed"),
            _content.Load<Texture2D>("Textures/Menu/book_open"),
            _content.Load<Texture2D>("Textures/Menu/desk_wood"));

        _caps = Game.Content.Load<SpriteFont>("Fonts/buttonfont");
        _pages = new ComicPages(device, Game.Content.Load<SpriteFont>("Fonts/titlefont"), _caps,
            Game.Content.Load<SpriteFont>("Fonts/menufont"));
        _spreads = new RenderTarget2D[Campaign.Count];
        for (int i = 0; i < _spreads.Length; i++)
            _spreads[i] = _pages.CreateTarget();
        _cover = _pages.CreateTarget();

        _ring = _content.Load<Texture2D>("Textures/Menu/node_ring");
        _gem = _content.Load<Texture2D>("Textures/Menu/node_gem");
        _keys = new KeyIcons(_content);
        _button = _content.Load<Texture2D>("Textures/Menu/ui_button");
        _buttonHover = _content.Load<Texture2D>("Textures/Menu/ui_button_hover");
        _arrow = _content.Load<Texture2D>("Textures/Menu/ui_arrow");
        _arrowHover = _content.Load<Texture2D>("Textures/Menu/ui_arrow_hover");

        _pageInfo = LoadPageInfo();
        if (_save != null)
            _save.Changed += MarkDirty;
        if (_justCleared > 0)
            _unlockTime = 0;
    }

    private void MarkDirty() => _spreadsDirty = true;

    /// <summary>Everything the pages show: each place's backdrop, the bosses, the suits</summary>
    private ComicPages.Page[] LoadPageInfo()
    {
        var bossArt = new BossArt(_content);
        var info = new ComicPages.Page[Campaign.Count];
        foreach (var chapter in Campaign.Chapters)
        {
            var suit = Costumes.RewardFor(chapter.Boss);
            Texture2D portrait = null;
            if (suit != null)
                portrait = TryLoad(suit.Portrait);
            var layout = BossSheets.For(chapter.Boss);
            var frame = layout.Cell(layout["idle"][0]);
            info[chapter.Number - 1] = new ComicPages.Page(chapter, false, false, LoadBackdrop(chapter.Stage),
                bossArt.Sheet(chapter.Boss), frame, bossArt.Silhouette(chapter.Boss), suit, portrait);
        }
        return info;
    }

    private Texture2D[] LoadBackdrop(StageId stage)
    {
        var (prefix, count) = stage switch
        {
            StageId.NewYork => ("Textures/night", 5),
            StageId.Subway => ("Textures/Stages/subway", 3),
            StageId.Oscorp => ("Textures/Stages/oscorp", 3),
            StageId.Grid => ("Textures/Stages/grid_night", 5),
            StageId.VenomWorld => ("Textures/Stages/venom_night", 5),
            StageId.Underwater => ("Textures/Stages/underwater", 5),
            StageId.Future => ("Textures/Stages/future_night", 10),
            _ => ("Textures/night", 5),
        };
        var layers = new List<Texture2D>();
        for (int i = 1; i <= count; i++)
        {
            if (TryLoad($"{prefix}{i}") is Texture2D layer)
                layers.Add(layer);
        }
        return layers.ToArray();
    }

    private Texture2D TryLoad(string name)
    {
        try
        {
            return _content.Load<Texture2D>(name);
        }
        catch (ContentLoadException)
        {
            return null;
        }
    }

    protected override void Unload()
    {
        if (_save != null)
            _save.Changed -= MarkDirty;
        if (_spreads != null)
            foreach (var target in _spreads)
                target.Dispose();
        _cover?.Dispose();
        _pages?.Dispose();
        _book?.Dispose();
        _content?.Unload();
        base.Unload();
    }

    // ---------------------------------------------------------------- what's unlocked

    private bool IsUnlocked(int chapter) => _save?.IsChapterUnlocked(chapter) ?? chapter == 1;
    private bool IsCleared(int chapter) => _save?.IsChapterCleared(chapter) ?? false;

    /// <summary>
    /// While a chapter's just been won, the next one is shown locked until the path reaches it
    /// </summary>
    private bool ShownUnlocked(int chapter)
        => IsUnlocked(chapter) && !(_justCleared > 0 && chapter == _justCleared + 1 && UnlockProgress < 1);

    private float UnlockProgress => _unlockTime < 0 ? 1 : Math.Clamp((_unlockTime - 0.7f) / 1.1f, 0f, 1f);

    // ---------------------------------------------------------------- update

    public override void Update(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _clock += dt;
        _enterTime += dt;
        _modeTime += dt;
        _hopTime += dt;

        if (_unlockTime >= 0)
        {
            float before = UnlockProgress;
            _unlockTime += dt;
            if (before < 1 && UnlockProgress >= 1)
            {
                Theme.Sounds.Play(UiSound.Confirm);
                _spreadsDirty = true;       // its page isn't inked over any more
            }
        }

        // the pages are drawn here, not in Draw (switching render targets mid-frame loses the screen)
        if (_spreadsDirty && _pages != null)
            PaintSpreads();

        switch (_mode)
        {
            case Mode.Opening when _modeTime >= OpenSeconds:
                SetMode(Mode.Open);
                break;
            case Mode.Closing when _modeTime >= OpenSeconds:
                SetMode(Mode.Closed);
                break;
            case Mode.Leaving when _modeTime >= 0.55f:
                // (only once: then wait for the state to change)
                _modeTime = float.NegativeInfinity;
                _onPlay?.Invoke(Campaign.Chapter(_selected), _playWith);
                break;
        }

        if (Flipping)
        {
            _flipTime += dt;
            float length = Math.Abs(_flipTarget - _flipFrom) > 1 ? FastFlipSeconds : FlipSeconds;
            if (_flipTime >= length)
            {
                _selected = _flipTo;
                _flipTo = 0;
                if (_flipTarget != _selected)
                    StartFlip(_flipTarget);
            }
        }
    }

    private void PaintSpreads()
    {
        _spreadsDirty = false;
        for (int i = 0; i < _spreads.Length; i++)
        {
            int number = i + 1;
            _pages.Paint(_spreads[i], _pageInfo[i] with { Unlocked = ShownUnlocked(number), Cleared = IsCleared(number) });
        }
        _pages.PaintCover(_cover, _content.Load<Texture2D>("Textures/Menu/comic_cover"));
    }

    private void SetMode(Mode mode)
    {
        _mode = mode;
        _modeTime = 0;
    }

    // ---------------------------------------------------------------- input

    public override void HandleInput(GameTime gameTime)
    {
        if (_mode is Mode.Opening or Mode.Closing or Mode.Leaving || _enterTime < 0.3f)
            return;

        bool open = _mode == Mode.Open;
        if (Ui.WasPressed(UiControl.Left))
            Step(-1);
        else if (Ui.WasPressed(UiControl.Right))
            Step(1);
        else if (Ui.WasPressed(UiControl.Confirm, out var source))
        {
            if (open)
                Play(source);
            else
                OpenBook();
        }
        else if (Ui.WasPressed(UiControl.Cancel))
        {
            if (open)
                CloseBook();
            else
                Leave();
        }
        else if (Input.ScrollWheelDelta != 0)
            Step(Input.ScrollWheelDelta < 0 ? 1 : -1);

        HandleMouse();
    }

    private void HandleMouse()
    {
        if (!Game.IsActive)
            return;
        var mouse = Input.MousePosition;
        bool click = Input.WasLeftClicked;
        bool open = _mode == Mode.Open;

        bool hovering = false;
        for (int i = 0; i < _nodeBounds.Length; i++)
        {
            if (!_nodeBounds[i].Contains(mouse))
                continue;
            hovering = true;
            if (click)
                GoTo(i + 1);
        }
        if (_backButton.Contains(mouse))
        {
            hovering = true;
            if (click)
            {
                if (open)
                    CloseBook();
                else
                    Leave();
            }
        }
        if (_leftArrow.Contains(mouse) || _rightArrow.Contains(mouse))
        {
            hovering = true;
            if (click)
                Step(_leftArrow.Contains(mouse) ? -1 : 1);
        }
        if (open && _playButton.Contains(mouse) && IsUnlocked(_selected))
        {
            hovering = true;
            if (click)
                Play(Ui.MouseSource);
        }
        else if (!open && (_bookBounds.Contains(mouse) || _playButton.Contains(mouse)))
        {
            hovering = true;
            if (click)
                OpenBook();
        }
        if (hovering)
            Stack.RequestHandCursor();
    }

    /// <summary>To the next or previous chapter (turning a page if the book's open)</summary>
    private void Step(int direction)
    {
        int target = (Flipping ? _flipTarget : _selected) + direction;
        if (target < 1 || target > Campaign.Count)
            return;
        GoTo(target);
    }

    /// <summary>To a chapter: the book hops (closed) or the pages turn to it (open)</summary>
    private void GoTo(int chapter)
    {
        if (chapter < 1 || chapter > Campaign.Count)
            return;
        if (_mode == Mode.Open)
        {
            if (chapter == (Flipping ? _flipTarget : _selected))
                return;
            _flipTarget = chapter;
            if (!Flipping)
                StartFlip(chapter);
            return;
        }
        if (_mode != Mode.Closed || chapter == _selected)
            return;
        _hopDirection = Math.Sign(chapter - _selected);
        _selected = chapter;
        _hopTime = 0;
        Theme.Sounds.Play(UiSound.Move);
        _audio?.PlayPageFlip();
    }

    private void StartFlip(int toward)
    {
        _flipFrom = _selected;
        _flipTo = _selected + Math.Sign(toward - _selected);
        _flipTime = 0;
        _audio?.PlayPageFlip();
    }

    private void OpenBook()
    {
        if (_mode != Mode.Closed)
            return;
        SetMode(Mode.Opening);
        _audio?.PlayBookOpen();
    }

    private void CloseBook()
    {
        if (_mode != Mode.Open || Flipping)
            return;
        SetMode(Mode.Closing);
        _audio?.PlayBookOpen();
        Theme.Sounds.Play(UiSound.Cancel);
    }

    private void Play(InputSource source)
    {
        if (Flipping || _mode != Mode.Open)
            return;
        if (!IsUnlocked(_selected))
        {
            Theme.Sounds.Play(UiSound.Cancel);
            return;
        }
        Theme.Sounds.Play(UiSound.Confirm);
        _playWith = source ?? Ui.MouseSource;
        SetMode(Mode.Leaving);
    }

    private void Leave()
    {
        Theme.Sounds.Play(UiSound.Cancel);
        _onBack?.Invoke();
    }

    // ---------------------------------------------------------------- draw

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>How open the book is, 0 (closed) to 1 (open), and the camera with it</summary>
    private float Openness => _mode switch
    {
        Mode.Opening => Smooth(_modeTime / OpenSeconds),
        Mode.Closing => 1 - Smooth(_modeTime / OpenSeconds),
        Mode.Open or Mode.Leaving => 1,
        _ => 0,
    };

    private void PlaceCamera()
    {
        // from further back over the closed book, in closer over the open one; and when a chapter's
        // picked, right down into the page
        float open = Openness;
        float leaving = _mode == Mode.Leaving ? Smooth(_modeTime / 0.55f) : 0;
        float arrive = 1 - Smooth(_enterTime / 0.9f);       // coming in from the main menu: dropping down to the desk
        var target = Vector3.Lerp(new Vector3(0, 0, -0.38f), new Vector3(0, 0, -0.2f), open);
        float distance = MathHelper.Lerp(6.0f, 4.3f, open) * (1 - 0.55f * leaving) + 2.5f * arrive;
        float elevation = MathHelper.ToRadians(MathHelper.Lerp(60, 72, open) + 10 * arrive);
        var eye = target + new Vector3(0, MathF.Sin(elevation), MathF.Cos(elevation)) * distance;
        if (leaving > 0)
            target += new Vector3(0.45f * leaving, 0, 0);      // toward the right page
        _book.CameraTarget = target;
        _book.CameraPosition = eye;
        _book.Light = 0.92f + 0.08f * MathF.Sin(_clock * 0.7f);
    }

    public override void Draw(GameTime gameTime)
    {
        if (_book == null)
            return;
        var device = Game.GraphicsDevice;
        var screen = Stack.Screen;
        float alpha = Transition.Alpha;

        // ---- 3D: the desk and the book ----
        var pixels = Stack.ToScreenPixels(new Rectangle(0, 0, screen.Width, screen.Height));
        var viewport = new Viewport(pixels);
        var fullViewport = device.Viewport;
        PlaceCamera();
        device.Viewport = viewport;
        device.Clear(ClearOptions.DepthBuffer, Color.Black, 1, 0);
        _book.Begin(viewport);
        _book.DrawDesk();
        DrawBook();
        device.Viewport = fullViewport;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullCounterClockwise;

        // the closed book's outline on screen, in virtual units (for clicking it)
        var bookPixels = _book.ClosedBookOnScreen(Vector3.Zero, viewport);
        float s = Stack.ScreenScale;
        _bookBounds = new Rectangle((int)(bookPixels.X / s), (int)(bookPixels.Y / s), (int)(bookPixels.Width / s),
            (int)(bookPixels.Height / s));

        // ---- 2D: the lamp light, the nodes, the buttons ----
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        DrawVignette(screen);
        DrawNodes(alpha);
        DrawChapterLabel(alpha);
        DrawButtons(screen, alpha);
        if (alpha < 1)
            Fill(new RectangleF(0, 0, screen.Width, screen.Height), Color.Black * (1 - alpha));
        if (_mode == Mode.Leaving)
            Fill(new RectangleF(0, 0, screen.Width, screen.Height), Color.Black * Smooth((_modeTime - 0.2f) / 0.35f));
        SpriteBatch.End();
    }

    private void DrawBook()
    {
        float open = Openness;
        var spread = _spreads[_selected - 1];

        if (_mode == Mode.Closed)
        {
            // hops over when the chapter changes: up, a half spin, back down
            float h = Math.Clamp(_hopTime / HopSeconds, 0f, 1f);
            float lift = 0.35f * MathF.Sin(h * MathF.PI);
            float tilt = h < 1 ? _hopDirection * MathF.Sin(h * MathF.PI) * 0.35f : 0;
            float spin = h < 1 ? _hopDirection * MathF.Sin(h * MathF.PI * 2) * 0.08f : 0;
            _book.DrawShadow(Vector3.Zero, new Vector2(1.7f, 2.2f), 0.7f - lift);
            // a gentle breathing glow on the cover isn't needed: it bobs slightly instead
            float idle = 0.015f * MathF.Sin(_clock * 1.6f);
            _book.DrawClosed(_book.ClosedWorld(Vector3.Zero, lift + idle + 0.01f, spin, tilt));
            return;
        }

        var world = CampaignBook.OpenWorld(Vector3.Zero);
        _book.DrawShadow(Vector3.Zero, new Vector2(2.9f, 2.1f), 0.75f);

        if (_mode is Mode.Opening or Mode.Closing)
        {
            // the cover (the comic's cover art) swings over from the right to the left
            float angle = open * MathF.PI;
            bool past = angle > MathF.PI / 2;
            _book.DrawOpen(world, past ? spread : null, spread);
            _book.DrawLeaf(world, angle, _cover, spread, frontWhole: true, forward: _mode == Mode.Opening);
            return;
        }

        if (Flipping)
        {
            float length = Math.Abs(_flipTarget - _flipFrom) > 1 ? FastFlipSeconds : FlipSeconds;
            float t = Smooth(_flipTime / length);
            var from = _spreads[_flipFrom - 1];
            var to = _spreads[_flipTo - 1];
            bool forward = _flipTo > _flipFrom;
            if (forward)
            {
                // the right page lifts and goes over: under it, the next chapter's right page
                _book.DrawOpen(world, t > 0.5f ? from : from, to);
                _book.DrawLeaf(world, t * MathF.PI, from, to, forward: true);
            }
            else
            {
                // the left page comes back over to the right
                _book.DrawOpen(world, to, from);
                _book.DrawLeaf(world, (1 - t) * MathF.PI, to, from, forward: false);
            }
            return;
        }

        _book.DrawOpen(world, spread, spread);
    }

    private void DrawVignette(Viewport screen)
    {
        // the edges of the desk falling off into the dark, warmer in the middle where the lamp is
        const int rings = 14;
        for (int i = 0; i < rings; i++)
        {
            float t = i / (float)rings;
            float inset = t * 90;
            float a = 0.055f;
            var r = new RectangleF(inset * 1.6f, inset, screen.Width - inset * 3.2f, screen.Height - inset * 2);
            Fill(new RectangleF(0, 0, screen.Width, r.Y), Color.Black * a);
            Fill(new RectangleF(0, r.Y + r.Height, screen.Width, screen.Height - r.Y - r.Height), Color.Black * a);
            Fill(new RectangleF(0, r.Y, r.X, r.Height), Color.Black * a);
            Fill(new RectangleF(r.X + r.Width, r.Y, screen.Width - r.X - r.Width, r.Height), Color.Black * a);
        }
        // a dark band behind the nodes so they read over the wood
        for (int i = 0; i < 12; i++)
            Fill(new RectangleF(0, i * 10, screen.Width, 10), Color.Black * (0.55f * (1 - i / 12f)));
    }

    private Vector2 NodeCenter(int chapter)
        => new(MathF.Round(NodeLeft + (NodeRight - NodeLeft) * (chapter - 1) / (Campaign.Count - 1)), NodeY);

    private void DrawNodes(float alpha)
    {
        // the path first: black all the way, red between unlocked chapters (filling in after a win)
        for (int n = 1; n < Campaign.Count; n++)
        {
            var a = NodeCenter(n);
            var b = NodeCenter(n + 1);
            DrawLine(a, b, Color.Black * (0.6f * alpha), 9);
            DrawLine(a, b, PathBlack * alpha, 6);
            float red = 0;
            if (IsUnlocked(n + 1))
                red = _justCleared == n ? UnlockProgress : 1;
            if (red > 0)
                DrawLine(a, Vector2.Lerp(a, b, red), PathRed * alpha, 4);
        }

        int focus = Flipping ? _flipTarget : _selected;
        for (int n = 1; n <= Campaign.Count; n++)
        {
            var chapter = Campaign.Chapter(n);
            var center = NodeCenter(n);
            bool unlocked = ShownUnlocked(n);
            bool selected = n == focus;
            float scale = NodeScale * (selected ? 1.15f + 0.05f * MathF.Sin(_clock * 4) : 1f);
            // just unlocked: it pops
            if (_justCleared > 0 && n == _justCleared + 1 && UnlockProgress >= 1)
                scale *= 1 + 0.35f * MathF.Max(0, 1 - (_unlockTime - 1.8f) * 3);

            var origin = new Vector2(_ring.Width / 2f, _ring.Height / 2f + 2);
            if (selected)
            {
                // a glow behind it in its color, and tech brackets round it
                var glow = (unlocked ? StageColor(chapter.Stage) : Tech) * (0.35f * alpha);
                Fill(new RectangleF(center.X - 24, center.Y - 24, 48, 48), glow * 0.4f);
                DrawBrackets(center, 30, Tech * alpha);
            }
            var gemColor = unlocked ? StageColor(chapter.Stage) : new Color(14, 14, 18);
            var ringColor = unlocked ? Color.White : new Color(70, 70, 78);
            SpriteBatch.Draw(_gem, center, null, gemColor * alpha, 0, origin, scale, SpriteEffects.None, 0);
            SpriteBatch.Draw(_ring, center, null, ringColor * alpha, 0, origin, scale, SpriteEffects.None, 0);

            // the chapter's number under it; a star once it's won
            // the chapter's number under it: gold once it's won
            var numberColor = IsCleared(n) ? new Color(255, 214, 90) : unlocked ? Color.White : new Color(110, 110, 120);
            DrawCaps(n.ToString(), center + new Vector2(0, 26), 0.36f, numberColor * alpha, centered: true);
            _nodeBounds[n - 1] = new Rectangle((int)center.X - 24, (int)center.Y - 24, 48, 56);
        }
    }

    private void DrawChapterLabel(float alpha)
    {
        // (with the book open, the pages say it all)
        alpha *= 1 - Openness;
        if (alpha <= 0.01f)
            return;
        int n = Flipping ? _flipTarget : _selected;
        var chapter = Campaign.Chapter(n);
        bool unlocked = ShownUnlocked(n);
        string text = unlocked ? $"CHAPTER {n}  -  {chapter.Title.ToUpperInvariant()}" : $"CHAPTER {n}  -  LOCKED";
        string status = !unlocked ? $"WIN CHAPTER {n - 1} TO UNLOCK" : IsCleared(n) ? "CLEARED" : "NOT CLEARED YET";
        DrawCaps(text, new Vector2(400, 114), 0.5f, Color.White * alpha, centered: true, outline: true);
        DrawCaps(status, new Vector2(400, 133), 0.34f, (unlocked ? Tech : new Color(255, 110, 100)) * alpha, centered: true);
    }

    private void DrawButtons(Viewport screen, float alpha)
    {
        var mouse = Input.MousePosition;
        bool open = _mode == Mode.Open;

        // page arrows either side of the book
        int focus = Flipping ? _flipTarget : _selected;
        _leftArrow = focus > 1 ? new Rectangle(28, 250, 54, 54) : Rectangle.Empty;
        _rightArrow = focus < Campaign.Count ? new Rectangle(screen.Width - 82, 250, 54, 54) : Rectangle.Empty;
        if (_leftArrow != Rectangle.Empty)
            DrawArrow(_leftArrow, flip: true, _leftArrow.Contains(mouse), alpha);
        if (_rightArrow != Rectangle.Empty)
            DrawArrow(_rightArrow, flip: false, _rightArrow.Contains(mouse), alpha);

        // BACK bottom left, and OPEN / PLAY bottom right
        _backButton = new Rectangle(16, screen.Height - 58, 170, 46);
        DrawTechButton(_backButton, open ? "CLOSE" : "BACK", _backButton.Contains(mouse), alpha, enabled: true, flip: true);

        string action = open ? (IsUnlocked(_selected) ? "PLAY" : "LOCKED") : "OPEN BOOK";
        _playButton = new Rectangle(screen.Width - 16 - 190, screen.Height - 58, 190, 46);
        bool enabled = !open || IsUnlocked(_selected);
        DrawTechButton(_playButton, action, _playButton.Contains(mouse) && enabled, alpha, enabled, flip: false);

        // the buttons as pictures: the player's keys, or their gamepad's buttons (a gamepad's
        // left and right are both on the d-pad, so it shows once)
        string turn = SpiderManEndless.Input.InputGlyphs.UsingGamePad ? "{LEFT}" : "{LEFT} {RIGHT}";
        string hint = open
            ? $"{turn} TURN THE PAGE      {{CONFIRM}} PLAY      {{CANCEL}} CLOSE"
            : $"{turn} CHAPTER      {{CONFIRM}} OPEN THE BOOK      {{CANCEL}} BACK";
        const float hintScale = 0.22f;
        float hintWidth = _keys.Measure(_caps, hint, hintScale);
        var hintAt = new Vector2(MathF.Round(400 - hintWidth / 2), MathF.Round(screen.Height - 22 - _caps.LineSpacing * hintScale / 2));
        _keys.DrawLine(SpriteBatch, _caps, hint, hintAt + new Vector2(1, 1), hintScale, Color.Black * (0.8f * alpha));   // shadow
        _keys.DrawLine(SpriteBatch, _caps, hint, hintAt, hintScale, Tech * (0.85f * alpha));
    }

    private void DrawTechButton(Rectangle area, string label, bool hovered, float alpha, bool enabled, bool flip)
    {
        var texture = hovered ? _buttonHover : _button;
        var tint = enabled ? Color.White : new Color(110, 110, 120);
        SpriteBatch.Draw(texture, area, null, tint * alpha, 0, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        var color = hovered ? new Color(10, 30, 60) : Color.White;
        DrawCaps(label, new Vector2(area.Center.X + (flip ? 10 : -10), area.Center.Y), 0.42f, color * alpha, centered: true,
            outline: !hovered, middle: true);
    }

    private void DrawArrow(Rectangle area, bool flip, bool hovered, float alpha)
    {
        var texture = hovered ? _arrowHover : _arrow;
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 3);
        SpriteBatch.Draw(texture, area, null, Color.White * (alpha * (hovered ? 1 : pulse)), 0, Vector2.Zero,
            flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }

    private void DrawBrackets(Vector2 center, float half, Color color)
    {
        const float arm = 9, thick = 2;
        foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            var corner = center + new Vector2(sx * half, sy * half);
            Fill(new RectangleF(sx < 0 ? corner.X : corner.X - arm, sy < 0 ? corner.Y : corner.Y - thick, arm, thick), color);
            Fill(new RectangleF(sx < 0 ? corner.X : corner.X - thick, sy < 0 ? corner.Y : corner.Y - arm, thick, arm), color);
        }
    }

    private static readonly Vector2[] CapsOutline = { new(-1.5f, 0), new(1.5f, 0), new(0, -1.5f), new(0, 1.5f) };

    private void DrawCaps(string text, Vector2 at, float scale, Color color, bool centered = false, bool outline = false,
        bool middle = false)
    {
        var size = _caps.MeasureString(text) * scale;
        var position = new Vector2(centered ? at.X - size.X / 2 : at.X,
            middle ? TextLayout.CenteredTop(_caps, text, at.Y, scale) : at.Y - size.Y / 2);
        position = new Vector2(MathF.Round(position.X), MathF.Round(position.Y));
        if (outline)
        {
            var shadow = Color.Black * (color.A / 255f * 0.85f);
            foreach (var d in CapsOutline)
                SpriteBatch.DrawString(_caps, text, position + d, shadow, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
        SpriteBatch.DrawString(_caps, text, position, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    private void DrawLine(Vector2 from, Vector2 to, Color color, float width)
    {
        var d = to - from;
        if (d.LengthSquared() < 0.01f)
            return;
        SpriteBatch.Draw(Stack.BlankTexture, from, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f),
            new Vector2(d.Length(), width), SpriteEffects.None, 0);
    }

    private void Fill(RectangleF area, Color color)
        => SpriteBatch.Draw(Stack.BlankTexture, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero,
            new Vector2(area.Width, area.Height), SpriteEffects.None, 0);
}
