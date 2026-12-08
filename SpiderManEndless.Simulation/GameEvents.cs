using CIS580.Simulation;

namespace SpiderManEndless.Simulation;

/// <summary>
/// Base type for the events the simulation raises for the rest of the game to react to
/// (e.g. by playing a sound). Add your own events by deriving from this record.
/// </summary>
/// <param name="Tick">The tick on which the event happened</param>
public abstract record GameEvent(long Tick);

/// <summary>
/// A player joined the game
/// </summary>
public sealed record PlayerJoined(long Tick, PlayerId Player) : GameEvent(Tick);

/// <summary>
/// A player left the game
/// </summary>
public sealed record PlayerLeft(long Tick, PlayerId Player) : GameEvent(Tick);

/// <summary>
/// Fired when Spider-Man jumps
/// </summary>
public sealed record RunnerJumped(long Tick) : GameEvent(Tick);

/// <summary>
/// Fired when he lands on a roof
/// </summary>
/// <param name="FallSpeed">Fall speed when he hit (units/sec), used to make hard landings feel heavier</param>
public sealed record RunnerLanded(long Tick, float FallSpeed) : GameEvent(Tick);

/// <summary>
/// Fired when his web sticks
/// </summary>
public sealed record WebAttached(long Tick) : GameEvent(Tick);

/// <summary>
/// Fired when he lets go of the web
/// </summary>
public sealed record WebReleased(long Tick) : GameEvent(Tick);

/// <summary>
/// Fired when he starts an attack (doesn't mean it hit anything)
/// </summary>
/// <param name="Kind">Which attack - they all do the same damage, they just look different</param>
public sealed record RunnerAttacked(long Tick, AttackKind Kind) : GameEvent(Tick);

/// <summary>
/// How the run ended
/// </summary>
public enum RunEndReason
{
    /// <summary>Fell down a gap</summary>
    Fell,
    /// <summary>Ran or swung into the side of a building</summary>
    HitWall,
    /// <summary>A task force soldier's bullet got him</summary>
    Shot,
    /// <summary>A falling pylon landed on him</summary>
    Crushed,
    /// <summary>Ran into a pylon on a roof</summary>
    HitPylon,
    /// <summary>A pumpkin bomb blew up on (or next to) him</summary>
    Blasted,
    /// <summary>Ran into a task force soldier without attacking</summary>
    Tackled,
    /// <summary>Hit by a subway train</summary>
    HitTrain,
    /// <summary>Ran into an Oscorp guard's punch</summary>
    Punched,
    /// <summary>Caught in a lightning beam (the Grid), or Electro's live floor</summary>
    Zapped,
    /// <summary>A boss got him (his body, a punch, a tentacle, something he threw)</summary>
    Boss,
}

/// <summary>
/// Run's over. The game saves the distance when it sees this, along with the essence collected
/// (<see cref="EssenceField.CollectedThisRun"/>).
/// </summary>
public sealed record RunEnded(long Tick, double DistanceMeters, RunEndReason Reason) : GameEvent(Tick);

/// <summary>
/// The player continued after dying and picked the run back up. The game takes <paramref name="Cost"/>
/// out of the player's total Spider-Essence when it sees this.
/// </summary>
/// <param name="ContinuesUsed">How many continues this run has used, including this one</param>
/// <param name="Cost">Spider-Essence this continue costs</param>
/// <param name="DistanceMeters">Distance when he died (it carries on from here)</param>
public sealed record RunContinued(long Tick, int ContinuesUsed, int Cost, double DistanceMeters) : GameEvent(Tick);

/// <summary>
/// Fired when he grabs a Spider-Essence orb
/// </summary>
/// <param name="X">Orb's x along the track</param>
/// <param name="Y">Orb's y from the top of the screen</param>
/// <param name="CollectedThisRun">Total collected this run, including this one</param>
/// <param name="Pack">Which pack the orb came from (see <see cref="EssenceOrb.Pack"/>), so audio can tell a
/// streak through one pack from a new pack</param>
public sealed record EssenceCollected(long Tick, double X, float Y, int CollectedThisRun, int Pack) : GameEvent(Tick);

/// <summary>
/// Something dangerous just started coming at him: a soldier started aiming, a pylon or pumpkin
/// bomb started falling, or a bomb was thrown in from the side. The spider sense shows over his
/// head while any threat is active (see <see cref="HazardField.SpiderSenseActive"/>); this event is
/// for the tingle sound.
/// </summary>
public sealed record SpiderSenseTriggered(long Tick, ThreatKind Kind) : GameEvent(Tick);

/// <summary>A soldier fired a bullet from (X, Y) in track space</summary>
public sealed record BulletFired(long Tick, double X, float Y) : GameEvent(Tick);

/// <summary>
/// He hit a soldier (punch sound, screen shake, hit-stop). The soldier flies off and bursts into
/// essence a moment later (<see cref="EnemyExploded"/>).
/// </summary>
/// <param name="X">Soldier's track x</param>
/// <param name="Y">Middle of the soldier's body</param>
/// <param name="Combo">Soldiers beaten in a row, including this one</param>
/// <param name="Multiplier">What the combo multiplies this soldier's essence by</param>
/// <param name="ShieldBroken">True if he was a shielded soldier (a dive kick or swing kick broke through)</param>
public sealed record EnemyDefeated(long Tick, double X, float Y, EnemyKind Kind, bool WasShooter, int Combo, int Multiplier,
    bool ShieldBroken = false)
    : GameEvent(Tick);

/// <summary>
/// His attack hit the front of a riot shield and bounced off (a jab or upward kick can't get
/// through: dive kick over it or swing kick it). The view flashes the shield, the audio clangs
/// </summary>
/// <param name="X">Track x of the front of the shield</param>
/// <param name="Y">Middle of the shield</param>
public sealed record AttackBlocked(long Tick, double X, float Y) : GameEvent(Tick);

/// <summary>A beaten soldier burst into <paramref name="Essence"/> Spider-Essence, which flies to Spider-Man</summary>
public sealed record EnemyExploded(long Tick, double X, float Y, int Essence) : GameEvent(Tick);

/// <summary>A falling pylon hit the roof at (X, Y) (its bottom center)</summary>
/// <param name="Shattered">True if it broke apart on landing (the subway's stalactites)</param>
public sealed record PylonLanded(long Tick, double X, float Y, bool Shattered = false) : GameEvent(Tick);

/// <summary>A pumpkin bomb went off at (X, Y)</summary>
public sealed record PumpkinExploded(long Tick, double X, float Y) : GameEvent(Tick);

/// <summary>
/// A close call: a spider-sense threat went by without hitting him. Worth a little essence.
/// (X, Y) is above his head, where the view shows the popup.
/// </summary>
public sealed record NearMiss(long Tick, double X, float Y, int Essence) : GameEvent(Tick);

/// <summary>What the task force is set up to deal with, from how he's been playing</summary>
public enum TaskForceFocus
{
    /// <summary>The start of a run: a bit of everything</summary>
    Mixed,
    /// <summary>He's been swinging a lot: more flyers and pumpkin bombs, at the height he swings</summary>
    Air,
    /// <summary>He's been on the roofs: more rooftop soldiers and pylons</summary>
    Ground,
}

/// <summary>
/// The task force switched focus to match how he's playing, or (if <paramref name="Level"/> is
/// above 1) is doubling down because he's still playing the same way. The view shows a callout
/// </summary>
public sealed record TaskForceAdapted(long Tick, TaskForceFocus Focus, int Level = 1) : GameEvent(Tick);

/// <summary>The Daily Bugle boards that teach the game</summary>
public enum NewsBoard
{
    /// <summary>The controls: jump, hold for higher, press again in the air to swing. At the very start</summary>
    Controls,
    /// <summary>Trust your spider sense. Early in the run, before anything dangerous shows up</summary>
    SpiderSense,
    /// <summary>Attack soldiers to take them down, dodge their shots. Right before the first normal soldier</summary>
    Soldiers,
}

/// <summary>Time to put up a Daily Bugle board (the view decides where and how it's drawn)</summary>
public sealed record NewsBoardRaised(long Tick, NewsBoard Board) : GameEvent(Tick);

/// <summary>A pumpkin bomb finished its warning and launched along its line</summary>
public sealed record PumpkinLaunched(long Tick, double X, float Y) : GameEvent(Tick);

/// <summary>
/// He crossed into a new stage. The view fades the backdrop and tiles across and shows the title
/// card; the audio switches songs
/// </summary>
/// <param name="From">The stage he just left</param>
/// <param name="To">The stage he's in now</param>
/// <param name="Number">How many stages into the run this is (1 = the first change)</param>
/// <param name="StartMeters">Where the new stage starts</param>
public sealed record StageChanged(long Tick, StageId From, StageId To, int Number, double StartMeters) : GameEvent(Tick);

/// <summary>A stage-change cutscene started (see <see cref="Cutscene"/>)</summary>
public sealed record CutsceneStarted(long Tick, StageId From, StageId To, TransitionKind Kind) : GameEvent(Tick);

/// <summary>A moment in a cutscene that makes a sound</summary>
public sealed record CutsceneBeatReached(long Tick, TransitionKind Kind, CutsceneBeat Beat) : GameEvent(Tick);

/// <summary>A cutscene ended: the player has control again</summary>
public sealed record CutsceneEnded(long Tick) : GameEvent(Tick);

/// <summary>A Grid lightning beam fired across the screen</summary>
public sealed record BeamFired(long Tick, float Y) : GameEvent(Tick);

/// <summary>A train showed up down the track (for the horn)</summary>
public sealed record TrainIncoming(long Tick, double X) : GameEvent(Tick);

// ---- bosses (see BossFight) ----

/// <summary>A boss was seen in the background: he's waiting in the stage coming up</summary>
public sealed record BossSighted(long Tick, BossId Boss) : GameEvent(Tick);

/// <summary>A boss fight started (the boss is coming in). The HUD shows his health bar</summary>
/// <param name="MaxHits">His health, in hits</param>
/// <param name="Phases">How many phases his fight has</param>
public sealed record BossFightStarted(long Tick, BossId Boss, int MaxHits, int Phases) : GameEvent(Tick);

/// <summary>He hit the boss</summary>
/// <param name="HitsLeft">The boss's health left, in hits</param>
public sealed record BossHit(long Tick, BossId Boss, int HitsLeft, double X, float Y) : GameEvent(Tick);

/// <summary>His attack bounced off the boss (Rhino armored up, or from the front)</summary>
public sealed record BossBlocked(long Tick, BossId Boss, double X, float Y) : GameEvent(Tick);

/// <summary>The boss moved on to his next phase</summary>
public sealed record BossPhaseChanged(long Tick, BossId Boss, int Phase) : GameEvent(Tick);

/// <summary>A boss started an attack (for its sound)</summary>
public sealed record BossAttacked(long Tick, BossId Boss, BossMove Move, double X, float Y) : GameEvent(Tick);

/// <summary>One of a boss's strikes (a tentacle, a spark, the mech's laser...) is done warning and lashes out</summary>
public sealed record BossStrikeFired(long Tick, BossStrikeKind Kind, float Y) : GameEvent(Tick);

/// <summary>A sand or symbiote wall went up in front of him (punch through it)</summary>
public sealed record BossWallRaised(long Tick, double X) : GameEvent(Tick);

/// <summary>He punched through a sand or symbiote wall</summary>
public sealed record BossWallBroken(long Tick, double X, float Y) : GameEvent(Tick);

/// <summary>
/// The boss is beaten. He burst into <paramref name="Essence"/> Spider-Essence; the game unlocks his
/// codex entry. The fight ends (<see cref="BossFightEnded"/>) a couple of seconds later
/// </summary>
public sealed record BossDefeated(long Tick, BossId Boss, double X, float Y, int Essence) : GameEvent(Tick);

/// <summary>
/// The boss's last hit: he's knocked up into the middle of the screen, stunned, and Spider-Man
/// leaps up to him to finish him off (every press is a hit until time's up)
/// </summary>
public sealed record BossFinisherStarted(long Tick, BossId Boss, double X, float Y) : GameEvent(Tick);

/// <summary>A hit in the finisher</summary>
/// <param name="Hits">Hits landed in the finisher so far, this one included</param>
/// <param name="Combo">The combo, this hit included</param>
public sealed record BossFinisherHit(long Tick, BossId Boss, double X, float Y, int Hits, int Combo) : GameEvent(Tick);

/// <summary>The fight's over (he's gone): the stage goes back to normal</summary>
public sealed record BossFightEnded(long Tick, BossId Boss) : GameEvent(Tick);

/// <summary>
/// The campaign chapter's boss is beaten and gone (right after his <see cref="BossFightEnded"/>):
/// the chapter's won
/// </summary>
/// <param name="Chapter">The chapter's number (see <see cref="Campaign"/>)</param>
public sealed record ChapterCleared(long Tick, int Chapter) : GameEvent(Tick);

/// <summary>
/// The end of the final boss: beaten so hard the dark suit comes apart, and it's Peter Parker
/// kneeling there (at track x, y). The ending plays on, then the credits
/// </summary>
public sealed record BossUnmasked(long Tick, BossId Boss, double X, float Y) : GameEvent(Tick);

/// <summary>A moment in Doc Ock's missile launch (for the sound)</summary>
public enum LaunchBeat
{
    /// <summary>One beep of the launch alarm</summary>
    Alarm,
    /// <summary>The missile's engines light and it lifts off</summary>
    Liftoff,
    /// <summary>Spider-Man shoots a web up after it</summary>
    WebZip,
    /// <summary>Doc Ock lands on the missile, up in the sky</summary>
    Touchdown,
}

/// <summary>A moment in Doc Ock's missile launch</summary>
public sealed record MissileLaunchBeat(long Tick, LaunchBeat Beat) : GameEvent(Tick);
