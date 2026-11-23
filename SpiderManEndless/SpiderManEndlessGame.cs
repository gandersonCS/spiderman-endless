using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Audio;
using CIS580.Flow;
using CIS580.Input;
using CIS580.Settings;
using CIS580.UI;
using SpiderManEndless.Audio;
using SpiderManEndless.Input;
using SpiderManEndless.Settings;
using SpiderManEndless.States;
using SpiderManEndless.UI;

namespace SpiderManEndless;

/// <summary>
/// The main game class. This is deliberately very simple: it creates the shared services, and
/// the app's flow (its high-level states) and layer stack (its user interface) do the rest.
/// </summary>
/// <remarks>
/// Each frame runs in this order:
/// <list type="number">
/// <item>read the input devices</item>
/// <item>update the app's flow: change state if requested, then update the states (which runs the game)</item>
/// <item>update the user interface layers</item>
/// <item>update the audio (applying any changed settings)</item>
/// <item>draw the layers</item>
/// </list>
/// <para>
/// Everything is drawn at the size the game was designed for (<see cref="CanvasWidth"/> x
/// <see cref="CanvasHeight"/>) into a render target, which is then scaled up to fill the window
/// or screen (with black bars if the shape differs). So fullscreen on any monitor looks like the
/// game at 800x480, just bigger, and the mouse is converted to match.
/// </para>
/// </remarks>
public class SpiderManEndlessGame : Game
{
    private GraphicsDeviceManager _graphics;
    private readonly InputState _input;
    private readonly UiInput _uiInput;
    private readonly LayerStack _layers;
    private readonly AppFlow _flow;
    private readonly AudioManager _audio;
    private GameAudio _gameAudio;
    private readonly UserSettings _settings;
    private readonly SaveFile _save;

    /// <summary>The size the game is drawn at, before it's scaled up to the screen</summary>
    public const int CanvasWidth = 800, CanvasHeight = 480;

    private RenderTarget2D _canvas;
    private RenderTarget2D _sharpCanvas;    // the canvas blown up by a whole number, for "sharp bilinear" scaling
    private SpriteBatch _presentBatch;
    private Rectangle _canvasOnScreen;      // where the canvas was last drawn in the window
    private ScreenMode _appliedScreenMode;

    /// <param name="args">
    /// Command-line arguments. "--play" skips the menus and starts a game immediately,
    /// which is handy while working on gameplay.
    /// </param>
    public SpiderManEndlessGame(string[] args)
    {
        _graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        Window.Title = "Spider-Man Endless";
        IsMouseVisible = true;

        // Services shared with the rest of the game
        _input = new InputState();
        Services.AddService(_input);

        _uiInput = new UiInput(_input);
        Services.AddService(_uiInput);

        // The player's settings and controls, as they last left them
        _settings = UserSettings.Load(new SettingsStore(SettingsStore.DefaultDirectory("SpiderManEndless")));
#if DEBUG
        Console.WriteLine($"[Settings] {_settings.Store.Directory}"
            + (_settings.Store.LastError != null ? $" (couldn't load: {_settings.Store.LastError.Message})" : ""));
#endif
        // fullscreen by default; changing it in Options takes effect right away (see Update)
        ApplyScreenMode(_settings.Game.ScreenMode, applyNow: false);
        _input.MouseTransform = WindowToCanvas;

        Services.AddService(_settings);
        Services.AddService(_settings.Game);
        Services.AddService(_settings.Input);        // The local players' input preferences (e.g. invert Y)
        Services.AddService(_settings.Controls);
        Services.AddService(new PausePolicy());      // Change its settings to change who can pause, etc.

        // save data (high score, last score, essence), stored next to the settings file
        _save = new SaveFile(_settings.Store);
#if DEBUG
        Console.WriteLine($"[Save] {_settings.Store.PathOf(SaveFile.FileName)}");
#endif
        Services.AddService(_save);

        _audio = new AudioManager();
        Services.AddService(_audio);

        // The layer stack retrieves the input services, so it must be created after them.
        // It loads the theme (including the menus' sounds) when its content loads.
        _layers = new LayerStack(this, content => GameTheme.Create(content, _audio));
        Components.Add(_layers);

        _flow = new AppFlow(this, _layers, _uiInput);
#if DEBUG
        _flow.StateChanged += change => Console.WriteLine($"[AppFlow] {change}");
#endif

        if (args.Contains("--play"))
            _flow.Change(new LoadingState(new InGameState(new[] { _settings.Controls.SinglePlayer(0) })));
        else
            _flow.Change(new IntroState());      // the opening cutscene, then the title screen
    }

    /// <summary>
    /// Sets up the window for a screen mode: exclusive fullscreen, a window, or a borderless
    /// window covering the screen ("fullscreen windowed")
    /// </summary>
    /// <param name="mode">The screen mode</param>
    /// <param name="applyNow">
    /// Whether to apply it right away (false while the game is starting up, when the graphics
    /// device hasn't been created yet and picks the settings up when it is)
    /// </param>
    private void ApplyScreenMode(ScreenMode mode, bool applyNow)
    {
        _appliedScreenMode = mode;
        var display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        bool fullscreen = mode != ScreenMode.Windowed;
        bool hardwareSwitch = mode == ScreenMode.Fullscreen;

        // switching straight from one kind of fullscreen to the other doesn't always take on
        // DesktopGL, so drop back to a window first
        if (applyNow && fullscreen && _graphics.IsFullScreen && _graphics.HardwareModeSwitch != hardwareSwitch)
        {
            _graphics.IsFullScreen = false;
            _graphics.ApplyChanges();
        }

        int width, height;
        if (fullscreen)
        {
            (width, height) = (display.Width, display.Height);
        }
        else
        {
            // the biggest whole-number multiple of the canvas that comfortably fits on the screen,
            // so the pixel art stays crisp (800x480 -> 1600x960 on a 1080p monitor)
            int scale = Math.Max(1, Math.Min((int)(display.Width * 0.9f) / CanvasWidth,
                (int)(display.Height * 0.9f) / CanvasHeight));
            (width, height) = (CanvasWidth * scale, CanvasHeight * scale);
        }

        _graphics.HardwareModeSwitch = hardwareSwitch;
        _graphics.IsFullScreen = fullscreen;
        _graphics.PreferredBackBufferWidth = width;
        _graphics.PreferredBackBufferHeight = height;

        if (applyNow)
        {
            _graphics.ApplyChanges();
            if (!fullscreen)
                Window.Position = new Point((display.Width - width) / 2, (display.Height - height) / 2);
        }
    }

    /// <summary>
    /// Converts a point in the window (e.g. the mouse) to the same point on the canvas
    /// </summary>
    private Point WindowToCanvas(Point point)
    {
        var area = _canvasOnScreen;
        if (area.Width <= 0 || area.Height <= 0)
            return point;
        return new Point(
            (int)MathF.Floor((point.X - area.X) * (float)CanvasWidth / area.Width),
            (int)MathF.Floor((point.Y - area.Y) * (float)CanvasHeight / area.Height));
    }

    protected override void LoadContent()
    {
        _canvas = new RenderTarget2D(GraphicsDevice, CanvasWidth, CanvasHeight);
        _presentBatch = new SpriteBatch(GraphicsDevice);

        // The game's music and sound effects
        _gameAudio = new GameAudio(_audio, Content, Services.GetService<GameSettings>());
        Services.AddService(_gameAudio);
    }

    protected override void Update(GameTime gameTime)
    {
        // Read the input devices once per frame, before anything uses them
        _input.Update();
        _uiInput.Update(gameTime.ElapsedGameTime);

        // the Options menu changed the screen mode
        if (_settings.Game.ScreenMode != _appliedScreenMode)
            ApplyScreenMode(_settings.Game.ScreenMode, applyNow: true);

        _flow.Update(gameTime);

        base.Update(gameTime);    // Updates the LayerStack component

        _gameAudio.Update(gameTime);
    }

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        // Settings are saved when the options menu closes; this catches anything changed since
        _settings.Save();
        base.OnExiting(sender, args);
    }

    protected override bool BeginDraw()
    {
        if (!base.BeginDraw())
            return false;

        // everything draws onto the canvas, at the game's own size
        GraphicsDevice.SetRenderTarget(_canvas);
        return true;
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);

        base.Draw(gameTime);    // The real drawing happens inside the LayerStack component

        PresentCanvas();
    }

    /// <summary>
    /// Draws the canvas scaled up to fill the window, as big as fits while keeping its shape
    /// (centered, with black bars on the sides or top and bottom if needed)
    /// </summary>
    private void PresentCanvas()
    {
        GraphicsDevice.SetRenderTarget(null);
        GraphicsDevice.Clear(Color.Black);

        var screen = GraphicsDevice.PresentationParameters.Bounds;
        float scale = MathF.Min(screen.Width / (float)CanvasWidth, screen.Height / (float)CanvasHeight);
        int width = (int)MathF.Round(CanvasWidth * scale), height = (int)MathF.Round(CanvasHeight * scale);
        _canvasOnScreen = new Rectangle((screen.Width - width) / 2, (screen.Height - height) / 2, width, height);

        // "Sharp bilinear" scaling. A whole-number scale (2x, 3x) can copy each pixel into an exact
        // square, so it's drawn with point sampling and stays perfectly sharp. A scale like 2.25x
        // (800x480 on a 1080p screen) can't: point sampling would make some pixels 2 wide and some
        // 3 (wobbly), and smoothing (linear) the whole way blurs every edge across 2+ screen pixels.
        // So: first blow it up by the biggest whole number that fits (2x -> 1600x960) with point
        // sampling, then smooth only the small leftover stretch (1.125x). Edges only blur by a
        // fraction of a pixel, so it looks crisp but still fills the screen evenly.
        int wholeScale = Math.Max(1, (int)MathF.Floor(scale + 0.001f));
        if (MathF.Abs(scale - wholeScale) < 0.001f)
        {
            _presentBatch.Begin(samplerState: SamplerState.PointClamp);
            _presentBatch.Draw(_canvas, _canvasOnScreen, Color.White);
            _presentBatch.End();
        }
        else
        {
            if (_sharpCanvas == null || _sharpCanvas.Width != CanvasWidth * wholeScale)
            {
                _sharpCanvas?.Dispose();
                _sharpCanvas = new RenderTarget2D(GraphicsDevice, CanvasWidth * wholeScale, CanvasHeight * wholeScale);
            }

            GraphicsDevice.SetRenderTarget(_sharpCanvas);
            _presentBatch.Begin(samplerState: SamplerState.PointClamp);
            _presentBatch.Draw(_canvas, _sharpCanvas.Bounds, Color.White);
            _presentBatch.End();

            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(Color.Black);
            _presentBatch.Begin(samplerState: SamplerState.LinearClamp);
            _presentBatch.Draw(_sharpCanvas, _canvasOnScreen, Color.White);
            _presentBatch.End();
        }

        // leave the viewport at the canvas size, so anything that looks at it between frames
        // (e.g. while updating) sees the size the game is drawn at
        GraphicsDevice.Viewport = new Viewport(0, 0, Math.Min(CanvasWidth, screen.Width),
            Math.Min(CanvasHeight, screen.Height));
    }
}
