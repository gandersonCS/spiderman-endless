using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using CIS580.Feedback;
using CIS580.Flow;
using CIS580.Input;
using CIS580.Simulation;
using SpiderManEndless.Audio;
using SpiderManEndless.Feedback;
using SpiderManEndless.Input;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.UI;
using SpiderManEndless.Views;

namespace SpiderManEndless.States;

/// <summary>
/// A game in progress.
/// </summary>
/// <remarks>
/// This state owns the game: the <see cref="GameSession"/> (the simulation), the
/// <see cref="SessionRunner"/> that advances it, and the local players feeding it commands.
/// Each frame it reads the players' input, runs the simulation, and watches for players
/// pausing. The views only read the session.
/// </remarks>
public sealed class InGameState : AppState, ILoadable
{
    private readonly IReadOnlyList<InputSource> _inputSources;
    private readonly List<LocalPlayer> _players = new();
    private readonly HashSet<LocalPlayer> _lostDevice = new();

    private ContentManager _content;
    private SpriteFont _gameFont;
    private Texture2D _tileset;
    private CityBackdrop _backdrop;
    private Texture2D _spidey;
    private Texture2D _attackOverlay;    // e.g. Iron Spider's spider arms, null for most suits
    private Color _webColor;              // e.g. the Ultimate black suit's purple webs
    private HazardSprites _hazardSprites;
    private Dictionary<StageId, StageArt> _stageArt;
    private BossArt _bossArt;
    private WorldView _worldView;
    private HudLayer _hud;
    private PausePolicy _pausePolicy;
    private GameAudio _audio;
    private GameSettings _settings;
    private SaveFile _save;
    private int _bankedEssence;        // essence from this run already added to the save, so a continue doesn't count it twice
    private bool _runCounted;          // this run already counted toward "runs played"
    private ContinuePromptLayer _continuePrompt;   // "Continue for N essence?" while it's open
    private bool _continueConfirmed;                // they said yes: send the continue to the simulation
    private int _quietFrames;                       // ignore death-screen input for a moment after the prompt closes
    private bool _creditsOpen;                      // the credits (after the final boss) are up: the run waits
    private readonly CampaignChapter _chapter;      // the campaign chapter being played, or null for an endless run
    private bool _chapterWon;                       // the chapter's boss is beaten: the run stops under the results
    private readonly Rumble _rumble = new();

    /// <summary>
    /// Debug keys (number row or numpad): 1 New York, 2 VenomWorld, 3 Subway, 4 Oscorp, 5 Grid,
    /// 6 Underwater, 7 Future (in <see cref="StageId"/> order). Hold Shift for that stage with its
    /// boss waiting in it. 8 skips to the next stage, 9 brings this stage's boss in right now (Rhino in 2099),
    /// 0 continues after a death for free (whatever the essence or continues left)
    /// </summary>
    private static readonly Keys[] DebugKeys = { Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9 };
    private static readonly Keys[] DebugPadKeys =
    {
        Keys.NumPad0, Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8,
        Keys.NumPad9,
    };

    /// <summary>True while Debug mode is on in Options (the testing keys work)</summary>
    private bool DebugMode => _settings?.DebugMode == true;

    /// <summary>The death screen's retry: R on the keyboard, Y on any gamepad</summary>
    private bool RetryPressed()
    {
        if (Input.WasKeyPressed(InputGlyphs.RetryKey))
            return true;
        for (int i = 0; i < InputState.MaxGamePads; i++)
        {
            if (Input.WasButtonPressed(InputGlyphs.RetryButton, i))
                return true;
        }
        return false;
    }

    private bool DebugPressed(int number) => Input.WasKeyPressed(DebugKeys[number]) || Input.WasKeyPressed(DebugPadKeys[number]);
    private readonly HitStop _hitStop = new();

    /// <summary>
    /// The simulation
    /// </summary>
    public GameSession Session { get; private set; }

    /// <summary>
    /// Advances the simulation
    /// </summary>
    public SessionRunner Runner { get; private set; }

    /// <summary>
    /// The players on this machine
    /// </summary>
    public IReadOnlyList<LocalPlayer> Players => _players;

    /// <summary>
    /// The rules for pausing
    /// </summary>
    public PausePolicy PausePolicy => _pausePolicy;

    /// <summary>
    /// Raised for each event the simulation raises (once per event, after the tick it happened
    /// in). Views, audio, and effects subscribe to this to react to what happens in the game.
    /// </summary>
    public event Action<GameEvent> GameEventRaised;

    /// <param name="inputSources">One input source for each local player</param>
    /// <param name="chapter">The campaign chapter to play, or null for an endless run</param>
    public InGameState(IReadOnlyList<InputSource> inputSources, CampaignChapter chapter = null)
    {
        if (inputSources == null || inputSources.Count == 0)
            throw new ArgumentException("A game needs at least one player.", nameof(inputSources));
        _inputSources = inputSources;
        _chapter = chapter;
    }

    /// <summary>The campaign chapter being played, or null for an endless run</summary>
    public CampaignChapter Chapter => _chapter;

    /// <summary>
    /// Where leaving the game goes: back to the campaign book (open on this chapter) from a
    /// chapter, the main menu from an endless run
    /// </summary>
    public AppState LeaveState() => _chapter != null ? new CampaignState(_chapter.Number) : new MainMenuState();

    /// <summary>Plays the same thing again from the start (the chapter, or a fresh endless run)</summary>
    private void Retry() => Flow.Change(new LoadingState(new InGameState(_inputSources, _chapter)));

    /// <summary>
    /// Loads the game's content and creates the session (run by a LoadingState)
    /// </summary>
    public IEnumerable<float> Load()
    {
        var services = Game.Services;

        // Gameplay content is loaded with its own ContentManager, so it can all be
        // unloaded when the game ends
        _content = new ContentManager(services, "Content");
        _gameFont = _content.Load<SpriteFont>("Fonts/gamefont");
        _tileset = _content.Load<Texture2D>("Textures/tileset_city_free");
        _backdrop = new CityBackdrop(_content);
        // whichever suit is equipped in the Closet (all suits share the same frame layout)
        var costume = Costumes.Equipped(services.GetService<SaveFile>());
        _spidey = _content.Load<Texture2D>(costume.SpriteSheet);
        _attackOverlay = costume.AttackOverlay != null ? _content.Load<Texture2D>(costume.AttackOverlay) : null;
        _webColor = costume.Web;
        _hazardSprites = new HazardSprites(_content);
        yield return 0.4f;
        _stageArt = StageArt.LoadAll(_content, _tileset, _backdrop, _hazardSprites);
        _bossArt = new BossArt(_content);
        yield return 0.6f;

        _pausePolicy = services.GetService<PausePolicy>() ?? new PausePolicy();
        _audio = services.GetService<GameAudio>();
        _settings = services.GetService<GameSettings>();
        _save = services.GetService<SaveFile>();

        Session = new GameSession(seed: (ulong)Environment.TickCount64, _chapter);
        Runner = new SessionRunner(Session);

        var profile = services.GetService<InputProfile>();
        for (int i = 0; i < _inputSources.Count; i++)
        {
            var player = new LocalPlayer(new PlayerId(i + 1), _inputSources[i], profile);
            _players.Add(player);
            Runner.AddPlayer(player.Id, player.Commands);
        }
        yield return 1f;
    }

    protected override void Enter()
    {
        // No menus are open during play
        ListenTo(Array.Empty<InputSource>());

        // The world, with the HUD over it; both react to the simulation's events
        // Their on-screen buttons only respond while the game is the top state (not under the pause menu)
        _worldView = Show(new WorldView(Session, _gameFont, _tileset, _backdrop, _spidey, _save,
            webColor: _webColor,
            canContinue: () => Session.World.CanContinue && CanAffordContinue(),
            buttonsActive: () => IsTop && _continuePrompt == null,
            hazardSprites: _hazardSprites, attackOverlay: _attackOverlay, stageArt: _stageArt, bossArt: _bossArt));
        _hud = Show(new HudLayer(_players,
            showPause: () => Session.World.Runner.State != RunnerState.Dead && Session.World.Cutscene == null,
            buttonsActive: () => IsTop));
        GameEventRaised += _worldView.OnGameEvent;
        GameEventRaised += _hud.OnGameEvent;

        // the campaign: the chapter's objective on the HUD, and the death screen leads back to the book.
        // The dark spider spreads over the city as the story goes on (in endless runs too, as far as
        // the player's got)
        _worldView.Chapter = _chapter;
        _worldView.StoryBrand = _chapter?.StoryBrand ?? Campaign.StoryBrandAfter(_save?.ChaptersCleared ?? 0);

        // So do the sounds and the game feel (shake, rumble, hit-stop)
        var feedback = new GameFeedback(_players, _worldView, _rumble, _hitStop);
        GameEventRaised += feedback.OnGameEvent;
        GameEventRaised += gameEvent => _audio.OnGameEvent(gameEvent, Session.World);
        _audio.PlayGameMusic();
        _audio.PreloadNextStageMusic(Session.World);

        // auto-save progress whenever a run ends
        GameEventRaised += OnGameEvent;
        _save?.RecordStageVisited(Session.World.Stages.Current.Stage);
        Game.Exiting += OnGameExiting;

        // the final boss waits in 2099 once all of the Sinister Six are beaten
        if (_save != null)
            Session.World.Stages.ConfigureFinalBoss(_save.FinalBossRevealed, _save.HasDefeated(BossId.FinalBoss));
    }

    private void OnGameEvent(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case RunEnded ended:
                // bank what they collected (that's also what pays for a continue)
                if (RecordRun(ended.DistanceMeters) is RunRecord saved)
                {
                    _worldView.ShowRunRecord(saved with { EssenceCollected = Session.World.Essence.CollectedThisRun });
                    if (saved.NewHighScore)
                        _audio.PlayNewBest();
                }
                break;

            case RunContinued continued:
                // pay for it out of the total Spider-Essence in the save
                _save?.TrySpend(continued.Cost);
                break;

            // the codex (in The Closet): a stage unlocks when you get there, a boss when you beat him
            case StageChanged changed:
                _save?.RecordStageVisited(changed.To);
                break;
            case BossDefeated defeated:
                // the first time a boss goes down, his suit is yours: say so with an achievement
                if (_save?.RecordBossDefeated(defeated.Boss) == true && Costumes.RewardFor(defeated.Boss) is Costume reward)
                {
                    _hud.ShowAchievement($"{reward.Name} unlocked!",
                        $"For defeating {OutfitsLayer.BossName(defeated.Boss)}. Wear it from the Closet",
                        _content.Load<Texture2D>(reward.Portrait));
                }
                break;

            // the final boss's ending is over: the credits
            case BossFightEnded { Boss: BossId.FinalBoss }:
                // hold on the faded-out ending a moment, so it plays out before the credits come in
                if (!_creditsOpen && _creditsIn <= 0)
                    _creditsIn = CreditsHoldSeconds;
                break;

            // the campaign chapter's boss is beaten and gone: the chapter's won
            case ChapterCleared cleared:
                WinChapter(cleared.Chapter);
                break;
        }
    }

    /// <summary>
    /// The chapter's won: banks the essence, unlocks the next chapter, and puts the results up over
    /// the (now stopped) run. The last chapter has the credits first (see <see cref="OpenCredits"/>),
    /// and its results come up after them
    /// </summary>
    private void WinChapter(int number)
    {
        if (_chapterWon || _chapter == null || number != _chapter.Number)
            return;
        _chapterWon = true;
        if (Session.World.Runner.State != RunnerState.Dead)
            RecordRun(Session.World.Track.DistanceMeters);
        bool firstTime = _save?.RecordChapterCleared(number) ?? false;
        _rumble.StopAll();
        if (!_creditsOpen && _creditsIn <= 0)
            ShowChapterResults(firstTime);
        else
            _resultsAfterCredits = firstTime;
    }

    private bool? _resultsAfterCredits;

    /// <summary>Counting down to the credits after the final boss's ending (0: not waiting)</summary>
    private float _creditsIn;

    /// <summary>How long the screen stays black after the ending before the credits fade in</summary>
    private const float CreditsHoldSeconds = 1.5f;

    private void ShowChapterResults(bool firstTime)
    {
        _audio?.StopEffects();
        var results = new ChapterClearedLayer(_chapter, firstTime, Session.World.Essence.CollectedThisRun,
            onContinue: () => Flow.Change(new CampaignState(Math.Min(Campaign.Count, _chapter.Number + 1),
                justCleared: firstTime ? _chapter.Number : 0)),
            onReplay: Retry);
        ListenTo(_players.Select(p => p.Input).ToArray());
        _worldView.ShowPopup(results);
    }

    /// <summary>
    /// The end of the game: banks what the run's collected so far (the 10000 for him included),
    /// then the credits go up over the run. Continue Run comes back here and the run carries on
    /// </summary>
    private void OpenCredits()
    {
        if (_creditsOpen)
            return;
        if (Session.World.Runner.State != RunnerState.Dead)
            RecordRun(Session.World.Track.DistanceMeters);
        _creditsOpen = true;
        _rumble.StopAll();
        _audio?.StopEffects();
        Flow.Push(new CreditsState(_spidey, _stageArt, _bossArt, onContinue: () =>
        {
            _creditsOpen = false;
            // the campaign's last chapter: its results, then back to the book
            if (_resultsAfterCredits is bool firstTime)
            {
                _resultsAfterCredits = null;
                ShowChapterResults(firstTime);
                return;
            }
            _audio?.ResumeStageMusic(Session.World);
        }, menuState: _chapter != null ? (Func<AppState>)(() => new CampaignState(_chapter.Number)) : null)
        {
            ContinueText = _chapter != null ? "Continue" : null,
        });
    }

    /// <summary>
    /// True if the player can pay for the next continue (they always can if there's no save to charge)
    /// </summary>
    private bool CanAffordContinue()
        => _save == null || _save.Data.SpiderEssence >= Session.World.NextContinueCost;

    /// <summary>
    /// Saves this run's distance + the essence collected since the last save. After a continue the
    /// same run gets saved again, so only the new essence is added and it isn't counted as another run.
    /// </summary>
    private RunRecord? RecordRun(double meters)
    {
        if (_save == null || Session == null)
            return null;

        int collected = Session.World.Essence.CollectedThisRun;
        int newEssence = collected - _bankedEssence;
        bool firstTime = !_runCounted;
        _bankedEssence = collected;
        _runCounted = true;
        return _save.RecordRun(meters, newEssence, countsAsRun: firstTime);
    }

    /// <summary>
    /// If you quit in the middle of a run you still keep the essence you got (and the distance so far)
    /// </summary>
    private void SaveRunInProgress()
    {
        var world = Session?.World;
        if (world != null && world.Runner.State != RunnerState.Dead && world.Track.DistanceMeters >= 1)
            RecordRun(world.Track.DistanceMeters);
    }

    private void OnGameExiting(object sender, EventArgs args) => SaveRunInProgress();

    protected override void Covered()
    {
        // Paused: don't leave gamepads vibrating
        _rumble.StopAll();
    }

    protected override void Uncovered()
    {
        // Back from the pause menu
        ListenTo(Array.Empty<InputSource>());
    }

    protected override void Exit()
    {
        // quit mid-run from the pause menu - save what they collected
        Game.Exiting -= OnGameExiting;
        SaveRunInProgress();

        // Stop the game's sounds and vibration (the music changes with the next state)
        _rumble.StopAll();
        _audio?.StopEffects();      // also stops the web tension loop

        // The world view keeps drawing (with this content) while it fades out, so only
        // unload the content once it is gone
        if (_worldView != null)
            _worldView.Removed += () => _content.Unload();
        else
            _content?.Unload();
    }

    public override void Update(GameTime gameTime)
    {
        if (!IsTop && (_pausePolicy.PausesSimulation || _creditsOpen))
            return;

        // the ending's over: everything stands still on the black screen until the credits come in
        if (_creditsIn > 0)
        {
            _creditsIn -= (float)gameTime.ElapsedGameTime.TotalSeconds;
            if (_creditsIn <= 0)
                OpenCredits();
            return;
        }

        // the chapter's won: the run stands still under the results
        if (_chapterWon)
            return;

        // debug keys for testing stages: 1-7 head into that stage now (with the normal
        // transition; hold Shift to have its boss waiting there), 8 into whatever stage was
        // coming next, 9 brings this stage's boss in right now. Only with Debug mode on (in
        // Options), so a stray number key can't skip a player's stage or summon a boss
        if (IsTop && DebugMode)
        {
            bool shift = Input.IsKeyDown(Keys.LeftShift) || Input.IsKeyDown(Keys.RightShift);
            for (int i = 0; i < 7; i++)
            {
                if (DebugPressed(i + 1))
                    Session.RequestStage((StageId)i, withBoss: shift);
            }
            if (DebugPressed(8))
                Session.RequestStageSkip();
            if (DebugPressed(9))
                Session.RequestBoss();
            if (DebugPressed(0) && Session.World.Runner.State == RunnerState.Dead && _continuePrompt == null)
                Session.RequestFreeContinue();
        }

        // Read each player's input before running the simulation, so it responds immediately.
        // Players using a menu (e.g. the pause menu, if it doesn't stop the simulation) stand still.
        // After dying, pressing jump (or clicking Continue) asks "Continue for N Spider-Essence?"
        // first; only a yes sends the continue to the simulation. If they can't pay, nothing
        // happens (the screen tells them to press Esc for the menu)
        var world = Session.World;
        bool dead = world.Runner.State == RunnerState.Dead;
        bool canContinue = world.CanContinue && CanAffordContinue();
        if (!dead)
            _continueConfirmed = false;
        if (_quietFrames > 0)
            _quietFrames--;

        // The death screen's buttons can be clicked: Main Menu, or Continue (which asks first)
        if (dead && IsTop && _continuePrompt == null && _quietFrames == 0 && !_continueConfirmed)
        {
            if (ClickedOn(_worldView.MenuButton))
            {
                Flow.Change(LeaveState());
                return;
            }

            // R (Y on a gamepad): straight back in, from the start
            if (RetryPressed())
            {
                Retry();
                return;
            }

            bool asked = ClickedOn(_worldView.ContinueButton)
                         || _players.Any(p => p.Input.WasPressed(nameof(GameAction.Jump), Input));
            if (asked && canContinue && world.Runner.CanContinueNow)
            {
                // a free get-up (the campaign's) has nothing to confirm: straight back up
                if (world.NextContinueCost == 0)
                    _continueConfirmed = true;
                else
                    OpenContinuePrompt();
            }
        }

        foreach (var player in _players)
        {
            // a confirmed continue holds jump for the first player until he's back up (the
            // simulation continues on the press, and he doesn't swing from the hold)
            if (_continueConfirmed && player == _players[0])
                player.Commands.Submit(new PlayerCommand { Actions = ActionSet.Empty.With(GameAction.Jump) });
            else if (!dead && (IsTop || !Ui.Sources.Contains(player.Input)))
                player.SubmitCommand<GameAction>(Input);
            else
                player.SubmitIdle();
        }

        // A hit-stop freezes the simulation for a moment by swallowing the elapsed time
        Runner.Update(_hitStop.Apply(gameTime.ElapsedGameTime));

        // Pass on what happened in the simulation, then clear the events for the next frame
        foreach (var gameEvent in Session.Events.Pending)
            GameEventRaised?.Invoke(gameEvent);
        Session.Events.Clear();

        _rumble.Enabled = _settings?.Vibration ?? true;
        _rumble.Update(gameTime);

        // not while the continue prompt is open (its Esc means "no", not "main menu")
        if (IsTop && _continuePrompt == null && _quietFrames == 0)
            CheckForPause();
    }

    /// <summary>
    /// Asks whether to spend Spider-Essence on a continue. Yes continues, no goes back to the
    /// death screen
    /// </summary>
    private void OpenContinuePrompt()
    {
        var prompt = new ContinuePromptLayer(Session.World.NextContinueCost, _save?.Data.SpiderEssence);
        prompt.Accepted += _ =>
        {
            _continueConfirmed = true;
            CloseContinuePrompt();
        };
        prompt.Cancelled += _ => CloseContinuePrompt();

        // the prompt answers to the players' controls while it's open
        ListenTo(_players.Select(p => p.Input).ToArray());
        _continuePrompt = _worldView.ShowPopup(prompt);
    }

    private void CloseContinuePrompt()
    {
        _continuePrompt = null;
        _quietFrames = 2;       // so the key that answered it doesn't also count on the death screen
        ListenTo(Array.Empty<InputSource>());
    }

    private void CheckForPause()
    {
        bool dead = Session.World.Runner.State == RunnerState.Dead;

        // Pause if the window loses focus (alt-tab, clicking another window), so the run doesn't
        // keep going and kill him while nobody's looking
        if (!dead && !Game.IsActive)
        {
            Pause(_players[0]);
            return;
        }

        // Clicking the HUD's pause button pauses for the first player
        if (!dead && ClickedOn(_hud.PauseButton))
        {
            Pause(_players[0]);
            return;
        }

        foreach (var player in _players)
        {
            // Esc (or Start on a gamepad): mid-run it opens the pause menu, but once the run is
            // over (on the death screen) it goes back to the main menu. Exit() saves the
            // essence they collected so far
            if (player.Input.WasPressed(StandardControls.Pause, Input))
            {
                if (dead)
                    Flow.Change(LeaveState());
                else
                    Pause(player);
                return;
            }

            // Pause when a player's gamepad is unplugged (only once, not every frame it stays unplugged)
            bool lost = player.Input.HasLostDevice(Input);
            if (lost && _lostDevice.Add(player) && _pausePolicy.PauseWhenDeviceLost)
            {
                Flow.Push(new PausedState(this, player));
                return;
            }
            if (!lost)
                _lostDevice.Remove(player);
        }
    }

    private void Pause(LocalPlayer player)
    {
        if (_pausePolicy.CanPause(player, _players))
            Flow.Push(new PausedState(this, player));
    }

    /// <summary>
    /// True if the left mouse button was clicked this frame inside the given on-screen button
    /// </summary>
    private bool ClickedOn(Rectangle? button)
        => button is Rectangle bounds && Game.IsActive && Input.WasLeftClicked && bounds.Contains(Input.MousePosition);
}
