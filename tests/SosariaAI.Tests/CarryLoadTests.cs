using Server;
using Server.Items;
using Server.Misc;
using SosariaAI.Economy;
using SosariaAI.Mobiles;
using SosariaAI.Skills;
using Xunit;

namespace SosariaAI.Tests;

/// <summary>
/// A buy stops at the body's carry limit, and an overloaded person sheds its craft stock,
/// then its spare gear. A tailor bought 47 hides of 5 stones each, stood at 317 of 253
/// stones, and could not walk for four hours: only harvest was shed, and the hides were not
/// harvest. A red with kindling, mauls and looted clothes had no haul to shed at all.
/// Elspeth drew 700 gold at the counter, stood at 390 of 379 stones and crept 20 tiles in
/// eight hours: the bank filled its pack past the limit, its supplies and gold were never
/// shed, and every point of stamina went on a step the engine refused.
/// </summary>
public class CarryLoadTests
{
    // A T2A body of 50 strength carries 40 + 3.5 * 50 = 215 stones (PlayerMobile.MaxWeight),
    // its own 14 stones (Mobile.BodyWeight) among them: 201 stones of room, 40 hides.
    private const int Strength = 50;
    private const int HidesAsked = 47;
    private const int HidesThatFit = 40;
    private const int IngotsAsked = 100;
    private const int CoinsAsked = 20000;

    // A purse that fills the body to its limit, and ten 1-stone stacks of 10 bandages past
    // it: the bandages above the limit go, and every coin stays. A test world cannot split a
    // stack, so every stack here goes whole.
    private const int BandageStacksCarried = 10;

    // A purse that leaves 2 stones of room: two of the five stacks of 10 bandages fit.
    private const int RoomLeftStones = 2;
    private const int BandageStacksInBox = 5;
    private const int BandageStack = 10;
    private const int BandagesThatFit = 20;
    private const int TiredStamina = 1;
    private const int Dexterity = 50;
    private const int RestedStamina = 50;
    private const uint FirstSerial = 0xC901;
    private const uint PackSerialOffset = 0x10;
    private const uint BankSerialOffset = 0x20;
    private const uint ItemSerialOffset = 0x30;
    private const uint BoxItemSerialOffset = 0x50;
    private const uint TiredItemSerialOffset = 0x60;

    // The engine's own stamina settings (StaminaSystem.Configure), which no test run loads.
    private const int StonesPerOverweightLoss = 25;
    private const int StonesOverweightAllowance = 4;
    private const int BaseOverweightLoss = 5;

    static CarryLoadTests()
    {
        Timer.Init(0);
        StaminaSystem.StonesPerOverweightLoss = StonesPerOverweightLoss;
        StaminaSystem.StonesOverweightAllowance = StonesOverweightAllowance;
        StaminaSystem.BaseOverweightLoss = BaseOverweightLoss;
    }

    public CarryLoadTests() => TestMap.EnsureInternal();

    [Fact]
    public void UnitsItCarries_StopsAtTheBodyLimit()
    {
        var person = Person((Serial)0x7D40);

        Assert.Equal(HidesThatFit, CarryLoad.UnitsItCarries(person, new Hides((Serial)0x7D42) { Amount = 1 }, HidesAsked));
        Assert.Equal(IngotsAsked, CarryLoad.UnitsItCarries(person, new IronIngot((Serial)0x7D43) { Amount = 1 }, IngotsAsked));
    }

    [Fact]
    public void UnitsItCarries_CountsCoinsByTheirWeight()
    {
        var person = Person((Serial)0x7D41);
        var coinsThatFit = (int)((CarryLoad.Limit(person) - CarryLoad.Carried(person)) / CarryLoad.CoinWeight);

        Assert.Equal(coinsThatFit, CarryLoad.UnitsItCarries(person, CarryLoad.CoinWeight, CoinsAsked));
    }

    [Fact]
    public void IsSupply_RefillsGo_GoldBooksAndToolsStay()
    {
        Assert.True(CarryLoad.IsSupply(new Bandage((Serial)0xC9A1)));
        Assert.True(CarryLoad.IsSupply(new BlackPearl((Serial)0xC9A2)));
        Assert.True(CarryLoad.IsSupply(new RecallScroll((Serial)0xC9A3)));
        Assert.True(CarryLoad.IsSupply(new GreaterHealPotion((Serial)0xC9A4)));
        Assert.True(CarryLoad.IsSupply(new CookedBird((Serial)0xC9A5)));
        Assert.False(CarryLoad.IsSupply(new Gold((Serial)0xC9A6)));
        Assert.False(CarryLoad.IsSupply(new Spellbook((Serial)0xC9A7)));
        Assert.False(CarryLoad.IsSupply(new Runebook((Serial)0xC9A8)));
        Assert.False(CarryLoad.IsSupply(new Pickaxe((Serial)0xC9A9)));
        Assert.False(CarryLoad.IsSupply(new Backpack((Serial)0xC9AA)));
    }

    [Fact]
    public void Shed_OnTheRoad_SuppliesGoBeforeGold_JustEnoughToWalk()
    {
        var person = Walker(FirstSerial);
        var purse = Purse(person, roomLeft: 0);
        person.Backpack.DropItem(new Gold((Serial)(FirstSerial + ItemSerialOffset)) { Movable = true, Stackable = true, Amount = purse });

        for (var i = 0; i < BandageStacksCarried; i++)
        {
            person.Backpack.DropItem(
                new Bandage((Serial)(FirstSerial + ItemSerialOffset + 1 + (uint)i)) { Movable = true, Stackable = true, Amount = BandageStack }
            );
        }

        Assert.True(StaminaSystem.IsOverloaded(person));
        var bandagesShed = CarryRules.SurplusStones(CarryLoad.Carried(person), CarryLoad.Limit(person)) * BandageStack;

        Assert.Equal(bandagesShed, CarryLoad.Shed(person));

        Assert.False(StaminaSystem.IsOverloaded(person));
        Assert.Equal(purse, person.Backpack.GetAmount(typeof(Gold)));
        Assert.Equal(BandageStacksCarried * BandageStack - bandagesShed, person.Backpack.GetAmount(typeof(Bandage)));
    }

    [Fact]
    public void TakeFromBank_DrawsNoMoreThanTheBodyCarries()
    {
        var person = Walker(FirstSerial + 1);
        var purse = Purse(person, RoomLeftStones);
        person.Backpack.DropItem(new Gold((Serial)(FirstSerial + BoxItemSerialOffset)) { Movable = true, Stackable = true, Amount = purse });

        for (var i = 0; i < BandageStacksInBox; i++)
        {
            person.BankBox.DropItem(
                new Bandage((Serial)(FirstSerial + BoxItemSerialOffset + 1 + (uint)i)) { Movable = true, Stackable = true, Amount = BandageStack }
            );
        }

        var moved = SupplyCheck.TakeFromBank(person, new SupplyNeed(SupplyKind.Bandages, 0, SupplyRules.BandageTarget));

        Assert.Equal(BandagesThatFit, moved);
        Assert.Equal(BandagesThatFit, person.Backpack.GetAmount(typeof(Bandage)));
        Assert.False(StaminaSystem.IsOverloaded(person));
    }

    [Fact]
    public void TooTiredToStep_AnOverloadedBodyWaitsForTheStaminaAStepCosts()
    {
        var person = Walker(FirstSerial + 2);
        person.Stam = TiredStamina;
        Assert.False(CarryLoad.TooTiredToStep(person));

        person.Backpack.DropItem(new Gold((Serial)(FirstSerial + TiredItemSerialOffset)) { Movable = true, Stackable = true, Amount = CoinsAsked });
        person.Stam = TiredStamina;
        Assert.True(CarryLoad.TooTiredToStep(person));

        person.Stam = RestedStamina;
        Assert.False(CarryLoad.TooTiredToStep(person));
    }

    [Fact]
    public void IsHaul_HarvestAndCraftStock_NotGearOrSupplies()
    {
        Assert.True(CarryLoad.IsHaul(new Hides((Serial)0x7D44)));
        Assert.True(CarryLoad.IsHaul(new Leather((Serial)0x7D45)));
        Assert.True(CarryLoad.IsHaul(new Board((Serial)0x7D46)));
        Assert.True(CarryLoad.IsHaul(new Log((Serial)0x7D47)));
        Assert.True(CarryLoad.IsHaul(new IronIngot((Serial)0x7D48)));
        Assert.False(CarryLoad.IsHaul(new Bandage((Serial)0x7D49)));
        Assert.False(CarryLoad.IsHaul(new BlackPearl((Serial)0x7D4A)));
        Assert.False(CarryLoad.IsHaul(new SewingKit((Serial)0x7D4B)));
        Assert.False(CarryLoad.IsHaul(new LeatherCap((Serial)0x7D4C)));
    }

    [Fact]
    public void IsSpareGear_LooseGearGoes_SuppliesToolsAndHaulStay()
    {
        var person = Person((Serial)0x7D50);

        Assert.True(CarryLoad.IsSpareGear(person, new Kindling((Serial)0x7D51)));
        Assert.True(CarryLoad.IsSpareGear(person, new Maul((Serial)0x7D52)));
        Assert.True(CarryLoad.IsSpareGear(person, new Bascinet((Serial)0x7D53)));
        Assert.True(CarryLoad.IsSpareGear(person, new Shirt((Serial)0x7D54)));
        Assert.False(CarryLoad.IsSpareGear(person, new Gold((Serial)0x7D55)));
        Assert.False(CarryLoad.IsSpareGear(person, new Bandage((Serial)0x7D56)));
        Assert.False(CarryLoad.IsSpareGear(person, new BlackPearl((Serial)0x7D57)));
        Assert.False(CarryLoad.IsSpareGear(person, new Spellbook((Serial)0x7D58)));
        Assert.False(CarryLoad.IsSpareGear(person, new Runebook((Serial)0x7D59)));
        Assert.False(CarryLoad.IsSpareGear(person, new RecallRune((Serial)0x7D5A)));
        Assert.False(CarryLoad.IsSpareGear(person, new Skillet((Serial)0x7D5B)));
        Assert.False(CarryLoad.IsSpareGear(person, new Pickaxe((Serial)0x7D5C)));
        Assert.False(CarryLoad.IsSpareGear(person, new Hatchet((Serial)0x7D5D)));
        Assert.False(CarryLoad.IsSpareGear(person, new Hides((Serial)0x7D5E)));
        Assert.False(CarryLoad.IsSpareGear(person, new Backpack((Serial)0x7D5F)));
    }

    /// <summary>
    /// A player with a backpack and a bank box, off the map so no banker hears it: the engine
    /// weighs the steps of a player only.
    /// </summary>
    private static SosariaCharacter Walker(uint serial)
    {
        var person = Person((Serial)serial);
        person.Player = true;
        person.RawDex = Dexterity;
        Wear(person, new Backpack((Serial)(serial + PackSerialOffset)) { Layer = Layer.Backpack, Movable = true });
        Wear(person, new BankBox((Serial)(serial + BankSerialOffset)) { Layer = Layer.Bank });
        return person;
    }

    /// <summary>The coins that fill the body up to <paramref name="roomLeft"/> stones under its limit.</summary>
    private static int Purse(Mobile person, int roomLeft) =>
        (int)((CarryLoad.Limit(person) - CarryLoad.Carried(person) - roomLeft) / CarryLoad.CoinWeight);

    private static void Wear(Mobile person, Item item)
    {
        item.Parent = person;
        person.Items.Add(item);
    }

    private static SosariaCharacter Person(Serial serial)
    {
        var person = new SosariaCharacter(serial);
        person.DefaultMobileInit();
        person.RawStr = Strength;
        return person;
    }
}
