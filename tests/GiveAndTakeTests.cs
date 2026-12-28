using System;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Bite = HundoBuddy.EatByHand.Bite;

namespace HundoBuddyTests;

internal static class GiveAndTakeTests
{
    public static void Run()
    {
        Carrying();
        OffThePda();
        Messages();
        Mouth();
        Bodies();
        Drinks();
        Dinners();
        Logged();
        WithNitrox();
    }

    private static void Carrying()
    {
        bool same = true;
        foreach (TechType type in new[] { TechType.FilteredWater, TechType.FirstAidKit, TechType.Battery, TechType.HighCapacityTank, TechType.Peeper, TechType.Titanium })
        {
            FriendCarry.Unpack(FriendCarry.Pack(true, FriendCarry.Number(type)), out _, out TechType listed);
            same &= listed == TechType.None && FriendCarry.ByNumber(listed, (int)type) == type;
        }
        Check("carried: anything else travels as the game's own number", same);
        Check("carried: an empty hand stays empty", FriendCarry.ByNumber(TechType.None, 0f) == TechType.None
            && FriendCarry.ByNumber(TechType.None, -5f) == TechType.None && FriendCarry.ByNumber(TechType.None, float.MaxValue) == TechType.None);
        Check("carried: what is in the list doesn't need a number", FriendCarry.ByNumber(TechType.PowerCell, 0f) == TechType.PowerCell);

        Check("carried: a bottle is as long as it is", Near(HandPicture.Length(TechType.FilteredWater, 0.22f), 0.22f));
        Check("carried: a tank is made to fit, and a crumb can be seen",
            Near(HandPicture.Length(TechType.HighCapacityTank, 0.9f), 0.36f) && Near(HandPicture.Length(TechType.Battery, 0.03f), 0.1f));
        Check("carried: cells and decoys are as before", Near(HandPicture.Length(TechType.PowerCell, 0.6f), 0.36f)
            && Near(HandPicture.Length(TechType.PrecursorIonPowerCell, 0.1f), 0.36f) && Near(HandPicture.Length(TechType.CyclopsDecoy, 0.7f), 0.5f));
    }

    private static void OffThePda()
    {
        Check("pull: the game says which tool the PDA draws again", InHand.Resolve());
        Check("drag: the game says where the laser last met a menu", DragStart.Resolve());
        Vector3 pressed = new(1f, 2f, 3f);
        Check("drag: 4 cm in any direction start it, also in depth", DragStart.IsFar(pressed, pressed + (Vector3.right * 0.041f))
            && DragStart.IsFar(pressed, pressed + (Vector3.up * 0.041f)) && DragStart.IsFar(pressed, pressed + (Vector3.back * 0.041f)));
        Check("drag: a hand that shakes a little doesn't", !DragStart.IsFar(pressed, pressed) && !DragStart.IsFar(pressed, pressed + new Vector3(0.02f, 0.02f, 0.02f)));
    }

    private static void Messages()
    {
        bool same = true;
        foreach (int kind in new[] { HandOver.Ask, HandOver.Given, HandOver.No, HandOver.Full, HandOver.Able })
        {
            foreach (bool from in new[] { true, false })
            {
                foreach (bool to in new[] { true, false })
                {
                    same &= HandOver.Unpack(HandOver.Pack(kind, from, to), out bool givers, out bool takers) == kind && givers == from && takers == to;
                }
            }
        }
        Check("give: what a message says arrives", same);
        // These numbers travel, so they can't change any more.
        Check("give: the numbers are the ones that were sent before", HandOver.Pack(HandOver.Ask, false, false) == 1 && HandOver.Pack(HandOver.Given, true, false) == 10
            && HandOver.Pack(HandOver.Full, true, true) == 28 && HandOver.Able == 5 && HandOver.Gives == 1 && HandOver.TakesFirstAid == 2);

        same = true;
        foreach (ushort player in new ushort[] { 0, 1, 300, ushort.MaxValue })
        {
            foreach (int ticket in new[] { 0, 1, 64, 127 })
            {
                Guid id = Guid.NewGuid();
                ItemId.Pack(id, HandOver.Address(player, ticket), out Vector3 position, out Quaternion rotation);
                same &= ItemId.Unpack(position, rotation, out Guid read, out float address) && read == id
                    && HandOver.ReadAddress(address, out ushort to, out int which) && to == player && which == ticket;
            }
        }
        Check("give: a thing, a player and a question fit into one message", same);
        Check("give: anything else isn't for anybody", !HandOver.ReadAddress(-1f, out _, out _) && !HandOver.ReadAddress(0.5f, out _, out _)
            && !HandOver.ReadAddress(1 << 24, out _, out _));
    }

    private static void Mouth()
    {
        Check("eat: a bottle of water when you are thirsty", EatByHand.Judge(80f, 40f, 0f, 20f, false) == Bite.Soon);
        Check("eat: nothing by itself when most of it would be wasted", EatByHand.Judge(80f, 97f, 0f, 20f, false) == Bite.Full);
        Check("eat: no food above 99, as in the game", EatByHand.Judge(99.5f, 80f, 44f, 0f, false) == Bite.Full && EatByHand.Judge(98f, 80f, 44f, 0f, false) == Bite.Soon);
        Check("eat: a live fish waits for the trigger", EatByHand.Judge(10f, 10f, 16f, 0f, true) == Bite.Ask);
        Check("eat: what has gone bad is never eaten", EatByHand.Judge(10f, 10f, -5f, -3f, false) == Bite.Never && EatByHand.Judge(10f, 10f, 0f, 0f, true) == Bite.Never);
        Check("eat: a salted fish still counts, though it makes you thirsty", EatByHand.Judge(30f, 60f, 36f, -2f, false) == Bite.Soon);

        Check("eat: a fish that is thrown past your face stays whole", EatByHand.IsSwing(Vector3.zero, new Vector3(0f, 0.02f, 0.02f), 0.0111f, 1f)
            && EatByHand.IsSwing(Vector3.zero, new Vector3(0.06f, 0f, 0f), 0.05f, 1f));
        Check("eat: a hand that comes to your mouth doesn't throw", !EatByHand.IsSwing(Vector3.zero, new Vector3(0f, 0.004f, 0.004f), 0.0111f, 1f)
            && !EatByHand.IsSwing(Vector3.zero, Vector3.zero, 0.0111f, 1f));

        // The same sums as in Survival.Eat.
        bool same = true;
        var random = new System.Random(5);
        for (int i = 0; i < 2000; i++)
        {
            float food = (float)random.NextDouble() * 200f, water = (float)random.NextDouble() * 100f;
            float foodValue = random.Next(0, 60), waterValue = random.Next(0, 60);
            float ate = food <= 99f ? Mathf.Clamp(food + foodValue, 0f, 200f) : food, drank = Mathf.Clamp(water + waterValue, 0f, 100f);
            same &= Mathf.Abs(ate - food + drank - water - EatByHand.Gain(food, water, foodValue, waterValue)) < 0.01f;
        }
        Check("eat: what you get out of it is what the game gives you", same);
        Check("first aid: not for a scratch", !FirstAid.NeedsHelp(95f, 100f) && FirstAid.NeedsHelp(90f, 100f) && FirstAid.NeedsHelp(1f, 100f));
    }

    private static void Bodies()
    {
        var eyes = new Vector3(0f, 1.7f, 0f);
        var chest = new Vector3(0f, 1.35f, 0f);
        Vector3 hips = new(0f, 1f, 0.05f);
        Check("first aid: against the chest or the belly", FirstAid.FromBody(new Vector3(0.2f, 1.4f, 0f), eyes, chest, hips) < 0.21f
            && FirstAid.FromBody(new Vector3(0f, 1f, 0.25f), eyes, chest, hips) < 0.26f);
        Check("first aid: not at the knees, nor above the head", FirstAid.FromBody(new Vector3(0f, 0.5f, 0f), eyes, chest, hips) > 0.42f
            && FirstAid.FromBody(new Vector3(0f, 2.2f, 0f), eyes, chest, hips) > 0.42f);
        Check("first aid: a swimmer lies on their belly", FirstAid.FromBody(new Vector3(0f, 0.1f, -0.7f), Vector3.zero,
            new Vector3(0f, -0.03f, -0.21f), new Vector3(0f, -0.05f, -0.78f)) < 0.2f);
        Check("first aid: with a Seaglide the belly isn't where the neck points", FirstAid.FromBody(new Vector3(0f, 0f, -0.6f), Vector3.zero,
            new Vector3(0f, -0.11f, -0.18f), new Vector3(0f, -0.15f, -0.69f)) < 0.16f);
        Check("first aid: an avatar without a neck does no harm", Near(FirstAid.FromBody(new Vector3(0f, 0f, 1f), eyes, eyes, eyes), Vector3.Distance(new Vector3(0f, 0f, 1f), eyes)));
    }

    private static void Drinks()
    {
        Check("cheers: water and coffee", new[] { TechType.FilteredWater, TechType.DisinfectedWater, TechType.BigFilteredWater,
            TechType.WaterFiltrationSuitWater, TechType.Coffee }.All(Toast.IsDrink));
        Check("cheers: not with a fish", !Toast.IsDrink(TechType.Peeper) && !Toast.IsDrink(TechType.None) && !Toast.IsDrink(TechType.FirstAidKit));
    }

    private static void Dinners()
    {
        Check("dinner: two meals within a minute on one ship", Dinner.IsTogether(100f, 7, 159f, 7, 60f) && Dinner.IsTogether(159f, 7, 100f, 7, 60f));
        Check("dinner: not later, and not on two ships", !Dinner.IsTogether(100f, 7, 161f, 7, 60f) && !Dinner.IsTogether(100f, 7, 110f, 8, 60f));
        Check("dinner: not in the water", !Dinner.IsTogether(100f, 0, 110f, 0, 60f));
        Check("dinner: not before you ate anything", !Dinner.IsTogether(float.NegativeInfinity, 7, 1f, 7, 60f));
        ShipId.Unpack(ShipId.Pack(0, (int)TechType.CookedPeeper), out long none, out int food);
        Check("dinner: a friend hears what was eaten, also in the water", none == 0 && food == (int)TechType.CookedPeeper);
    }

    private static void Logged()
    {
        LogBook.Entry At(int since) => new(since, 3, Deed.Toast, 63, "", "kelpforest", new[] { "Ben", "Anna" });
        Check("log: a toast in words", LogWords.Text(At(2)) == "Cheers! Anna and Ben raised a glass on board 63 m down in the Kelp Forest."
            && LogWords.Text(At(3)) == "Anna and Ben drank to each other 63 m down in the Kelp Forest.");
        var book = new LogBook(Guid.NewGuid());
        book.Add(new LogBook.Entry(1, 1, Deed.Start, 0, "", "", new[] { "Anna" }));
        bool first = book.HasRoomFor(At(10000));
        book.Add(At(10000));
        Check("log: one toast in an evening", first && !book.HasRoomFor(At(10010)) && !book.HasRoomFor(At(10000 + 2 * LogBook.Hour))
            && book.HasRoomFor(At(10000 + 5 * LogBook.Hour)));
        book.Add(At(10003));
        Check("log: both games write it down, and it is there once", book.Shown.Count(entry => entry.Kind == Deed.Toast) == 1);
        Check("log: a toast gets through the mail", LogBook.TryReadMail(book.ToMail(null, false), out LogBook read, out _)
            && read.Shown.Any(entry => entry.Kind == Deed.Toast));
    }

    private static void WithNitrox()
    {
        WireTests.LoadNitrox();
        string missing = "";
        try
        {
            if (!NitroxBridge.Giving.Resolve()) missing = "not resolved";
        }
        catch (Exception e)
        {
            missing = e.Message;
        }
        Check("Nitrox: everything for handing things over was found", missing == "", missing);
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.001f;
}
