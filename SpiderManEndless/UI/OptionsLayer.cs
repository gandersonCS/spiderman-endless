using System;
using CIS580.Input;
using CIS580.UI;
using CIS580.UI.Widgets;
using SpiderManEndless.Settings;

namespace SpiderManEndless.UI;

/// <summary>
/// The options menu, which edits the game's settings. Each kind of menu item shows a different
/// kind of setting: a choice from an enum or list, a toggle, and a number in a range.
/// </summary>
public class OptionsLayer : MenuLayer
{
    /// <param name="overGame">
    /// Whether the menu is shown over a game in progress (from the pause menu), in which case
    /// the game shows dimly behind it
    /// </param>
    public OptionsLayer(bool overGame = false) : base("Options")
    {
        // Over the game, the world shows dimly behind the menu
        DimBackground = overGame;
    }

    protected override void Load()
    {
        base.Load();

        var settings = Game.Services.GetService<UserSettings>().Game;

        Menu.Add(new ChoiceItem<Difficulty>("Difficulty", Enum.GetValues<Difficulty>(),
                () => settings.Difficulty, value => settings.Difficulty = value))
            .Add(new ChoiceItem<string>("Player color", GameSettings.PlayerColors,
                () => settings.PlayerColor, value => settings.PlayerColor = value))
            .Add(new ToggleItem("Sound", () => settings.SoundEnabled, value => settings.SoundEnabled = value))
            .Add(new RangeItem("Music volume", 0, GameSettings.MaxVolume, 1,
                () => settings.MusicVolume, value => settings.MusicVolume = value))
            .Add(new RangeItem("Effects volume", 0, GameSettings.MaxVolume, 1,
                () => settings.EffectsVolume, value => settings.EffectsVolume = value))
            .Add(new ToggleItem("Vibration", () => settings.Vibration, value => settings.Vibration = value))
            // the game applies the change as soon as it's picked (see SpiderManEndlessGame.ApplyScreenMode)
            .Add(new ChoiceItem<ScreenMode>("Display", Enum.GetValues<ScreenMode>(),
                () => settings.ScreenMode, value => settings.ScreenMode = value, ScreenModeName))
            .Add(new ButtonItem("Controls", _ => Open(new ControlsLayer(DimBackground))))
            // the testing keys (see GameSettings.DebugMode); shown on screen during a run while it's on
            .Add(new ToggleItem("Debug mode", () => settings.DebugMode, value => settings.DebugMode = value));

        // wiping the save is only offered from the main menu, not in the middle of a run
        if (!DimBackground)
            Menu.Add(new ButtonItem("Erase Save Data", _ => ConfirmErase()));

        Menu.Add(new ButtonItem("Back", OnCancel));
    }

    /// <summary>
    /// Asks twice (it can't be undone), then wipes the save: campaign progress, essence, suits,
    /// codex, best distance. Settings stay
    /// </summary>
    private void ConfirmErase()
    {
        var first = new PromptLayer("Erase ALL save data? Campaign progress, Spider-Essence, suits and records will be lost.");
        first.Accepted += _ =>
        {
            var second = new PromptLayer("Are you sure? This can't be undone.");
            second.Accepted += _ =>
            {
                var save = Game.Services.GetService<SaveFile>();
                bool ok = save?.Erase() ?? false;
                Open(new PromptLayer(ok ? "Save data erased. Back to chapter 1!" : "Couldn't erase the save file.", showHints: false)
                    { OkText = "OK", CancelText = "Close" });
            };
            Open(second);
        };
        Open(first);
    }

    private static string ScreenModeName(ScreenMode mode) => mode switch
    {
        ScreenMode.Windowed => "Windowed",
        ScreenMode.FullscreenWindowed => "Fullscreen Windowed",
        _ => "Fullscreen",
    };

    /// <summary>
    /// Saves the settings when the player leaves the menu
    /// </summary>
    protected override void OnCancel(InputSource source)
    {
        var settings = Game.Services.GetService<UserSettings>();
        if (!settings.Save())
            Console.WriteLine($"Couldn't save settings: {settings.Store.LastError?.Message}");
        base.OnCancel(source);
    }
}
