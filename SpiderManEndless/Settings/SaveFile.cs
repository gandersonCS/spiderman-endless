using System;
using System.Collections.Generic;
using CIS580.Settings;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Settings;

/// <summary>
/// Player progress that carries over between runs (different from <see cref="GameSettings"/>,
/// which is just preferences). Gets saved to save.json next to the settings file.
/// </summary>
/// <remarks>
/// To save something new just add a property here, it gets serialized automatically. Give it a
/// default value so old save files still load.
/// </remarks>
public sealed class SaveData
{
    /// <summary>Best distance, in meters</summary>
    public int HighScoreMeters { get; set; }

    /// <summary>Last run's distance, in meters</summary>
    public int LastScoreMeters { get; set; }

    /// <summary>Total runs finished</summary>
    public int RunsPlayed { get; set; }

    /// <summary>Spider-Essence the player can spend in the Closet</summary>
    public int SpiderEssence { get; set; } = StartingEssence;

    /// <summary>What a brand new save starts with, so the first get-ups and suits aren't out of reach</summary>
    public const int StartingEssence = 5000;

    /// <summary>Ids of costumes the player has bought (free ones aren't listed, they're always owned)</summary>
    public List<string> OwnedCostumes { get; set; } = new();

    /// <summary>Id of the costume the player is wearing</summary>
    public string EquippedCostume { get; set; } = "classic";

    /// <summary>Bosses the player has beaten at least once (BossId names): their codex entries are unlocked</summary>
    public List<string> BossesDefeated { get; set; } = new();

    /// <summary>Stages the player has been to (StageId names): their codex entries are unlocked</summary>
    public List<string> StagesVisited { get; set; } = new();

    /// <summary>
    /// How many campaign chapters are won: chapter N+1 is unlocked once chapter N is cleared (and
    /// endless runs unlock once chapter 1 is)
    /// </summary>
    public int CampaignChaptersCleared { get; set; }
}

/// <summary>
/// Result of recording a run, used by the end-of-run screen
/// </summary>
/// <param name="Meters">Distance of the run</param>
/// <param name="EssenceCollected">Essence picked up this run</param>
/// <param name="TotalEssence">Player's total essence after adding this run</param>
/// <param name="NewHighScore">True if this beat the old best</param>
/// <param name="HighScoreMeters">Current best (this run if it was a new record)</param>
/// <param name="Saved">Whether saving worked (check the store's LastError if not)</param>
public readonly record struct RunRecord(
    int Meters, int EssenceCollected, int TotalEssence, bool NewHighScore, int HighScoreMeters, bool Saved);

/// <summary>
/// Loads progress on startup and saves whenever a run ends or something gets bought. One shared
/// instance lives in the game's services.
/// </summary>
/// <remarks>
/// Uses the same <see cref="SettingsStore"/> as the settings, so if the save file is missing or
/// corrupted we just start fresh (the bad file gets kept as save.json.bad) instead of crashing.
/// </remarks>
public sealed class SaveFile
{
    public const string FileName = "save.json";

    public SaveFile(SettingsStore store)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
        Data = store.Load(FileName, () => new SaveData());
    }

    /// <summary>Raised after the save is erased or everything is unlocked (anything showing progress can refresh)</summary>
    public event Action Changed;

    /// <summary>Path to the save file</summary>
    public SettingsStore Store { get; }

    /// <summary>Current progress (replaced by a fresh one when the save is erased: don't hold on to it)</summary>
    public SaveData Data { get; private set; }

    /// <summary>True once the player has finished at least one run</summary>
    public bool HasPlayed => Data.RunsPlayed > 0;

    /// <summary>
    /// Records a finished run - updates last score, high score if it's a record, adds the essence -
    /// and then saves.
    /// </summary>
    /// <param name="meters">Distance reached</param>
    /// <param name="essence">Essence to add to the total. After a continue this is just what was
    /// collected since the last time the run was recorded, so nothing is counted twice</param>
    /// <param name="countsAsRun">False when this is the same run being recorded again (it died,
    /// continued, and died again), so it doesn't count as another run played</param>
    public RunRecord RecordRun(double meters, int essence, bool countsAsRun = true)
    {
        // round it the same way the HUD does so the saved score matches what the player saw
        int score = (int)Math.Round(Math.Max(0, meters));
        bool newBest = score > Data.HighScoreMeters;

        Data.LastScoreMeters = score;
        if (newBest)
            Data.HighScoreMeters = score;
        if (countsAsRun)
            Data.RunsPlayed++;
        Data.SpiderEssence = AddClamped(Data.SpiderEssence, Math.Max(0, essence));

        bool saved = Save();
        return new RunRecord(score, essence, Data.SpiderEssence, newBest, Data.HighScoreMeters, saved);
    }

    /// <summary>
    /// Spends essence (like buying a suit in the Closet) if the player has enough, then saves
    /// </summary>
    /// <returns>False if they couldn't afford it (nothing gets spent)</returns>
    public bool TrySpend(int amount)
    {
        if (amount < 0 || amount > Data.SpiderEssence)
            return false;
        Data.SpiderEssence -= amount;
        Save();
        return true;
    }

    /// <summary>True if the player can wear this costume (free ones always count)</summary>
    public bool Owns(Costume costume)
    {
        if (costume == null)
            return false;
        if (costume.UnlockedBy is BossId boss)
            return HasDefeated(boss);       // won, not bought
        if (costume.IsFree)
            return true;
        Data.OwnedCostumes ??= new List<string>();
        return Data.OwnedCostumes.Contains(costume.Id);
    }

    /// <summary>True if this costume is the one being worn</summary>
    public bool IsEquipped(Costume costume) => costume != null && Costumes.Equipped(this) == costume;

    /// <summary>
    /// Buys a costume: spends its price and adds it to the owned list, then saves. Doesn't equip it.
    /// </summary>
    /// <returns>False if it's already owned or they can't afford it (nothing changes)</returns>
    public bool TryBuyCostume(Costume costume)
    {
        if (costume == null || costume.IsReward || Owns(costume) || costume.Price > Data.SpiderEssence)
            return false;
        Data.SpiderEssence -= costume.Price;
        Data.OwnedCostumes.Add(costume.Id);
        Save();
        return true;
    }

    /// <summary>
    /// Puts on a costume the player owns, then saves
    /// </summary>
    /// <returns>False if they don't own it</returns>
    public bool Equip(Costume costume)
    {
        if (!Owns(costume))
            return false;
        Data.EquippedCostume = costume.Id;
        Save();
        return true;
    }

    // ---- the codex (in The Closet) ----

    /// <summary>True if the player has beaten this boss (his codex entry is unlocked)</summary>
    public bool HasDefeated(BossId boss)
        => Data.BossesDefeated?.Contains(boss.ToString()) ?? false;

    /// <summary>True if the player has been to this stage (its codex entry is unlocked)</summary>
    public bool HasVisited(StageId stage)
        => Data.StagesVisited?.Contains(stage.ToString()) ?? false;

    /// <summary>True once all of the Sinister Six are beaten: the one who hired them shows himself</summary>
    public bool FinalBossRevealed => Array.TrueForAll(Bosses.SinisterSix, HasDefeated);

    /// <summary>Unlocks a boss's codex entry, then saves. Returns true if it's new</summary>
    public bool RecordBossDefeated(BossId boss)
    {
        Data.BossesDefeated ??= new List<string>();
        if (HasDefeated(boss))
            return false;
        Data.BossesDefeated.Add(boss.ToString());
        Save();
        return true;
    }

    /// <summary>Unlocks a stage's codex entry, then saves. Returns true if it's new</summary>
    public bool RecordStageVisited(StageId stage)
    {
        Data.StagesVisited ??= new List<string>();
        if (HasVisited(stage))
            return false;
        Data.StagesVisited.Add(stage.ToString());
        Save();
        return true;
    }

    // ---- the campaign ----

    /// <summary>How many campaign chapters are won</summary>
    public int ChaptersCleared => Math.Clamp(Data.CampaignChaptersCleared, 0, Campaign.Count);

    /// <summary>True if the chapter can be played: the first always, the others once the one before is won</summary>
    public bool IsChapterUnlocked(int chapter) => chapter >= 1 && chapter <= Math.Min(Campaign.Count, ChaptersCleared + 1);

    /// <summary>True if the chapter has been won</summary>
    public bool IsChapterCleared(int chapter) => chapter >= 1 && chapter <= ChaptersCleared;

    /// <summary>Endless runs (Run on the main menu) open up once the first chapter is won</summary>
    public bool RunUnlocked => ChaptersCleared >= 1;

    /// <summary>The chapter to open the book on: the first one not won yet (the last one once they're all won)</summary>
    public int NextChapter => Math.Min(Campaign.Count, ChaptersCleared + 1);

    /// <summary>
    /// Records a chapter as won (unlocking the next), then saves. Returns true if it's newly won
    /// (replaying an old chapter changes nothing)
    /// </summary>
    public bool RecordChapterCleared(int chapter)
    {
        if (chapter <= ChaptersCleared)
            return false;
        // chapters are won in order, so winning N means everything up to N is won
        Data.CampaignChaptersCleared = Math.Clamp(chapter, 0, Campaign.Count);
        Save();
        return true;
    }

    // ---- debug / settings ----

    /// <summary>
    /// Unlocks everything (the debug key): every chapter won, every boss beaten (their suits and
    /// codex entries), every stage visited. Essence and bought suits are left alone
    /// </summary>
    public void UnlockEverything()
    {
        Data.CampaignChaptersCleared = Campaign.Count;
        Data.BossesDefeated ??= new List<string>();
        foreach (var boss in Enum.GetValues<BossId>())
        {
            if (!HasDefeated(boss))
                Data.BossesDefeated.Add(boss.ToString());
        }
        Data.StagesVisited ??= new List<string>();
        foreach (var stage in Enum.GetValues<StageId>())
        {
            if (!HasVisited(stage))
                Data.StagesVisited.Add(stage.ToString());
        }
        Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Erases all progress (from Options, or the debug key): back to a brand new save, as if the
    /// game had never been played. Settings and controls are kept (they're a different file)
    /// </summary>
    public bool Erase()
    {
        Data = new SaveData();
        bool saved = Save();
        Changed?.Invoke();
        return saved;
    }

    /// <summary>
    /// Saves progress to disk
    /// </summary>
    /// <returns>Whether it saved (check the store's LastError if not)</returns>
    public bool Save() => Store.Save(FileName, Data);

    private static int AddClamped(int a, int b) => (int)Math.Min(int.MaxValue, (long)a + b);
}
