using CIS580.Flow;
using SpiderManEndless.Audio;
using SpiderManEndless.Input;
using SpiderManEndless.UI;

namespace SpiderManEndless.States;

/// <summary>
/// The opening cutscene, played when the game launches: Spider-Man runs, climbs and swings
/// across the city past the credits (see <see cref="IntroLayer"/>), to the intro music. Then it's
/// on to the title screen. Any button skips it.
/// </summary>
public sealed class IntroState : AppState
{
    private bool _finished;

    protected override void Enter()
    {
        ListenTo(Game.Services.GetService<GameControls>().AllDevices());
        var audio = Game.Services.GetService<GameAudio>();

        // the music isn't started here: this runs on the game's very first update, which can be
        // well before the window is actually on screen. The layer waits until it is, then calls
        // onStarted, so the music and the picture start together
        Show(new IntroLayer(audio, onStarted: audio.PlayIntroMusic, onFinished: Finish));
    }

    /// <summary>
    /// The cutscene ended (or was skipped): on to the title screen, whose music cross-fades in
    /// </summary>
    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        Flow.Change(new MainMenuState(showTitle: true));
    }
}
