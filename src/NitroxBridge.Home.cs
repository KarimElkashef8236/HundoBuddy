using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

// Nitrox's ids of ships, cabinets and frames, and the two messages ShipHome sends that Nitrox knows itself.
internal static partial class NitroxBridge
{
    private static bool _homeResolved, _homeOk;
    private static ConstructorInfo _serverCommand, _cabinetClicked;
    private static PropertyInfo _permissions;
    private static byte _mayChangeTime;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveHome()
    {
        if (!_homeResolved && ResolveEntities())
        {
            _homeResolved = true;
            _serverCommand = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.ServerCommand"), typeof(string));
            _cabinetClicked = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.MedicalCabinetClicked"),
                _entityId.FieldType, typeof(bool), typeof(bool), typeof(float));
            _permissions = Prop(_localPlayerType, "Permissions");
            // The server's own rule for its "time" command, see TimeCommand.
            _mayChangeTime = Convert.ToByte(Enum.Parse(_permissions.PropertyType, "MODERATOR"));
            _homeOk = true;
        }
        return _homeOk;
    }

    /// <summary>The id Nitrox shares this object under. False when it has none, as Nitrox's invisible copy of a ship.</summary>
    public static bool TryGetId(GameObject thing, out Guid id)
    {
        id = default;
        Component entity = ResolveHome() && thing ? thing.GetComponent(_entityType) : null;
        if (!entity || !(_entityId.GetValue(entity) is object nitroxId))
        {
            return false;
        }
        id = (Guid)_idGuid.GetValue(nitroxId);
        return true;
    }

    /// <summary>The object with this id, or null when it isn't in this world.</summary>
    public static GameObject FindObject(Guid id)
    {
        if (!ResolveHome())
        {
            return null;
        }
        object[] args = { NewId(id.ToByteArray()), null };
        return (bool)_tryGetObject.Invoke(null, args) ? args[1] as GameObject : null;
    }

    /// <summary>Whether the server lets this player change the time. Whoever plays on the PC with the server may.</summary>
    public static bool MayChangeTime()
    {
        object local = ResolveHome() ? Locate(_localPlayerType, ref _localPlayer) : null;
        return local != null && Convert.ToByte(_permissions.GetValue(local)) >= _mayChangeTime;
    }

    /// <summary>The same as typing a slash and this in Nitrox's chat. The server checks whether the player may.</summary>
    public static bool SendServerCommand(string command) => ResolveHome() && Send(ServerCommandPacket(command));

    internal static object ServerCommandPacket(string command) => _serverCommand.Invoke(new object[] { command });

    /// <summary>Tells the others about a medical cabinet, as Nitrox does when you use one.</summary>
    public static bool SendCabinet(Guid id, bool doorOpen, bool hasMedKit, float nextAt) =>
        ResolveHome() && Send(CabinetPacket(id, doorOpen, hasMedKit, nextAt));

    internal static object CabinetPacket(Guid id, bool doorOpen, bool hasMedKit, float nextAt) =>
        _cabinetClicked.Invoke(new[] { NewId(id.ToByteArray()), doorOpen, hasMedKit, nextAt });
}
