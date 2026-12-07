using System;
using System.Collections.Generic;
using System.Linq;
using CIS580.Feedback;
using CIS580.Input;
using CIS580.Simulation;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.Feedback;

/// <summary>
/// Decides how the game "feels" when things happen: screen shake, gamepad rumble, and hit-stop.
/// </summary>
/// <remarks>
/// <para>
/// Like <see cref="Audio.GameAudio"/> for sound, this turns the simulation's events into
/// effects the players notice, without the simulation knowing anything about them. Keeping it
/// in one place makes the game's feel easy to tune.
/// </para>
/// <para>
/// For example, when you add a "player hit" event, you might respond with:
/// <code>
/// case PlayerHit hit:
///     _world.Shake(0.4f);                                          // Shake the view
///     _rumble.Play(PlayerFor(hit.Player), 0.8f, 0.4f, TimeSpan.FromMilliseconds(200));
///     _hitStop.Start(TimeSpan.FromMilliseconds(80));               // Freeze for a moment
///     break;
/// </code>
/// </para>
/// </remarks>
public sealed class GameFeedback
{
    private readonly IReadOnlyList<LocalPlayer> _players;
    private readonly WorldView _world;
    private readonly Rumble _rumble;
    private readonly HitStop _hitStop;

    // with the Web Fists on he's knocking soldiers out several a second, so the hit-stop gets
    // much shorter or the game would keep freezing
    private bool _fistsOn;

    /// <summary>Tick of the last spider-sense jolt, so a burst of threats only jolts once</summary>
    private long _lastSenseTick = long.MinValue / 2;

    /// <summary>Minimum ticks between spider-sense jolts (60 ticks = 1 second)</summary>
    private const long SenseCooldownTicks = 90;

    /// <param name="players">The players on this machine</param>
    /// <param name="world">The view of the world (for screen shake)</param>
    /// <param name="rumble">Vibrates the players' gamepads</param>
    /// <param name="hitStop">Freezes the game for a moment</param>
    public GameFeedback(IReadOnlyList<LocalPlayer> players, WorldView world, Rumble rumble, HitStop hitStop)
    {
        _players = players ?? throw new ArgumentNullException(nameof(players));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _rumble = rumble ?? throw new ArgumentNullException(nameof(rumble));
        _hitStop = hitStop ?? throw new ArgumentNullException(nameof(hitStop));
    }

    /// <summary>
    /// Responds to something that happened in the game
    /// </summary>
    public void OnGameEvent(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case RunEnded:
                _fistsOn = false;
                // big rumble when you die
                _world.Shake(0.6f);
                _hitStop.Start(TimeSpan.FromMilliseconds(90));
                foreach (var local in _players)
                    _rumble.Play(local, 0.8f, 0.4f, TimeSpan.FromMilliseconds(250));
                break;
            case RunContinued:
                // back in action
                _world.Shake(0.2f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.3f, 0.6f, TimeSpan.FromMilliseconds(150));
                break;
            case EnemyDefeated defeated:
                // the punch: a jolt that gets bigger as the combo builds, and a tiny freeze to sell it
                int combo = Math.Min(defeated.Combo, 4);
                _world.Shake(0.4f + 0.06f * combo);
                _hitStop.Start(TimeSpan.FromMilliseconds(_fistsOn ? 20 : 70 + 10 * combo));
                foreach (var local in _players)
                    _rumble.Play(local, 0.5f, 0.3f, TimeSpan.FromMilliseconds(90));
                break;
            case AttackBlocked:
                // the shield held: a small jolt, less than a hit
                _world.Shake(0.15f);
                _hitStop.Start(TimeSpan.FromMilliseconds(35));
                foreach (var local in _players)
                    _rumble.Play(local, 0.35f, 0.1f, TimeSpan.FromMilliseconds(70));
                break;
            case BossHit:
                // landing a hit on a boss: bigger than a soldier
                _world.Shake(0.7f);
                _hitStop.Start(TimeSpan.FromMilliseconds(120));
                foreach (var local in _players)
                    _rumble.Play(local, 0.8f, 0.4f, TimeSpan.FromMilliseconds(160));
                break;
            case BossFinisherHit:
                // every finisher hit: a quick jolt (short, so mashing stays snappy)
                _world.Shake(0.35f);
                _hitStop.Start(TimeSpan.FromMilliseconds(30));
                foreach (var local in _players)
                    _rumble.Play(local, 0.5f, 0.25f, TimeSpan.FromMilliseconds(60));
                break;
            case BossFinisherStarted:
                _world.Shake(0.8f);
                _hitStop.Start(TimeSpan.FromMilliseconds(180));
                foreach (var local in _players)
                    _rumble.Play(local, 0.9f, 0.5f, TimeSpan.FromMilliseconds(250));
                break;
            case BossBlocked:
                _world.Shake(0.15f);
                _hitStop.Start(TimeSpan.FromMilliseconds(35));
                foreach (var local in _players)
                    _rumble.Play(local, 0.35f, 0.1f, TimeSpan.FromMilliseconds(70));
                break;
            case BossPhaseChanged:
                _world.Shake(0.55f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.5f, 0.5f, TimeSpan.FromMilliseconds(300));
                break;
            case BossDefeated:
                _world.Shake(0.9f);
                _hitStop.Start(TimeSpan.FromMilliseconds(220));
                foreach (var local in _players)
                    _rumble.Play(local, 1f, 0.6f, TimeSpan.FromMilliseconds(400));
                break;
            case BossWallBroken:
                _world.Shake(0.4f);
                _hitStop.Start(TimeSpan.FromMilliseconds(50));
                foreach (var local in _players)
                    _rumble.Play(local, 0.5f, 0.2f, TimeSpan.FromMilliseconds(120));
                break;
            case PowerupCollected { Type: PowerUpType.WebFists }:
                _fistsOn = true;
                break;
            case PowerupEnded { Type: PowerUpType.WebFists }:
                _fistsOn = false;
                break;
            case ShieldBroken:
                _world.Shake(0.5f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.7f, 0.4f, TimeSpan.FromMilliseconds(200));
                break;
            case FistsSmashed:
                _world.Shake(0.25f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.4f, 0.3f, TimeSpan.FromMilliseconds(70));
                break;
            case PumpkinExploded:
                _world.Shake(0.35f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.6f, 0.2f, TimeSpan.FromMilliseconds(160));
                break;
            case PylonLanded:
                _world.Shake(0.2f);
                foreach (var local in _players)
                    _rumble.Play(local, 0.4f, 0.1f, TimeSpan.FromMilliseconds(120));
                break;
            case SpiderSenseTriggered sense:
                // several threats can start close together late in a run; only jolt once per burst
                if (sense.Tick - _lastSenseTick < SenseCooldownTicks)
                    break;
                _lastSenseTick = sense.Tick;

                // a split-second "time stops" beat: the danger registers before he reacts
                _hitStop.Start(TimeSpan.FromMilliseconds(sense.Kind == ThreatKind.PumpkinBomb ? 60 : 45));

                // a buzzy tingle, not a thud: mostly the high-frequency motor, short and light
                foreach (var local in _players)
                    _rumble.Play(local, 0.15f, 0.55f, TimeSpan.FromMilliseconds(110));
                break;
            case NearMiss:
                foreach (var local in _players)
                    _rumble.Play(local, 0.1f, 0.4f, TimeSpan.FromMilliseconds(80));
                break;
            case RunnerLanded landed when landed.FallSpeed > 700f:
                // hard landing
                _world.Shake(0.15f);
                break;
            case PlayerJoined joined:
                // A short buzz, so players can tell which gamepad is theirs
                var player = PlayerFor(joined.Player);
                if (player != null)
                    _rumble.Play(player, 0.2f, 0.5f, TimeSpan.FromMilliseconds(150));
                break;
        }
    }

    /// <summary>
    /// Finds the local player with a simulation id (null if they play on another machine)
    /// </summary>
    private LocalPlayer PlayerFor(PlayerId id) => _players.FirstOrDefault(p => p.Id == id);
}
