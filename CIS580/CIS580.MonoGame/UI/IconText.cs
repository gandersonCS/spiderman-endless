using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CIS580.UI;

/// <summary>
/// Lets a game draw button pictures inside the library's own text (a <see cref="PromptLayer"/>'s
/// hints): text can name a control in braces, like "{CONFIRM} OK", and the game draws the
/// player's button for it. The library doesn't know about button pictures itself, so a game that
/// has them sets both of these at startup; without them the library writes the controls out as text.
/// </summary>
public static class IconText
{
    /// <summary>How wide a line with {CONTROL}s in it draws: (font, text, scale) → width</summary>
    public static Func<SpriteFont, string, float, float> Measure { get; set; }

    /// <summary>Draws a line with {CONTROL}s in it: (batch, font, text, top-left, scale, color)</summary>
    public static Action<SpriteBatch, SpriteFont, string, Vector2, float, Color> Draw { get; set; }

    /// <summary>True when the game has set both</summary>
    public static bool Available => Measure != null && Draw != null;
}
