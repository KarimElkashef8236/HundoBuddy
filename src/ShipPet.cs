using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A pet for the ship: eggs that hatch aboard (EggTank, TankView, EggRescue), and a cuddlefish that you can call
/// (PetCall), feed (PetMeal) and give a high five (PetFive), and that swims along with the ship (PetEscort).
/// </summary>
internal static class ShipPet
{
    /// <summary>What a message is about. It carries the id of a tank or a fish, and up to 40 bits more.</summary>
    public const byte Hatched = 1, Called = 2, Fed = 3, Five = 4;

    public static void Bind(ConfigFile config)
    {
        EggTank.Bind(config);
        PetEscort.Bind(config);
        PetCall.Bind(config);
        PetMeal.Bind(config);
        PetFive.Bind(config);
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.ShipPet, Received);
        EggTank.Register();
        EggRescue.Register();
        PetMeal.Register();
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        EggTank.Tick();
        TankView.Tick();
        EggRescue.Tick();
        PetEscort.Tick();
        PetCall.Tick();
        PetMeal.Tick();
        PetFive.Tick();
        PetSteer.Tick();
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        EggTank.Reset();
        TankView.Reset();
        EggRescue.Reset();
        PetEscort.Reset();
        PetCall.Reset();
        PetMeal.Reset();
        PetSteer.Leave();
    }

    public static void Send(byte kind, Guid about, long extra = 0)
    {
        WorldNews.Pack(about, extra, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.ShipPet, kind, position, rotation);
    }

    private static void Received(ushort sender, byte kind, Vector3 position, Quaternion rotation)
    {
        if (!WorldNews.TryUnpack(position, rotation, out Guid about, out long extra))
        {
            return;
        }
        switch (kind) // One this version doesn't know comes from a newer one.
        {
            case Hatched:
                EggTank.Heard(about, extra);
                break;
            case Called:
                PetCall.Heard(about);
                break;
            case Fed:
                PetMeal.Heard(about);
                break;
            case Five:
                PetFive.Heard(about);
                break;
        }
    }
}
