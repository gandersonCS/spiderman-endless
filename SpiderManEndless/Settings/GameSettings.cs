namespace SpiderManEndless.Settings;

/// <summary>
/// How hard the game is
/// </summary>
public enum Difficulty
{
    Easy,
    Normal,
    Hard,
}

/// <summary>
/// How the game's window is shown
/// </summary>
public enum ScreenMode
{
    /// <summary>Exclusive fullscreen, at the monitor's resolution</summary>
    Fullscreen,

    /// <summary>A normal window</summary>
    Windowed,

    /// <summary>A borderless window covering the whole monitor (easy alt-tabbing)</summary>
    FullscreenWindowed,
}

/// <summary>
/// The player's settings for this game. These are placeholders showing the kinds of settings
/// (an enum, a list of choices, a toggle, and a number) the options menu can edit; replace
/// them with your own game's settings.
/// </summary>
/// <remarks>
/// A single instance is shared through the game's services, so every part of the game sees
/// the same settings.
/// </remarks>
public sealed class GameSettings
{
    /// <summary>
    /// The player colors to choose from
    /// </summary>
    public static readonly string[] PlayerColors = { "Red", "Green", "Blue" };

    public Difficulty Difficulty { get; set; } = Difficulty.Normal;

    public string PlayerColor { get; set; } = PlayerColors[0];

    /// <summary>
    /// Whether the game makes any sound at all (mutes the master audio bus)
    /// </summary>
    public bool SoundEnabled { get; set; } = true;

    /// <summary>
    /// The music volume, from 0 to <see cref="MaxVolume"/>
    /// </summary>
    public int MusicVolume { get; set; } = 7;

    /// <summary>
    /// The sound effects volume (game and menu sounds), from 0 to <see cref="MaxVolume"/>
    /// </summary>
    public int EffectsVolume { get; set; } = 10;

    /// <summary>
    /// The highest volume setting
    /// </summary>
    public const int MaxVolume = 10;

    /// <summary>
    /// Fullscreen, windowed, or fullscreen windowed (borderless)
    /// </summary>
    public ScreenMode ScreenMode { get; set; } = ScreenMode.Fullscreen;

    /// <summary>
    /// Whether gamepads vibrate
    /// </summary>
    public bool Vibration { get; set; } = true;

    /// <summary>
    /// The testing keys during a run: 1-7 jump to a stage (Shift: with its boss), 8 the next
    /// stage, 9 the boss now, 0 a free get-up after dying. Off for players
    /// </summary>
    public bool DebugMode { get; set; }
}
