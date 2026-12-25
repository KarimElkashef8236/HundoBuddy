using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What the Seaglide needs from Nitrox: its message about torches, and the one about the item in your hand.</summary>
internal static partial class NitroxBridge
{
    private static bool _glideResolved, _glideOk;
    private static ConstructorInfo _torch, _techType;
    private static PropertyInfo _torchId, _torchOn;
    private static MethodInfo _tellHeld;
    private static object _drawAsTool, _drawAsItem;

    /// <summary>Whether this Nitrox has what's needed. Looked up once.</summary>
    internal static bool ResolveGlide()
    {
        if (_glideResolved || !Resolve())
        {
            return _glideOk;
        }
        _glideResolved = true;
        try
        {
            if (!ResolveEntities())
            {
                throw Missing("NitroxEntity");
            }
            Type torch = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.ToggleLights");
            _torch = Ctor(torch, _entityId.FieldType, typeof(bool));
            _torchId = Prop(torch, "Id");
            _torchOn = Prop(torch, "IsOn");
            _tellHeld = _localPlayerType.GetMethod("BroadcastHeldItemChanged") ?? throw Missing("LocalPlayer.BroadcastHeldItemChanged");
            ParameterInfo[] args = _tellHeld.GetParameters(); // Which item, what happened to it, and what kind it is.
            if (args.Length != 3 || args[0].ParameterType != _entityId.FieldType)
            {
                throw Missing("LocalPlayer.BroadcastHeldItemChanged(id, type, techType)");
            }
            _drawAsTool = Enum.Parse(args[1].ParameterType, "DRAW_AS_TOOL");
            _drawAsItem = Enum.Parse(args[1].ParameterType, "DRAW_AS_ITEM");
            _techType = Ctor(args[2].ParameterType, typeof(string));
            _glideOk = true;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"This Nitrox version shares torches in another way, so a friend's Seaglide may still switch yours: {e.Message}");
        }
        return _glideOk;
    }

    /// <summary>Reads Nitrox's message that a torch was switched.</summary>
    public static bool ReadTorch(object packet, out Guid item, out bool on)
    {
        item = default;
        on = false;
        if (packet == null || !ResolveGlide() || _torchId.GetValue(packet) is not object id)
        {
            return false;
        }
        item = (Guid)_idGuid.GetValue(id);
        on = (bool)_torchOn.GetValue(packet);
        return true;
    }

    internal static object TorchPacket(byte[] item, bool on) => _torch.Invoke(new[] { NewId(item), on });

    /// <summary>Tells everyone, with Nitrox's own message, whether this torch is on.</summary>
    public static bool SendTorch(GameObject item, bool on) =>
        ResolveGlide() && ItemId(item) is object id && Send(_torch.Invoke(new[] { id, on }));

    /// <summary>The number Nitrox knows an item by. False when it has none.</summary>
    public static bool TryItemId(GameObject item, out Guid id)
    {
        object shared = ResolveGlide() ? ItemId(item) : null;
        id = shared != null ? (Guid)_idGuid.GetValue(shared) : default;
        return shared != null;
    }

    private static object ItemId(GameObject item)
    {
        Component entity = item ? item.GetComponent(_entityType) : null;
        return entity ? _entityId.GetValue(entity) : null;
    }

    /// <summary>
    /// Tells everyone once more what you hold, the way Nitrox does when you draw it. Whoever shows it already changes
    /// nothing. It is never your first time with that item, so nobody sees you unpack it.
    /// </summary>
    public static bool SendHeld(Pickupable item)
    {
        if (!InSession(out _) || !ResolveGlide() || !item || ItemId(item.gameObject) is not object id
            || Locate(_localPlayerType, ref _localPlayer) is not object local)
        {
            return false;
        }
        object type = item.GetComponent<PlayerTool>() ? _drawAsTool : _drawAsItem;
        _tellHeld.Invoke(local, new[] { id, type, _techType.Invoke(new object[] { item.GetTechType().ToString() }) });
        return true;
    }
}
