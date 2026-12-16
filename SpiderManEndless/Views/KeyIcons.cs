using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;
using SpiderManEndless.Input;

namespace SpiderManEndless.Views;

/// <summary>
/// Pictures of the keys, the mouse and the gamepad's buttons (Gerald's Keys, a mouse-click icon
/// and an Xbox 360 button sheet), for showing the controls in a line of text.
/// </summary>
/// <remarks>
/// <para>
/// Write a control in braces and <see cref="DrawLine"/> draws its button there: {JUMP},
/// {ATTACK}, {PAUSE}, {RETRY}, {CONFIRM}, {CANCEL}, {LEFT}, {RIGHT}, {UP}, {DOWN}. Each one shows
/// the player's own binding for it, on whatever they're playing with right now (see
/// <see cref="InputGlyphs"/>): keys after they touch the keyboard, gamepad buttons after they
/// touch a gamepad. A key without a picture is drawn as a keycap with its name on it.
/// </para>
/// <para>
/// The old fixed names still work ({SPACE}, {E}, {ESC}, {R}, {A}, {CLICK}) and always show that
/// exact key.
/// </para>
/// </remarks>
public sealed class KeyIcons
{
    private readonly Dictionary<string, Texture2D> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Keys, Texture2D> _keys = new();
    private readonly Texture2D _pixel;

    // Gerald's blank keys (small, medium, large): a key the pack doesn't have (Enter, the arrows,
    // Tab, 0...) gets its name written on the smallest one it fits on, so it matches the rest
    private readonly Texture2D[] _blanks;

    public KeyIcons(ContentManager content)
    {
        foreach (var (token, asset) in new[]
                 {
                     ("SPACE", "key_space"), ("E", "key_e"), ("ESC", "key_esc"), ("R", "key_r"), ("A", "key_a"),
                     ("CLICK", "mouse_left"),
                     ("PAD_A", "pad_a"), ("PAD_B", "pad_b"), ("PAD_X", "pad_x"), ("PAD_Y", "pad_y"),
                     ("PAD_LB", "pad_lb"), ("PAD_RB", "pad_rb"), ("PAD_LT", "pad_lt"), ("PAD_RT", "pad_rt"),
                     ("PAD_LS", "pad_ls"), ("PAD_RS", "pad_rs"), ("PAD_DPAD", "pad_dpad"),
                     ("PAD_BACK", "pad_back"), ("PAD_START", "pad_start"),
                 })
        {
            try { _icons[token] = content.Load<Texture2D>($"Textures/Keys/{asset}"); }
            catch (ContentLoadException) { }     // (missing: the name gets drawn instead)
        }

        // every key in Gerald's Keys: the letters, 1-9, Shift, Ctrl, Alt, Space, Esc
        for (var key = Keys.A; key <= Keys.Z; key++)
            LoadKey(content, key, $"key_{(char)('a' + (key - Keys.A))}");
        for (int digit = 1; digit <= 9; digit++)
        {
            LoadKey(content, Keys.D0 + digit, $"key_{digit}");
            LoadKey(content, Keys.NumPad0 + digit, $"key_{digit}");
        }
        LoadKey(content, Keys.LeftShift, "key_shift");
        LoadKey(content, Keys.RightShift, "key_shift");
        LoadKey(content, Keys.LeftControl, "key_ctrl");
        LoadKey(content, Keys.RightControl, "key_ctrl");
        LoadKey(content, Keys.LeftAlt, "key_alt");
        LoadKey(content, Keys.RightAlt, "key_alt");
        LoadKey(content, Keys.Space, "key_space");
        LoadKey(content, Keys.Escape, "key_esc");
        _blanks = new[] { TryLoad(content, "key_blank_sm"), TryLoad(content, "key_blank_md"), TryLoad(content, "key_blank_lg") };

        if (content.ServiceProvider.GetService(typeof(IGraphicsDeviceService)) is IGraphicsDeviceService graphics)
        {
            _pixel = new Texture2D(graphics.GraphicsDevice, 1, 1);
            _pixel.SetData(new[] { Color.White });
        }
    }

    private void LoadKey(ContentManager content, Keys key, string asset)
    {
        if (TryLoad(content, asset) is Texture2D texture)
            _keys[key] = texture;
    }

    private static Texture2D TryLoad(ContentManager content, string asset)
    {
        try { return content.Load<Texture2D>($"Textures/Keys/{asset}"); }
        catch (ContentLoadException) { return null; }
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
        float alpha = color.A / 255f;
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
            var (icon, label) = Resolve(token);
            if (icon != null)
            {
                // the gamepad's flat buttons (bumpers, Back, Start) are half as tall as the round ones
                float h = icon.Height * 2 <= icon.Width ? iconHeight * 0.75f : iconHeight;
                float w = icon.Width * h / icon.Height;
                if (draw)
                    batch.Draw(icon, new Rectangle((int)MathF.Round(x), (int)MathF.Round(at.Y + (iconHeight - h) / 2 - iconHeight * 0.08f),
                        (int)MathF.Round(w), (int)MathF.Round(h)), Color.White * alpha);
                x += w + 2 * scale;
            }
            else
            {
                x += DrawKeycap(batch, font, label, new Vector2(x, at.Y), scale, iconHeight, alpha, draw);
            }
            i = close + 1;
        }
        return x - at.X;
    }

    /// <summary>How wide <see cref="DrawLine"/> would draw it</summary>
    public float Measure(SpriteFont font, string text, float scale) => DrawLine(null, font, text, Vector2.Zero, scale, Color.White, draw: false);

    /// <summary>The picture for a {TOKEN}, or (if there isn't one) the name to put on a keycap</summary>
    private (Texture2D Icon, string Label) Resolve(string token)
    {
        // one exact binding (the Controls menu lists them like this)
        if (ParseBinding(token) is Binding exact)
            return IconFor(exact);
        // one of the game's controls: whatever it's bound to, on the device in use
        if (InputGlyphs.BindingFor(token) is Binding binding)
            return IconFor(binding);
        // one of the old fixed keys, or any key by name ({W}, {SHIFT})
        if (_icons.TryGetValue(token, out var icon))
            return (icon, null);
        if (Enum.TryParse<Keys>(token, true, out var named) && _keys.TryGetValue(named, out var keyIcon))
            return (keyIcon, null);
        // a control with nothing bound on this device, or a word that isn't a control
        return (null, token);
    }

    private (Texture2D Icon, string Label) IconFor(Binding binding)
    {
        if (binding is KeyBinding key && _keys.TryGetValue(key.Key, out var keyIcon))
            return (keyIcon, null);
        string name = binding switch
        {
            MouseButtonBinding { Button: MouseButton.Left } => "CLICK",
            GamePadButtonBinding pad => pad.Button switch
            {
                Buttons.A => "PAD_A",
                Buttons.B => "PAD_B",
                Buttons.X => "PAD_X",
                Buttons.Y => "PAD_Y",
                Buttons.LeftShoulder => "PAD_LB",
                Buttons.RightShoulder => "PAD_RB",
                Buttons.LeftTrigger => "PAD_LT",
                Buttons.RightTrigger => "PAD_RT",
                Buttons.Back => "PAD_BACK",
                Buttons.Start => "PAD_START",
                Buttons.LeftStick or Buttons.LeftThumbstickUp or Buttons.LeftThumbstickDown
                    or Buttons.LeftThumbstickLeft or Buttons.LeftThumbstickRight => "PAD_LS",
                Buttons.RightStick or Buttons.RightThumbstickUp or Buttons.RightThumbstickDown
                    or Buttons.RightThumbstickLeft or Buttons.RightThumbstickRight => "PAD_RS",
                Buttons.DPadUp or Buttons.DPadDown or Buttons.DPadLeft or Buttons.DPadRight => "PAD_DPAD",
                _ => null,
            },
            GamePadAxisBinding axis => axis.Axis switch
            {
                GamePadAxis.LeftTrigger => "PAD_LT",
                GamePadAxis.RightTrigger => "PAD_RT",
                GamePadAxis.LeftStickX or GamePadAxis.LeftStickY => "PAD_LS",
                _ => "PAD_RS",
            },
            _ => null,
        };
        if (name != null && _icons.TryGetValue(name, out var icon))
            return (icon, null);
        return (null, KeycapName(binding));
    }

    /// <summary>
    /// The {TOKEN} for one exact binding, whatever device is in use: {KEY_Space}, {BTN_A},
    /// {MOUSE_Left}, {AXIS_LeftStickX+}. The Controls menu shows each binding this way
    /// </summary>
    public static string TokenFor(Binding binding) => binding switch
    {
        KeyBinding key => $"{{KEY_{key.Key}}}",
        GamePadButtonBinding pad => $"{{BTN_{pad.Button}}}",
        MouseButtonBinding mouse => $"{{MOUSE_{mouse.Button}}}",
        GamePadAxisBinding axis => $"{{AXIS_{axis.Axis}{(axis.Positive ? "+" : "-")}}}",
        _ => binding.DisplayName,
    };

    /// <summary>The binding a {KEY_...}/{BTN_...}/{MOUSE_...}/{AXIS_...} token names, or null</summary>
    private static Binding ParseBinding(string token)
    {
        int split = token.IndexOf('_');
        if (split < 0)
            return null;
        string kind = token[..split], name = token[(split + 1)..];
        switch (kind)
        {
            case "KEY" when Enum.TryParse<Keys>(name, out var key):
                return new KeyBinding(key);
            case "BTN" when Enum.TryParse<Buttons>(name, out var button):
                return new GamePadButtonBinding(button);
            case "MOUSE" when Enum.TryParse<MouseButton>(name, out var mouse):
                return new MouseButtonBinding(mouse);
            case "AXIS" when name.Length > 1 && Enum.TryParse<GamePadAxis>(name[..^1], out var axis):
                return new GamePadAxisBinding(axis, name[^1] != '-');
            default:
                return null;
        }
    }

    /// <summary>A short name for a key with no picture: "W", "SHIFT", "ENTER", "MOUSE R"</summary>
    private static string KeycapName(Binding binding) => binding switch
    {
        KeyBinding key => key.Key switch
        {
            Keys.LeftShift or Keys.RightShift => "SHIFT",
            Keys.LeftControl or Keys.RightControl => "CTRL",
            Keys.LeftAlt or Keys.RightAlt => "ALT",
            Keys.Enter => "ENTER",
            Keys.Up => "UP",
            Keys.Down => "DOWN",
            Keys.Left => "LEFT",
            Keys.Right => "RIGHT",
            >= Keys.D0 and <= Keys.D9 => ((int)(key.Key - Keys.D0)).ToString(),
            _ => key.DisplayName.ToUpperInvariant(),
        },
        MouseButtonBinding mouse => mouse.Button switch
        {
            MouseButton.Right => "MOUSE R",
            MouseButton.Middle => "MOUSE M",
            _ => "MOUSE",
        },
        _ => binding.DisplayName.ToUpperInvariant(),
    };

    /// <summary>
    /// A key without a picture of its own: its name written on one of Gerald's blank keys (the
    /// smallest that fits it), or a plain dark keycap if those didn't load. Returns how wide it is
    /// </summary>
    private float DrawKeycap(SpriteBatch batch, SpriteFont font, string label, Vector2 at, float scale, float height, float alpha, bool draw)
    {
        float textScale = scale * 0.7f;
        var size = font.MeasureString(label) * textScale;

        // the smallest blank key whose face is wide enough for the name (the face is the key's
        // width less its rim); a name too long even for the large one stretches the large one
        Texture2D blank = null;
        float width = 0;
        foreach (var candidate in _blanks)
        {
            if (candidate == null)
                continue;
            blank = candidate;
            width = candidate.Width * height / candidate.Height;
            if (width - height * 0.45f >= size.X)
                break;
        }
        if (blank != null)
        {
            width = MathF.Max(width, size.X + height * 0.45f);
            if (draw)
            {
                var box = new Rectangle((int)MathF.Round(at.X), (int)MathF.Round(at.Y - height * 0.08f), (int)MathF.Round(width),
                    (int)MathF.Round(height));
                batch.Draw(blank, box, Color.White * alpha);
                // the name sits on the key's top face (its upper ~3/4: the rest is the key's side)
                float faceMiddle = box.Y + box.Height * 0.38f;
                batch.DrawString(font, label, new Vector2(MathF.Round(box.X + (width - size.X) / 2), MathF.Round(faceMiddle - size.Y / 2)),
                    Color.White * alpha, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
            }
            return width + 2 * scale;
        }

        // no blank keys: a plain dark keycap drawn here
        float pad = 5 * scale + 2;
        width = MathF.Max(height, size.X + pad * 2);
        if (draw && _pixel != null)
        {
            var box = new Rectangle((int)MathF.Round(at.X), (int)MathF.Round(at.Y - height * 0.08f), (int)MathF.Round(width),
                (int)MathF.Round(height));
            batch.Draw(_pixel, box, new Color(235, 235, 240) * alpha);
            batch.Draw(_pixel, new Rectangle(box.X + 2, box.Y + 2, box.Width - 4, box.Height - 5), new Color(40, 42, 52) * alpha);
            batch.DrawString(font, label, new Vector2(MathF.Round(box.X + (width - size.X) / 2), MathF.Round(box.Y + (height - 3 - size.Y) / 2)),
                Color.White * alpha, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
        }
        return width + 2 * scale;
    }
}
