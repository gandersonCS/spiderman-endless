using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Flow;
using SpiderManEndless.Audio;
using SpiderManEndless.Input;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.UI;
using SpiderManEndless.Views;

namespace SpiderManEndless.States;

/// <summary>
/// The credits (see <see cref="CreditsLayer"/>), to Mothership In, then Mothership Out under the
/// buttons. Two ways in:
/// <list type="bullet">
/// <item>the end of the game, after the final boss: pushed over the run, which waits underneath
/// (it doesn't move while they're up). Continue Run or Main Menu at the end</item>
/// <item>the Credits button in the main menu's corner: Back at the end (or any time)</item>
/// </list>
/// </summary>
public sealed class CreditsState : AppState
{
    private Texture2D _spidey;
    private IReadOnlyDictionary<StageId, StageArt> _stageArt;
    private BossArt _bossArt;
    private readonly Action _onContinue;
    private readonly Action _onBack;
    private readonly bool _fromMenu;
    private ContentManager _content;      // (from the menu: its own art, unloaded when it closes)
    private bool _leaving;
    private readonly Func<AppState> _menuState;

    /// <summary>What the Continue button says at the end of the game (null for the usual "Continue Run")</summary>
    public string ContinueText { get; init; }

    /// <summary>The end of the game, over the run</summary>
    /// <param name="spidey">His suit's sprite sheet</param>
    /// <param name="stageArt">How each place looks (for the ending)</param>
    /// <param name="bossArt">The bosses (locked up in the ending)</param>
    /// <param name="onContinue">Back into the run (the state underneath picks up from here)</param>
    /// <param name="menuState">Where the Main Menu button goes (null: the main menu)</param>
    public CreditsState(Texture2D spidey, IReadOnlyDictionary<StageId, StageArt> stageArt, BossArt bossArt, Action onContinue,
        Func<AppState> menuState = null)
    {
        _spidey = spidey;
        _stageArt = stageArt;
        _bossArt = bossArt;
        _onContinue = onContinue;
        _menuState = menuState;
    }

    /// <summary>From the main menu</summary>
    /// <param name="onBack">Back to the menu (it puts its music back on)</param>
    public CreditsState(Action onBack)
    {
        _fromMenu = true;
        _onBack = onBack;
    }

    protected override void Enter()
    {
        ListenTo(Game.Services.GetService<GameControls>().AllDevices());
        var audio = Game.Services.GetService<GameAudio>();

        if (_fromMenu)
        {
            // the ending's art, loaded just for this
            _content = new ContentManager(Game.Services, "Content");
            var save = Game.Services.GetService<SaveFile>();
            _spidey = _content.Load<Texture2D>(Costumes.Equipped(save).SpriteSheet);
            var tileset = _content.Load<Texture2D>("Textures/tileset_city_free");
            var backdrop = new CityBackdrop(_content);
            _stageArt = StageArt.LoadAll(_content, tileset, backdrop, new HazardSprites(_content));
            _bossArt = new BossArt(_content);
        }

        var length = audio.PlayCreditsMusic();
        Show(new CreditsLayer(length, _spidey, _stageArt, _bossArt,
            onFinished: audio.PlayCreditsOutro,
            onContinue: _fromMenu ? null : Continue,
            onMenu: _fromMenu ? Back : ToMenu,
            continueText: ContinueText,
            menuText: _menuState != null ? "Chapters" : null));
    }

    private void Continue()
    {
        if (_leaving)
            return;
        _leaving = true;
        Flow.Pop();
        _onContinue?.Invoke();
    }

    private void ToMenu()
    {
        if (_leaving)
            return;
        _leaving = true;
        Flow.Change(_menuState?.Invoke() ?? new MainMenuState());
    }

    private void Back()
    {
        if (_leaving)
            return;
        _leaving = true;
        Flow.Pop();
        _onBack?.Invoke();
    }

    protected override void Exit()
    {
        _content?.Unload();
        _content = null;
    }
}
