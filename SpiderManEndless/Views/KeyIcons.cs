using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace SpiderManEndless.Views;

/// <summary>
/// Pictures of the keys and the mouse (Gerald's Keys and a mouse-click icon, both CC0), for
/// showing the controls: write {SPACE}, {E}, {ESC}, {R}, {A} or {CLICK} in a line of text and
/// <see cref="DrawLine"/> draws the key there instead of the word.
/// </summary>
public sealed class KeyIcons
{
    private readonly Dictionary<string, Texture2D> _icons = new(StringComparer.OrdinalIgnoreCase);

    public KeyIcons(ContentManager content)
    {
        foreach (var (token, asset) in new[] { ("SPACE", "key_space"), ("E", "key_e"), ("ESC", "key_esc"), ("R", "key_r"),
                     ("A", "key_a"), ("CLICK", "mouse_left") })
        {
            try { _icons[token] = content.Load<Texture2D>($"Textures/Keys/{asset}"); }
            catch (ContentLoadException) { }     // (missing: the word gets drawn instead)
        }
    }

    /// <summary>True if the text has any {KEY} in it</summary>
    public static bool HasIcons(string text) => text.Contains('{');

    /// <summary>
    /// Draws one line, with each {KEY} as its picture (as tall as a capital, a little bigger).
    /// Returns how wide it came out
    /// </summary>
    public float DrawLine(SpriteBatch batch, SpriteFont font, string text, Vector2 at, float scale, Color color, bool draw = true)
    {
        float capital = font.GetGlyphs().TryGetValue('M', out var m) ? m.BoundsInTexture.Height : font.LineSpacing;
        float iconHeight = MathF.Max(capital * 1.3f, font.LineSpacing * 0.9f) * scale;     // a little taller than a capital
        float x = at.X;
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('{', i);
            int close = open < 0 ? -1 : text.IndexOf('}', open);
            string plain = open < 0 || close < 0 ? text[i..] : text[i..open];
            if (plain.Length > 0)
            {
                if (draw)
                    batch.DrawString(font, plain, new Vector2(MathF.Round(x), MathF.Round(at.Y)), color, 0, Vector2.Zero, scale,
                        SpriteEffects.None, 0);
                x += font.MeasureString(plain).X * scale;
            }
            if (open < 0 || close < 0)
                break;
            string token = text[(open + 1)..close];
            if (_icons.TryGetValue(token, out var icon))
            {
                float w = icon.Width * iconHeight / icon.Height;
                if (draw)
                    batch.Draw(icon, new Rectangle((int)MathF.Round(x), (int)MathF.Round(at.Y - iconHeight * 0.08f), (int)MathF.Round(w),
                        (int)MathF.Round(iconHeight)), Color.White * (color.A / 255f));
                x += w;
            }
            else
            {
                if (draw)
                    batch.DrawString(font, token, new Vector2(MathF.Round(x), MathF.Round(at.Y)), color, 0, Vector2.Zero, scale,
                        SpriteEffects.None, 0);
                x += font.MeasureString(token).X * scale;
            }
            i = close + 1;
        }
        return x - at.X;
    }

    /// <summary>How wide <see cref="DrawLine"/> would draw it</summary>
    public float Measure(SpriteFont font, string text, float scale) => DrawLine(null, font, text, Vector2.Zero, scale, Color.White, draw: false);
}
