using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Getting out of a Seamoth or a Prawn Suit in VR.
///
/// The game puts you three metres away in a random direction and turns your whole body to a point ahead of the vehicle,
/// up or down with its nose, and then levels you over half a second. Your headset hangs on that body, so the horizon
/// tipped over and swung back.
///
/// Now there is a blink of black, you come out on the side you look to if there is room, facing the way the vehicle
/// does, and level from the first moment. The same goes for a vehicle that breaks around you.
///
/// Your body is only touched when you leave a vehicle for the sea. Docking has already taken you out of it by then.
/// </summary>
internal static class VehicleExit
{
    private static readonly HookGuard Guard = new("getting out of a vehicle in VR");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Player", "ExitLockedMode", typeof(VehicleExit), prefix: nameof(Exit_Prefix), postfix: nameof(Exit_Postfix));
        Hooks.Add(Hooks.Game, "Player", "SpawnNearby", typeof(VehicleExit), prefix: nameof(SpawnNearby_Prefix));
    }

    // The original forgets the vehicle on the way.
    public static void Exit_Prefix(Player __instance, out Vehicle __state) => __state = __instance.currentMountedVehicle;

    public static void Exit_Postfix(Player __instance, Vehicle __state, bool __result, bool __runOriginal)
    {
        if (!__state || !__result || !__runOriginal || !Guard.On)
        {
            return;
        }
        try
        {
            ViewFade.Dark(stay: false);
            Transform vehicle = __state.transform;
            __instance.transform.rotation = Quaternion.Euler(0f, ShipLadders.Yaw(Heading(vehicle.forward, vehicle.up)), 0f);
            if (MainCameraControl.main)
            {
                MainCameraControl.main.rotationX = MainCameraControl.main.rotationY = 0f;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on Player.SpawnNearby(radius, thing to ignore). The original tries ten random directions, and still does
    // when there is no room on either side.
    public static bool SpawnNearby_Prefix(Player __instance, float __0, GameObject __1, ref bool __result)
    {
        Vehicle vehicle = __instance.currentMountedVehicle;
        if (!Guard.On || !__1 || !vehicle || !ReferenceEquals(vehicle.gameObject, __1))
        {
            return true;
        }
        try
        {
            Vector3 from = __instance.transform.position;
            Vector3 side = ToTheRight(Heading(vehicle.transform.forward, vehicle.transform.up)) * __0;
            if (MainCamera.camera && Vector3.Dot(MainCamera.camera.transform.forward, side) < 0f)
            {
                side = -side;
            }
            if (!IsFree(__instance, from + side, __1))
            {
                side = -side;
                if (!IsFree(__instance, from + side, __1))
                {
                    return true;
                }
            }
            __instance.transform.parent = null;
            __instance.SetPosition(from + side);
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    private static bool IsFree(Player player, Vector3 place, GameObject vehicle) =>
        player.playerController.WayToPositionClear(place, vehicle, ignoreLiving: true);

    /// <summary>
    /// Which way a vehicle faces over the ground. One that stands on its nose or its tail doesn't say, but its roof does:
    /// it leans to where the nose came from.
    /// </summary>
    internal static Vector3 Heading(Vector3 forward, Vector3 up)
    {
        Vector3 heading = forward.x * forward.x + forward.z * forward.z > 0.01f ? forward : forward.y > 0f ? -up : up;
        heading.y = 0f;
        float length = heading.magnitude;
        return length > 0.001f ? heading / length : Vector3.forward;
    }

    /// <summary>A quarter turn to the right over the ground.</summary>
    internal static Vector3 ToTheRight(Vector3 heading) => new(heading.z, 0f, -heading.x);
}
