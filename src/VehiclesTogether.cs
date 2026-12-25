using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The Seamoth and the Prawn Suit with two players. Each part has its own file.</summary>
internal static class VehiclesTogether
{
    // What a VehicleWork message is about. A number that a HundoBuddy doesn't know is ignored.
    public const byte Zap = 1;
    public const byte Sonar = 2;
    public const byte Rocket = 3;

    public static void Bind(ConfigFile config)
    {
        VehicleLaunch.Bind(config);
        SharedModules.Bind(config);
        RocketCrew.Bind(config);
    }

    public static void Register()
    {
        VehicleLaunch.Register();
        OwnBuzz.Register();
        VehicleHits.Register();
        DrillTogether.Register();
        FriendVehicles.Register();
        SharedModules.Register();
        RocketCrew.Register();
        PeerEvents.Listen(PeerEvents.VehicleWork, Received);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        switch (data)
        {
            case Zap:
                SharedModules.ZapReceived(sender, position);
                break;
            case Sonar:
                SharedModules.SonarReceived(sender, position);
                break;
            case Rocket:
                RocketCrew.Received(sender, position);
                break;
        }
    }

    public static void Tick()
    {
        DrillTogether.Tick();
        FriendVehicles.Tick();
        SharedModules.Tick();
    }

    public static void Reset()
    {
        DrillTogether.Reset();
        SharedModules.Reset();
        RocketCrew.Reset();
    }
}
