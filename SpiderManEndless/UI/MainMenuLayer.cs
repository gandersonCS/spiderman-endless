using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;
using CIS580.UI;
using CIS580.UI.Widgets;
using CIS580.Views;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// The main menu: Peter's apartment at night (<see cref="ApartmentScene"/>), seen through his
/// suit's HUD. Every option is something in the room: the comic book on the desk (Campaign), the
/// window (Run: locked until the campaign's first chapter is won), the wardrobe (The Closet), the TV
/// (Options), the front door (Exit) and the bookshelf (Credits). The options are also a row of
/// tech buttons along the bottom; picking one (keys, pad, or pointing at a button or at the thing
/// itself) puts the HUD's brackets on it and Spider-Man walks over to it.
/// </summary>
/// <remarks>
/// When the game starts it opens on the title screen first (<c>showTitle</c>): the logo, with
/// Spider-Man hanging under it from a web over the night skyline, and "press any button" below.
/// Pressing anything makes him let go and leap down into the apartment while it fades in. The
/// state that opened the menu decides what each option does.
/// <para>
/// Debug keys: F9 unlocks everything (every chapter, boss, suit and stage), F10 erases the save
/// (after asking). Options has "Erase Save Data" too.
/// </para>
/// </remarks>
public class MainMenuLayer : MenuLayer
{
    // the suit HUD's colors
    private static readonly Color Tech = new(90, 220, 255);
    private static readonly Color TechDim = new(40, 110, 150);
    private static readonly Color TechPanel = new(6, 16, 28);
    private static readonly Color Warning = new(255, 96, 84);
    private static readonly Color HintColor = new(125, 138, 163);

    // ---- title screen ----

    /// <summary>
    /// Where the menu is: the title screen, the leap from the title into the menu, the menu itself,
    /// or the leap back up to the title ("Back to Title": the same leap played backwards)
    /// </summary>
    private enum Phase { Title, Intro, Menu, Outro }

    private static readonly Color WebColor = new(235, 240, 245);
    private static readonly Color LogoRed = new(214, 38, 38);
    private static readonly Color LogoOutline = new(10, 12, 20);

    private const string PressText = "PRESS ANY BUTTON TO START";
    // plain ASCII only: menufont has no (c) or middle-dot glyphs and no default character, so either would crash
    private const string DisclaimerText = "Fan project  -  Spider-Man (c) Marvel  -  Not affiliated with or endorsed by Marvel";

    /// <summary>How long the leap from the title screen into the menu takes, in seconds</summary>
    private const float IntroSeconds = 0.95f;

    /// <summary>How long the web takes to zip back up to the logo once he lets go</summary>
    private const float WebRetractSeconds = 0.15f;

    // the pendulum: each half-swing picks a new random width (degrees) and length (seconds per full swing)
    private const float MinSwingDegrees = 7f, MaxSwingDegrees = 24f;
    private const float MinSwingPeriod = 2.2f, MaxSwingPeriod = 3.0f;

    // every gamepad button, for "press any button"
    private static readonly Buttons[] AllButtons = Enum.GetValues<Buttons>();

    // ---- the menu ----

    // the menu's items, in order (the dock along the bottom shows the first five)
    private const int CampaignIndex = 0, RunIndex = 1, ClosetIndex = 2, OptionsIndex = 3, ExitIndex = 4, TitleIndex = 5,
        CreditsIndex = 6;
    private const int DockCount = 5;

    /// <summary>The thing in the room each item is (Back to Title is just a button)</summary>
    private static readonly ApartmentScene.Spot?[] Spots =
    {
        ApartmentScene.Spot.Campaign, ApartmentScene.Spot.Run, ApartmentScene.Spot.Closet, ApartmentScene.Spot.Options,
        ApartmentScene.Spot.Exit, null, ApartmentScene.Spot.Credits,
    };

    // what the HUD says about each item (same order as the items)
    private static readonly string[] Labels =
    {
        "CAMPAIGN", "ENDLESS RUN", "THE CLOSET", "OPTIONS", "EXIT", "BACK TO TITLE", "CREDITS",
    };

    private static readonly string[] Hints =
    {
        "The story so far: Peter's comic book",
        "Swing out into an endless city",
        "Suits, Spider-Essence, stats and the codex",
        "Audio, controls, display",
        "Quit to desktop",
        "Back to the title screen",
        "Who made it, and what with",
    };

    /// <summary>An option that plays out in the room first (zooming in on it), then happens</summary>
    private enum Action2 { None, Campaign, Run, Closet }

    private const float ZoomSeconds = 0.6f;
    private const float WalkSpeed = 260;       // virtual pixels a second

    private readonly Action<InputSource> _onPlay;
    private readonly Action<InputSource> _onCampaign;
    private readonly Action _onTitleDismissed;
    private readonly Action _onReturnedToTitle;
    private readonly Action _onCredits;
    private readonly Action _onOptionsOpened;
    private readonly Action _onOptionsClosed;
    private readonly Action _onExit;
    private readonly Random _random = new();
    private readonly MenuSpiderMan _spiderMan = new();
    private readonly ApartmentScene _room = new();
    private readonly float[] _fade;
    private Phase _phase;
    private Texture2D _logo;           // Textures/title_logo, if it exists (otherwise the title is drawn as text)
    private Texture2D _button, _buttonHover;
    private float _introTime;
    private float _releaseAngle;       // the web's angle when he let go
    private float _swingPhase;         // where in the swing he is (radians: 0 = middle, swinging right)
    private float _swingPeriod = 2.6f;
    private float _swingDegrees;       // how wide the swing is right now
    private float _swingTarget;        // ...and how wide it's easing toward
    private Texture2D _skyline;
    private Texture2D _spidey;
    private Texture2D _attackOverlay;    // e.g. Iron Spider's spider arms, null for most suits
    private SaveFile _save;
    private Costume _costume;
    private SpriteFont _buttonFont;
    private SpriteFont _logoTopFont;       // big versions of the button and title fonts, so the
    private SpriteFont _logoBottomFont;    // text logo is drawn near actual size instead of blown up (blurry)
    private float _clock;

    // Spider-Man walking about the room
    private float _spideyX = ApartmentScene.StandX(ApartmentScene.Spot.Run);
    private int _facing = 1;
    private float _walkTime;
    private bool _walking;

    // an option playing out (zooming in on it), and the zoom back out when coming back
    private Action2 _action;
    private float _actionTime;
    private InputSource _actionSource;
    private float _arriveTime = -1;     // coming back from the campaign: zooming back out of the book
    private float _bracketTime;         // the selection brackets snap in when the selection moves
    private int _lastSelected = -1;
    private Layer _closet;

    // where things were drawn (for the mouse)
    private readonly Rectangle[] _dockBounds = new Rectangle[DockCount];
    private Rectangle _titleBounds, _creditsBounds;

    /// <param name="onPlay">Runs when someone picks Run (an endless run), and gets told who picked it</param>
    /// <param name="onExit">Called when the player confirms they want to exit</param>
    /// <param name="showTitle">Start on the title screen ("press any button") instead of the menu</param>
    /// <param name="onTitleDismissed">Called when someone presses a button on the title screen</param>
    /// <param name="onOptionsOpened">Called when the Options menu opens</param>
    /// <param name="onOptionsClosed">Called once the Options menu has closed</param>
    /// <param name="onReturnedToTitle">Called when someone picks "Back to Title"</param>
    /// <param name="onCredits">Called when someone picks "Credits"</param>
    /// <param name="onCampaign">Runs when someone picks Campaign</param>
    /// <param name="fromCampaign">Coming back from the campaign: the view zooms back out of the comic book</param>
    public MainMenuLayer(Action<InputSource> onPlay, Action onExit, bool showTitle = false,
        Action onTitleDismissed = null, Action onOptionsOpened = null, Action onOptionsClosed = null,
        Action onReturnedToTitle = null, Action onCredits = null, Action<InputSource> onCampaign = null,
        bool fromCampaign = false)
        : base("")
    {
        _onPlay = onPlay;
        _onCampaign = onCampaign;
        _onExit = onExit;
        _onTitleDismissed = onTitleDismissed;
        _onOptionsOpened = onOptionsOpened;
        _onOptionsClosed = onOptionsClosed;
        _onReturnedToTitle = onReturnedToTitle;
        _onCredits = onCredits;
        _phase = showTitle ? Phase.Title : Phase.Menu;
        FitToScreen = false;

        Menu.Add(new ButtonItem("Campaign", source => StartAction(Action2.Campaign, source)))
            .Add(new ButtonItem("Run", source => StartAction(Action2.Run, source)))
            .Add(new ButtonItem("The Closet", source => StartAction(Action2.Closet, source)))
            .Add(new ButtonItem("Options", _ => OpenOptions()))
            .Add(new ButtonItem("Exit Game", OnCancel))
            .Add(new ButtonItem("Back to Title", _ => ReturnToTitle()))
            .Add(new ButtonItem("Credits", _ => _onCredits?.Invoke()));

        _fade = new float[Menu.Items.Count];

        // start mid-swing so he isn't hanging dead still on the first frame
        _swingDegrees = _swingTarget = RandomBetween(MinSwingDegrees, MaxSwingDegrees);
        _swingPhase = RandomBetween(0, MathF.Tau);

        if (fromCampaign)
        {
            _arriveTime = 0;
            _spideyX = ApartmentScene.StandX(ApartmentScene.Spot.Campaign);
        }
    }

    private void OpenOptions()
    {
        _onOptionsOpened?.Invoke();
        var options = Open(new OptionsLayer());
        options.Removed += () => _onOptionsClosed?.Invoke();
    }

    /// <summary>The key pictures for the controls line under the header</summary>
    private KeyIcons _keys;

    protected override void Load()
    {
        base.Load();
        _skyline = Game.Content.Load<Texture2D>("Textures/background_tileset_city_free");
        _save = Game.Services.GetService<SaveFile>();
        LoadCostume();
        _buttonFont = Game.Content.Load<SpriteFont>("Fonts/buttonfont");    // Action Comics Black
        _keys = new KeyIcons(Game.Content);
        _logoTopFont = Game.Content.Load<SpriteFont>("Fonts/buttonfont_large");
        _logoBottomFont = Game.Content.Load<SpriteFont>("Fonts/titlefont_large");
        _button = Game.Content.Load<Texture2D>("Textures/Menu/ui_button");
        _buttonHover = Game.Content.Load<Texture2D>("Textures/Menu/ui_button_hover");
        _room.Load(Game.Content, Stack.BlankTexture);
        RefreshUnlocks();

        // the title logo. until there's art for it the title is drawn as text: drop a
        // Textures/title_logo.png in Assets and it gets used automatically
        try
        {
            _logo = Game.Content.Load<Texture2D>("Textures/title_logo");
        }
        catch (ContentLoadException)
        {
            _logo = null;
        }
    }

    /// <summary>Run's locked until the campaign's first chapter is won; the story so far brands Peter's monitor</summary>
    private void RefreshUnlocks()
    {
        bool runUnlocked = _save?.RunUnlocked ?? true;
        Menu.Items[RunIndex].IsEnabled = runUnlocked;
        _room.RunUnlocked = runUnlocked;
        _room.StoryBrand = Campaign.StoryBrandAfter(_save?.ChaptersCleared ?? 0);
    }

    /// <summary>
    /// Loads the sprite sheet for whichever suit is equipped (it can change in the Closet)
    /// </summary>
    private void LoadCostume()
    {
        _costume = Costumes.Equipped(_save);
        _spidey = Game.Content.Load<Texture2D>(_costume.SpriteSheet);
        _attackOverlay = _costume.AttackOverlay != null ? Game.Content.Load<Texture2D>(_costume.AttackOverlay) : null;
    }

    /// <summary>
    /// Cancelling the main menu asks the player to confirm they want to exit
    /// </summary>
    protected override void OnCancel(InputSource source)
    {
        var prompt = new PromptLayer("Are you sure you want to exit?");
        prompt.Accepted += _ => _onExit();
        Open(prompt);
    }

    // ---------------------------------------------------------------- input

    public override void HandleInput(GameTime gameTime)
    {
        switch (_phase)
        {
            case Phase.Title:
                if (AnyButtonPressed())
                    StartIntro();
                break;
            case Phase.Intro:
                // pressing again skips the leap
                if (AnyButtonPressed())
                    FinishIntro();
                break;
            case Phase.Outro:
                break;      // nothing to do while he leaps back up
            default:
                if (_action == Action2.None && _arriveTime < 0)
                    HandleMenuInput();
                break;
        }
    }

    private void HandleMenuInput()
    {
        // debug (only with Debug mode on in Options): F9 unlocks everything, F10 erases the save (asks first)
        bool debug = Game.Services.GetService<GameSettings>()?.DebugMode == true;
        if (debug && Input.WasKeyPressed(Keys.F9) && _save != null)
        {
            _save.UnlockEverything();
            RefreshUnlocks();
            Theme.Sounds.Play(UiSound.Confirm);
            Open(new PromptLayer("DEBUG: everything unlocked (all chapters, bosses, suits, stages).", showHints: false)
                { OkText = "OK", CancelText = "Close" });
            return;
        }
        if (debug && Input.WasKeyPressed(Keys.F10) && _save != null)
        {
            var prompt = new PromptLayer("DEBUG: erase ALL save data?");
            prompt.Accepted += _ =>
            {
                _save.Erase();
                RefreshUnlocks();
                Menu.SelectedIndex = CampaignIndex;
            };
            Open(prompt);
            return;
        }

        int selected = Menu.SelectedIndex;
        // left/right along the dock (and up/down too: the dock wraps round to the small buttons)
        if (Ui.WasPressed(UiControl.Left) || Ui.WasPressed(UiControl.Up))
            MoveTo(selected == 0 ? Menu.Items.Count - 1 : selected - 1);
        else if (Ui.WasPressed(UiControl.Right) || Ui.WasPressed(UiControl.Down))
            MoveTo(selected == Menu.Items.Count - 1 ? 0 : selected + 1);
        else if (Ui.WasPressed(UiControl.Confirm, out var source))
            Activate(Menu.SelectedIndex, source);
        else if (Ui.WasPressed(UiControl.Cancel, out var cancelSource))
        {
            Theme.Sounds.Play(UiSound.Cancel);
            OnCancel(cancelSource);
        }

        HandleMouse();
    }

    private void HandleMouse()
    {
        var mouseSource = Ui.MouseSource;
        if (mouseSource == null || !Game.IsActive)
            return;
        var mouse = Input.MousePosition;

        int hovered = -1;
        for (int i = 0; i < DockCount; i++)
        {
            if (_dockBounds[i].Contains(mouse))
                hovered = i;
        }
        if (_titleBounds.Contains(mouse))
            hovered = TitleIndex;
        if (_creditsBounds.Contains(mouse))
            hovered = CreditsIndex;
        // or the thing itself, in the room
        if (hovered < 0)
        {
            for (int i = 0; i < Spots.Length; i++)
            {
                if (Spots[i] is ApartmentScene.Spot spot && ApartmentScene.Contains(ApartmentScene.AreaOf(spot), mouse))
                    hovered = i;
            }
        }
        if (hovered < 0)
            return;

        Stack.RequestHandCursor();
        if (Input.MouseMoved && hovered != Menu.SelectedIndex)
            MoveTo(hovered);
        if (Input.WasLeftClicked)
        {
            Menu.SelectedIndex = hovered;
            Activate(hovered, mouseSource);
        }
    }

    private void MoveTo(int index)
    {
        if (index == Menu.SelectedIndex)
            return;
        Menu.SelectedIndex = index;
        Theme.Sounds.Play(UiSound.Move);
    }

    private void Activate(int index, InputSource source)
    {
        var item = Menu.Items[index];
        if (!item.IsEnabled)
        {
            // Run, still locked: say why
            Theme.Sounds.Play(UiSound.Cancel);
            _bracketTime = 0;
            return;
        }
        Theme.Sounds.Play(UiSound.Confirm);
        item.Activate(source);
    }

    /// <summary>Campaign, Run and The Closet play out in the room first: he walks over and the view zooms in on it</summary>
    private void StartAction(Action2 action, InputSource source)
    {
        if (_action != Action2.None)
            return;
        _action = action;
        _actionTime = 0;
        _actionSource = source;
    }

    /// <summary>The zoom's done: now it actually happens</summary>
    private void FinishAction()
    {
        var action = _action;
        switch (action)
        {
            case Action2.Campaign:
                _onCampaign?.Invoke(_actionSource);
                break;
            case Action2.Run:
                _onPlay?.Invoke(_actionSource);
                break;
            case Action2.Closet:
                // the Closet opens over the room (its doors stay open until it closes)
                _closet = Open(new ClosetLayer());
                _closet.Removed += () =>
                {
                    _closet = null;
                    _action = Action2.None;
                    _actionTime = 0;
                };
                return;
        }
    }

    /// <summary>
    /// True if any key, mouse button or gamepad button was pressed this frame
    /// </summary>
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

    /// <summary>He lets go of the web and leaps down to the menu</summary>
    private void StartIntro()
    {
        _phase = Phase.Intro;
        _introTime = 0;
        _releaseAngle = SwingAngle;
        Theme.Sounds.Play(UiSound.Confirm);
        _onTitleDismissed?.Invoke();
    }

    /// <summary>
    /// "Back to Title": he leaps back up and catches the web (the intro played backwards),
    /// then the title screen carries on as if the game had just started
    /// </summary>
    private void ReturnToTitle()
    {
        if (_phase != Phase.Menu)
            return;

        _phase = Phase.Outro;
        _introTime = IntroSeconds;
        _releaseAngle = SwingAngle;     // where the web will be when he catches it
        Menu.SelectedIndex = 0;         // back on Campaign for next time
        _onReturnedToTitle?.Invoke();
    }

    /// <summary>He's landed: the menu takes over</summary>
    private void FinishIntro()
    {
        _phase = Phase.Menu;
        _spiderMan.Land();
    }

    // ---------------------------------------------------------------- update

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        _clock = (float)gameTime.TotalGameTime.TotalSeconds;
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _room.Update(dt);
        _bracketTime += dt;

        switch (_phase)
        {
            case Phase.Title:
                UpdateSwing(dt);
                break;
            case Phase.Intro:
                _introTime += dt;
                if (_introTime >= IntroSeconds)
                    FinishIntro();
                break;
            case Phase.Outro:
                // the leap played backwards: time runs down to 0, when he's back on the web
                _introTime -= dt;
                if (_introTime <= 0)
                {
                    _introTime = 0;
                    _phase = Phase.Title;
                }
                break;
            default:
                UpdateWalk(gameTime, dt);
                break;
        }

        if (_arriveTime >= 0)
        {
            _arriveTime += dt;
            if (_arriveTime >= ZoomSeconds)
                _arriveTime = -1;
        }

        // an option playing out: the Closet's doors swing open first, then the view zooms in
        if (_action != Action2.None && _closet == null)
        {
            _actionTime += dt;
            if (_actionTime >= ActionLength(_action) && _actionTime - dt < ActionLength(_action))
                FinishAction();
        }
        float doorsTarget = _action == Action2.Closet ? 1 : 0;
        _room.ClosetOpen = Math.Clamp(_room.ClosetOpen + (doorsTarget > _room.ClosetOpen ? 3.5f : -3f) * dt, 0f, 1f);

        if (_save != null && Costumes.Equipped(_save) != _costume)
            LoadCostume();
        if (_save != null && Menu.Items[RunIndex].IsEnabled != _save.RunUnlocked)
            RefreshUnlocks();

        if (Menu.SelectedIndex != _lastSelected)
        {
            _lastSelected = Menu.SelectedIndex;
            _bracketTime = 0;
        }

        // highlight fades in/out as you move the selection
        float step = dt * 8;
        for (int i = 0; i < _fade.Length; i++)
        {
            bool selected = HasFocus && _phase == Phase.Menu && i == Menu.SelectedIndex;
            _fade[i] = Math.Clamp(_fade[i] + (selected ? step : -step), 0f, 1f);
        }
    }

    /// <summary>How long an option plays out before it happens (the Closet's doors open first)</summary>
    private static float ActionLength(Action2 action) => action == Action2.Closet ? 0.45f : ZoomSeconds;

    /// <summary>Spider-Man walks over to whatever's selected, then idles (and shadow-boxes) there</summary>
    private void UpdateWalk(GameTime gameTime, float dt)
    {
        float target = Spots[Menu.SelectedIndex] is ApartmentScene.Spot spot ? ApartmentScene.StandX(spot) : _spideyX;
        float gap = target - _spideyX;
        if (MathF.Abs(gap) > 3)
        {
            _walking = true;
            _facing = Math.Sign(gap);
            _spideyX += MathF.Sign(gap) * MathF.Min(MathF.Abs(gap), WalkSpeed * dt);
            _walkTime += dt;
        }
        else
        {
            if (_walking)
                _spiderMan.Land();      // a little crouch as he stops
            _walking = false;
            _facing = 1;
            _spiderMan.Update(gameTime);
        }
    }

    /// <summary>
    /// How far the view's zoomed in, and on what: in on the book (Campaign), the window (Run) or the
    /// wardrobe (The Closet) as one's picked, and back out of the book when coming back from the campaign
    /// </summary>
    private (float Amount, Vector2 Center) Zoom()
    {
        if (_arriveTime >= 0)
            return (1 - SmoothStep(_arriveTime / ZoomSeconds), ApartmentScene.BookCenter);
        switch (_action)
        {
            case Action2.Campaign:
                return (SmoothStep(_actionTime / ZoomSeconds), ApartmentScene.BookCenter);
            case Action2.Run:
                return (SmoothStep(_actionTime / ZoomSeconds), ApartmentScene.WindowCenter);
            case Action2.Closet when _closet == null:
                return (0.35f * SmoothStep(_actionTime / 0.45f), ApartmentScene.WardrobeCenter);
            case Action2.Closet:
                return (0.35f, ApartmentScene.WardrobeCenter);
            default:
                return (0, Vector2.Zero);
        }
    }

    // ---------------------------------------------------------------- draw

    /// <summary>
    /// His size on the menu: whole number scales so the pixels stay square (3x at the default 800x480)
    /// </summary>
    private static float MenuScale(float height) => MathF.Max(2, MathF.Round(height / 160));

    public override void Draw(GameTime gameTime)
    {
        var viewport = Stack.Screen;
        float width = viewport.Width, height = viewport.Height;
        float alpha = Transition.Alpha;

        var feet = new Vector2(MathF.Round(_spideyX), ApartmentScene.FloorY + 22);
        var title = TitleLayout(width, height);

        // how much of the title screen and of the room are showing (0 to 1)
        float titleShown, roomShown;
        switch (_phase)
        {
            case Phase.Title:
                titleShown = 1;
                roomShown = 0;
                break;
            case Phase.Intro:
            case Phase.Outro:
                float u = IntroProgress;
                titleShown = 1 - SmoothStep(u / 0.4f);
                roomShown = SmoothStep((u - 0.15f) / 0.6f);
                break;
            default:
                titleShown = 0;
                roomShown = 1;
                break;
        }

        // the view zooms in on things as they're picked
        var (zoom, zoomAt) = Zoom();
        float zoomScale = 1 + 2.2f * zoom;
        var zoomMatrix = Matrix.CreateTranslation(-zoomAt.X, -zoomAt.Y, 0) * Matrix.CreateScale(zoomScale, zoomScale, 1)
                         * Matrix.CreateTranslation(Vector2.Lerp(zoomAt, new Vector2(width / 2, height / 2), zoom).X,
                             Vector2.Lerp(zoomAt, new Vector2(width / 2, height / 2), zoom).Y, 0);
        if (zoom <= 0)
            zoomMatrix = Matrix.Identity;

        // --- pixel art (point sampling so it doesn't get blurry) ---
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: zoomMatrix);
        if (roomShown < 1)
            DrawSkyline(width, height, alpha);
        if (roomShown > 0)
        {
            bool showSelection = _phase == Phase.Menu;
            var highlighted = showSelection ? Spots[Menu.SelectedIndex] : null;
            _room.Draw(SpriteBatch, width, height, alpha * roomShown, highlighted);
        }
        switch (_phase)
        {
            case Phase.Title:
                DrawHanging(title, alpha);
                break;
            case Phase.Intro:
            case Phase.Outro:
                DrawLeap(title, feet, height, alpha);
                break;
            default:
                DrawSpiderMan(feet, height, alpha);
                break;
        }
        SpriteBatch.End();

        // --- the suit HUD over it all ---
        SpriteBatch.Begin();
        if (titleShown > 0)
            DrawTitleScreen(title, width, height, alpha * titleShown);
        if (roomShown > 0)
        {
            float hud = alpha * roomShown * (1 - MathF.Min(1, zoom * 3));
            DrawScanlines(width, height, hud);
            if (_phase == Phase.Menu)
                DrawSelection(hud);
            DrawHeader(width, hud);
            DrawDock(width, height, hud);
        }
        // the zoom ends in black (and comes back out of it)
        if (zoom > 0 && _action != Action2.Closet)
            Fill(new RectangleF(0, 0, width, height), Color.Black * SmoothStep((zoom - 0.45f) / 0.5f));
        SpriteBatch.End();
    }

    private void DrawSkyline(float width, float height, float alpha)
    {
        // skyline image is 320x192. scale it to the screen height, tile it horizontally, and scroll
        // it slowly so the menu doesn't look static
        float scale = height / _skyline.Height;
        float tileWidth = _skyline.Width * scale;
        float offset = _clock * 12 % tileWidth;
        var tint = new Color(alpha * 0.8f, alpha * 0.8f, alpha * 0.9f);    // darken it a bit so it looks like night

        for (float x = -offset; x < width; x += tileWidth)
            SpriteBatch.Draw(_skyline, new Vector2(MathF.Round(x), 0), null, tint, 0, Vector2.Zero, scale,
                SpriteEffects.None, 0);
    }

    private void DrawSpiderMan(Vector2 feet, float height, float alpha)
    {
        float scale = MenuScale(height);
        var frame = _walking ? SpiderFrames.Running[(int)(_walkTime / 0.06f) % SpiderFrames.Running.Length] : _spiderMan.CurrentFrame;
        var effects = _facing < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        var origin = _facing < 0 ? new Vector2(frame.Source.Width - frame.Origin.X, frame.Origin.Y) : frame.Origin;

        // soft shadow under his feet
        var shadowSize = new Vector2(30 * scale, 3 * scale);
        Fill(new RectangleF(feet.X - shadowSize.X / 2, feet.Y - shadowSize.Y / 2, shadowSize.X, shadowSize.Y),
            Color.Black * (0.35f * alpha));

        // suit extras that come out when he attacks, drawn behind him
        if (!_walking && _attackOverlay != null && _spiderMan.IsAttacking && SpiderArms.TryGetCell(frame, out var armSource, out var armOrigin))
            SpriteBatch.Draw(_attackOverlay, feet, armSource, Color.White * alpha, 0, armOrigin, scale,
                SpriteEffects.None, 0);

        SpriteBatch.Draw(_spidey, feet, frame.Source, Color.White * alpha, 0, origin, scale, effects, 0);
    }

    /// <summary>Faint scan lines and a cyan edge glow: we're looking through his mask's lenses</summary>
    private void DrawScanlines(float width, float height, float alpha)
    {
        for (float y = 0; y < height; y += 4)
            Fill(new RectangleF(0, y, width, 1), Color.Black * (0.10f * alpha));
        for (int i = 0; i < 6; i++)
        {
            float w = 18 - i * 3;
            var c = Tech * (0.03f * alpha);
            Fill(new RectangleF(0, 0, w, height), c);
            Fill(new RectangleF(width - w, 0, w, height), c);
        }
    }

    /// <summary>Brackets round the selected thing in the room, a label over it, and a line down to its button</summary>
    private void DrawSelection(float alpha)
    {
        int selected = Menu.SelectedIndex;
        if (Spots[selected] is not ApartmentScene.Spot spot)
            return;
        var area = ApartmentScene.AreaOf(spot);
        bool locked = !Menu.Items[selected].IsEnabled;
        var color = (locked ? Warning : Tech) * alpha;

        // the brackets close in on it as it's picked, then breathe
        float snap = 1 - SmoothStep(_bracketTime / 0.25f);
        float pad = 8 + 18 * snap + 2 * MathF.Sin(_clock * 3);
        var box = new RectangleF(area.X - pad, area.Y - pad, area.Width + pad * 2, area.Height + pad * 2);
        DrawBrackets(box, color, 14, 3);

        // the label plate above it (kept on screen)
        string label = Labels[selected];
        string hint = locked ? "LOCKED: WIN CAMPAIGN CHAPTER 1" : SpotDetail(selected);
        float labelScale = 0.46f, hintScale = 0.3f;
        float labelWidth = MathF.Max(_buttonFont.MeasureString(label).X * labelScale, _buttonFont.MeasureString(hint).X * hintScale);
        var plate = new RectangleF(box.Center.X - labelWidth / 2 - 12, box.Y - 46, labelWidth + 24, 38);
        if (plate.X < 8)
            plate = plate with { X = 8 };
        if (plate.X + plate.Width > Stack.Screen.Width - 8)
            plate = plate with { X = Stack.Screen.Width - 8 - plate.Width };
        if (plate.Y < 30)
            plate = plate with { Y = box.Y + box.Height + 6 };
        Fill(plate, TechPanel * (0.85f * alpha));
        Fill(new RectangleF(plate.X, plate.Y, 3, plate.Height), color);
        DrawCaps(label, new Vector2(plate.X + 12, plate.Y + 4), labelScale, Color.White * alpha);
        DrawCaps(hint, new Vector2(plate.X + 12, plate.Y + 22), hintScale, color);

        // a thin line down from the brackets to its button in the dock
        if (selected < DockCount)
        {
            var button = _dockBounds[selected];
            var from = new Vector2(box.Center.X, box.Y + box.Height);
            var to = new Vector2(button.Center.X, button.Y);
            if (to.Y > from.Y)
            {
                var elbow = new Vector2(from.X, MathF.Max(from.Y, to.Y - 14));
                DrawLine(from, elbow, color * 0.6f, 1.5f);
                DrawLine(elbow, new Vector2(to.X, elbow.Y), color * 0.6f, 1.5f);
                DrawLine(new Vector2(to.X, elbow.Y), to, color * 0.6f, 1.5f);
            }
        }
    }

    /// <summary>The second line of the selection's label: what's there right now</summary>
    private string SpotDetail(int index)
    {
        switch (index)
        {
            case CampaignIndex:
                int next = _save?.NextChapter ?? 1;
                bool allDone = (_save?.ChaptersCleared ?? 0) >= Campaign.Count;
                return allDone ? "ALL CHAPTERS CLEARED" : $"CHAPTER {next}: {Campaign.Chapter(next).Title.ToUpperInvariant()}";
            case RunIndex:
                return _save != null && _save.Data.HighScoreMeters > 0 ? $"BEST: {_save.Data.HighScoreMeters} M" : "HOW FAR CAN YOU GO?";
            case ClosetIndex:
                return _save != null ? $"{_save.Data.SpiderEssence} SPIDER-ESSENCE" : "SUITS AND STATS";
            default:
                return Hints[index].ToUpperInvariant();
        }
    }

    /// <summary>Top left: the logo and the HUD's readout. Top right: the two small buttons</summary>
    private void DrawHeader(float width, float alpha)
    {
        DrawLogo(new RectangleF(14, 6, 170, 46), alpha);
        DrawCaps("SPIDER-OS // PARKER APT.", new Vector2(196, 12), 0.27f, Tech * (0.8f * alpha));
        string progress = $"STORY {_save?.ChaptersCleared ?? 0}/{Campaign.Count}   ESSENCE {_save?.Data.SpiderEssence ?? 0}";
        DrawCaps(progress, new Vector2(196, 26), 0.27f, TechDim * 1.5f * alpha);

        // the controls, with the keys drawn
        if (_keys != null)
            _keys.DrawLine(SpriteBatch, _buttonFont, "{JUMP} JUMP / HOLD TO SWING    {ATTACK} PUNCH    {PAUSE} PAUSE",
                new Vector2(196, 42), 0.27f, Color.White * (0.85f * alpha));

        // Back to Title and Credits, small, top right
        _creditsBounds = SmallButton("CREDITS", new Vector2(width - 12, 10), CreditsIndex, alpha);
        _titleBounds = SmallButton("TITLE", new Vector2(_creditsBounds.X - 8, 10), TitleIndex, alpha);
    }

    private Rectangle SmallButton(string label, Vector2 topRight, int index, float alpha)
    {
        const float scale = 0.32f;
        float textWidth = _buttonFont.MeasureString(label).X * scale;
        var area = new Rectangle((int)(topRight.X - textWidth - 20), (int)topRight.Y, (int)(textWidth + 20), 24);
        float fade = _fade[index];
        Fill(new RectangleF(area.X, area.Y, area.Width, area.Height), Color.Lerp(TechPanel, Tech * 0.5f, fade) * (0.8f * alpha));
        Fill(new RectangleF(area.X, area.Y + area.Height - 2, area.Width, 2), Tech * ((0.4f + 0.6f * fade) * alpha));
        DrawCaps(label, new Vector2(area.X + 10, area.Y + 4), scale, Color.White * alpha);
        return area;
    }

    /// <summary>The five tech buttons along the bottom</summary>
    private void DrawDock(float width, float height, float alpha)
    {
        const float buttonHeight = 44, gap = 6, margin = 10;
        float buttonWidth = (width - margin * 2 - gap * (DockCount - 1)) / DockCount;
        float y = height - buttonHeight - 8;

        // a dark strip behind it
        Fill(new RectangleF(0, y - 8, width, height - y + 8), TechPanel * (0.55f * alpha));
        Fill(new RectangleF(0, y - 8, width, 1), Tech * (0.4f * alpha));

        for (int i = 0; i < DockCount; i++)
        {
            var area = new Rectangle((int)(margin + i * (buttonWidth + gap)), (int)y, (int)buttonWidth, (int)buttonHeight);
            _dockBounds[i] = area;
            float fade = _fade[i];
            bool locked = !Menu.Items[i].IsEnabled;
            var texture = fade > 0.5f ? _buttonHover : _button;
            var tint = locked ? new Color(120, 120, 135) : Color.White;
            // lifts a little when selected
            var drawn = new Rectangle(area.X, area.Y - (int)(4 * fade), area.Width, area.Height);
            SpriteBatch.Draw(texture, drawn, tint * alpha);
            string label = Labels[i] == "ENDLESS RUN" ? "RUN" : Labels[i];
            var textColor = fade > 0.5f ? new Color(8, 26, 54) : locked ? new Color(190, 190, 200) : Color.White;
            float scale = TextLayout.FitScale(_buttonFont, label, buttonWidth - 46, 0.56f);
            var size = _buttonFont.MeasureString(label) * scale;
            var at = new Vector2(MathF.Round(drawn.X + (drawn.Width - 18 - size.X) / 2),
                TextLayout.CenteredTop(_buttonFont, label, drawn.Center.Y - 1, scale));
            if (fade <= 0.5f)
                SpriteBatch.DrawString(_buttonFont, label, at + new Vector2(1.5f, 1.5f), Color.Black * (0.7f * alpha), 0, Vector2.Zero,
                    scale, SpriteEffects.None, 0);
            SpriteBatch.DrawString(_buttonFont, label, at, textColor * alpha, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            if (locked)
                DrawLockIcon(new Vector2(drawn.Right - 34, drawn.Center.Y), alpha);
        }
    }

    private void DrawLockIcon(Vector2 at, float alpha)
    {
        var steel = new Color(200, 200, 210) * alpha;
        Fill(new RectangleF(at.X - 5, at.Y - 9, 2, 6), steel);
        Fill(new RectangleF(at.X + 3, at.Y - 9, 2, 6), steel);
        Fill(new RectangleF(at.X - 5, at.Y - 10, 10, 2), steel);
        Fill(new RectangleF(at.X - 7, at.Y - 3, 14, 10), new Color(230, 180, 50) * alpha);
    }

    private void DrawBrackets(RectangleF box, Color color, float arm, float thick)
    {
        float right = box.X + box.Width, bottom = box.Y + box.Height;
        Fill(new RectangleF(box.X, box.Y, arm, thick), color);
        Fill(new RectangleF(box.X, box.Y, thick, arm), color);
        Fill(new RectangleF(right - arm, box.Y, arm, thick), color);
        Fill(new RectangleF(right - thick, box.Y, thick, arm), color);
        Fill(new RectangleF(box.X, bottom - thick, arm, thick), color);
        Fill(new RectangleF(box.X, bottom - arm, thick, arm), color);
        Fill(new RectangleF(right - arm, bottom - thick, arm, thick), color);
        Fill(new RectangleF(right - thick, bottom - arm, thick, arm), color);
    }

    private void DrawCaps(string text, Vector2 at, float scale, Color color)
    {
        var position = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        SpriteBatch.DrawString(_buttonFont, text, position + new Vector2(1, 1), Color.Black * (color.A / 255f * 0.8f), 0, Vector2.Zero,
            scale, SpriteEffects.None, 0);
        SpriteBatch.DrawString(_buttonFont, text, position, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    // ======================= title screen =======================

    /// <summary>Where things go on the title screen (worked out from the window size each frame)</summary>
    private readonly record struct TitleSpots(
        RectangleF Logo, Vector2 Anchor, float RopeLength, float Scale, float PressY);

    private TitleSpots TitleLayout(float width, float height)
    {
        // logo across the top, web hanging from the middle of its bottom edge, "press any button" near the bottom
        float logoHeight = height * 0.25f;
        var logo = new RectangleF(width * 0.15f, height * 0.04f, width * 0.7f, logoHeight);
        var anchor = new Vector2(MathF.Round(width / 2), MathF.Round(logo.Y + logoHeight - height * 0.02f));

        // twice his size on the menu (6x at 800x480)
        float scale = MenuScale(height) * 2;
        return new TitleSpots(logo, anchor, height * 0.1f, scale, height * 0.88f);
    }

    /// <summary>How far through the leap from the title into the menu he is, 0 to 1</summary>
    private float IntroProgress => Math.Clamp(_introTime / IntroSeconds, 0f, 1f);

    /// <summary>The web's angle from straight down right now (radians, positive = swung to the right)</summary>
    private float SwingAngle => MathHelper.ToRadians(_swingDegrees) * MathF.Sin(_swingPhase);

    /// <summary>
    /// Swings him back and forth. It's a pendulum whose swing gets wider or narrower (and a bit
    /// faster or slower) at random every time he passes through the middle, so it never settles
    /// into the exact same rhythm
    /// </summary>
    private void UpdateSwing(float dt)
    {
        int halfSwing = (int)(_swingPhase / MathF.PI);
        _swingPhase += dt * MathF.Tau / _swingPeriod;
        if ((int)(_swingPhase / MathF.PI) != halfSwing)
        {
            _swingTarget = RandomBetween(MinSwingDegrees, MaxSwingDegrees);
            _swingPeriod = RandomBetween(MinSwingPeriod, MaxSwingPeriod);
        }
        if (_swingPhase > MathF.Tau * 1000)       // keep the number small
            _swingPhase -= MathF.Tau * 1000;

        _swingDegrees += (_swingTarget - _swingDegrees) * MathF.Min(1, dt * 1.2f);
    }

    /// <summary>The end of the web (where his feet are) for a web at this angle</summary>
    private static Vector2 RopeEnd(TitleSpots title, float angle)
        => title.Anchor + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * title.RopeLength;

    /// <summary>The middle of his body while hanging from a web at this angle</summary>
    private static Vector2 HangingCenter(TitleSpots title, float angle)
    {
        var frame = MenuSpiderFrames.WebDrop;
        var fromOrigin = (new Vector2(frame.Source.Width, frame.Source.Height) / 2 - frame.Origin) * title.Scale;
        return RopeEnd(title, angle) + Vector2.Transform(fromOrigin, Matrix.CreateRotationZ(-angle));
    }

    /// <summary>Title screen: hanging upside down from the logo by a web</summary>
    private void DrawHanging(TitleSpots title, float alpha)
    {
        float angle = SwingAngle;
        var end = RopeEnd(title, angle);
        DrawWeb(title.Anchor, end, alpha);

        // the sprite turns with the web (MonoGame rotates clockwise, the web angle goes counterclockwise)
        var frame = MenuSpiderFrames.WebDrop;
        SpriteBatch.Draw(_spidey, end, frame.Source, Color.White * alpha, -angle, frame.Origin, title.Scale,
            SpriteEffects.None, 0);
    }

    /// <summary>
    /// The leap from the title into the menu: the web zips back up, and he flips through the air
    /// in an arc down to his spot on the roof, shrinking to his menu size on the way
    /// </summary>
    private void DrawLeap(TitleSpots title, Vector2 feet, float height, float alpha)
    {
        // web zips back up to the logo
        float retract = Math.Clamp(_introTime / WebRetractSeconds, 0f, 1f);
        if (retract < 1)
            DrawWeb(title.Anchor, Vector2.Lerp(RopeEnd(title, _releaseAngle), title.Anchor, retract), alpha);

        float u = IntroProgress;
        float scale = MathHelper.Lerp(title.Scale, MenuScale(height), SmoothStep(u));

        // his body's center moves in a straight line from where he hung to where he'll stand,
        // plus a hop up and over (a parabola), like a jump
        var start = HangingCenter(title, _releaseAngle);
        var falling = SpiderFrames.Falling;
        var end = feet - new Vector2(0, falling.Source.Height / 2f * MenuScale(height));
        var center = Vector2.Lerp(start, end, u) - new Vector2(0, height * 0.22f * 4 * u * (1 - u));

        // tucked flip for most of it, then straightens out to drop onto the roof
        SpiderFrames.Frame frame;
        if (u < 0.7f)
            frame = SpiderFrames.Flip[(int)(_introTime / 0.06f) % SpiderFrames.Flip.Length];
        else if (u < 0.82f)
            frame = SpiderFrames.Apex;
        else
            frame = falling;

        // drawn around the middle of the frame so swapping frames doesn't make him jump around
        var middle = new Vector2(frame.Source.Width, frame.Source.Height) / 2;
        SpriteBatch.Draw(_spidey, center, frame.Source, Color.White * alpha, 0, middle, scale,
            SpriteEffects.None, 0);
    }

    private void DrawWeb(Vector2 from, Vector2 to, float alpha)
    {
        DrawLine(from, to, Color.Black * (0.35f * alpha), 5);
        DrawLine(from, to, (_costume?.Web ?? WebColor) * alpha, 2.5f);
    }

    private void DrawLine(Vector2 from, Vector2 to, Color color, float width)
    {
        var d = to - from;
        if (d.LengthSquared() < 0.01f)
            return;
        SpriteBatch.Draw(Stack.BlankTexture, from, null, color, MathF.Atan2(d.Y, d.X),
            new Vector2(0, 0.5f), new Vector2(d.Length(), width), SpriteEffects.None, 0);
    }

    /// <summary>The logo and the blinking "press any button" (they fade and drift up as the menu comes in)</summary>
    private void DrawTitleScreen(TitleSpots title, float width, float height, float alpha)
    {
        float rise = (1 - alpha) * height * 0.08f;
        var logo = title.Logo with { Y = title.Logo.Y - rise };

        DrawLogo(logo, alpha);

        // "press any button", gently pulsing (it vanishes quickly once something's pressed)
        float pulse = _phase == Phase.Title ? 0.55f + 0.45f * MathF.Sin(_clock * 4f) : 1f;
        var font = _buttonFont;
        float textScale = TextLayout.FitScale(font, PressText, width * 0.8f, 0.7f);
        var textSize = font.MeasureString(PressText) * textScale;
        var textPosition = new Vector2(MathF.Round((width - textSize.X) / 2),
            TextLayout.CenteredTop(font, PressText, title.PressY - rise, textScale));
        float pressAlpha = alpha * alpha * pulse;
        DrawOutlinedText(font, PressText, textPosition, textScale, Color.White * pressAlpha, LogoOutline * pressAlpha, 2);

        // small fan-project disclaimer along the bottom edge (steady, not pulsing)
        var smallFont = Theme.TextFont;
        float smallScale = TextLayout.FitScale(smallFont, DisclaimerText, width * 0.9f, 0.6f);
        var smallSize = smallFont.MeasureString(DisclaimerText) * smallScale;
        var smallPosition = new Vector2(MathF.Round((width - smallSize.X) / 2),
            TextLayout.CenteredTop(smallFont, DisclaimerText, height * 0.96f - rise, smallScale));
        DrawOutlinedText(smallFont, DisclaimerText, smallPosition, smallScale,
            HintColor * (alpha * alpha), LogoOutline * (alpha * alpha), 1);
    }

    /// <summary>
    /// The logo, fit inside the box (keeping its shape) and centered along the box's bottom edge,
    /// which is where the web hangs from on the title screen
    /// </summary>
    private void DrawLogo(RectangleF box, float alpha)
    {
        if (_logo == null)
        {
            DrawTextLogo(box, alpha);
            return;
        }

        float scale = MathF.Min(box.Width / _logo.Width, box.Height / _logo.Height);
        var size = new Vector2(_logo.Width, _logo.Height) * scale;
        var position = new Vector2(box.X + (box.Width - size.X) / 2, box.Y + box.Height - size.Y);
        SpriteBatch.Draw(_logo, position, null, Color.White * alpha, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    /// <summary>
    /// Stand-in logo until there's art: "SPIDER-MAN" in the Amazing Spider-Man font, "ENDLESS" under it
    /// </summary>
    private void DrawTextLogo(RectangleF box, float alpha)
    {
        const string top = "ENDLESS", bottom = "WEB";

        // each line as big as fits: "SPIDER-MAN" gets the full width and ~60% of the height,
        // "ENDLESS" 60% of the width and ~30% of the height
        var topFont = _logoTopFont;
        var (topInkTop, topInkBottom) = TextLayout.InkExtent(topFont, top);
        float topScale = MathF.Min(TextLayout.FitScale(topFont, bottom, box.Width, 4f),
            box.Height * 0.3f / (topInkBottom - topInkTop));
        float topWidth = topFont.MeasureString(top).X * topScale;

        var bottomFont = _logoBottomFont;
        var (bottomInkTop, bottomInkBottom) = TextLayout.InkExtent(bottomFont, bottom);
        float bottomScale = MathF.Min(TextLayout.FitScale(bottomFont, top, box.Width, 4f),
            box.Height * 0.6f / (bottomInkBottom - bottomInkTop));
        float bottomWidth = bottomFont.MeasureString(bottom).X * bottomScale;

        // stack the two lines (by their visible pixels) and sit them on the bottom of the box
        float gap = box.Height * 0.04f;
        float topInk = (topInkBottom - topInkTop) * topScale;
        float bottomInk = (bottomInkBottom - bottomInkTop) * bottomScale;
        float inkTop = box.Y + box.Height - (topInk + gap + bottomInk);

        var topPosition = new Vector2(MathF.Round(box.X + (box.Width - topWidth) / 2), MathF.Round(inkTop - topInkTop * topScale));
        var bottomPosition = new Vector2(MathF.Round(box.X + (box.Width - bottomWidth) / 2),
            MathF.Round(inkTop + topInk + gap - bottomInkTop * bottomScale));

        DrawOutlinedText(topFont, top, topPosition, topScale, LogoRed * alpha, LogoOutline * alpha, 3);
        DrawOutlinedText(bottomFont, bottom, bottomPosition, bottomScale, Color.White * alpha, LogoOutline * alpha, 3);
    }

    private void DrawOutlinedText(SpriteFont font, string text, Vector2 position, float scale, Color color,
        Color outline, float thickness)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx != 0 || dy != 0)
                    SpriteBatch.DrawString(font, text, position + new Vector2(dx, dy) * thickness, outline, 0,
                        Vector2.Zero, scale, SpriteEffects.None, 0);
            }
        }
        SpriteBatch.DrawString(font, text, position, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private float RandomBetween(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    private void Fill(RectangleF area, Color color)
        => SpriteBatch.Draw(Stack.BlankTexture, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero,
            new Vector2(area.Width, area.Height), SpriteEffects.None, 0);
}
