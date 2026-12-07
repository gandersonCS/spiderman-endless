using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Flow;
using SpiderManEndless.Audio;
using SpiderManEndless.Input;
using SpiderManEndless.Simulation;
using SpiderManEndless.UI;
using SpiderManEndless.Views;

namespace SpiderManEndless.States;

/// <summary>
/// The end of the game, after the final boss: the credits (see <see cref="CreditsLayer"/>) to
/// Mothership In, then Mothership Out under Continue Run or Main Menu. Pushed over the run, which
/// waits underneath (it doesn't move while the credits are up)
/// </summary>
public sealed class CreditsState : AppState
{
    private readonly Texture2D _spidey;
    private readonly IReadOnlyDictionary<StageId, StageArt> _stageArt;
    private readonly BossArt _bossArt;
    private readonly Action _onContinue;
    private bool _leaving;

    /// <param name="spidey">His suit's sprite sheet</param>
    /// <param name="stageArt">How each place looks (for the ending)</param>
    /// <param name="bossArt">The bosses (locked up in the ending)</param>
    /// <param name="onContinue">Back into the run (the state underneath picks up from here)</param>
    public CreditsState(Texture2D spidey, IReadOnlyDictionary<StageId, StageArt> stageArt, BossArt bossArt, Action onContinue)
    {
        _spidey = spidey;
        _stageArt = stageArt;
        _bossArt = bossArt;
        _onContinue = onContinue;
    }

    protected override void Enter()
    {
        ListenTo(Game.Services.GetService<GameControls>().AllDevices());
        var audio = Game.Services.GetService<GameAudio>();
        var length = audio.PlayCreditsMusic();
        Show(new CreditsLayer(length, _spidey, _stageArt, _bossArt,
            onFinished: audio.PlayCreditsOutro,
            onContinue: () =>
            {
                if (_leaving)
                    return;
                _leaving = true;
                Flow.Pop();
                _onContinue?.Invoke();
            },
            onMenu: () =>
            {
                if (_leaving)
                    return;
                _leaving = true;
                Flow.Change(new MainMenuState());
            }));
    }
}
