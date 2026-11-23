using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CIS580.UI;

/// <summary>
/// The SpriteBatch the layers draw with. Layers lay things out on a fixed-size "virtual screen"
/// (e.g. 800x480, see <see cref="LayerStack.VirtualSize"/>), and this draws them at the window's
/// real resolution: every <see cref="Begin"/> adds <see cref="ScreenTransform"/> (scale up, and
/// center), so the GPU draws each sprite straight onto the real screen pixels.
/// </summary>
/// <remarks>
/// <para>
/// Why not just draw at 800x480 and stretch the picture up to fill the screen? Because then every
/// edge and every letter is only as detailed as an 800x480 picture, blown up: that's what made
/// everything look fuzzy. Drawing at the real resolution, the edges of sprites land exactly on
/// screen pixels, and text is drawn from big, detailed fonts (see <see cref="SharpFonts"/>).
/// </para>
/// <para>
/// This works by hiding (<c>new</c>) SpriteBatch's Begin and DrawString. They aren't virtual, so
/// that only happens when the call is made through this type: the layers' <c>SpriteBatch</c>
/// property is a ScaledSpriteBatch, so their calls go through here. Code that takes a plain
/// <c>SpriteBatch</c> parameter still gets the scaling (it's inside the Begin), but its text
/// is drawn from the small fonts, so pass a ScaledSpriteBatch to anything that draws text.
/// </para>
/// </remarks>
public sealed class ScaledSpriteBatch : SpriteBatch
{
    public ScaledSpriteBatch(GraphicsDevice graphicsDevice) : base(graphicsDevice)
    {
    }

    /// <summary>
    /// Added after every Begin's own transform: virtual screen units to real screen pixels
    /// </summary>
    public Matrix ScreenTransform { get; set; } = Matrix.Identity;

    // how the current batch was begun, so text can briefly switch to smooth sampling (see DrawSharp)
    private SpriteSortMode _sortMode;
    private BlendState _blendState;
    private SamplerState _samplerState;
    private DepthStencilState _depthStencilState;
    private RasterizerState _rasterizerState;
    private Effect _effect;
    private Matrix _transform;

    /// <summary>
    /// Begins a batch, exactly like SpriteBatch.Begin, but in virtual screen units (the
    /// <paramref name="transformMatrix"/>, if any, is applied first, then the screen scaling)
    /// </summary>
    public new void Begin(SpriteSortMode sortMode = SpriteSortMode.Deferred, BlendState blendState = null,
        SamplerState samplerState = null, DepthStencilState depthStencilState = null,
        RasterizerState rasterizerState = null, Effect effect = null, Matrix? transformMatrix = null)
    {
        var transform = (transformMatrix ?? Matrix.Identity) * ScreenTransform;
        (_sortMode, _blendState, _samplerState, _depthStencilState, _rasterizerState, _effect, _transform)
            = (sortMode, blendState, samplerState, depthStencilState, rasterizerState, effect, transform);
        base.Begin(sortMode, blendState, samplerState, depthStencilState, rasterizerState, effect, transform);
    }

    /// <summary>
    /// Whether text has to be drawn in a batch of its own: the sharp fonts are drawn shrunk, and
    /// shrinking with point sampling (which pixel art batches use, to keep their pixels crisp)
    /// makes letters jagged. Only for batches drawn in order (Deferred/Immediate), where
    /// splitting the batch doesn't change what's drawn on top of what
    /// </summary>
    private bool TextNeedsSmoothBatch
        => _samplerState != null && _samplerState.Filter == TextureFilter.Point
           && (_sortMode == SpriteSortMode.Deferred || _sortMode == SpriteSortMode.Immediate);

    /// <summary>Draws sharp text, smoothly sampled even in a pixel art (point sampled) batch</summary>
    private void DrawSharp(System.Action draw)
    {
        if (!TextNeedsSmoothBatch)
        {
            draw();
            return;
        }

        base.End();
        base.Begin(_sortMode, _blendState, SamplerState.LinearClamp, _depthStencilState, _rasterizerState, _effect, _transform);
        draw();
        base.End();
        base.Begin(_sortMode, _blendState, _samplerState, _depthStencilState, _rasterizerState, _effect, _transform);
    }

    // ---- text: drawn from the sharp (big) copy of the font when there is one ----

    public new void DrawString(SpriteFont spriteFont, string text, Vector2 position, Color color)
        => DrawString(spriteFont, text, position, color, 0, Vector2.Zero, Vector2.One, SpriteEffects.None, 0);

    public new void DrawString(SpriteFont spriteFont, string text, Vector2 position, Color color, float rotation,
        Vector2 origin, float scale, SpriteEffects effects, float layerDepth)
        => DrawString(spriteFont, text, position, color, rotation, origin, new Vector2(scale), effects, layerDepth);

    public new void DrawString(SpriteFont spriteFont, string text, Vector2 position, Color color, float rotation,
        Vector2 origin, Vector2 scale, SpriteEffects effects, float layerDepth)
    {
        // the sharp font is "ratio" times bigger: draw it that much smaller, so it comes out the
        // same size, but with that much more detail. The origin is in the font's units, so it grows too
        if (SharpFonts.TryGet(spriteFont, out var sharp, out float ratio))
            DrawSharp(() => base.DrawString(sharp, text, position, color, rotation, origin * ratio, scale / ratio, effects, layerDepth));
        else
            base.DrawString(spriteFont, text, position, color, rotation, origin, scale, effects, layerDepth);
    }

    public new void DrawString(SpriteFont spriteFont, StringBuilder text, Vector2 position, Color color)
        => DrawString(spriteFont, text, position, color, 0, Vector2.Zero, Vector2.One, SpriteEffects.None, 0);

    public new void DrawString(SpriteFont spriteFont, StringBuilder text, Vector2 position, Color color, float rotation,
        Vector2 origin, float scale, SpriteEffects effects, float layerDepth)
        => DrawString(spriteFont, text, position, color, rotation, origin, new Vector2(scale), effects, layerDepth);

    public new void DrawString(SpriteFont spriteFont, StringBuilder text, Vector2 position, Color color, float rotation,
        Vector2 origin, Vector2 scale, SpriteEffects effects, float layerDepth)
    {
        if (SharpFonts.TryGet(spriteFont, out var sharp, out float ratio))
            DrawSharp(() => base.DrawString(sharp, text, position, color, rotation, origin * ratio, scale / ratio, effects, layerDepth));
        else
            base.DrawString(spriteFont, text, position, color, rotation, origin, scale, effects, layerDepth);
    }
}
