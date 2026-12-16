using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using CIS580.Input;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Input;

/// <summary>
/// Which buttons to show in the game's on-screen prompts: whatever the player is using right now.
/// Touching the keyboard or mouse switches every prompt to keys; touching a gamepad switches them
/// to its buttons. The prompts follow the player's own bindings too (see <see cref="BindingFor"/>),
/// so rebinding Jump to W changes every "{JUMP}" in the game to W.
/// </summary>
/// <remarks>
/// One shared instance for the whole game (a static, like the input itself: there's one
/// keyboard and one player at a time). The game calls <see cref="Update"/> once a frame,
/// right after reading the input.
/// </remarks>
public static class InputGlyphs
{
    /// <summary>True when the last thing the player touched was a gamepad</summary>
    public static bool UsingGamePad { get; private set; }

    /// <summary>The player's controls (set by the game at startup)</summary>
    public static GameControls Controls { get; set; }

    // a stick or trigger has to go this far to count as "using the gamepad" (drift doesn't)
    private const float StickThreshold = 0.5f;
    private const float TriggerThreshold = 0.3f;

    // the mouse has to move this far in one frame to switch back to keys (a bumped desk doesn't)
    private const int MouseMoveThreshold = 6;

    public static void Update(InputState input)
    {
        var now = input.Current;
        var before = input.Previous;

        // keyboard: a key that wasn't down last frame
        foreach (var key in now.Keyboard.GetPressedKeys())
        {
            if (!before.Keyboard.IsKeyDown(key))
            {
                UsingGamePad = false;
                return;
            }
        }

        // mouse: a click, or a real move
        var mouse = now.Mouse;
        var lastMouse = before.Mouse;
        bool clicked = (mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released)
                       || (mouse.RightButton == ButtonState.Pressed && lastMouse.RightButton == ButtonState.Released);
        var moved = mouse.Position - lastMouse.Position;
        if (clicked || Math.Abs(moved.X) + Math.Abs(moved.Y) >= MouseMoveThreshold)
        {
            UsingGamePad = false;
            return;
        }

        // any gamepad: a button, a stick pushed, or a trigger squeezed
        for (int i = 0; i < InputState.MaxGamePads; i++)
        {
            var pad = now.GamePad(i);
            if (!pad.IsConnected)
                continue;
            bool button = false;
            foreach (var b in PadButtons)
            {
                if (pad.IsButtonDown(b) && !before.GamePad(i).IsButtonDown(b))
                {
                    button = true;
                    break;
                }
            }
            if (button || pad.ThumbSticks.Left.Length() > StickThreshold || pad.ThumbSticks.Right.Length() > StickThreshold
                || pad.Triggers.Left > TriggerThreshold || pad.Triggers.Right > TriggerThreshold)
            {
                UsingGamePad = true;
                return;
            }
        }
    }

    private static readonly Buttons[] PadButtons =
    {
        Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.Start, Buttons.Back, Buttons.LeftShoulder, Buttons.RightShoulder,
        Buttons.LeftStick, Buttons.RightStick, Buttons.DPadUp, Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight,
    };

    /// <summary>
    /// The prompt words a line of text can use, each standing for one of the game's controls:
    /// {JUMP}, {ATTACK}, {PAUSE}, {CONFIRM}, {CANCEL}, {LEFT}, {RIGHT}, {UP}, {DOWN}
    /// </summary>
    private static readonly Dictionary<string, string> ControlTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["JUMP"] = nameof(GameAction.Jump),
        ["ATTACK"] = nameof(GameAction.Attack),
        ["PAUSE"] = StandardControls.Pause,
        ["CONFIRM"] = StandardControls.UiConfirm,
        ["CANCEL"] = StandardControls.UiCancel,
        ["LEFT"] = StandardControls.UiLeft,
        ["RIGHT"] = StandardControls.UiRight,
        ["UP"] = StandardControls.UiUp,
        ["DOWN"] = StandardControls.UiDown,
    };

    /// <summary>
    /// What a prompt word stands for right now: the binding of that control on the device the
    /// player is using (the first one, if there are several), or null if the word isn't a control.
    /// {RETRY} is R on the keyboard and Y on a gamepad (it can't be rebound)
    /// </summary>
    public static Binding BindingFor(string token)
    {
        if (token.Equals("RETRY", StringComparison.OrdinalIgnoreCase))
            return UsingGamePad ? new GamePadButtonBinding(RetryButton) : new KeyBinding(RetryKey);
        if (Controls == null || !ControlTokens.TryGetValue(token, out var control))
            return null;
        var scheme = UsingGamePad ? Controls.GamePad : Controls.Keyboard;
        var wanted = UsingGamePad ? DeviceKind.GamePad : DeviceKind.KeyboardMouse;
        return scheme.GetBindings(control).FirstOrDefault(b => b.DeviceKind == wanted);
    }

    /// <summary>Restarts the run (or the chapter) from the death screen</summary>
    public const Keys RetryKey = Keys.R;
    public const Buttons RetryButton = Buttons.Y;
}
