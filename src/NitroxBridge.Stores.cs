using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What StoreNet and ItemCrossing need from Nitrox: the message that says where a thing is now.</summary>
    internal static class Stores
    {
        private static bool _resolved, _ok;
        private static ConstructorInfo _move, _usedUp;
        private static PropertyInfo _movedThing, _movedTo, _isSuppressed, _bag;
        private static MethodInfo _ownerOf;

        /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
        internal static bool Resolve()
        {
            if (!_resolved && ResolveHome() && ResolveRemote())
            {
                _resolved = true;
                Type id = _entityId.FieldType;
                Type move = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.EntityReparented");
                _move = Ctor(move, id, id);
                _usedUp = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.EntityDestroyed"), id);
                _movedThing = Prop(move, "Id");
                _movedTo = Prop(move, "NewParentId");
                _isSuppressed = Need(Client, "NitroxClient.Communication.PacketSuppressor`1").MakeGenericType(move)
                    .GetProperty("IsSuppressed", BindingFlags.Public | BindingFlags.Static)
                    ?? throw Missing("PacketSuppressor.IsSuppressed");
                _ownerOf = Need(Client, "NitroxClient.GameLogic.Helper.InventoryContainerHelper")
                    .GetMethod("TryGetOwnerId", new[] { typeof(Transform), id.MakeByRefType() })
                    ?? throw Missing("InventoryContainerHelper.TryGetOwnerId");
                _bag = Prop(_remotePlayerType, "Inventory");
                if (_bag.PropertyType != typeof(ItemsContainer))
                {
                    throw Missing("RemotePlayer.Inventory");
                }
                _ok = true;
            }
            return _ok;
        }

        /// <summary>Nitrox is there, but you play alone. Then there is nobody to tell anything.</summary>
        public static bool IsAlone() => NitroxBridge.Resolve() && !(_multiplayerMain.GetValue(null) as UnityEngine.Object);

        /// <summary>Whether what happens to things right now comes from a message, and not from this game's player.</summary>
        public static bool IsTold() => Resolve() && (bool)_isSuppressed.GetValue(null);

        /// <summary>Reads an EntityReparented packet.</summary>
        public static bool ReadMove(object packet, out Guid thing, out Guid to)
        {
            thing = to = default;
            if (packet == null || !Resolve() || !(_movedThing.GetValue(packet) is object id)
                || !(_movedTo.GetValue(packet) is object parent))
            {
                return false;
            }
            thing = (Guid)_idGuid.GetValue(id);
            to = (Guid)_idGuid.GetValue(parent);
            return true;
        }

        internal static object MovePacket(Guid thing, Guid to) =>
            _move.Invoke(new[] { NewId(thing.ToByteArray()), NewId(to.ToByteArray()) });

        /// <summary>What Nitrox calls the locker or the player that this belongs to. That is what a message names.</summary>
        public static bool TryGetOwner(ItemsContainer box, out Guid owner)
        {
            object[] args = { box.tr, null };
            bool found = box.tr && Resolve() && (bool)_ownerOf.Invoke(null, args) && args[1] != null;
            owner = found ? (Guid)_idGuid.GetValue(args[1]) : default;
            return found;
        }

        /// <summary>Tells everyone where a thing is, as Nitrox does when you put it there.</summary>
        public static bool SayWhere(Guid thing, ItemsContainer box) =>
            TryGetOwner(box, out Guid owner) && Send(MovePacket(thing, owner));

        internal static object UsedUpPacket(Guid thing) => _usedUp.Invoke(new[] { NewId(thing.ToByteArray()) });

        /// <summary>
        /// Tells everyone that a thing is used up, as Nitrox does when you craft with something out of your bag. The server
        /// forgets it and takes it out of every other game, wherever it is there.
        /// </summary>
        public static bool SayUsedUp(Guid thing) => Resolve() && Send(UsedUpPacket(thing));

        /// <summary>A friend's bag, as this game sees it.</summary>
        public static ItemsContainer BagOf(object remote) =>
            remote != null && Resolve() ? _bag.GetValue(remote) as ItemsContainer : null;
    }
}
