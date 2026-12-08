using System;
using System.Collections.Generic;

namespace SpiderManEndless.Simulation;

/// <summary>The Sinister Six, plus the secret final boss</summary>
public enum BossId
{
    GreenGoblin,
    Rhino,
    Sandman,
    Electro,
    Venom,
    DocOck,
    /// <summary>
    /// The Peter Parker from another universe who hired the rest, in his dark suit. He waits in
    /// 2099 once all of the Sinister Six have been beaten (see <see cref="StageDirector.ConfigureFinalBoss"/>)
    /// </summary>
    FinalBoss,
}

/// <summary>Who a boss is and how his fight works (see <see cref="BossFight"/> for the fight itself)</summary>
/// <param name="Id">Which boss</param>
/// <param name="Name">What the health bar says</param>
/// <param name="Stage">The stage he shows up in (each stage has its own)</param>
/// <param name="Phases">How many phases his fight has: he moves on to the next as his health drops</param>
/// <param name="Flies">True if he fights from the air (beat him like a flyer: kick him), false if he's on the ground</param>
/// <param name="HalfWidth">Half the width of his hurt box</param>
/// <param name="Height">Height of his hurt box</param>
/// <param name="ArenaGaps">True if the flat arena can have the odd small gap to jump</param>
public sealed record BossInfo(BossId Id, string Name, StageId Stage, int Phases, bool Flies, float HalfWidth, float Height,
    bool ArenaGaps);

/// <summary>
/// The bosses, and the rules every boss fight shares: how likely one is to show up, how much
/// health one has, and when he changes phase
/// </summary>
/// <remarks>
/// <para>
/// Each stage (but 2099) has its own boss. Whenever the run picks the next stage, it rolls to see if
/// that stage's boss is waiting in it (<see cref="StageDirector.NextStageBoss"/>). The chance starts
/// at <see cref="StartChance"/>, goes up by <see cref="ChanceStep"/> every stage he doesn't show up,
/// and goes back to the start when one does. A boss is seen flying (or running) past in the
/// background just before the change into his stage, then fights you in it.
/// </para>
/// <para>
/// Health is counted in hits. A boss has 3 at the start of a run, up to 12 deep into a run (see
/// <see cref="HitsFor"/>); 12 splits evenly into 1, 2 or 3 phases. The final boss has 4 phases, and
/// starts at 4 hits (one a phase), up to 8 (see <see cref="FinalBossHitsFor"/>).
/// </para>
/// </remarks>
public static class Bosses
{
    /// <summary>Chance the first stage after New York has its boss in it</summary>
    public const float StartChance = 0.40f;

    /// <summary>The chance goes up this much for every stage without a boss...</summary>
    public const float ChanceStep = 0.08f;

    /// <summary>...up to this</summary>
    public const float MaxChance = 0.90f;

    /// <summary>The fewest hits a boss takes (the start of a run)</summary>
    public const int MinHits = 3;

    /// <summary>The most hits a boss takes (deep into a run)</summary>
    public const int MaxHits = 12;

    /// <summary>The fewest hits the final boss takes (one for each of his 4 phases)...</summary>
    public const int FinalBossMinHits = 4;

    /// <summary>...and the most, deep into a run</summary>
    public const int FinalBossMaxHits = 8;

    /// <summary>Spider-Essence for beating the final boss (on top of what the mash attack knocks out of him)</summary>
    public const int FinalBossEssence = 10000;

    public static readonly IReadOnlyDictionary<BossId, BossInfo> All = new Dictionary<BossId, BossInfo>
    {
        [BossId.GreenGoblin] = new(BossId.GreenGoblin, "GREEN GOBLIN", StageId.Oscorp, 2, Flies: true, 26, 64, ArenaGaps: true),
        [BossId.Rhino] = new(BossId.Rhino, "RHINO", StageId.NewYork, 1, Flies: false, 40, 112, ArenaGaps: true),
        [BossId.Sandman] = new(BossId.Sandman, "SANDMAN", StageId.Subway, 1, Flies: false, 20, 80, ArenaGaps: true),
        [BossId.Electro] = new(BossId.Electro, "ELECTRO", StageId.Grid, 2, Flies: true, 16, 76, ArenaGaps: false),
        [BossId.Venom] = new(BossId.Venom, "VENOM", StageId.VenomWorld, 3, Flies: true, 22, 112, ArenaGaps: true),
        [BossId.DocOck] = new(BossId.DocOck, "DOCTOR OCTOPUS", StageId.Underwater, 3, Flies: false, 25, 92, ArenaGaps: false),
        [BossId.FinalBoss] = new(BossId.FinalBoss, "SPIDER-MAN", StageId.Future, 4, Flies: true, 16, 76, ArenaGaps: true),
    };

    /// <summary>The bosses that can turn up in a run, in codex order</summary>
    public static readonly BossId[] SinisterSix =
    {
         BossId.Rhino, BossId.Sandman, BossId.GreenGoblin, BossId.Electro, BossId.Venom, BossId.DocOck,
    };

    public static BossInfo InfoFor(BossId id) => All[id];

    /// <summary>The boss whose stage this is, or null</summary>
    public static BossId? ForStage(StageId stage)
    {
        foreach (var info in All.Values)
        {
            if (info.Stage == stage)
                return info.Id;
        }
        return null;
    }

    /// <summary>
    /// A boss's health (in hits) at a difficulty: 3 early in a run, then 6, 9 and 12 as the run's
    /// difficulty climbs. Always a multiple of 3, so it splits evenly between phases
    /// </summary>
    public static int HitsFor(float difficulty)
    {
        if (difficulty < 0.3f)
            return 3;
        if (difficulty < 0.5f)
            return 6;
        if (difficulty < 0.7f)
            return 9;
        return MaxHits;
    }

    /// <summary>
    /// The phase (1 to <paramref name="phases"/>) a boss is in after taking <paramref name="hitsTaken"/>
    /// of his <paramref name="maxHits"/>. A two-phase boss changes for his last third of health (at 3 hits,
    /// that's when he has 1 left); a three-phase boss changes every third (one phase per hit at 3 hits)
    /// </summary>
    public static int PhaseFor(int phases, int maxHits, int hitsTaken)
    {
        if (phases <= 1 || maxHits <= 0)
            return 1;
        hitsTaken = Math.Clamp(hitsTaken, 0, maxHits);
        if (phases == 2)
            return maxHits - hitsTaken <= maxHits / 3 ? 2 : 1;
        return Math.Min(phases, 1 + hitsTaken * phases / maxHits);
    }

    /// <summary>
    /// The final boss's health (in hits) at a difficulty: 4, 8, 12 or 16, so it always splits evenly
    /// into his 4 phases
    /// </summary>
    public static int FinalBossHitsFor(float difficulty) => System.Math.Min(FinalBossMaxHits, HitsFor(difficulty) / 3 * FinalBossMinHits); // at most 2 a phase: 16 was a slog

    /// <summary>The chance after a roll: back to the start if a boss came up, otherwise a step higher</summary>
    public static float NextChance(float chance, bool bossCame)
        => bossCame ? StartChance : MathF.Min(MaxChance, chance + ChanceStep);
}
