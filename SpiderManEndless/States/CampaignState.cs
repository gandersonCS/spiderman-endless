using CIS580.Flow;
using CIS580.Input;
using SpiderManEndless.Audio;
using SpiderManEndless.Input;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.UI;

namespace SpiderManEndless.States;

/// <summary>
/// The campaign: Peter's desk with the comic book, where the chapters are picked (see
/// <see cref="CampaignLayer"/>). Reached from the main menu's Campaign button, and it's where a
/// chapter goes back to when it ends (won, or left from the death screen or the pause menu).
/// </summary>
public sealed class CampaignState : AppState
{
    private readonly int _openOn;
    private readonly int _justCleared;

    /// <param name="openOn">The chapter to open the book on (0: the first one not won yet)</param>
    /// <param name="justCleared">A chapter just won for the first time: the path on to the next one fills in</param>
    public CampaignState(int openOn = 0, int justCleared = 0)
    {
        _openOn = openOn;
        _justCleared = justCleared;
    }

    protected override void Enter()
    {
        var controls = Game.Services.GetService<GameControls>();
        ListenTo(controls.AllDevices());
        Game.Services.GetService<GameAudio>()?.PlayMenuMusic();

        var save = Game.Services.GetService<SaveFile>();
        int openOn = _openOn > 0 ? _openOn : save?.NextChapter ?? 1;
        Show(new CampaignLayer(openOn, _justCleared,
            onPlay: (chapter, source) =>
            {
                var player = controls.SinglePlayerFor(source ?? controls.AllDevices()[0]);
                Flow.Change(new LoadingState(new InGameState(new[] { player }, chapter)));
            },
            onBack: () => Flow.Change(new MainMenuState(fromCampaign: true))));
    }
}
