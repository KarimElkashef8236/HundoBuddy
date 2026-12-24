using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Smoke in the Cyclops: it belongs to a room, and it is thinner near the floor.
///
/// The game knows which room you are in from walking into it. Nitrox takes your character's body out of the ship's
/// physics while you are aboard, so the game never noticed, and thought you were in the lower storage room all the
/// time. You saw the smoke of that room wherever you stood: clear air next to a fire, or fog in a clean cabin. This
/// looks up the room by where you are.
///
/// The game also hurts you once for every smoky room of the ship, whichever you are in. Now only for yours.
/// </summary>
internal static class ShipSmoke
{
    private const float LookEvery = 0.5f;
    private const float Harmful = 0.5f; // The game's own limit.
    private const int MaxFailures = 5;

    // The game puts your eyes this far above the deck, and VR adds how far your real head has moved since you last
    // recentered the view. So a seated player starts at the same height as one who stands.
    private const float EyeHeight = 1.5f;
    internal const float SmokeAbove = 1.4f, ClearBelow = 1.05f, LeastSmoke = 0.2f;
    private const float Glide = 0.3f;

    private struct Room
    {
        public CyclopsRooms Name;
        public Collider Space;
    }

    private static readonly List<Room> Rooms = new();
    private static SubRoot _ship;
    private static SubFire _smoke;
    private static float _nextLook;
    private static bool _hurt;
    private static float _damage;
    private static Vector3 _from;
    private static float _share = 1f;
    private static int _roomFailures, _duckFailures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "SubFire", "SmokeSimulation", typeof(ShipSmoke),
            prefix: nameof(Smoke_Prefix), postfix: nameof(Smoke_Postfix), transpiler: nameof(Smoke_Transpiler));
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "CyclopsSmokeScreenFXController", "Update", typeof(ShipSmoke), postfix: nameof(SmokeScreen_Postfix));
        }
    }

    public static void Tick()
    {
        if (_roomFailures > MaxFailures)
        {
            return;
        }
        try
        {
            LookAround();
        }
        catch (Exception e)
        {
            RoomFailed(e);
        }
    }

    public static void Reset()
    {
        Rooms.Clear();
        _ship = null;
        _smoke = null;
        _hurt = false;
        _share = 1f;
    }

    // ---------- Which room you are in ----------

    private static void LookAround()
    {
        Player player = Player.main;
        SubRoot ship = player ? player.currentSub : null;
        if (!ship || !ship.isCyclops)
        {
            return;
        }
        if (!ReferenceEquals(ship, _ship))
        {
            _ship = ship;
            _nextLook = 0f;
            FindRooms(ship);
        }
        if (!_smoke || Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        Vector3 position = player.transform.position;
        foreach (Room room in Rooms)
        {
            if (room.Space && UWE.Utils.IsInsideCollider(room.Space, position))
            {
                _smoke.SetPlayerRoom(room.Name);
                return;
            }
        }
        // Between two rooms, on a ladder for example, you are still in the last one.
    }

    private static void FindRooms(SubRoot ship)
    {
        Rooms.Clear();
        _smoke = ship.GetComponent<SubFire>();
        if (!_smoke)
        {
            return;
        }
        foreach (Transform place in _smoke.fireSpawnsRoot)
        {
            if (place.TryGetComponent(out RoomLinks links) && place.TryGetComponent(out Collider space))
            {
                Rooms.Add(new Room { Name = links.room, Space = space });
            }
        }
        if (Rooms.Count == 0)
        {
            Plugin.LogOnce("smoke-rooms", "Couldn't find the rooms of this Cyclops, so the smoke you see may be that of another room.");
        }
    }

    // ---------- What smoke does to you ----------

    // SubFire.SmokeSimulation runs every three seconds. Its call that hurts you, once per smoky room, only takes a note
    // now. Afterwards you are hurt once, if it is your room.
    public static IEnumerable<CodeInstruction> Smoke_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo hurt = AccessTools.Method(typeof(LiveMixin), nameof(LiveMixin.TakeDamage));
        List<CodeInstruction> calls = code.FindAll(i => (i.opcode == OpCodes.Callvirt || i.opcode == OpCodes.Call) && Equals(i.operand, hurt));
        if (calls.Count == 1)
        {
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(ShipSmoke), nameof(NoteDamage));
        }
        else
        {
            Plugin.LogOnce("smoke-damage", "This game version deals smoke damage in another way, so smoke anywhere in the Cyclops still hurts you.");
        }
        return code;
    }

    /// <summary>In the place of LiveMixin.TakeDamage, with the same arguments.</summary>
    internal static bool NoteDamage(LiveMixin player, float damage, Vector3 from, DamageType type, GameObject dealer)
    {
        _hurt = true;
        _damage = damage;
        _from = from;
        return false;
    }

    public static void Smoke_Prefix() => _hurt = false;

    public static void Smoke_Postfix(Dictionary<CyclopsRooms, SubFire.RoomFire> ___roomFires, CyclopsRooms ___playerCurrentRoom)
    {
        if (!_hurt)
        {
            return;
        }
        _hurt = false;
        try
        {
            if (___roomFires.TryGetValue(___playerCurrentRoom, out SubFire.RoomFire room) && room.smokeValue > Harmful)
            {
                Player.main.GetComponent<LiveMixin>().TakeDamage(_damage, _from, DamageType.Smoke);
            }
        }
        catch (Exception e)
        {
            RoomFailed(e);
        }
    }

    private static void RoomFailed(Exception e)
    {
        _roomFailures++;
        Plugin.LogOnce("smoke-room", $"Couldn't work out the smoke in your room of the Cyclops: {e}");
    }

    // ---------- Ducking, in VR ----------

    // Postfix on CyclopsSmokeScreenFXController.Update, which has just set how thick the smoke before your eyes is.
    // This only ever makes it thinner.
    public static void SmokeScreen_Postfix(CyclopsSmokeScreenFX ___fx)
    {
        if (_duckFailures > MaxFailures || !___fx || !___fx.enabled || !ShipFires.DuckUnderSmoke.Value)
        {
            return;
        }
        try
        {
            Camera camera = MainCamera.camera;
            if (camera)
            {
                _share = Follow(_share, SmokeShare(EyeHeight + camera.transform.localPosition.y), Time.deltaTime);
                ___fx.intensity *= _share;
            }
        }
        catch (Exception e)
        {
            _duckFailures++;
            Plugin.LogOnce("smoke-duck", $"Couldn't thin the smoke while you duck: {e}");
        }
    }

    /// <summary>How much of the smoke is left with your head this high over the deck, in metres.</summary>
    internal static float SmokeShare(float head) =>
        Mathf.Lerp(LeastSmoke, 1f, Mathf.SmoothStep(0f, 1f, (head - ClearBelow) / (SmokeAbove - ClearBelow)));

    /// <summary>Glides to the wanted value at the same pace at every frame rate.</summary>
    internal static float Follow(float now, float wanted, float frame) => wanted + (now - wanted) * Mathf.Exp(-Mathf.Max(frame, 0f) / Glide);
}
