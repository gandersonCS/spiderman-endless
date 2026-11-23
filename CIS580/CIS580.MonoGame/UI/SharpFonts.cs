using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace CIS580.UI;

/// <summary>
/// Pairs each font with a sharp copy: the same font built at a much bigger size (e.g.
/// Fonts/menufont with Fonts/menufont_hd). A SpriteFont is a picture of every letter at one size,
/// so drawing it bigger than that blurs it. The game still measures and lays out text with the
/// normal font, and <see cref="ScaledSpriteBatch"/> draws it with the sharp one, shrunk to the
/// same size: on a big screen the letters have the detail to stay crisp.
/// </summary>
public static class SharpFonts
{
    /// <summary>The name ending of a font's sharp copy (e.g. "Fonts/menufont" + "_hd")</summary>
    public const string Suffix = "_hd";

    private static readonly Dictionary<SpriteFont, (SpriteFont Sharp, float Ratio)> _fonts = new();

    /// <summary>
    /// Pairs a font with its sharp copy
    /// </summary>
    public static void Register(SpriteFont font, SpriteFont sharp)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(sharp);

        // how much bigger the sharp copy is: measured on all of the font's own letters, rather
        // than taken from the font sizes, so the text comes out the same width as it was laid out
        string sample = new(font.Characters.Where(c => c > ' ' && sharp.Characters.Contains(c)).ToArray());
        float width = sample.Length > 0 ? font.MeasureString(sample).X : 0;
        float ratio = width > 0 ? sharp.MeasureString(sample).X / width : sharp.LineSpacing / (float)font.LineSpacing;
        _fonts[font] = (sharp, ratio);
    }

    /// <summary>
    /// Finds a font's sharp copy, and how many times bigger it is
    /// </summary>
    public static bool TryGet(SpriteFont font, out SpriteFont sharp, out float ratio)
    {
        if (font != null && _fonts.TryGetValue(font, out var entry))
        {
            (sharp, ratio) = entry;
            return true;
        }
        sharp = font;
        ratio = 1;
        return false;
    }
}

/// <summary>
/// The game's ContentManager: works just like the normal one, but whenever a font is loaded it
/// also loads the font's sharp copy if there is one (the same name + <see cref="SharpFonts.Suffix"/>)
/// and pairs them up. So nothing that loads fonts needs to know about the sharp copies
/// </summary>
public sealed class SharpContentManager : ContentManager
{
    private readonly HashSet<string> _checked = new(StringComparer.OrdinalIgnoreCase);

    public SharpContentManager(IServiceProvider serviceProvider, string rootDirectory)
        : base(serviceProvider, rootDirectory)
    {
    }

    public override T Load<T>(string assetName)
    {
        var asset = base.Load<T>(assetName);

        // only the first time each font is loaded (after that it comes from the cache)
        if (asset is SpriteFont font && !assetName.EndsWith(SharpFonts.Suffix, StringComparison.OrdinalIgnoreCase)
            && _checked.Add(assetName))
        {
            try
            {
                SharpFonts.Register(font, base.Load<SpriteFont>(assetName + SharpFonts.Suffix));
            }
            catch (ContentLoadException)
            {
                // no sharp copy of this one: it's drawn as it is
            }
        }
        return asset;
    }
}
