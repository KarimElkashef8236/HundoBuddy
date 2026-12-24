using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipSystems, ShipPlaces and ShipBites can be tried without the game.</summary>
internal static class ShipSystemsTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    public static void Run()
    {
        Reactor();
        Joining();
        DryRooms();
        Bites();
        WithNitrox();
    }

    private static void Reactor()
    {
        Check("ship: the reactor charges in one game when everyone is aboard", !ShipSystems.ChargesHere(1, 1) && !ShipSystems.ChargesHere(3, 3));
        Check("ship: it still charges when the player whose game does it may be far away",
            ShipSystems.ChargesHere(0, 0) && ShipSystems.ChargesHere(1, 0) && ShipSystems.ChargesHere(2, 1));
    }

    private static void Joining()
    {
        Vector3 desk = new(1.1f, 0.8f, -13f), lower = new(0.1f, -4.41f, -14f), engine = new(0.4f, -3.2f, 8f);
        Check("ship: you join where you left, on both decks", ShipPlaces.JoinAt(desk) == desk && ShipPlaces.JoinAt(lower) == lower && ShipPlaces.JoinAt(engine) == engine);
        // What the server stores while you drive, and where the game puts you when you let go of the wheel.
        Check("ship: you don't join in the pilot's seat",
            ShipPlaces.JoinAt(new Vector3(-0.05f, 0.97f, -23.54f)) == ShipPlaces.BehindHelm && ShipPlaces.JoinAt(new Vector3(-0.05f, 0.99f, -23.7f)) == ShipPlaces.BehindHelm);
        var nowhere = new Vector3?[]
        {
            null, Vector3.zero, new Vector3(400, -80, 1200), new Vector3(0, -4.4f, -21.3f), new Vector3(0, -4.5f, -7f), new Vector3(0, float.NaN, -14f), new Vector3(0, 9, 0),
        };
        Check("ship: an unknown or wet place becomes the ship's entry", nowhere.All(p => ShipPlaces.JoinAt(p) == ShipPlaces.Entry));
        Check("ship: the places HundoBuddy picks are places to stand",
            ShipPlaces.JoinAt(ShipPlaces.Entry) == ShipPlaces.Entry && ShipPlaces.JoinAt(ShipPlaces.BehindHelm) == ShipPlaces.BehindHelm);
        Vector3 respawn = ShipPlaces.OutOfTheFloor(new Vector3(-0.2f, -5.06f, -15.72f));
        Check("ship: you respawn on the floor, not in it", respawn == ShipPlaces.Entry && ShipPlaces.OutOfTheFloor(desk) == desk);
    }

    private static void DryRooms()
    {
        static bool Dry(Vector3 p) => ShipPlaces.DryRoom(p, p) != null;

        // Where the game puts you after climbing in or up, and in the middle of rooms.
        Vector3[] inside = { new(0.03f, -4.41f, -18.86f), new(-0.52f, -4.4f, -18.46f), new(-0.21f, 1.18f, -18.82f), new(0, 0.8f, -13), new(0, 0.8f, -1), new(0, -4.4f, 0) };
        Check("ship: you are put aboard in its dry rooms", inside.All(Dry));

        // From the ship's own prefab: the hatches with their triggers and end points, the bay, and places on the hull
        // where lava larvae hold on.
        Vector3[] wet =
        {
            new(0.01f, -6.14f, -21.38f), new(-0.04f, -6.95f, -21.65f), new(-0.06f, -4.09f, -21.25f), new(-0.04f, -4.43f, -20.14f), new(0, -7.37f, -21.41f),
            new(-0.05f, -0.05f, -7.01f), new(-0.05f, -7.12f, -7.01f), new(0, -4, -7), new(0, -3.79f, -7.03f), new(0, 0.6f, -7),
        };
        Vector3[] hull =
        {
            new(1.57f, -4.17f, -17.01f), new(-1.49f, -5.2f, -11.6f), new(1.29f, -5.73f, -10.94f), new(1.5f, -2.34f, 8.16f), new(-1.41f, -3.47f, 6.69f),
            new(-2.87f, -1.53f, -20.03f), new(2.2f, -2.18f, -22.27f), new(-0.04f, -4.86f, -23.26f), new(-0.95f, -6.52f, -2.91f), new(3.56f, 0.71f, -21.88f),
            new(-1.92f, -0.06f, -25.4f), new(-1.6f, 2.16f, -25.29f), new(-0.04f, 3.23f, -24.88f), new(2.32f, 2.66f, -23.89f), new(-3.33f, 0.66f, 9.15f),
            new(-1.94f, 2.59f, 13.67f), new(1.47f, 3.29f, 11.04f), new(2.45f, -0.05f, 13.55f), new(-2.45f, 3.81f, -16.83f), new(2.44f, 3.78f, -15.2f),
            new(2.91f, 2.34f, 2.37f), new(3.21f, -0.99f, -6.67f), new(-2.81f, -1.38f, -0.29f), new(-3.28f, 2.3f, -3.51f),
        };
        Check("ship: not in the dive chamber, the bay or a hatch", !wet.Any(Dry));
        bool clear = true;
        foreach (Vector3 p in hull)
        {
            // Half a metre around it as well: about as far as you can lean, or be pushed.
            for (int i = 0; i < 27; i++) clear &= !Dry(p + new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1) * 0.5f);
        }
        Check("ship: not outside, even right against the hull", clear);
        Vector3 room = new(0, 0.8f, -13);
        Check("ship: your body and your head both have to be in", ShipPlaces.DryRoom(room, room + Vector3.up * 0.4f) != null
            && ShipPlaces.DryRoom(room, room + Vector3.up * 2) == null && ShipPlaces.DryRoom(room + Vector3.right * 4, room) == null
            && ShipPlaces.DryRoom(new Vector3(0, float.NaN, -13), room) == null);
    }

    private static void Bites()
    {
        bool same = true;
        foreach (float damage in new[] { 30f, 40f, 50f, 85f, 250f })
        {
            foreach (bool electric in new[] { false, true })
            {
                ShipBites.Unpack(ShipBites.Pack(damage, electric), out float got, out bool kind);
                same &= kind == electric && Math.Abs(got - damage) <= 1f;
            }
        }
        Check("bites: one arrives as hard as it was, and of the same kind", same);
        ShipBites.Unpack(ShipBites.Pack(9999f, false), out float most, out bool shock);
        Check("bites: the damage in a message has an end", most == 254f && !shock);

        bool ids = true;
        for (int i = 0; i < 1000; i++)
        {
            Guid biter = Guid.NewGuid(), ship = Guid.NewGuid();
            ShipBites.PackIds(biter, ship, out Vector3 p, out Quaternion r);
            ids &= ShipBites.UnpackIds(p, r, out Guid gotBiter, out byte[] start) && gotBiter == biter && ShipBites.StartsWith(ship, start) && !ShipBites.StartsWith(Guid.NewGuid(), start);
        }
        Check("bites: which creature and which ship fit in a message", ids);
        Check("bites: numbers that can't be ids are refused",
            !ShipBites.UnpackIds(new Vector3(-1, 0, 0), default, out _, out _) && !ShipBites.UnpackIds(new Vector3(0, float.NaN, 0), default, out _, out _)
            && !ShipBites.UnpackIds(default, new Quaternion(0, 0, 0, 1e9f), out _, out _));

        var last = new Dictionary<Guid, float>();
        Guid one = Guid.NewGuid(), two = Guid.NewGuid();
        Check("bites: a creature bites no faster than the game lets it",
            ShipBites.InTime(last, one, 10f) && !ShipBites.InTime(last, one, 10.5f) && ShipBites.InTime(last, two, 10.5f) && ShipBites.InTime(last, one, 12f));
        for (int i = 0; i < 500; i++) ShipBites.InTime(last, Guid.NewGuid(), 20f + i);
        Check("bites: creatures from long ago are forgotten", last.Count <= 33, last.Count.ToString());
    }

    // The same, with Nitrox's own code and packets.
    private static void WithNitrox()
    {
        WireTests.LoadNitrox();
        string missing = "";
        try
        {
            if (!(NitroxBridge.Systems.ResolvePawns() & NitroxBridge.Systems.ResolveJoining() & NitroxBridge.Systems.ResolveBites())) missing = "not resolved";
        }
        catch (Exception e)
        {
            missing = e.Message;
        }
        Check("Nitrox: everything for walking, joining and bites aboard was found", missing == "", missing);
        Check("game: the way to turn the sonar off was found", Hooks.FindType("Assembly-CSharp", "CyclopsSonarButton")?.GetMethod("TurnOffSonar", Any)?.GetParameters().Length == 0);

        object battery = Activator.CreateInstance(GameLogic("Entities.Metadata.BatteryMetadata"), 41.02f);
        NitroxBridge.Systems.SetCharge(battery, 40.98f);
        Check("ship: a battery's message gets the new charge", (float)battery.GetType().GetProperty("Charge").GetValue(battery) == 40.98f);

        Type packets = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packets.GetMethod("InitSerializer", Any).Invoke(null, null);
        bool arrive = true;
        for (int i = 0; i < 200; i++)
        {
            Guid biter = Guid.NewGuid(), bitten = Guid.NewGuid();
            ShipBites.PackIds(biter, bitten, out Vector3 p, out Quaternion r);
            object sent = NitroxBridge.EventPacket(HandCodec.EncodeEvent(PeerEvents.Bite, 2, 20), p, r);
            object got = packets.GetMethod("Deserialize", new[] { typeof(byte[]) }).Invoke(null, new[] { packets.GetMethod("Serialize", Type.EmptyTypes).Invoke(sent, null) });
            NitroxBridge.ReadEvent(got, out p, out r);
            arrive &= ShipBites.UnpackIds(p, r, out Guid gotBiter, out byte[] start) && gotBiter == biter && ShipBites.StartsWith(bitten, start);
        }
        Check("bites: both ids survive the trip in Nitrox's own packet", arrive);

        object me = NewId(), ship = NewId(), place = Activator.CreateInstance(Hooks.FindType("Nitrox.Model", "Nitrox.Model.DataStructures.Unity.NitroxVector3"), 0.5f, -4.4f, -14f);
        object packet = Packet(me, ship, Entity(ship, null, Entity(NewId(), null), Entity(me, place)), Entity(NewId(), null));
        Check("ship: the server's place for you aboard is read", NitroxBridge.Systems.ReadPlaceAboard(packet, out Vector3 read) && read == new Vector3(0.5f, -4.4f, -14f), read.ToString());
        NitroxBridge.Systems.SetJoiningPlace(packet, new Vector3(100, -200, 300));
        Check("ship: Nitrox gets the new place to join at", packet.GetType().GetProperty("PlayerSpawnData").GetValue(packet).Equals(
            Activator.CreateInstance(place.GetType(), 100f, -200f, 300f)));
        Check("ship: no place when you left outside, or the ship doesn't list you",
            !NitroxBridge.Systems.ReadPlaceAboard(Packet(me, null, Entity(ship, null, Entity(me, place))), out _)
            && !NitroxBridge.Systems.ReadPlaceAboard(Packet(me, ship, Entity(ship, null), Entity(me, place)), out _)
            && !NitroxBridge.Systems.ReadPlaceAboard(Packet(me, ship), out _));
    }

    private static Type GameLogic(string name) => Hooks.FindType("Nitrox.Model.Subnautica", "Nitrox.Model.Subnautica.DataStructures.GameLogic." + name);

    private static object NewId() => Activator.CreateInstance(Hooks.FindType("Nitrox.Model", "Nitrox.Model.DataStructures.NitroxId"), Guid.NewGuid().ToByteArray());

    private static void Set(object on, string property, object value)
    {
        for (Type type = on.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetField($"<{property}>k__BackingField", Any | BindingFlags.DeclaredOnly) is FieldInfo field)
            {
                field.SetValue(on, value);
                return;
            }
        }
        throw new MissingFieldException(on.GetType().Name, property);
    }

    private static IList Entities(params object[] entities)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(GameLogic("Entity")));
        foreach (object entity in entities) list.Add(entity);
        return list;
    }

    private static object Entity(object id, object place, params object[] children)
    {
        object entity = FormatterServices.GetUninitializedObject(GameLogic(children.Length > 0 ? "Entities.VehicleEntity" : "Entities.PlayerEntity"));
        object transform = FormatterServices.GetUninitializedObject(entity.GetType().GetProperty("Transform").PropertyType);
        if (place != null) transform.GetType().GetField("LocalPosition").SetValue(transform, place);
        Set(entity, "Id", id);
        Set(entity, "Transform", transform);
        Set(entity, "ChildEntities", Entities(children));
        return entity;
    }

    private static object Packet(object me, object ship, params object[] entities)
    {
        object packet = FormatterServices.GetUninitializedObject(Hooks.FindType("Nitrox.Model.Subnautica", "Nitrox.Model.Subnautica.Packets.InitialPlayerSync"));
        Set(packet, "PlayerGameObjectId", me);
        Set(packet, "GlobalRootEntities", Entities(entities));
        if (ship != null)
        {
            object aboard = Activator.CreateInstance(packet.GetType().GetProperty("PlayerSubRootId").PropertyType);
            Set(aboard, "Value", ship);
            Set(packet, "PlayerSubRootId", aboard);
        }
        return packet;
    }
}
