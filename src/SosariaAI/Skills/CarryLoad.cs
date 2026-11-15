using System;
using System.Collections.Generic;
using Server;
using Server.Items;
using Server.Logging;
using Server.Misc;
using SosariaAI.Configuration;
using SosariaAI.Logging;
using SosariaAI.Mobiles;

namespace SosariaAI.Skills;

/// <summary>
/// What a person carries against the engine's own carry limit (<see cref="StaminaSystem"/>),
/// how much more of a piece it takes and still walks, and the way a player lightens an
/// overloaded pack so it can walk again: the haul onto its pack beast when the beast stands
/// by, into the bank box at the counter, else the surplus on the ground at its feet. When no
/// haul or spare gear is left, its supplies and gold go too, just enough to walk. World
/// thread only.
/// </summary>
public static class CarryLoad
{
    private const string IntoBankWay = "into the bank";
    private const string OnGroundWay = "on the ground";
    private const string HaulNoun = "haul";
    private const string SpareGearNoun = "spare gear";
    private const string SuppliesNoun = "supplies";
    private const string GoldNoun = "gold";
    private const double WholeLimit = 1.0;

    /// <summary>The weight of one gold coin before Mondain's Legacy, as Gold.DefaultWeight.</summary>
    private const double ClassicCoinWeight = 0.02;

    /// <summary>Coins weighed a third as much from Mondain's Legacy on, as Gold.DefaultWeight.</summary>
    private const double CoinWeightDivisorMl = 3;

    private static readonly ILogger logger = SosariaLog.For(typeof(CarryLoad));

    /// <summary>The body and everything it wears and carries, as the engine weighs a step.</summary>
    public static int Carried(Mobile person) => Mobile.BodyWeight + person.TotalWeight;

    /// <summary>The most the body carries before the engine taxes its steps.</summary>
    public static int Limit(Mobile person) => StaminaSystem.GetMaxWeight(person);

    /// <summary>The weight of one gold coin in this era.</summary>
    public static double CoinWeight => Core.ML ? ClassicCoinWeight / CoinWeightDivisorMl : ClassicCoinWeight;

    /// <summary>Stones past the limit and its allowance, the stones the engine taxes a step for.</summary>
    public static int OverweightStones(Mobile person) =>
        Carried(person) - (Limit(person) + StaminaSystem.StonesOverweightAllowance);

    /// <summary>
    /// True when the next step on foot would be refused for the load
    /// (<see cref="CarryRules.TooTiredToStep"/>). A rider whose mount carries the load is never.
    /// </summary>
    public static bool TooTiredToStep(Mobile person) =>
        !(StaminaSystem.EnableMountStamina && person.Mount != null) &&
        StaminaSystem.IsOverloaded(person) &&
        CarryRules.TooTiredToStep(
            OverweightStones(person),
            person.Stam,
            StaminaSystem.GetStamLoss(person, OverweightStones(person), running: false)
        );

    /// <summary>True when the load has reached <paramref name="fillFraction"/> of the body's limit.</summary>
    public static bool IsLoaded(Mobile person, double fillFraction) =>
        PackFill.IsAtOrAboveFraction(Carried(person), Limit(person), fillFraction);

    /// <summary>Stones that still fit under <paramref name="fillFraction"/> of the body's limit.</summary>
    public static int RoomStones(Mobile person, double fillFraction) =>
        CarryRules.RoomStones(Carried(person), Limit(person), fillFraction);

    /// <summary>The weight one more <paramref name="sample"/> adds: a pile adds its own weight, each other piece its whole self.</summary>
    public static double UnitWeight(Item sample) => sample.Stackable ? sample.Weight : sample.PileWeight + sample.TotalWeight;

    /// <summary>Units of <paramref name="sample"/> the body still carries under its limit, never more than <paramref name="units"/>.</summary>
    public static int UnitsItCarries(Mobile person, Item sample, int units) => UnitsItCarries(person, UnitWeight(sample), units);

    /// <summary>Units of <paramref name="unitWeight"/> stones each the body still carries under its limit, never more than <paramref name="units"/>.</summary>
    public static int UnitsItCarries(Mobile person, double unitWeight, int units) =>
        CarryRules.UnitsInRoom(RoomStones(person, WholeLimit), unitWeight, units);

    /// <summary>
    /// What a person sheds first: its harvest, and the craft stock a crafter bought (hides,
    /// leather, boards, ingots).
    /// </summary>
    public static bool IsHaul(Item item) =>
        HarvestPack.IsHarvest(item) || CraftResources.GetFromType(item.GetType()) != CraftResource.None;

    /// <summary>
    /// What a person keeps while its haul or spare gear can go: gold, bags, books and runes,
    /// reagents, bandages, potions, scrolls, food, and the tools of a trade.
    /// </summary>
    public static bool IsKept(Item item) =>
        item is Gold or Container or Spellbook or Runebook or RecallRune or BaseReagent or Bandage or BasePotion
            or SpellScroll or Food or BaseTool or BaseHarvestTool or BaseAxe;

    /// <summary>
    /// What a person sheds when its haul is gone and it is still overloaded: every other loose
    /// piece of the pack, except a finished piece held for a buyer. A red stood at 443 of 323
    /// stones for half an hour with kindling, mauls and looted clothes and no haul to shed.
    /// </summary>
    public static bool IsSpareGear(SosariaCharacter person, Item item) =>
        !IsHaul(item) && !IsKept(item) && !person.IsOrderPiece(item);

    /// <summary>
    /// What a person still overloaded with no haul or spare gear left sheds, with its gold:
    /// reagents, bandages, potions, scrolls and food, which a shop or the bank refills. Bags,
    /// books, runes and tools stay. Elspeth drew 700 gold at the counter, stood at 390 of 379
    /// stones with one piece of spare gear to shed, and crept 20 tiles in eight hours.
    /// </summary>
    public static bool IsSupply(Item item) => item is BaseReagent or Bandage or BasePotion or SpellScroll or Food;

    /// <summary>
    /// Lightens an overloaded person down to its limit. The whole haul goes onto a pack beast
    /// in reach; what is still too much goes into the bank box at a banker, else on the
    /// ground, heaviest pieces first: the haul, then the spare gear, then the gold and the
    /// supplies. At the counter the gold goes in first, since the box keeps it; on the road
    /// the supplies go first, since gold on the ground is lost. Returns the pieces shed; zero
    /// when the person walks freely.
    /// </summary>
    public static int Shed(SosariaCharacter person)
    {
        if (person?.Backpack == null || !StaminaSystem.IsOverloaded(person))
        {
            return 0;
        }

        // The beast's own line tells this load.
        var onBeast = PackAnimals.Load(person);

        if (!StaminaSystem.IsOverloaded(person))
        {
            return onBeast;
        }

        var haul = (Pieces: HeaviestFirst(person.Backpack, IsHaul), Noun: HaulNoun);
        var gear = (Pieces: HeaviestFirst(person.Backpack, item => IsSpareGear(person, item)), Noun: SpareGearNoun);
        var supplies = (Pieces: HeaviestFirst(person.Backpack, IsSupply), Noun: SuppliesNoun);
        var gold = (Pieces: HeaviestFirst(person.Backpack, item => item is Gold), Noun: GoldNoun);

        if (haul.Pieces.Count == 0 && gear.Pieces.Count == 0 && supplies.Pieces.Count == 0 && gold.Pieces.Count == 0)
        {
            return onBeast;
        }

        var box = BankTeller.FindBanker(person) != null && BankTeller.OpenBox(person) ? person.BankBox : null;
        (List<Item> Pieces, string Noun)[] tiers = box != null ? [haul, gear, gold, supplies] : [haul, gear, supplies, gold];
        var shed = 0;

        for (var i = 0; i < tiers.Length && StaminaSystem.IsOverloaded(person); i++)
        {
            shed += ShedPieces(person, tiers[i].Pieces, box, tiers[i].Noun);
        }

        return onBeast + shed;
    }

    /// <summary>Sheds <paramref name="pieces"/> in order until the person is back at its limit. Returns the units shed.</summary>
    private static int ShedPieces(SosariaCharacter person, List<Item> pieces, Container box, string noun)
    {
        var carriedBefore = Carried(person);
        var banked = 0;
        var dropped = 0;

        foreach (var stack in pieces)
        {
            var units = CarryRules.UnitsToShed(
                CarryRules.SurplusStones(Carried(person), Limit(person)),
                stack.Weight,
                stack.Amount
            );

            if (units <= 0)
            {
                break;
            }

            if (units < stack.Amount)
            {
                Mobile.LiftItemDupe(stack, units);
            }

            if (box != null && box.TryDropItem(person, stack, false))
            {
                banked += units;
                continue;
            }

            stack.MoveToWorld(person.Location, person.Map);
            dropped += units;
        }

        if (banked > 0)
        {
            LogShed(person, banked, noun, IntoBankWay, carriedBefore);
        }

        if (dropped > 0)
        {
            LogShed(person, dropped, noun, OnGroundWay, carriedBefore);
        }

        return banked + dropped;
    }

    private static List<Item> HeaviestFirst(Container pack, Predicate<Item> sheds)
    {
        var pieces = new List<Item>();

        foreach (var item in pack.Items)
        {
            if (item is { Deleted: false, Movable: true } && sheds(item))
            {
                pieces.Add(item);
            }
        }

        pieces.Sort((a, b) => CarryRules.HeaviestFirst(a.Weight, b.Weight));
        return pieces;
    }

    private static void LogShed(SosariaCharacter person, int pieces, string noun, string way, int carriedBefore)
    {
        if (SosariaSettings.LogActivity)
        {
            logger.Information(
                "{Name} was overloaded at {Carried} of {Limit} stones and put {Count} pieces of its {Noun} {Way}",
                person.Name,
                carriedBefore,
                Limit(person),
                pieces,
                noun,
                way
            );
        }
    }
}
