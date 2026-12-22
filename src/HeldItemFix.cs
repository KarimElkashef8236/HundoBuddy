using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes a tool show up in another player's hand when they draw it right after picking it up.
///
/// When a player picks up a loose item, the server tells everyone else to delete their copy and spawn a new one
/// in that player's inventory, which takes at least a frame. Picking up a tool with empty hands also draws it at
/// once, so the "drew a tool" message arrives while the old copy is on its way out and has no inventory link.
/// Nitrox 1.8.1 then throws (or, if the item is already gone, silently gives up), and the avatar's hand stays
/// empty until the tool is put away and drawn again.
///
/// This holds such a draw until the new copy is there, then lets Nitrox handle it as usual. Nitrox's own
/// development version fixes it the same way.
/// </summary>
internal static class HeldItemFix
{
    // The new copy can take several seconds to spawn while the game is busy loading an area. Waiting longer
    // than needed costs nothing: putting the tool away or drawing another one ends the wait.
    private const float Patience = 10f;
    private const int MaxFailures = 5;

    private static readonly HeldItemQueue Queue = new(Patience);
    private static readonly Func<object, bool> Ready = NitroxBridge.HeldItemReady;
    private static readonly Action<object> Apply = Replay;
    private static readonly Action<ushort> GaveUp = player =>
        Plugin.Verbose($"The item player {player} drew never appeared here, so it isn't shown in their hand.");

    private static object _processor;
    private static MethodBase _process;
    private static object[] _args;
    private static bool _replaying, _subscribed;
    private static int _failures;

    // Prefix on NitroxClient...PlayerHeldItemChangedProcessor.Process(PlayerHeldItemChanged).
    public static bool Process_Prefix(object __instance, MethodBase __originalMethod, object __0)
    {
        if (_replaying || _failures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.ReadHeldItem(__0, out ushort player, out Guid item, out bool isDraw))
            {
                return true;
            }
            if (!_subscribed)
            {
                _subscribed = true;
                NitroxBridge.SessionEnded += Queue.Clear;
            }
            _processor = __instance;
            _process = __originalMethod;
            return Queue.Offer(player, item, isDraw, __0, Ready, Time.unscaledTime);
        }
        catch (Exception e)
        {
            Fail(e);
            return true;
        }
    }

    /// <summary>Called every frame by the plugin.</summary>
    public static void Tick()
    {
        if (Queue.Count == 0)
        {
            return;
        }
        try
        {
            Queue.Tick(Time.unscaledTime, Ready, Apply, GaveUp);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private static void Replay(object packet)
    {
        if (!NitroxBridge.ReadHeldItem(packet, out ushort player, out _, out _) || NitroxBridge.FindRemote(player) == null)
        {
            return; // They left while the tool was on its way.
        }
        _replaying = true;
        _args ??= new object[1];
        try
        {
            _args[0] = packet;
            _process.Invoke(_processor, _args);
            Plugin.Verbose("Showed a tool in another player's hand once it had spawned.");
        }
        finally
        {
            _replaying = false;
            _args[0] = null;
        }
    }

    private static void Fail(Exception e)
    {
        if (++_failures > MaxFailures)
        {
            Queue.Clear();
        }
        Plugin.LogOnce("held-item", $"Showing another player's tool failed; Nitrox handles it alone after repeated failures. {e}");
    }
}
