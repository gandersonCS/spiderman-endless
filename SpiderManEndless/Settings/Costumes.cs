using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Settings;

/// <summary>
/// One outfit Spider-Man can wear. Every costume uses the same frame layout as
/// Textures/spiderman.png (see SpiderFrames), so swapping suits is just swapping the texture.
/// </summary>
/// <param name="Id">Saved in save.json, so don't rename it once players own the costume</param>
/// <param name="Name">Shown on the card</param>
/// <param name="FirstAppearance">Shown on the card under the name</param>
/// <param name="Price">Spider-Essence it costs (0 = free and always owned)</param>
/// <param name="SpriteSheet">Content name of the recolored sprite sheet</param>
/// <param name="Portrait">Content name of the art shown on the card</param>
/// <param name="AttackOverlay">
/// Optional sheet drawn behind him while he attacks, e.g. Iron Spider's spider arms (see SpiderArms)
/// </param>
/// <param name="UnlockedBy">
/// A suit that can't be bought: it's won the first time you beat this boss (each of the Sinister
/// Six has one, and the final boss gives the Dark Spider suit). Null for the ones in the shop
/// </param>
/// <param name="WebColor">The colour of his web lines in this suit (null = the usual white)</param>
public sealed record Costume(string Id, string Name, string FirstAppearance, int Price, string SpriteSheet, string Portrait,
    string AttackOverlay = null, BossId? UnlockedBy = null, Color? WebColor = null)
{
    /// <summary>The usual web colour</summary>
    public static readonly Color DefaultWebColor = new(235, 240, 245);

    /// <summary>The colour of his webs in this suit</summary>
    public Color Web => WebColor ?? DefaultWebColor;

    public bool IsFree => Price <= 0 && UnlockedBy == null;

    /// <summary>True for a suit that's won, not bought</summary>
    public bool IsReward => UnlockedBy != null;
}

/// <summary>
/// Every costume in the game. To add one: drop its recolored sheet and portrait in
/// Assets/Textures, then add a line to <see cref="All"/>. The Closet's Outfits screen shows them in
/// this order.
/// </summary>
public static class Costumes
{
    public static readonly Costume Classic = new(
        "classic", "Classic Suit", "Amazing Fantasy #15 (1962)", 0,
        "Textures/spiderman", "Textures/suit_classic");

    public static readonly Costume Symbiote = new(
        "symbiote", "Symbiote Suit", "Spider-Man 3 Directed By Sam Raimi #252 (2007)", 2000,
        "Textures/spiderman_symbiote", "Textures/suit_symbiote",
        WebColor: new Color(22, 22, 28));       // black webs (a hair off pure black so they still read at night)

    public static readonly Costume IronSpider = new(
        "iron_spider", "Iron Spider Suit", "The Amazing Spider-Man #529 (2006)", 2500,
        "Textures/spiderman_ironspider", "Textures/suit_ironspider",
        AttackOverlay: "Textures/spiderman_ironspider_arms");    // gold spider arms pop out when he attacks

    /// <summary>Peter Parker in his street clothes: still swings and shoots webs, just no mask</summary>
    public static readonly Costume PeterParker = new(
        "peter_parker", "Peter Parker", "Amazing Fantasy #15 (1962)", 20000,
        "Textures/spiderman_peter", "Textures/suit_peter");

    // ---- won, not bought: the first time you beat each boss, his suit is yours ----

    /// <summary>For beating Rhino</summary>
    public static readonly Costume SpiderArmor = new(
        "spider_armor_mk1", "Spider-Armor MK I", "Web of Spider-Man #100 (1993)", 0,
        "Textures/spiderman_armor", "Textures/suit_armor", UnlockedBy: BossId.Rhino);

    /// <summary>For beating Sandman</summary>
    public static readonly Costume FutureFoundation = new(
        "future_foundation", "Future Foundation Suit", "FF #1 (2011)", 0,
        "Textures/spiderman_ff", "Textures/suit_ff", UnlockedBy: BossId.Sandman);

    /// <summary>For beating the Green Goblin</summary>
    public static readonly Costume BattleDamaged = new(
        "battle_damaged", "Battle Damaged Suit", "Amazing Fantasy #15 (1962)", 0,
        "Textures/spiderman_damaged", "Textures/suit_damaged", UnlockedBy: BossId.GreenGoblin);

    /// <summary>For beating Electro</summary>
    public static readonly Costume ElectroProof = new(
        "electro_proof", "Electro-Proof Suit", "The Amazing Spider-Man #425 (1997)", 0,
        "Textures/spiderman_electroproof", "Textures/suit_electroproof", UnlockedBy: BossId.Electro);

    /// <summary>For beating Venom: purple webs</summary>
    public static readonly Costume UltimateBlack = new(
        "ultimate_black", "Ultimate Black Suit", "Ultimate Spider-Man #33 (2003)", 0,
        "Textures/spiderman_ultimate", "Textures/suit_ultimate", UnlockedBy: BossId.Venom,
        WebColor: new Color(168, 104, 240));

    /// <summary>For beating Doctor Octopus: his red robot arms come out when he attacks</summary>
    public static readonly Costume Superior = new(
        "superior", "Superior Spider-Man Suit", "Superior Spider-Man #1 (2013)", 0,
        "Textures/spiderman_superior", "Textures/suit_superior",
        AttackOverlay: "Textures/spiderman_superior_arms", UnlockedBy: BossId.DocOck);

    /// <summary>The final boss's own dark suit: yours once you've beaten him (it can't be bought)</summary>
    public static readonly Costume DarkSpider = new(
        "dark_spider", "Dark Spider Suit", "Marvel's Spider-Man (2018)", 0,
        "Textures/spiderman_darkspider", "Textures/suit_darkspider", UnlockedBy: BossId.FinalBoss);

    public static IReadOnlyList<Costume> All { get; } = new[]
    {
        Classic, Symbiote, IronSpider, PeterParker,
        SpiderArmor, FutureFoundation, BattleDamaged, ElectroProof, UltimateBlack, Superior,     // Sinister Six order
        DarkSpider,
    };

    /// <summary>The suit beating this boss wins you, or null</summary>
    public static Costume RewardFor(BossId boss)
    {
        foreach (var costume in All)
        {
            if (costume.UnlockedBy == boss)
                return costume;
        }
        return null;
    }

    /// <summary>The costume with this id, or null if there isn't one</summary>
    public static Costume Find(string id)
    {
        foreach (var costume in All)
        {
            if (string.Equals(costume.Id, id, StringComparison.OrdinalIgnoreCase))
                return costume;
        }
        return null;
    }

    /// <summary>The costume the player is wearing (the classic suit if the save says something odd)</summary>
    public static Costume Equipped(SaveFile save)
    {
        var costume = Find(save?.Data.EquippedCostume);
        return costume != null && save.Owns(costume) ? costume : Classic;
    }
}
