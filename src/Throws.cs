using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Throwing what is in your hand, and catching what a friend throws.
///
/// Close your grip on what is in your hand, swing, and open it: it flies the way your hand moved. A throw that goes roughly to
/// a friend goes right to them. They catch it by closing a hand near it, or by holding an open hand in its way.
///
/// This file knows the settings and the messages. What a hand does is in ThrowHands and ThrowCatch, and what flies in Flights.
/// Only the thrower's game decides who has the thing, for the same reason as in HandOver: two games can't both know it.
/// </summary>
internal static class Throws
{
    /// <summary>What a message says. These numbers travel.</summary>
    internal enum Word
    {
        /// <summary>It flies from here with this speed.</summary>
        Flies = 1,
        /// <summary>It lies here now.</summary>
        Lies = 2,
        /// <summary>It isn't there any more: somebody has it, or it is back in the bag.</summary>
        Gone = 3,
        /// <summary>To the thrower: my hand is on it.</summary>
        Caught = 4,
        /// <summary>In the water it is the real thing now, with this name.</summary>
        Real = 5,
        /// <summary>To whoever caught it: it is on its way into your bag, with this name.</summary>
        Yours = 6,
    }

    private const int WordBits = 7, RoomShift = 3, RoomBits = 3, DryBit = 32;
    private const float TellAfter = 2.5f; // Seconds. A newcomer's game has to load first, and to hear what else there is.

    private static readonly HookGuard Trade = new("giving a friend what they caught");
    private static ConfigEntry<bool> _on;
    private static float _tellAt = float.PositiveInfinity;

    public static bool IsOn => _on.Value;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Together", "ThrowAndCatch", true,
            "VR: close your grip on what is in your hand, swing and let go to throw it. Close a hand near something that flies to catch it. "
            + "Turn it off and nothing leaves your hand that way.");
        _on.SettingChanged += (_, _) =>
        {
            if (!_on.Value)
            {
                Flights.AllComeBack("throwing was switched off");
                Reset();
            }
            HandOver.TellAgain();
        };
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Throw, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
        if (Hooks.SubmersedVr)
        {
            ThrowHands.Register();
            ThrowCatch.Register();
        }
    }

    /// <summary>Whether a thing from your bag is flying or lying around, so nothing else may use it.</summary>
    public static bool IsLoose(Pickupable item) => Flights.IsLoose(item);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!_on.Value || !ShipHome.InSession || !Player.main || !Inventory.main || !MainCamera.camera)
        {
            if (Flights.All.Count > 0)
            {
                Reset();
            }
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            foreach (Flight flight in Flights.All)
            {
                if (flight.IsMine && flight.State == FlightState.Lies)
                {
                    TellLies(flight);
                }
            }
        }
        ThrowHands.Tick(now);
        Flights.Tick(now);
        ThrowCatch.Tick(now);
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        ThrowHands.Reset();
        ThrowCatch.Reset();
        Flights.Reset();
        ThrowAim.Reset();
    }

    // ---------- What is sent ----------

    internal static byte Pack(Word word, FlightRoom room, bool dry) =>
        (byte)((int)word | (int)room << RoomShift | (dry ? DryBit : 0));

    /// <summary>False when it is something that only a newer version knows.</summary>
    internal static bool Unpack(byte data, out Word word, out FlightRoom room, out bool dry)
    {
        word = (Word)(data & WordBits);
        int place = data >> RoomShift & RoomBits;
        room = (FlightRoom)place;
        dry = (data & DryBit) != 0;
        return word is >= Word.Flies and <= Word.Yours && place <= (int)FlightRoom.Pod;
    }

    public static void TellFlies(Flight flight)
    {
        Vector3 speed = flight.Path.Begins;
        var rest = new Quaternion(speed.x, speed.y, speed.z, ThrowRules.Pack(flight.Type, flight.Ticket));
        PeerEvents.Send(PeerEvents.Throw, Pack(Word.Flies, flight.Room, flight.Dry), flight.Path.At(0f), rest);
    }

    public static void TellLies(Flight flight)
    {
        var rest = new Quaternion(0f, 0f, 0f, ThrowRules.Pack(flight.Type, flight.Ticket));
        PeerEvents.Send(PeerEvents.Throw, Pack(Word.Lies, flight.Room, flight.Dry), flight.Path.End, rest);
    }

    /// <param name="taker">Who has it now. Null when it is back in your bag, or used up.</param>
    public static void TellGone(Flight flight, ushort? taker) => TellGone(flight.Ticket, taker);

    private static void TellGone(int ticket, ushort? taker) =>
        PeerEvents.Send(PeerEvents.Throw, Pack(Word.Gone, FlightRoom.World, false), new Vector3(ticket, taker ?? -1f, 0f), Quaternion.identity);

    public static void TellReal(Flight flight)
    {
        if (flight.RealId == default)
        {
            TellGone(flight, taker: null); // It has no name. The others see it anyway, only their picture has to go.
            return;
        }
        ItemId.Pack(flight.RealId, flight.Ticket, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.Throw, Pack(Word.Real, flight.Room, flight.Dry), position, rotation);
    }

    public static void TellCaught(Flight flight) =>
        PeerEvents.Send(PeerEvents.Throw, Pack(Word.Caught, flight.Room, flight.Dry),
            new Vector3(HandOver.Address(flight.Thrower, flight.Ticket), (int)flight.Type, 0f), Quaternion.identity);

    // ---------- What arrives ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_on.Value || !Unpack(data, out Word word, out FlightRoom room, out bool dry) || !Player.main || !Inventory.main
            || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        float now = Time.unscaledTime;
        switch (word)
        {
            case Word.Flies when ThrowRules.Unpack(rotation.w, out TechType type, out int ticket):
                Flights.Friends(sender, type, ticket, room, dry, position, new Vector3(rotation.x, rotation.y, rotation.z), now);
                break;
            case Word.Lies when ThrowRules.Unpack(rotation.w, out TechType type, out int ticket):
                Flights.Friends(sender, type, ticket, room, dry, position, null, now);
                break;
            case Word.Gone:
                Flight gone = Flights.Find(sender, (int)position.x);
                ThrowCatch.IsOver(sender, (int)position.x, isMine: position.y == me);
                if (gone != null)
                {
                    Flights.Remove(gone);
                }
                break;
            case Word.Real when ItemId.Unpack(position, rotation, out Guid id, out float number):
                ThrowCatch.IsOver(sender, (int)number, isMine: false);
                if (Flights.Find(sender, (int)number) is { } real)
                {
                    real.RealId = id;
                    real.Goes(FlightState.Real, now);
                }
                break;
            case Word.Caught when HandOver.ReadAddress(position.x, out ushort to, out int ticket) && to == me:
                CaughtBy(sender, me, ticket, (TechType)(int)position.y);
                break;
            case Word.Yours when ItemId.Unpack(position, rotation, out Guid id, out float address)
                && HandOver.ReadAddress(address, out ushort taker, out int ticket) && taker == me:
                ThrowCatch.Comes(sender, ticket, id);
                break;
        }
    }

    /// <summary>A friend has a hand on what you threw. The first one gets it.</summary>
    private static void CaughtBy(ushort friend, ushort me, int ticket, TechType type)
    {
        Flight flight = Flights.Find(me, ticket);
        if (flight == null || flight.State == FlightState.Real || flight.Type != type || !flight.Item)
        {
            TellGone(ticket, taker: null); // Too late. It is back in the bag, or somebody else has it.
            return;
        }
        try
        {
            if (Trade.On && Inventory.main.Contains(flight.Item) && HandOver.Give(friend, flight.Item, out Guid id))
            {
                ItemId.Pack(id, HandOver.Address(friend, ticket), out Vector3 position, out Quaternion rotation);
                PeerEvents.Send(PeerEvents.Throw, Pack(Word.Yours, flight.Room, flight.Dry), position, rotation);
                TellGone(flight, friend);
                Flights.Remove(flight);
                Haptics.Buzz(Haptics.Hand.Both, 0.05f, 100f, 0.5f);
                HandLog.Say("a throw was caught", $"a friend has the {type}.");
                return;
            }
        }
        catch (Exception e)
        {
            Trade.Failed(e);
        }
        Flights.ComesBack(flight, "it couldn't be given to a friend");
    }
}
