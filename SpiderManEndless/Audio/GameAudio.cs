using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using CIS580.Audio;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Audio;

/// <summary>
/// This game's sounds and music, and what plays them.
/// </summary>
/// <remarks>
/// <para>
/// The simulation never plays sounds itself (it doesn't even know sound exists). Instead it
/// raises events, and <see cref="OnGameEvent"/> decides what each one sounds like. To add a
/// sound for a new event, load a cue below and add a case for the event.
/// </para>
/// <para>
/// The player's settings (sound on or off, and the volumes) are applied to the audio buses
/// every frame, so changes in the options menu take effect immediately.
/// </para>
/// </remarks>
public sealed class GameAudio
{
    private readonly GameSettings _settings;
    private readonly Random _random = new();
    private int _lastRunTrack = -1;
    private readonly SoundCue _playerJoined;
    private readonly SoundCue _playerLeft;
    private readonly SoundCue _jump;
    private readonly SoundCue _webShoot;
    private readonly SoundCue _essence;
    private readonly SoundCue _deathHit;
    private readonly SoundCue _deathScream;
    private readonly SoundCue _pageFlip;      // the campaign book: turning a page...
    private readonly SoundCue _bookOpen;      // ...and opening or closing it
    private readonly SoundCue _punchLight;
    private readonly SoundCue _punchHeavy;
    private readonly SoundCue _newBest;
    private readonly SoundCue _spiderSense;
    private readonly SoundCue _gunshot;
    private readonly SoundCue _zap;
    private readonly SoundCue _gunCrack;
    private readonly SoundCue _pumpkinBlast;
    private readonly SoundCue _pylonSlam;
    private readonly SoundCue _closeCall;
    private readonly SoundCue _essenceBurst;
    private readonly SoundCue _trainArrive;
    private readonly SoundCue _zipWhoosh;
    private readonly SoundCue _zipTension;
    private readonly SoundCue _gooSplat;
    private readonly ContentManager _content;

    // each stage's song, loaded the first time it's needed (they're big, so not all at once).
    // The next stage's song starts loading in the background as soon as a stage begins
    private readonly Dictionary<StageId, Task<LoopingTrack>> _stageMusic = new();
    private TimeSpan _lastSpiderSense = TimeSpan.FromHours(-1);

    /// <summary>Spider sense tingles closer together than this are skipped, so a burst of threats doesn't stack up</summary>
    private static readonly TimeSpan SpiderSenseGap = TimeSpan.FromSeconds(1.0);
    private TimeSpan _newBestLength;
    private TimeSpan _unduckIn;            // time left until the music comes back up after the new-best jingle

    // Spider-Essence pickups climb in pitch while you grab a pack in one go
    private int _essenceStreak;
    private int _essencePack = -1;
    private TimeSpan _lastEssenceTime;

    // ---- swing sounds (the whoosh and the web tension) ----
    // These follow the swing itself, so instead of reacting to events they look at the runner every
    // frame (through the world from the last event). SoundCue only does fire-and-forget one-shots,
    // so their instances are managed here, kept in step with the Effects bus's volume and pause.
    private World _world;
    private bool _webConnected;           // whether the web was connected last frame

    private readonly SoundEffect[] _whooshSounds;
    private SoundEffectInstance _whoosh;
    private int _lastWhoosh = -1;
    private float _whooshLevel;           // 0 to 1: how much of the whoosh this swing has earned
    private float _whooshPitch;           // a little random pitch per whoosh, so they don't repeat exactly

    private readonly SoundEffect[] _tensionSounds;
    private int _lastTension = -1;
    private SoundEffectInstance _tension;

    // the subway train's horn: one instance, its volume follows the train (see UpdateTrainHorn)
    private SoundEffect _hornSound;
    private SoundEffectInstance _horn;
    private float _hornLevel;
    private int _hornTrain = -1;
    private float _tensionLevel;          // current fade level, 0 to 1

    /// <summary>
    /// How long the web takes to fly out to its anchor (WorldView draws it over 0.07s). The swing
    /// sounds start once it has, so they only play while the web is actually attached to something
    /// </summary>
    private const float WebFlySeconds = 0.07f;

    /// <summary>The whoosh's volume for a full-strength swing, 0 to 1</summary>
    private const float WhooshVolume = 0.6f;

    /// <summary>
    /// How long a swing takes to earn the full whoosh (seconds after the web connects). Letting
    /// go sooner leaves it at that fraction, so a split-second swing barely makes a sound
    /// </summary>
    private const float WhooshRampSeconds = 0.3f;

    /// <summary>
    /// Swing speeds (units/sec) for the quietest and loudest whoosh. The track runs 360 to 720,
    /// and a swing can go up to about 1.5x that
    /// </summary>
    private const float SlowSwingSpeed = 300f, FastSwingSpeed = 900f;

    /// <summary>How loud the tension loop is, 0 to 1 (a quiet bed under the swing)</summary>
    private const float TensionVolume = 0.45f;

    /// <summary>
    /// How quickly the tension fades in when the web connects, and out when it lets go (seconds).
    /// Both very short: just enough to avoid a click, so it's only heard while the web is attached
    /// </summary>
    private const float TensionFadeIn = 0.04f, TensionFadeOut = 0.03f;

    /// <summary>Each pickup in a streak is this much higher than the last (in octaves: 1/12 is a semitone)</summary>
    private const float EssencePitchStep = 1f / 12f;

    /// <summary>The highest the pickup pitch goes (in octaves)</summary>
    private const float EssenceMaxPitch = 0.75f;

    // a reward counting in: a tick at most this often, climbing in pitch
    private static readonly TimeSpan PayoutTickGap = TimeSpan.FromMilliseconds(55);
    private TimeSpan _lastPayoutTick = TimeSpan.FromSeconds(-10);
    private int _payoutTicks;

    /// <summary>A gap longer than this between pickups starts the climb over, even in the same pack</summary>
    private static readonly TimeSpan EssenceStreakWindow = TimeSpan.FromSeconds(0.5);

    /// <summary>The chance the "no!" scream plays on top of the hit when he dies</summary>
    private const double ScreamChance = 1.0 / 4.0;

    /// <param name="audio">The audio manager</param>
    /// <param name="content">Loads the sounds; they stay loaded while the game runs</param>
    /// <param name="settings">The player's settings</param>
    public GameAudio(AudioManager audio, ContentManager content, GameSettings settings)
    {
        Audio = audio ?? throw new ArgumentNullException(nameof(audio));
        _content = content;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        IntroMusic = content.Load<SoundEffect>("Audio/Music/Intro");
        TitleMusic = content.Load<SoundEffect>("Audio/Music/Title Loading");
        MenuMusic = content.Load<SoundEffect>("Audio/Music/Title Menu");
        SubmenuMusic = content.Load<SoundEffect>("Audio/Music/Title Submenu");

        // the jingle for beating your best distance. it goes on the Music bus (so the music volume
        // applies) but plays once over whatever's playing instead of replacing it
        var levelUp = content.Load<SoundEffect>("Audio/Music/Levelup");
        _newBestLength = levelUp.Duration;
        _newBest = new SoundCue(audio.Music, levelUp)
        {
            MaxInstances = 1,
        };

        // each run picks one of these at random. intro plays once, then it loops
        RunMusic = Array.ConvertAll(RunTracks, track => LoadLoopingTrack(content, track));

        // the subway train's arrival, when one shows up down the track
        _trainArrive = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/TrainArrive"))
        {
            MaxInstances = 1,
        };

        // its horn, blaring louder as it closes in and fading off once it's gone by
        _hornSound = content.Load<SoundEffect>("Audio/Sfx/TrainHorn");

        // Doc Ock's missile lifting off: a giant takeoff roar over a deep rumble
        _missileRumble = LoadCue(content, audio, "Audio/Sfx/Missile Rumble");
        _missileTakeoff = LoadCue(content, audio, "Audio/Sfx/Missile Takeoff");

        // Gameplay sounds go on the Effects bus, which is paused along with the game
        _playerJoined = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/player_join"))
        {
            PitchVariation = 0.05f,
        };
        _playerLeft = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/player_leave"));

        // a low push-off thump + shoe scuff + cloth flick: weighty but short (the old one is Sfx/Jump)
        _jump = new SoundCue(audio.Effects,
            content.Load<SoundEffect>("Audio/Sfx/NimbleJump1"),
            content.Load<SoundEffect>("Audio/Sfx/NimbleJump2"),
            content.Load<SoundEffect>("Audio/Sfx/NimbleJump3"),
            content.Load<SoundEffect>("Audio/Sfx/NimbleJump4"),
            content.Load<SoundEffect>("Audio/Sfx/NimbleJump5"))
        {
            PitchVariation = 0.04f,
            VolumeVariation = 0.1f,
            Volume = 0.75f,
        };

        // the web shot, designed in Thwip Lab: a heavy click-clack with a solenoid buzz, a short
        // spray, a high springy zip and a juicy splat. the four files are variations exported
        // together (their settings are in Sfx_Originals/thwip-settings.json). picks one at random
        // each time, never the same one twice in a row
        _webShoot = new SoundCue(audio.Effects,
            content.Load<SoundEffect>("Audio/Sfx/WebThwip1"),
            content.Load<SoundEffect>("Audio/Sfx/WebThwip2"),
            content.Load<SoundEffect>("Audio/Sfx/WebThwip3"),
            content.Load<SoundEffect>("Audio/Sfx/WebThwip4"))
        {
            PitchVariation = 0.05f,
            VolumeVariation = 0.1f,
        };

        // the soft swoosh of the swing, starting when the web connects. how loud it gets depends on
        // how fast and how long he swings (see UpdateSwingSounds). the old, louder one is Sfx/AirDash
        _whooshSounds = new[]
        {
            content.Load<SoundEffect>("Audio/Sfx/WebWhoosh1"),
            content.Load<SoundEffect>("Audio/Sfx/WebWhoosh2"),
            content.Load<SoundEffect>("Audio/Sfx/WebWhoosh3"),
            content.Load<SoundEffect>("Audio/Sfx/WebWhoosh4"),
        };

        // the web pulled taut, looped while it's attached: silky and tough (a smooth fiber shimmer,
        // a soft strained "eee" and the odd tiny creak) rather than a creaking rope. each swing
        // picks a different one of these (see UpdateSwingSounds)
        _tensionSounds = new[]
        {
            content.Load<SoundEffect>("Audio/Sfx/WebTension1"),
            content.Load<SoundEffect>("Audio/Sfx/WebTension2"),
            content.Load<SoundEffect>("Audio/Sfx/WebTension3"),
        };

        // no random pitch here: the streak sets the pitch so the climb sounds like a clean scale
        // a short bright "point": the bubble's pop pitched up, with a gem sparkle (old one: Sfx/Pickup4)
        _essence = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/EssencePickup"))
        {
            MaxInstances = 8,
            Volume = 0.9f,
        };

        // punches for combat. light = an attack connecting, heavy = getting hit or a big finisher.
        // nothing raises combat events yet, so for now these are played through PlayPunch()
        _punchLight = new SoundCue(audio.Effects,
            content.Load<SoundEffect>("Audio/Sfx/PunchLight1"),
            content.Load<SoundEffect>("Audio/Sfx/PunchLight2"),
            content.Load<SoundEffect>("Audio/Sfx/PunchLight3"),
            content.Load<SoundEffect>("Audio/Sfx/PunchLight4"))
        {
            PitchVariation = 0.06f,
            VolumeVariation = 0.15f,
            MaxInstances = 3,
        };
        _punchHeavy = new SoundCue(audio.Effects,
            content.Load<SoundEffect>("Audio/Sfx/PunchHeavy1"),
            content.Load<SoundEffect>("Audio/Sfx/PunchHeavy2"),
            content.Load<SoundEffect>("Audio/Sfx/PunchHeavy3"),
            content.Load<SoundEffect>("Audio/Sfx/PunchHeavy4"))
        {
            PitchVariation = 0.04f,
            VolumeVariation = 0.1f,
            MaxInstances = 2,
        };

        // ---- hazards ----

        // the spider sense: the "ultimate spider sense" tingle (from myinstants.com, trimmed and
        // levelled). It's about two seconds long, so a new threat doesn't cut it off and start it
        // over: it plays out, and the next one can only start a second after it began
        _spiderSense = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/SpiderSense"))
        {
            MaxInstances = 1,
            StealOldest = false,
            Volume = 0.75f,
        };

        // Electro's shocks (and the Goblin's finger zaps)
        _zap = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/Zap")) { MaxInstances = 3, Volume = 0.55f, PitchVariation = 0.1f };
        // real guns: the final boss's pistol
        _gunCrack = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/GunShot")) { MaxInstances = 3, Volume = 0.6f, PitchVariation = 0.06f };
        // task force rifles: a laser zap
        _gunshot = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/LaserBurst"))
        {
            MaxInstances = 3,
            Volume = 0.45f,
            PitchVariation = 0.08f,
        };

        // synthesized too (same script)
        _pumpkinBlast = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/PumpkinBlast"))
        {
            MaxInstances = 2,
            Volume = 0.85f,
            PitchVariation = 0.06f,
        };
        _pylonSlam = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/PylonSlam"))
        {
            MaxInstances = 2,
            Volume = 0.75f,
            PitchVariation = 0.05f,
        };

        // a whoosh going past for a close call (the old swing whoosh, louder than the new ones)
        _closeCall = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/AirDash"))
        {
            MaxInstances = 1,
            Volume = 0.5f,
            PitchVariation = 0.05f,
        };

        // a beaten soldier bursting into essence (the old pickup sound)
        _essenceBurst = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/Pickup4"))
        {
            MaxInstances = 2,
            Volume = 0.55f,
            PitchVariation = 0.05f,
        };

        // dying is getting hit hard, so it uses the heavy punches (old one: Sfx/Hit)
        _deathHit = _punchHeavy;

        // the stage-change cutscenes: a big whoosh when he's flung off (or leaps through the
        // portal), and the web pulled taut for the slingshot
        _zipWhoosh = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/AirDash"))
        {
            Volume = 0.8f,
        };
        _gooSplat = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/WetSplat"))
        {
            Volume = 0.9f,
        };
        _zipTension = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/WebTension1"))
        {
            Volume = 0.7f,
            MaxInstances = 1,
        };
        // the "no!" falling away: drops in pitch, dulls and echoes out (the original is spiderman-screaming-no.mp3)
        _deathScream = new SoundCue(audio.Effects, content.Load<SoundEffect>("Audio/Sfx/ScreamFall"))
        {
            MaxInstances = 1,
        };

        // the campaign book (Book Flip Sounds, see ASSETS.md). On the UI bus, since it's a menu.
        // The quick flips are page turns; the longer, heavier ones open and close the cover
        _pageFlip = new SoundCue(audio.Ui, LoadAll(content, "Audio/Sfx/BookFlip", 1, 2, 4, 6, 9, 10, 11, 12))
        {
            MaxInstances = 2,
            VolumeVariation = 0.1f,
            PitchVariation = 0.05f,
        };
        _bookOpen = new SoundCue(audio.Ui, LoadAll(content, "Audio/Sfx/BookFlip", 3, 5, 8, 13))
        {
            MaxInstances = 1,
            VolumeVariation = 0.08f,
        };
    }

    private static SoundEffect[] LoadAll(ContentManager content, string prefix, params int[] numbers)
        => Array.ConvertAll(numbers, n => content.Load<SoundEffect>($"{prefix}{n}"));

    /// <summary>A page of the campaign book turning</summary>
    public void PlayPageFlip() => _pageFlip.Play();

    /// <summary>The campaign book's cover opening or closing</summary>
    public void PlayBookOpen() => _bookOpen.Play();

    /// <summary>
    /// The audio manager
    /// </summary>
    public AudioManager Audio { get; }

    /// <summary>
    /// The music for the opening cutscene (plays once, not looped)
    /// </summary>
    public SoundEffect IntroMusic { get; }

    /// <summary>
    /// The music for the title screen ("press any button")
    /// </summary>
    public SoundEffect TitleMusic { get; }

    /// <summary>
    /// The music for the main menu
    /// </summary>
    public SoundEffect MenuMusic { get; }

    /// <summary>
    /// The music for submenus (Options) and the pause menu
    /// </summary>
    public SoundEffect SubmenuMusic { get; }

    /// <summary>
    /// The songs that can play during a run (random pick each run)
    /// </summary>
    public LoopingTrack[] RunMusic { get; }

    /// <summary>
    /// A song with an intro, plus its loop points (seconds from the start of the file)
    /// </summary>
    /// <param name="File">Name of the .wav in Assets/Audio/Loops, no extension</param>
    /// <param name="LoopStart">Loop start time. Anything before this is the intro and only plays once</param>
    /// <param name="LoopEnd">Where it jumps back to LoopStart (null = end of the file)</param>
    private readonly record struct LoopInfo(string File, double LoopStart, double? LoopEnd = null);

    // loop points for the run music: each song plays to the end of its file, then jumps back to
    // just after its intro. The loop is a whole number of bars (so the beat carries straight on)
    // and the last 30 ms of each file are blended into what leads up to the loop start, so the
    // jump is seamless. If one sounds off, nudge the number but keep the loop a whole number of bars
    private static readonly LoopInfo[] RunTracks =
    {
        new("Action A", LoopStart: 4.385, LoopEnd: 100.385),     // the original loop: back to 4.385 s at 100.385 s
        new("Action B", LoopStart: 2.340),     // the original loop: back to 2.34 s at the end
        // 1s riser, rest of the song loops
        new("Tutorial", LoopStart: 1.0096),
    };

    /// <summary>
    /// Each stage's song (New York uses the run songs above). Each plays to the end of its file
    /// (Subway, Tech Lab, VenomWorld and Mothership In were cut short, VenomWorld and Mothership
    /// In right where their music starts over), then jumps back to just after
    /// its intro, a whole number of beats back so the rhythm carries straight on (see ASSETS.md)
    /// </summary>
    private static readonly Dictionary<StageId, LoopInfo> StageTracks = new()
    {
        [StageId.VenomWorld] = new("VenomWorld", LoopStart: 4.0),
        // Subway: after its 2 s intro the whole song plays to the very end (its ending is written
        // to lead back in), then back to 2.0 s
        [StageId.Subway] = new("Subway", LoopStart: 2.0),
        // Chemical Lab: a 2 s intro, then the song loops back to 1.97 s from 93.47 s, right where it stops.
        // (Mothership In and the Mechtopus songs are kept for the secret final stage)
        [StageId.Oscorp] = new("Chemical Lab", LoopStart: 1.97),
        [StageId.Grid] = new("Tech Lab", LoopStart: 2.29778),
        [StageId.Underwater] = new("Underwater", LoopStart: 1.5),
        [StageId.Future] = new("Action A 2099", LoopStart: 1.08109),
    };

    /// <summary>How long the music takes to cross-fade into a new stage's song</summary>
    public static readonly TimeSpan StageMusicFade = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Every boss fight's song ("Boss A", from the same rip). Plays to 87.575 s, then back to
    /// 20.132 s (the end of its intro); the last 30 ms are blended into what leads up to the loop
    /// start. The final boss will get his own
    /// </summary>
    private static readonly LoopInfo BossTrack = new("Boss A", LoopStart: 20.132);

    /// <summary>How quickly the boss song comes in (and the stage's song comes back after)</summary>
    public static readonly TimeSpan BossMusicFade = TimeSpan.FromSeconds(1.2);

    private Task<LoopingTrack> _bossMusic;

    /// <summary>Starts loading the boss song in the background, if it isn't already</summary>
    private Task<LoopingTrack> PreloadBossMusic() => _bossMusic ??= Task.Run(() => LoadLoopingTrack(_content, BossTrack));

    private void PlayBossMusic()
    {
        try
        {
            Audio.MusicPlayer.Play(PreloadBossMusic().Result, BossMusicFade);
        }
        catch (Exception)
        {
            // a missing or broken song file shouldn't stop the game: keep the music that's playing
        }
    }

    // ---- the final boss: his own song, a part for each phase ----

    /// <summary>
    /// The final boss's song ("Mechtopus", from the same rip), in four parts, one for each phase.
    /// Each part has its own intro, then they all share the same loop (21.8 s, the end of each
    /// file): it loops there until the next phase. Loop points found by lining the four parts up
    /// by their ends (they're identical from there back)
    /// </summary>
    private static readonly LoopInfo[] FinalBossTracks =
    {
        new("Mechtopus Part1", LoopStart: 5.953625),
        new("Mechtopus Part2", LoopStart: 7.44121875),
        new("Mechtopus Part3", LoopStart: 8.43296875),
        new("Mechtopus Part4", LoopStart: 6.94534375),
    };

    private readonly Task<LoopingTrack>[] _finalBossMusic = new Task<LoopingTrack>[4];

    /// <summary>Starts loading all four parts in the background (when he's sighted, or his fight starts)</summary>
    private void PreloadFinalBossMusic()
    {
        for (int i = 0; i < _finalBossMusic.Length; i++)
        {
            var info = FinalBossTracks[i];
            _finalBossMusic[i] ??= Task.Run(() => LoadLoopingTrack(_content, info));
        }
    }

    /// <summary>The part of his song for a phase (1 to 4)</summary>
    private void PlayFinalBossMusic(int phase, TimeSpan fade)
    {
        PreloadFinalBossMusic();
        try
        {
            Audio.MusicPlayer.Play(_finalBossMusic[Math.Clamp(phase, 1, 4) - 1].Result, fade);
        }
        catch (Exception)
        {
            // a missing part falls back to the usual boss song
            PlayBossMusic();
        }
    }

    /// <summary>
    /// The credits' song: Mothership In, once. Returns how long it is (the outro and the buttons
    /// come after it), or zero if it's missing
    /// </summary>
    public TimeSpan PlayCreditsMusic()
    {
        if (LoadMusicOnce("Mothership In") is not SoundEffect song)
            return TimeSpan.Zero;
        Audio.MusicPlayer.Play(song, TimeSpan.FromSeconds(0.5), loop: false);
        return song.Duration;
    }

    /// <summary>After the credits: Mothership Out, once (no loop), under the Continue / Main Menu buttons</summary>
    public void PlayCreditsOutro()
    {
        if (LoadMusicOnce("Mothership Out") is SoundEffect song)
            Audio.MusicPlayer.Play(song, TimeSpan.FromSeconds(0.3), loop: false);
    }

    /// <summary>Back into the run after the credits: the stage's song again</summary>
    public void ResumeStageMusic(World world) => PlayStageMusic(world.Stages.Current.Stage, world);

    /// <summary>The sounds of a boss fight</summary>
    private void PlayBossEvent(GameEvent gameEvent, World world)
    {
        switch (gameEvent)
        {
            case BossSighted sighted:
                // he's out there: the song starts loading, and the spider sense goes off
                if (sighted.Boss == BossId.FinalBoss)
                    PreloadFinalBossMusic();
                else
                    PreloadBossMusic();
                PlaySpiderSense();
                break;
            case BossFightStarted started when started.Boss == BossId.FinalBoss:
                PlayFinalBossMusic(1, BossMusicFade);
                break;
            case BossFightStarted:
                PlayBossMusic();
                break;
            case BossPhaseChanged changed when changed.Boss == BossId.FinalBoss:
                // the next part of his song (it starts on its own intro)
                _pumpkinBlast.Play(volume: 0.9f, pitch: -0.4f);
                PlayFinalBossMusic(changed.Phase, TimeSpan.FromSeconds(0.5));
                break;
            case BossHit hit:
                PlayPunch(heavy: true, pan: PanFor(world, hit.X));
                _pylonSlam.Play(volume: 0.5f, pitch: 0.2f, pan: PanFor(world, hit.X));
                break;
            case BossBlocked blocked:
                _pylonSlam.Play(volume: 0.5f, pitch: 0.6f, pan: PanFor(world, blocked.X));
                _punchLight.Play(volume: 0.5f, pitch: -0.3f, pan: PanFor(world, blocked.X));
                break;
            case BossPhaseChanged:
                _pumpkinBlast.Play(volume: 0.9f, pitch: -0.4f);
                break;
            case BossWallRaised raised:
                _pylonSlam.Play(volume: 0.7f, pitch: -0.3f, pan: PanFor(world, raised.X));
                break;
            case BossWallBroken broken:
                _punchHeavy.Play(pan: PanFor(world, broken.X));
                _pylonSlam.Play(volume: 0.6f, pitch: 0.3f, pan: PanFor(world, broken.X));
                break;
            case BossDefeated defeated when defeated.Boss == BossId.FinalBoss:
                // his own KO song (the credits' song follows it, so the stage's song doesn't come back)
                _pumpkinBlast.Play(pan: PanFor(world, defeated.X));
                if (LoadMusicOnce("Mechtopus KO") is SoundEffect ko)
                    Audio.MusicPlayer.Play(ko, TimeSpan.FromSeconds(0.1), loop: false);
                break;
            case BossDefeated defeated:
                _pumpkinBlast.Play(pan: PanFor(world, defeated.X));
                PlayVictoryTheme();
                break;
            case BossUnmasked unmasked:
                _pumpkinBlast.Play(volume: 1f, pitch: -0.6f, pan: PanFor(world, unmasked.X));
                _punchHeavy.Play(pan: PanFor(world, unmasked.X));
                break;
            case BossFightEnded ended when ended.Boss == BossId.FinalBoss:
                // (the credits play their own music; the run's comes back after them: see ResumeStageMusic)
                break;
            case BossFightEnded:
                // (after a victory theme, the stage's song waits for it to finish: see Update)
                if (Audio.Now < _victoryEndsAt)
                    _stageMusicAfterVictory = world;
                else
                    PlayStageMusic(world.Stages.Current.Stage, world);
                break;
            case BossFinisherStarted:
                _zipWhoosh.Play(volume: 0.9f, pitch: -0.2f);
                _pylonSlam.Play(volume: 0.6f, pitch: 0.4f);
                // the boss song stops, and the build-up to the big hit plays while he gets pounded
                // (the final boss has his own)
                if (LoadMusicOnce(world.Boss?.Id == BossId.FinalBoss ? "Mechtopus KO Preparation" : "Super Attack Preparation")
                    is SoundEffect preparation)
                    Audio.MusicPlayer.Play(preparation, TimeSpan.FromSeconds(0.15), loop: false);
                break;
            case BossFinisherHit finisherHit:
                // a punch each hit, climbing in pitch as the hits pile up
                PlayPunch(heavy: finisherHit.Hits % 3 == 0, pan: PanFor(world, finisherHit.X));
                _punchLight.Play(volume: 0.35f, pitch: Math.Min(0.8f, finisherHit.Hits * 0.025f), pan: PanFor(world, finisherHit.X));
                break;
            case MissileLaunchBeat launch:
                switch (launch.Beat)
                {
                    case LaunchBeat.Alarm:
                        _spiderSense.Play(volume: 0.55f, pitch: 0.6f);
                        break;
                    case LaunchBeat.Liftoff:
                        _pumpkinBlast.Play(volume: 1f, pitch: -0.7f);
                        _missileTakeoff?.Play(volume: 1f);
                        if (_missileRumble != null)
                            _missileRumble.Play(volume: 1f);
                        else
                            _trainArrive.Play(volume: 0.8f, pitch: -0.3f);
                        break;
                    case LaunchBeat.WebZip:
                        _webShoot.Play();
                        _zipWhoosh.Play(volume: 0.9f);
                        break;
                    case LaunchBeat.Touchdown:
                        _pylonSlam.Play(volume: 0.9f, pitch: -0.4f);
                        break;
                }
                break;
            case BossAttacked attacked:
                float pan = PanFor(world, attacked.X);
                switch (attacked.Move)
                {
                    case BossMove.MiniMissiles:
                        _gunshot.Play(volume: 0.7f, pitch: 0.2f, pan: pan);
                        break;
                    case BossMove.LightningBeam:
                        _spiderSense.Play(volume: 0.4f, pitch: 0.4f, pan: pan);
                        _zap.Play(volume: 0.8f, pitch: -0.3f, pan: pan);
                        break;
                    case BossMove.BoltShot or BossMove.ShockBall or BossMove.FingerZap or BossMove.CallPylons:
                        _zap.Play(volume: 0.7f, pan: pan);
                        break;
                    case BossMove.GunShot:
                        _gunCrack.Play(volume: 0.8f, pan: pan);
                        break;
                    case BossMove.CallSymbiotes:
                        _gooSplat.Play(volume: 0.6f, pitch: -0.3f, pan: pan);
                        break;
                    case BossMove.SpikeBall or BossMove.LaunchGuards or BossMove.SandWall or BossMove.SandRise:
                        _zipWhoosh.Play(volume: 0.6f, pitch: -0.3f, pan: pan);
                        break;
                    case BossMove.WebBlast or BossMove.GooDash or BossMove.SymbioteWall or BossMove.SymbiotePods:
                        _gooSplat.Play(volume: 0.7f, pan: pan);
                        break;
                    case BossMove.HornCharge or BossMove.Stomp or BossMove.Debris:
                        _pylonSlam.Play(volume: attacked.Move == BossMove.HornCharge ? 0.9f : 0.6f, pitch: -0.5f, pan: pan);
                        break;
                    case BossMove.TentacleLunge or BossMove.TentacleGatling or BossMove.SandPunch or BossMove.SwingIn
                        or BossMove.Pounce or BossMove.GliderDive or BossMove.PumpkinBomb or BossMove.Sandball
                        or BossMove.SwingKick or BossMove.SwingPunch or BossMove.Uppercut
                        or BossMove.DarkPumpkins:
                        _zipWhoosh.Play(volume: 0.6f, pan: pan);
                        break;
                    case BossMove.WebLines or BossMove.DarkWebShot:
                        _webShoot.Play();
                        break;
                    case BossMove.DarkPylons:
                        _spiderSense.Play(volume: 0.4f, pitch: -0.2f, pan: pan);
                        break;
                    case BossMove.MechLaser:
                        // the mech out in the city turning its eyes on him
                        _spiderSense.Play(volume: 0.5f, pitch: -0.5f, pan: 0.8f);
                        _zipTension.Play(volume: 0.5f, pitch: -0.4f, pan: 0.8f);
                        break;
                }
                break;
        }
    }

    /// <summary>Starts loading the song for the stage after the one the run is in (call when a run starts)</summary>
    public void PreloadNextStageMusic(World world) => PreloadStageMusic(world.Stages.NextStage);

    /// <summary>Starts loading a stage's song in the background, if it isn't already</summary>
    private Task<LoopingTrack> PreloadStageMusic(StageId stage)
    {
        if (!StageTracks.TryGetValue(stage, out var info))
            return null;
        if (!_stageMusic.TryGetValue(stage, out var task))
        {
            task = Task.Run(() => LoadLoopingTrack(_content, info));
            _stageMusic[stage] = task;
        }
        return task;
    }

    /// <summary>
    /// A new stage: cross-fade into its song (New York gets one of the run songs again), and start
    /// loading the song for the stage after it
    /// </summary>
    private void PlayStageMusic(StageId stage, World world)
    {
        if (stage == StageId.NewYork)
            PlayGameMusic(StageMusicFade);
        else if (PreloadStageMusic(stage) is Task<LoopingTrack> load)
        {
            try
            {
                Audio.MusicPlayer.Play(load.Result, StageMusicFade);    // usually loaded long ago
            }
            catch (Exception)
            {
                // a missing or broken song file shouldn't stop the game: keep the music that's playing
            }
        }

        PreloadStageMusic(world.Stages.NextStage);
    }

    private static LoopingTrack LoadLoopingTrack(ContentManager content, LoopInfo info)
    {
        // these .wavs get copied as-is by the content builder instead of built, so we read them straight from disk
        string path = Path.Combine(content.RootDirectory, "Audio", "Loops", info.File + ".wav");
        using var stream = TitleContainer.OpenStream(path);
        return LoopingTrack.FromWav(stream, TimeSpan.FromSeconds(info.LoopStart),
            info.LoopEnd is double end ? TimeSpan.FromSeconds(end) : null);
    }

    /// <summary>
    /// Starts the intro cutscene's music right away. It plays once; the title music cross-fades
    /// in over the end of it
    /// </summary>
    public void PlayIntroMusic() => Audio.MusicPlayer.Play(IntroMusic, TimeSpan.Zero, loop: false);

    /// <summary>
    /// The web shot sound, for web shots outside the game (e.g. in the intro cutscene)
    /// </summary>
    public void PlayWebShoot() => _webShoot.Play();

    /// <summary>
    /// Cross-fades to the title screen music (if it isn't already playing)
    /// </summary>
    public void PlayTitleMusic() => Audio.MusicPlayer.Play(TitleMusic);

    /// <summary>
    /// Cross-fades to the menu music (if it isn't already playing)
    /// </summary>
    public void PlayMenuMusic()
    {
        // leaving the death screen mid-jingle shouldn't leave the menu music turned down
        if (_unduckIn > TimeSpan.Zero)
        {
            _unduckIn = TimeSpan.Zero;
            Audio.MusicPlayer.Unduck();
        }
        Audio.MusicPlayer.Play(MenuMusic, TimeSpan.FromSeconds(0.75));
    }

    /// <summary>
    /// Cross-fades to the submenu music (if it isn't already playing), e.g. for the Options menu
    /// </summary>
    public void PlaySubmenuMusic() => Audio.MusicPlayer.Play(SubmenuMusic, TimeSpan.FromSeconds(0.75));

    /// <summary>
    /// Pausing: puts the run's music on hold and plays the submenu music instead
    /// </summary>
    public void PlayPauseMusic() => Audio.MusicPlayer.Hold(SubmenuMusic, TimeSpan.FromSeconds(0.5));

    /// <summary>
    /// Resuming: brings the run's music back from where it was paused
    /// </summary>
    public void ResumeGameMusic() => Audio.MusicPlayer.Release(TimeSpan.FromSeconds(0.5));

    /// <summary>
    /// The level-up jingle, for a new best distance. Plays once over the music
    /// </summary>
    private readonly SoundCue _missileRumble;
    private readonly SoundCue _missileTakeoff;

    /// <summary>A sound that might not be there (null if it's missing, so the game still runs)</summary>
    private static SoundCue LoadCue(ContentManager content, AudioManager audio, string name)
    {
        try
        {
            return new SoundCue(audio.Effects, content.Load<SoundEffect>(name)) { MaxInstances = 1 };
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---- a boss beaten: the build-up while he's being pounded, then a victory theme ----

    private static readonly string[] VictoryThemes = { "Super Attack 01", "Super Attack 02" };
    private readonly Dictionary<string, SoundEffect> _onceMusic = new();
    private TimeSpan _victoryEndsAt = TimeSpan.MinValue;
    private World _stageMusicAfterVictory;

    /// <summary>A short song that plays once (loaded the first time it's needed; null if it's missing)</summary>
    private SoundEffect LoadMusicOnce(string name)
    {
        if (_onceMusic.TryGetValue(name, out var loaded))
            return loaded;
        try
        {
            loaded = _content.Load<SoundEffect>($"Audio/Music/{name}");
        }
        catch (Exception)
        {
            loaded = null;      // a missing song file shouldn't stop the game
        }
        _onceMusic[name] = loaded;
        return loaded;
    }

    /// <summary>One of the victory themes, in place of the boss song (the stage's song comes back after it)</summary>
    private void PlayVictoryTheme()
    {
        if (LoadMusicOnce(VictoryThemes[_random.Next(VictoryThemes.Length)]) is not SoundEffect theme)
        {
            PlayNewBest();
            return;
        }
        Audio.MusicPlayer.Play(theme, TimeSpan.FromSeconds(0.1), loop: false);
        _victoryEndsAt = Audio.Now + theme.Duration;
    }

    public void PlayNewBest()
    {
        // turn the run music down so the jingle stands out, then back up once it's done
        if (_newBest.Play())
        {
            Audio.MusicPlayer.Duck(0.25f, TimeSpan.FromSeconds(0.15));
            _unduckIn = _newBestLength;
        }
    }

    /// <summary>
    /// The jump sound, for jumps outside the game (e.g. Spider-Man leaping into place on the main menu)
    /// </summary>
    public void PlayJump() => _jump.Play();

    /// <summary>
    /// Cross-fades into a random run song. Never picks the same one as last run so it doesn't get
    /// repetitive. Plays the intro first, then loops without the intro.
    /// </summary>
    public void PlayGameMusic() => PlayGameMusic(null);

    private void PlayGameMusic(TimeSpan? fade)
    {
        int next;
        if (_lastRunTrack < 0)
            next = _random.Next(RunMusic.Length);
        else
        {
            next = _random.Next(RunMusic.Length - 1);
            if (next >= _lastRunTrack)
                next++;
        }

        _lastRunTrack = next;
        Audio.MusicPlayer.Play(RunMusic[next], fade);
    }

    /// <summary>
    /// Plays the sound (if any) for something that happened in the game
    /// </summary>
    /// <param name="gameEvent">What happened</param>
    /// <param name="world">The world it happened in, e.g. to find where a sound comes from</param>
    public void OnGameEvent(GameEvent gameEvent, World world)
    {
        _world = world;     // the swing sounds watch this world's runner every frame

        switch (gameEvent)
        {
            case StageChanged changed:
                PlayStageMusic(changed.To, world);
                break;
            case BossSighted or BossFightStarted or BossFightEnded or BossHit or BossBlocked or BossPhaseChanged
                or BossWallRaised or BossWallBroken or BossDefeated or BossAttacked or MissileLaunchBeat
                or BossFinisherStarted or BossFinisherHit or BossUnmasked:
                PlayBossEvent(gameEvent, world);
                break;
            case TrainIncoming:
                // (no arrival sound: its rising wail was more siren than train. The horn's enough)
                break;
            case PlayerJoined joined:
                var avatar = world.FindPlayer(joined.Player);
                _playerJoined.Play(pan: avatar != null ? PanFor(avatar.Position) : 0f);
                break;
            case PlayerLeft:
                _playerLeft.Play();
                break;
            case RunnerJumped:
                _jump.Play();
                break;
            case WebAttached:
                _webShoot.Play();
                break;
            case EssenceCollected collected:
                PlayEssence(collected);
                break;
            case SpiderSenseTriggered:
                PlaySpiderSense();
                break;
            case BulletFired fired:
                _gunshot.Play(pan: PanFor(world, fired.X));
                break;
            case EnemyDefeated defeated:
                // a shooter, a broken shield, or a big combo gets the heavy punch
                PlayPunch(heavy: defeated.WasShooter || defeated.ShieldBroken || defeated.Combo >= 3,
                    pan: PanFor(world, defeated.X));
                if (defeated.ShieldBroken)
                    _pylonSlam.Play(volume: 0.6f, pitch: 0.35f, pan: PanFor(world, defeated.X));
                break;
            case AttackBlocked blocked:
                // a dull clang off the riot shield
                _pylonSlam.Play(volume: 0.5f, pitch: 0.6f, pan: PanFor(world, blocked.X));
                _punchLight.Play(volume: 0.5f, pitch: -0.3f, pan: PanFor(world, blocked.X));
                break;
            case EnemyExploded exploded:
                _essenceBurst.Play(pan: PanFor(world, exploded.X));
                break;
            case PumpkinExploded blast:
                _pumpkinBlast.Play(pan: PanFor(world, blast.X));
                break;
            case PylonLanded landed:
                _pylonSlam.Play(pan: PanFor(world, landed.X));
                break;
            case NearMiss:
                _closeCall.Play();
                break;
            // powerups (reusing sounds the game already has)
            case PowerupCollected collected:
                _essenceBurst.Play(volume: 1f, pitch: 0.3f, pan: PanFor(world, collected.X));
                _zipWhoosh.Play(volume: 0.5f, pitch: 0.4f);
                break;
            case ShieldBroken broken:
                _pylonSlam.Play(volume: 0.7f, pitch: 0.5f, pan: PanFor(world, broken.X));
                _punchLight.Play(volume: 0.6f, pitch: 0.3f, pan: PanFor(world, broken.X));
                break;
            case FistsSmashed smashed when smashed.Kind != SmashKind.Pumpkin:     // (a bomb has its own blast)
                PlayPunch(heavy: true, pan: PanFor(world, smashed.X));
                if (smashed.Kind is SmashKind.Pylon or SmashKind.AerialPylon)
                    _pylonSlam.Play(volume: 0.5f, pitch: 0.4f, pan: PanFor(world, smashed.X));
                break;
            case WebShotFired fired:
                // full volume, same as a swing's web (it used to be quiet and pitched up, and got lost)
                _webShoot.Play(volume: 1f, pitch: 0.1f, pan: PanFor(world, fired.X));
                break;
            case WebShotHit hit:
                _gooSplat.Play(volume: 0.55f, pitch: 0.2f, pan: PanFor(world, hit.X));
                break;
            case CutsceneBeatReached beat:
                PlayCutsceneBeat(beat);
                break;
            case BossStrikeFired strike:
                switch (strike.Kind)
                {
                    case BossStrikeKind.MechLaser:
                        // the spider mech's giant laser
                        _gunshot.Play(volume: 1f, pitch: -0.6f);
                        _pumpkinBlast.Play(volume: 0.4f, pitch: 0.3f);
                        break;
                    case BossStrikeKind.Spark:
                        _zap.Play(volume: 0.6f, pitch: 0.2f);
                        break;
                    case BossStrikeKind.WebLine:
                        _webShoot.Play(volume: 0.7f);
                        break;
                    case BossStrikeKind.Shockwave:
                        _pylonSlam.Play(volume: 0.5f, pitch: -0.4f);
                        break;
                    default:      // tentacles, sand fists, punches
                        _zipWhoosh.Play(volume: 0.5f, pitch: -0.1f);
                        break;
                }
                break;
            case RunnerAttacked:
                // a whoosh on every swing of his fists (a hit adds its own punch on top)
                _zipWhoosh.Play(volume: 0.45f, pitch: 0.3f);
                break;
            case BeamFired:
                _gunshot.Play(volume: 1f, pitch: -0.45f);
                _pumpkinBlast.Play(volume: 0.35f, pitch: 0.4f);
                break;
            case RunEnded:
                _deathHit.Play();
                if (_random.NextDouble() < ScreamChance)
                    _deathScream.Play();
                break;
        }
    }

    /// <summary>
    /// Plays the essence pickup, a semitone higher for each orb grabbed in a row from the same
    /// pack. A new pack, or a pause between pickups, starts back at the normal pitch.
    /// </summary>
    private void PlayEssence(EssenceCollected collected)
    {
        TimeSpan now = Audio.Now;
        if (collected.Pack == EssenceField.PayoutPack)
        {
            // a reward counting in: quick, quiet ticks climbing in pitch, like coins being counted
            // (not one big pop)
            if (now - _lastPayoutTick < PayoutTickGap)
                return;
            _payoutTicks = now - _lastPayoutTick > TimeSpan.FromSeconds(0.4) ? 0 : _payoutTicks + 1;
            _lastPayoutTick = now;
            _essence.Play(volume: 0.4f, pitch: MathF.Min(_payoutTicks / 40f, EssenceMaxPitch));
            return;
        }
        bool continuesStreak = collected.Pack == _essencePack
            && _essenceStreak > 0
            && now - _lastEssenceTime <= EssenceStreakWindow;

        _essenceStreak = continuesStreak ? _essenceStreak + 1 : 1;
        _essencePack = collected.Pack;
        _lastEssenceTime = now;

        float pitch = MathF.Min((_essenceStreak - 1) * EssencePitchStep, EssenceMaxPitch);
        _essence.Play(pitch: pitch);
    }

    /// <summary>
    /// The spider sense tingle, unless one just played
    /// </summary>
    private void PlaySpiderSense()
    {
        TimeSpan now = Audio.Now;
        if (now - _lastSpiderSense < SpiderSenseGap)
            return;
        _lastSpiderSense = now;
        _spiderSense.Play();
    }

    /// <summary>The sounds of a stage-change cutscene (see <see cref="Cutscene.BeatsOf"/>)</summary>
    private void PlayCutsceneBeat(CutsceneBeatReached beat)
    {
        switch (beat.Beat)
        {
            case CutsceneBeat.Webs:
                _webShoot.Play();
                _webShoot.Play(pitch: 0.12f);       // two webs
                break;
            case CutsceneBeat.Tension:
                _zipTension.Play(pitch: 0.1f);
                break;
            case CutsceneBeat.Launch:
                _zipWhoosh.Play();
                break;
            case CutsceneBeat.Impact:
                _punchHeavy.Play();
                _pumpkinBlast.Play(volume: 0.7f, pitch: -0.2f);
                break;
            case CutsceneBeat.PortalOpen:
                _gunshot.Play(volume: 0.7f, pitch: -0.7f);
                break;
            case CutsceneBeat.Land:
                _jump.Play(pitch: -0.2f);
                break;
            case CutsceneBeat.Grab:
                _gooSplat.Play(pitch: -0.3f);
                break;
        }
    }

    /// <summary>
    /// Pans a sound toward where something is on screen (from its track x)
    /// </summary>
    private static float PanFor(World world, double trackX)
        => PanFor(new Vector2((float)(trackX - world.Track.ScrollX), 0));

    /// <summary>
    /// Plays a punch landing. Once combat raises its own events (e.g. an AttackHit or PlayerHit
    /// record in GameEvents.cs), add cases for them in <see cref="OnGameEvent"/> that call this.
    /// </summary>
    /// <param name="heavy">A heavy hit (getting hit, a finisher) rather than a light one</param>
    /// <param name="pan">Where the hit is, from -1 (left) to 1 (right)</param>
    public void PlayPunch(bool heavy, float pan = 0f)
        => (heavy ? _punchHeavy : _punchLight).Play(pan: pan);

    /// <summary>
    /// Applies the settings to the audio buses, and updates the audio. Call once per frame.
    /// </summary>
    public void Update(GameTime gameTime)
    {
        Audio.Master.Muted = !_settings.SoundEnabled;
        Audio.Music.Volume = _settings.MusicVolume / (float)GameSettings.MaxVolume;
        Audio.Effects.Volume = _settings.EffectsVolume / (float)GameSettings.MaxVolume;
        Audio.Ui.Volume = Audio.Effects.Volume;

        if (_unduckIn > TimeSpan.Zero)
        {
            _unduckIn -= gameTime.ElapsedGameTime;
            if (_unduckIn <= TimeSpan.Zero)
                Audio.MusicPlayer.Unduck(TimeSpan.FromSeconds(1));
        }

        // the victory theme's about done: the stage's song fades back in under its last moment
        if (_stageMusicAfterVictory is World world && Audio.Now >= _victoryEndsAt - TimeSpan.FromSeconds(0.3))
        {
            _stageMusicAfterVictory = null;
            PlayStageMusic(world.Stages.Current.Stage, world);
        }

        Audio.Update(gameTime.ElapsedGameTime);
        UpdateSwingSounds((float)gameTime.ElapsedGameTime.TotalSeconds);
        UpdateTrainHorn((float)gameTime.ElapsedGameTime.TotalSeconds);
    }

    // ---- train horn ----

    /// <summary>How far ahead of him (world units) a train's horn starts to be heard</summary>
    private const float HornHearDistance = 1500f;

    /// <summary>Loudest the horn gets (it's a loud file), and how quick it fades once the train's gone by</summary>
    private const float HornVolume = 1f;
    private const float HornFadeOutSeconds = 1.1f;

    /// <summary>
    /// The horn follows the train coming down the tracks: quiet far off, louder and louder as it
    /// gets to him, loudest as the engine goes by, dropping a little in pitch once it's past (like
    /// a real one going by), then fading out after the last car passes
    /// </summary>
    private void UpdateTrainHorn(float dt)
    {
        var bus = Audio.Effects;
        if (bus.IsPaused)
        {
            Pause(_horn);
            return;
        }
        Resume(_horn);

        // the nearest train that hasn't gone all the way past him yet
        float target = 0f, pitch = 0f;
        int trainId = _hornTrain;
        if (_world?.Hazards is HazardField hazards && _world.Runner.State != RunnerState.Dead)
        {
            double him = _world.Track.RunnerTrackX;
            Train nearest = null;
            foreach (var train in hazards.Trains)
            {
                if (train.X + train.Length > him && (nearest == null || train.X < nearest.X))
                    nearest = train;
            }
            if (nearest != null)
            {
                trainId = nearest.Id;
                double ahead = nearest.X - him;
                if (ahead > 0)
                {
                    // coming: from nothing at the edge of hearing up to full as it reaches him
                    float closeness = Math.Clamp(1f - (float)(ahead / HornHearDistance), 0f, 1f);
                    target = MathF.Sqrt(closeness);      // loud early: you hear it coming
                }
                else
                {
                    // going by: full, easing down a bit toward the last car, pitch dropping
                    float through = Math.Clamp((float)(-ahead / nearest.Length), 0f, 1f);
                    target = 1f - 0.15f * through;
                    pitch = 0f;     // (no Doppler drop: it bent the horn into a "weeeooo")
                }
            }
        }

        // a new train: start its horn fresh
        if (trainId != _hornTrain && target > 0f)
        {
            _horn?.Dispose();
            _horn = null;
            _hornTrain = trainId;
        }
        if (target > 0f && _horn == null)
        {
            _horn = _hornSound.CreateInstance();
            _horn.Volume = 0f;
            _horn.Play();
            _hornLevel = 0f;
        }

        // rise straight to where it should be; fall off smoothly once it's past
        _hornLevel = target >= _hornLevel ? target : MathF.Max(target, _hornLevel - dt / HornFadeOutSeconds);
        if (_horn == null)
            return;
        if (_hornLevel <= 0f || _horn.State == SoundState.Stopped)
        {
            _horn.Dispose();
            _horn = null;
            _hornLevel = 0f;
            return;
        }
        _horn.Volume = Math.Clamp(_hornLevel * HornVolume * bus.EffectiveVolume, 0f, 1f);
        _horn.Pitch = pitch;
    }


    /// <summary>
    /// Stops every gameplay sound right away, including the swing sounds (which aren't on the
    /// Effects bus's list, so Effects.StopAll() alone would miss them). Call when leaving the game.
    /// </summary>
    public void StopEffects()
    {
        Audio.Effects.StopAll();
        _world = null;
        _stageMusicAfterVictory = null;
        _webConnected = false;
        _whoosh?.Dispose();
        _whoosh = null;
        _tension?.Dispose();
        _tension = null;
        _tensionLevel = 0f;
        _horn?.Dispose();
        _horn = null;
        _hornLevel = 0f;
        _hornTrain = -1;
    }

    /// <summary>
    /// Runs the swing whoosh and the web tension from what the runner is actually doing:
    /// <list type="bullet">
    /// <item>both start when the web connects (it has flown out to its anchor)</item>
    /// <item>the tension loops only while the web is attached, with a pitch that rises over the swing</item>
    /// <item>the whoosh's volume grows with how long he's been swinging and how fast he's going, then
    /// stays at that level for its tail after he lets go</item>
    /// </list>
    /// </summary>
    private void UpdateSwingSounds(float dt)
    {
        var bus = Audio.Effects;
        if (bus.IsPaused)
        {
            Pause(_whoosh);
            Pause(_tension);
            return;
        }
        Resume(_whoosh);
        Resume(_tension);

        var runner = _world?.Runner;
        bool connected = runner != null && runner.State == RunnerState.Swinging
            && runner.SwingSeconds >= WebFlySeconds;
        if (connected && !_webConnected)
            StartWhoosh();
        _webConnected = connected;

        // 0 at a slow swing, 1 at a fast one
        float speed = 0f;
        if (runner != null)
        {
            float vx = _world.Track.Speed, vy = runner.VelocityY;
            speed = Math.Clamp((MathF.Sqrt(vx * vx + vy * vy) - SlowSwingSpeed) / (FastSwingSpeed - SlowSwingSpeed), 0f, 1f);
        }
        float swingTime = connected ? runner.SwingSeconds - WebFlySeconds : 0f;

        // whoosh
        if (_whoosh != null && _whoosh.State == SoundState.Stopped)
        {
            _whoosh.Dispose();
            _whoosh = null;
        }
        if (_whoosh != null)
        {
            if (connected)
            {
                float earned = Math.Clamp(swingTime / WhooshRampSeconds, 0f, 1f);
                _whooshLevel = earned * (0.15f + 0.85f * speed);
                _whoosh.Pitch = Math.Clamp(-0.08f + 0.2f * speed + _whooshPitch, -1f, 1f);
            }
            _whoosh.Volume = Math.Clamp(_whooshLevel * WhooshVolume * bus.EffectiveVolume, 0f, 1f);
        }

        // tension
        float step = dt / (connected ? TensionFadeIn : TensionFadeOut);
        _tensionLevel = Math.Clamp(_tensionLevel + (connected ? step : -step), 0f, 1f);
        if (_tensionLevel > 0f && _tension == null)
        {
            _tension = _tensionSounds[PickOther(_tensionSounds.Length, ref _lastTension)].CreateInstance();
            _tension.IsLooped = true;
            _tension.Volume = 0f;
            _tension.Play();
        }
        if (_tension != null)
        {
            if (_tensionLevel <= 0f)
            {
                _tension.Dispose();
                _tension = null;
            }
            else
            {
                if (connected)
                    _tension.Pitch = Math.Clamp(-0.1f + 0.25f * swingTime, -0.1f, 0.2f);
                _tension.Volume = Math.Clamp(_tensionLevel * TensionVolume * bus.EffectiveVolume, 0f, 1f);
            }
        }
    }

    /// <summary>
    /// Starts a whoosh (a different one from last time), silent until the swing earns it
    /// </summary>
    private void StartWhoosh()
    {
        _whoosh?.Dispose();
        _whoosh = _whooshSounds[PickOther(_whooshSounds.Length, ref _lastWhoosh)].CreateInstance();
        _whooshLevel = 0f;
        _whooshPitch = (float)(_random.NextDouble() * 0.12 - 0.06);
        _whoosh.Volume = 0f;
        _whoosh.Play();
    }

    /// <summary>
    /// Picks a random index from 0 to count - 1 that isn't the one picked last time, and remembers it
    /// </summary>
    private int PickOther(int count, ref int last)
    {
        if (count <= 1)
            return last = 0;
        int pick = last < 0 ? _random.Next(count) : _random.Next(count - 1);
        if (last >= 0 && pick >= last)
            pick++;
        return last = pick;
    }

    private static void Pause(SoundEffectInstance instance)
    {
        if (instance?.State == SoundState.Playing)
            instance.Pause();
    }

    private static void Resume(SoundEffectInstance instance)
    {
        if (instance?.State == SoundState.Paused)
            instance.Resume();
    }

    /// <summary>
    /// Pans a sound toward the side of the world it comes from (gently: hard left or right
    /// sounds odd on headphones)
    /// </summary>
    private static float PanFor(Vector2 position)
        => 0.6f * Math.Clamp(position.X / World.Width * 2f - 1f, -1f, 1f);
}
