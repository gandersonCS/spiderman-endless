using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;

namespace CIS580.UI;

/// <summary>
/// A stack of user interface layers, drawn bottom to top, with input going to the top.
/// </summary>
/// <remarks>
/// Each frame, the stack works down from the top layer to decide:
/// <list type="bullet">
/// <item>which layers are covered: everything beneath a layer that isn't a popup (except backdrops)</item>
/// <item>which layers have focus: the topmost layer that accepts input, and the layers beneath it
/// for as long as they pass input through</item>
/// </list>
/// Layers then transition toward visible or hidden, layers that finished closing are removed,
/// and each layer is updated, given input if it has focus, and drawn if it is on screen.
/// The game must register <see cref="InputState"/> and <see cref="UiInput"/> services before
/// creating the stack.
/// </remarks>
public sealed class LayerStack : DrawableGameComponent
{
    private readonly List<Layer> _layers = new();
    private readonly List<Layer> _snapshot = new();
    private readonly Func<ContentManager, UiTheme> _createTheme;

    private Layer[] _pendingReplacement;
    private bool _isLoaded;

    // Whether a layer wants the "hand" pointer this frame (it's over something clickable)
    private bool _handCursorRequested;
    private bool _handCursorShown;

    /// <summary>
    /// The layers, bottom to top
    /// </summary>
    public IReadOnlyList<Layer> Layers => _layers;

    /// <summary>
    /// The look of the user interface
    /// </summary>
    public UiTheme Theme { get; private set; }

    /// <summary>
    /// The state of the input devices
    /// </summary>
    public InputState Input { get; }

    /// <summary>
    /// Menu navigation input
    /// </summary>
    public UiInput UiInput { get; }

    /// <summary>
    /// A SpriteBatch shared by all layers. It draws in virtual screen units (see
    /// <see cref="VirtualSize"/>) at the window's real resolution
    /// </summary>
    public ScaledSpriteBatch SpriteBatch { get; private set; }

    /// <summary>
    /// The size of the "virtual screen" the layers lay things out on (e.g. 800x480), whatever the
    /// window's real size. It's scaled up to fit the window (keeping its shape, centered, with
    /// black bars if the shapes differ), but drawn at the window's full resolution, so it stays
    /// sharp. Zero (the default) means no virtual screen: layers work in real pixels.
    /// </summary>
    public Point VirtualSize { get; set; }

    /// <summary>
    /// The screen to lay things out on: the virtual screen if there is one, otherwise the real
    /// viewport. Use this, not GraphicsDevice.Viewport, for the screen's size
    /// </summary>
    public Viewport Screen => VirtualSize == Point.Zero
        ? GraphicsDevice.Viewport
        : new Viewport(0, 0, VirtualSize.X, VirtualSize.Y);

    /// <summary>Real screen pixels per virtual screen unit</summary>
    public float ScreenScale { get; private set; } = 1;

    /// <summary>Where the virtual screen's top-left corner is on the real screen (past any black bars)</summary>
    public Vector2 ScreenOffset { get; private set; }

    /// <summary>
    /// Works out <see cref="ScreenScale"/> and <see cref="ScreenOffset"/> for the window's current
    /// size (done at the start of every Draw, so it follows window and fullscreen changes)
    /// </summary>
    public void UpdateScreenScaling()
    {
        var pp = GraphicsDevice.PresentationParameters;
        if (VirtualSize == Point.Zero || pp.BackBufferWidth <= 0 || pp.BackBufferHeight <= 0)
        {
            ScreenScale = 1;
            ScreenOffset = Vector2.Zero;
        }
        else
        {
            ScreenScale = MathF.Min(pp.BackBufferWidth / (float)VirtualSize.X, pp.BackBufferHeight / (float)VirtualSize.Y);
            ScreenOffset = new Vector2(
                MathF.Round((pp.BackBufferWidth - VirtualSize.X * ScreenScale) / 2),
                MathF.Round((pp.BackBufferHeight - VirtualSize.Y * ScreenScale) / 2));
        }

        if (SpriteBatch != null)
            SpriteBatch.ScreenTransform = Matrix.CreateScale(ScreenScale, ScreenScale, 1)
                                        * Matrix.CreateTranslation(ScreenOffset.X, ScreenOffset.Y, 0);
    }

    /// <summary>
    /// Converts an area of the virtual screen to real screen pixels (e.g. for a graphics
    /// Viewport or a ScissorRectangle, which are always in real pixels)
    /// </summary>
    public Rectangle ToScreenPixels(Rectangle area)
    {
        int left = (int)MathF.Round(ScreenOffset.X + area.Left * ScreenScale);
        int top = (int)MathF.Round(ScreenOffset.Y + area.Top * ScreenScale);
        int right = (int)MathF.Round(ScreenOffset.X + area.Right * ScreenScale);
        int bottom = (int)MathF.Round(ScreenOffset.Y + area.Bottom * ScreenScale);
        return new Rectangle(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Converts a point in real screen pixels (e.g. the mouse) to the virtual screen
    /// </summary>
    public Point ToVirtual(Point pixel) => new(
        (int)MathF.Floor((pixel.X - ScreenOffset.X) / ScreenScale),
        (int)MathF.Floor((pixel.Y - ScreenOffset.Y) / ScreenScale));

    /// <summary>
    /// A 1x1 white texture, for drawing solid rectangles
    /// </summary>
    public Texture2D BlankTexture { get; private set; }

    /// <summary>
    /// Creates a layer stack
    /// </summary>
    /// <param name="game">The game</param>
    /// <param name="createTheme">Creates the UI theme once content can be loaded</param>
    public LayerStack(Game game, Func<ContentManager, UiTheme> createTheme) : base(game)
    {
        _createTheme = createTheme ?? throw new ArgumentNullException(nameof(createTheme));
        Input = game.Services.GetService<InputState>()
            ?? throw new InvalidOperationException("Register an InputState service before creating the LayerStack.");
        UiInput = game.Services.GetService<UiInput>()
            ?? throw new InvalidOperationException("Register a UiInput service before creating the LayerStack.");
    }

    protected override void LoadContent()
    {
        SpriteBatch = new ScaledSpriteBatch(GraphicsDevice);
        UpdateScreenScaling();
        BlankTexture = new Texture2D(GraphicsDevice, 1, 1);
        BlankTexture.SetData(new[] { Color.White });
        Theme = _createTheme(Game.Content);

        _isLoaded = true;
        foreach (var layer in _layers)
            layer.Load();
    }

    protected override void UnloadContent()
    {
        foreach (var layer in _layers)
            layer.Unload();
    }

    /// <summary>
    /// Adds a layer to the top of the stack
    /// </summary>
    public void Push(Layer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (layer.Stack != null)
            throw new InvalidOperationException("The layer is already in a stack.");

        layer.Stack = this;
        layer.IsClosing = false;
        _layers.Add(layer);
        if (_isLoaded)
            layer.Load();
    }

    /// <summary>
    /// Closes a layer, and any layers it opened: they transition off, then are removed
    /// </summary>
    public void Close(Layer layer)
    {
        if (layer.Stack == this)
            layer.MarkClosing();
    }

    /// <summary>
    /// Closes every layer, then, once they have all transitioned off, pushes the given layers.
    /// Use this to move between major parts of the game, such as from the menus into play.
    /// </summary>
    public void ReplaceAll(params Layer[] layers)
    {
        foreach (var layer in _layers)
            layer.IsClosing = true;
        _pendingReplacement = layers;
    }

    /// <summary>
    /// Fills the screen with a color (e.g. translucent black, to dim the layers beneath a popup)
    /// </summary>
    public void FillScreen(Color color)
    {
        SpriteBatch.Begin();
        SpriteBatch.Draw(BlankTexture, Screen.Bounds, color);
        SpriteBatch.End();
    }

    /// <summary>
    /// Shows the "hand" mouse pointer this frame, because the mouse is over something that can
    /// be clicked. Layers call this from Update or HandleInput, every frame it applies.
    /// </summary>
    public void RequestHandCursor() => _handCursorRequested = true;

    public override void Update(GameTime gameTime)
    {
        _handCursorRequested = false;
        UpdateLayerStates(_layers, gameTime.ElapsedGameTime, Game.IsActive);

        RemoveClosedLayers();

        if (_pendingReplacement != null && _layers.Count == 0)
        {
            var replacement = _pendingReplacement;
            _pendingReplacement = null;
            foreach (var layer in replacement)
                Push(layer);

            // Loading the new layers may have taken a while; don't try to catch up on that time
            Game.ResetElapsedTime();
        }

        // Update and handle input from the top down, using a copy of the list in case
        // layers are added or closed along the way
        _snapshot.Clear();
        _snapshot.AddRange(_layers);
        for (int i = _snapshot.Count - 1; i >= 0; i--)
        {
            var layer = _snapshot[i];
            layer.Update(gameTime);
            if (layer.HasFocus && !layer.IsClosing)
                layer.HandleInput(gameTime);
        }

        UpdateCursor();
    }

    private void UpdateCursor()
    {
        bool wanted = _handCursorRequested && Game.IsActive;
        if (wanted == _handCursorShown)
            return;

        _handCursorShown = wanted;
        try
        {
            Mouse.SetCursor(wanted ? MouseCursor.Hand : MouseCursor.Arrow);
        }
        catch (Exception)
        {
            // Some platforms can't change the pointer; it's only cosmetic
        }
    }

    public override void Draw(GameTime gameTime)
    {
        UpdateScreenScaling();
        _snapshot.Clear();
        _snapshot.AddRange(_layers);
        foreach (var layer in _snapshot)
        {
            if (layer.Transition.Position > 0f)
                layer.Draw(gameTime);
        }
    }

    /// <summary>
    /// Decides which layers are covered and which have focus, from the top down, and advances
    /// their transitions accordingly.
    /// </summary>
    /// <param name="layers">The layers, bottom to top</param>
    /// <param name="elapsed">The time since the last update</param>
    /// <param name="windowActive">Whether the game window has focus; if not, no layer does</param>
    internal static void UpdateLayerStates(IReadOnlyList<Layer> layers, TimeSpan elapsed, bool windowActive)
    {
        bool covered = false;
        bool focusAvailable = windowActive;

        for (int i = layers.Count - 1; i >= 0; i--)
        {
            var layer = layers[i];

            layer.IsCovered = covered && !layer.IsBackdrop;
            layer.Transition.Update(elapsed, !layer.IsClosing && !layer.IsCovered);

            layer.HasFocus = focusAvailable && !layer.IsClosing && !layer.IsCovered
                             && layer.InputMode != InputMode.None;
            if (layer.HasFocus && layer.InputMode == InputMode.Capture)
                focusAvailable = false;

            if (!layer.IsPopup && !layer.IsClosing)
                covered = true;
        }
    }

    private void RemoveClosedLayers()
    {
        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            if (layer.IsClosing && layer.Transition.State == TransitionState.Hidden)
            {
                _layers.RemoveAt(i);
                if (_isLoaded)
                    layer.Unload();
                layer.Stack = null;
                layer.RaiseRemoved();
            }
        }
    }
}
