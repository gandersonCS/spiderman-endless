using System;
namespace SpiderManEndless.Simulation;

/// <summary>
/// A stage change, played like the intro: the HUD goes away, the player can't steer (they can
/// still pause), and Spider-Man takes himself to the next stage. How it looks (a web zip, a portal,
/// smashing through a wall) is up to the view (see <see cref="Kind"/>); the simulation keeps him
/// running safely on flat ground the whole time, with nothing around to hit him.
/// </summary>
/// <remarks>
/// It's timed so the stage boundary comes at <see cref="SwitchSeconds"/>: the track is set to
/// cruising speed when it starts, and it starts that far ahead of the boundary. The view hides the
/// change of scenery at that moment (he's off screen, or there's a flash).
/// </remarks>
public sealed class Cutscene
{
    public Cutscene(StageId from, StageId to, TransitionKind kind)
    {
        From = from;
        To = to;
        Kind = kind;
        (Duration, SwitchSeconds) = TimingOf(kind);
    }

    public StageId From { get; }
    public StageId To { get; }
    public TransitionKind Kind { get; }

    /// <summary>How long it's been playing</summary>
    public float Seconds { get; internal set; }

    /// <summary>How long it plays</summary>
    public float Duration { get; }

    /// <summary>When the scenery changes over (the stage boundary)</summary>
    public float SwitchSeconds { get; }

    /// <summary>0 to 1 through the whole cutscene</summary>
    public float Progress => Seconds / Duration;

    /// <summary>True once it's past the change of scenery</summary>
    public bool Switched => Seconds >= SwitchSeconds;

    /// <summary>The moments in it that make a sound (in order), for the audio</summary>
    public (float Seconds, CutsceneBeat Beat)[] Beats => HasTentacles
        ? BeatsOf(Kind, Duration, SwitchSeconds)
        : Array.FindAll(BeatsOf(Kind, Duration, SwitchSeconds), b => b.Beat != CutsceneBeat.Grab);

    /// <summary>
    /// Whether something reaches out of the portal and drags him in (into VenomWorld, or Nueva
    /// York) instead of him jumping in himself
    /// </summary>
    public bool HasTentacles => Kind == TransitionKind.Portal && To is StageId.VenomWorld or StageId.Future;

    public static (float Seconds, CutsceneBeat Beat)[] BeatsOf(TransitionKind kind, float duration, float switchAt)
        => kind switch
        {
            TransitionKind.Portal => new[]
            {
                (0.05f, CutsceneBeat.PortalOpen), (0.95f, CutsceneBeat.Grab), (1.15f, CutsceneBeat.Launch),
                (switchAt, CutsceneBeat.Switch), (switchAt + 0.25f, CutsceneBeat.PortalOpen),
                (duration - 0.45f, CutsceneBeat.Land),
            },
            TransitionKind.BreakWall => new[]
            {
                (0.55f, CutsceneBeat.Launch), (0.8f, CutsceneBeat.Impact), (switchAt, CutsceneBeat.Switch),
                (duration - 0.35f, CutsceneBeat.Land),
            },
            TransitionKind.ZipIntoBuilding => new[]
            {
                (0.12f, CutsceneBeat.Webs), (0.85f, CutsceneBeat.Launch), (1.32f, CutsceneBeat.Impact),
                (switchAt, CutsceneBeat.Switch), (duration - 0.35f, CutsceneBeat.Land),
            },
            TransitionKind.TileBlend => new[] { (switchAt, CutsceneBeat.Switch) },
            TransitionKind.BreakIn => new[]
            {
                (0.12f, CutsceneBeat.Webs), (0.3f, CutsceneBeat.Tension), (0.85f, CutsceneBeat.Launch),
                (BreakInImpactSeconds, CutsceneBeat.Impact), (switchAt, CutsceneBeat.Switch), (duration - 0.35f, CutsceneBeat.Land),
            },
            TransitionKind.SkyDive => new[]
            {
                (0.05f, CutsceneBeat.Launch), (switchAt, CutsceneBeat.Switch), (duration - 0.35f, CutsceneBeat.Land),
            },
            _ => new[]
            {
                (0.12f, CutsceneBeat.Webs), (0.3f, CutsceneBeat.Tension), (0.85f, CutsceneBeat.Launch),
                (switchAt, CutsceneBeat.Switch), (duration - 0.4f, CutsceneBeat.Land),
            },
        };

    /// <summary>When he hits the wall, breaking into the base under the bay</summary>
    public const float BreakInImpactSeconds = 1.18f;

    /// <summary>How long each kind plays, and when its scenery changes</summary>
    public static (float Duration, float SwitchSeconds) TimingOf(TransitionKind kind) => kind switch
    {
        TransitionKind.Portal => (3.2f, 1.6f),
        TransitionKind.BreakWall => (3.0f, 1.05f),
        TransitionKind.TileBlend => (2.4f, 1.2f),
        TransitionKind.BreakIn => (3.2f, 1.55f),
        TransitionKind.SkyDive => (3.4f, 1.9f),
        TransitionKind.ZipAcross or TransitionKind.ZipIntoBuilding => (3.0f, 1.5f),
        _ => (2.7f, 1.35f),
    };
}

/// <summary>A moment in a cutscene that makes a sound</summary>
public enum CutsceneBeat
{
    /// <summary>Two webs shot out</summary>
    Webs,
    /// <summary>Pulling back on them like a slingshot</summary>
    Tension,
    /// <summary>Let go: flung off (or leaping into the portal, or lunging at the wall)</summary>
    Launch,
    /// <summary>The scenery changes over</summary>
    Switch,
    /// <summary>Lands in the new stage</summary>
    Land,
    /// <summary>A portal opens (or he comes out of one)</summary>
    PortalOpen,
    /// <summary>Smashes through the wall (or a window)</summary>
    Impact,
    /// <summary>Tentacles out of the portal grab him</summary>
    Grab,
}
