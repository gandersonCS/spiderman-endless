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
/// The layers lay everything out on an 800x480 "virtual screen" (<see cref="CanvasWidth"/> x 
/// <see cref="CanvasHeight"/>), the size the game was designed for, but it's DRAWN at the
/// window's real resolution: the LayerStack scales every SpriteBatch up to fit (keeping the shape,
/// centered, black bars if needed), and text uses big "_hd" copies of the fonts. So it looks the
/// same on any screen, just sharp. The mouse is converted back to virtual screen units to match.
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

    /// <summary>The size of the virtual screen everything is laid out on (scaled up to fit the window)</summary>
    public const int CanvasWidth = 800, CanvasHeight = 480;
    private ScreenMode _appliedScreenMode;

    /// <param name="args">
    /// Command-line arguments. "--play" skips the menus and starts a game immediately,
    /// which is handy while working on gameplay.
    /// </param>
    public SpiderManEndlessGame(string[] args)
    {
        _graphics = new GraphicsDeviceManager(this);
        // loads each font's sharp "_hd" copy along with it (see SharpFonts)
        Content = new SharpContentManager(Services, "Content");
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
        _input.MouseTransform = point => _layers.ToVirtual(point);    // window pixels -> virtual screen

        Services.AddService(_settings);
        Services.AddService(_settings.Game);
        Services.AddService(_settings.Input);        // The local players' input preferences (e.g. invert Y)
        Services.AddService(_settings.Controls);
        InputGlyphs.Controls = _settings.Controls;   // the on-screen prompts show the player's own bindings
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
        _layers.VirtualSize = new Point(CanvasWidth, CanvasHeight);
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

    protected override void LoadContent()
    {
        // The game's music and sound effects
        _gameAudio = new GameAudio(_audio, Content, Services.GetService<GameSettings>());
        Services.AddService(_gameAudio);

        // The library's popups (the "are you sure?" prompts) draw their confirm and cancel hints
        // with the button pictures too, keyboard or gamepad (see KeyIcons)
        var keys = new Views.KeyIcons(Content);
        CIS580.UI.IconText.Measure = keys.Measure;
        CIS580.UI.IconText.Draw = (batch, font, text, at, scale, color) => keys.DrawLine(batch, font, text, at, scale, color);
    }

    protected override void Update(GameTime gameTime)
    {
        // Read the input devices once per frame, before anything uses them
        _input.Update();
        _uiInput.Update(gameTime.ElapsedGameTime);
        InputGlyphs.Update(_input);     // keys or gamepad buttons in the prompts, whichever was touched last

        // Debug mode: F12 saves a screenshot (at the end of this frame's Draw)
        if (_settings.Game.DebugMode && _input.WasKeyPressed(Microsoft.Xna.Framework.Input.Keys.F12))
            _screenshotRequested = true;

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

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);     // also the black bars, if the window isn't 5:3

        base.Draw(gameTime);    // The real drawing happens inside the LayerStack component

        if (_screenshotRequested)
        {
            _screenshotRequested = false;
            SaveScreenshot();
        }
    }

    private bool _screenshotRequested;

    /// <summary>
    /// Saves what's on screen as a PNG in a Screenshots folder next to the game (Debug mode, F12),
    /// for showing changes off without a capture tool
    /// </summary>
    private void SaveScreenshot()
    {
        try
        {
            int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
            var pixels = new Color[width * height];
            GraphicsDevice.GetBackBufferData(pixels);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].A = 255;      // (the back buffer's alpha isn't meant to be seen)
            using var texture = new Texture2D(GraphicsDevice, width, height);
            texture.SetData(pixels);
            string folder = System.IO.Path.Combine(AppContext.BaseDirectory, "Screenshots");
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, $"shot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
            using var file = System.IO.File.Create(path);
            texture.SaveAsPng(file, width, height);
        }
        catch (Exception)
        {
            // (a screenshot is never worth crashing the game over)
        }
    }
}
