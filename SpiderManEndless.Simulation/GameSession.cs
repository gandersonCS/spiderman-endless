using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// The game simulation: the single source of truth for the state of a game in progress,
/// and the rules that change it.
/// </summary>
/// <remarks>
/// A SessionRunner advances the session one fixed-length tick at a time, supplying every
/// player's command. Everything else (screens, views, audio) only reads the session's state
/// and reacts to its <see cref="Events"/>; nothing outside the simulation changes its state.
/// This lets the same session run in a game client, a headless server, or a unit test.
/// </remarks>
public sealed class GameSession : ISimulation
{
    /// <summary>
    /// Everything that exists in the game world
    /// </summary>
    public World World { get; }

    /// <summary>
    /// Events raised by the simulation, for the rest of the game to react to
    /// </summary>
    public EventQueue<GameEvent> Events { get; } = new();

    /// <summary>
    /// The number of ticks simulated so far
    /// </summary>
    public long TickCount { get; private set; }

    /// <summary>
    /// Creates a new game session
    /// </summary>
    /// <param name="seed">
    /// The seed for the session's random numbers. Sessions with the same seed, given the same
    /// commands, will play out identically.
    /// </param>
    /// <param name="chapter">The campaign chapter to play, or null for a normal (endless) run</param>
    public GameSession(ulong seed, CampaignChapter chapter = null)
    {
        World = new World(seed, chapter);
    }

    private bool _skipStageRequested;

    /// <summary>
    /// For testing stages (the debug key): on the next tick, start the change to the next stage
    /// right away instead of waiting for the end of this one
    /// </summary>
    public void RequestStageSkip() => _skipStageRequested = true;

    private StageId? _skipTo;
    private bool _skipWithBoss;
    private bool _bossRequested;
    private bool _freeContinueRequested;

    /// <summary>Debug: picks the run back up after a death, free, however many continues are left</summary>
    public void RequestFreeContinue() => _freeContinueRequested = true;
    private BossId? _bossWanted;

    /// <summary>
    /// For testing bosses (the debug key): on the next tick, a boss comes in right away (this
    /// stage's own, unless one is named)
    /// </summary>
    public void RequestBoss(BossId? boss = null)
    {
        _bossRequested = true;
        _bossWanted = boss;
    }

    /// <summary>
    /// For testing stages (the debug keys): on the next tick, start the change to this stage
    /// right away, with the usual calm stretch and cutscene
    /// </summary>
    /// <param name="withBoss">True to have the stage's boss waiting in it</param>
    public void RequestStage(StageId stage, bool withBoss = false)
    {
        _skipStageRequested = true;
        _skipTo = stage;
        _skipWithBoss = withBoss;
    }

    /// <inheritdoc/>
    public void AddPlayer(PlayerId player)
    {
        World.AddPlayer(player);
        Events.Raise(new PlayerJoined(TickCount, player));
    }

    /// <inheritdoc/>
    public void RemovePlayer(PlayerId player)
    {
        World.RemovePlayer(player);
        Events.Raise(new PlayerLeft(TickCount, player));
    }

    /// <inheritdoc/>
    public void Tick(in TickContext context)
    {
        float dt = context.DeltaSeconds;

        foreach (var input in context.Inputs)
            World.FindPlayer(input.Player)?.ApplyInput(input, dt);

        World.Wanderer.Update(World, dt);

        // every player's input drives the same runner, so player 2 can help or take over
        bool jumpPressed = false, jumpDown = false, attackPressed = false;
        foreach (var input in context.Inputs)
        {
            jumpPressed |= input.WasPressed(GameAction.Jump);
            jumpDown |= input.IsDown(GameAction.Jump);
            attackPressed |= input.WasPressed(GameAction.Attack);
        }

        // the moment after a continue: he stands and looks around, nothing moves
        if (World.UpdateReady(dt))
        {
            World.Hazards.HoldStill();
            TickCount = context.Tick + 1;
            return;
        }

        World.Track.Advance(dt);

        // a debug skip (asked for between ticks) starts the change to the next stage now
        if (_skipStageRequested)
        {
            _skipStageRequested = false;
            if (World.Runner.State != RunnerState.Dead && World.Cutscene == null)
            {
                if (_skipTo is StageId stage)
                    World.Stages.SkipToStage(stage, World.Track.DistanceMeters);
                else
                    World.Stages.SkipToNextStage(World.Track.DistanceMeters);
                if (_skipWithBoss)
                    World.Stages.ForceBossNext();
            }
            _skipTo = null;
            _skipWithBoss = false;
        }
        if (_freeContinueRequested)
        {
            _freeContinueRequested = false;
            World.Continue(Events, context.Tick, free: true);
        }
        if (_bossRequested)
        {
            _bossRequested = false;
            World.StartBossNow(_bossWanted);
        }
        World.StartCutsceneIfDue(Events, context.Tick);
        World.Stages.Update(World.Track.DistanceMeters, Events, context.Tick);

        // a cutscene plays itself: the controls do nothing until it's over
        bool cutscene = World.Cutscene != null;
        // Doc Ock's launch plays itself too: he runs along on his own, then drops onto the missile.
        // So does the final boss's ending
        bool bossScene = World.Boss?.LaunchCinematic == true || World.Boss?.EndingCinematic == true;
        // a boss's finisher: he's up there with the boss, and every press is a hit
        bool finisher = World.Boss?.InFinisher == true;
        // with the Web Shooters on, attack shoots a web instead of punching (the powerups handle it below)
        // (except with a soldier right in his face: then it's his normal punch, see Powerups.PointBlank)
        bool webShooters = World.Powerups.Active == PowerUpType.WebShooters && !Powerups.SoldierPointBlank(World);
        bool freeToAct = !cutscene && !bossScene && !finisher;
        var runnerInput = !freeToAct ? default : new RunnerInput(jumpPressed, jumpDown, attackPressed && !webShooters);
        bool wantsContinue = false;
        if (finisher)
        {
            World.Runner.Suspend(World.Track, dt, World.Boss.FinisherRunnerFeet);
            if (attackPressed || jumpPressed)
                World.Boss.PressFinisher();
        }
        else if (World.Boss?.EndingRunnerFeet is float endingFeet)
            World.Runner.Suspend(World.Track, dt, endingFeet);
        else if (World.Boss?.EndingCinematic == true)
            World.Runner.Ride(World.Track);
        else if (World.Boss?.LaunchZip is float zip)
            World.Runner.ZipUp(World.Track, dt, zip, World.Boss.Floor);
        else if (World.Boss?.LaunchScripted == true)
            World.Runner.Ride(World.Track);
        else
            wantsContinue = World.Runner.Update(runnerInput, World.Track, dt, Events, context.Tick);

        // soldiers, bullets, pylons and bombs: after the runner moves (so attacks and hits use
        // where he actually is), before the essence (so a soldier beaten this tick starts paying out)
        if (cutscene)
            World.Hazards.HoldStill();
        else
            World.Hazards.Update(World.Track, World.Runner, World.Essence, Events, context.Tick, dt);

        // the boss (after the hazards, which some of his attacks use)
        if (!cutscene)
            World.UpdateBoss(Events, context.Tick, dt);

        // do this after the runner moves so he picks up what he actually went through
        // (in a transition, everything he passes is collected: see EssenceField.Update)
        World.Essence.Update(World.Track, World.Runner, Events, context.Tick, dt, sweepUp: cutscene);

        // powerups last: grabbing one, and running whichever one's on (the shield's hit and the
        // magnet's pull happen in the hazards and the essence, this just tells them)
        if (!cutscene)
            World.Powerups.Update(World, Events, context.Tick, dt, attackPressed && freeToAct && webShooters);

        // pressing jump after dying picks the run back up where it ended (if there are continues
        // left - the game only lets the press through if the player can afford it)
        if (wantsContinue)
            World.Continue(Events, context.Tick);

        World.UpdateCutscene(dt, Events, context.Tick);

        TickCount = context.Tick + 1;
    }
}
