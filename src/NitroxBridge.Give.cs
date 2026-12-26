using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What handing a thing to a friend needs from Nitrox.</summary>
    internal static class Giving
    {
        private static bool _resolved, _ok;
        private static MethodInfo _describe;
        private static ConstructorInfo _pickup, _destroyed;
        private static PropertyInfo _bag;
        private static Type _itemsType;
        private static object _items;

        /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
        internal static bool Resolve()
        {
            if (!_resolved && ResolveHome() && ResolveRemote())
            {
                _resolved = true;
                Type id = _entityId.FieldType;
                Type item = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.InventoryItemEntity");
                // The one behind every pickup. It also notes that the thing lies in a bag now. Without that this game can't
                // follow when your friend puts it into a locker. And it stops telling the others where it is in the water.
                _itemsType = Need(Client, "NitroxClient.GameLogic.Items");
                _describe = _itemsType.GetMethod("ConvertToInventoryEntityUntracked", BindingFlags.NonPublic | BindingFlags.Instance,
                                null, new[] { typeof(GameObject), id }, null)
                            ?? throw Missing("Items.ConvertToInventoryEntityUntracked");
                _pickup = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.PickupItem"), item);
                _destroyed = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.EntityDestroyed"), id);
                _bag = Prop(_remotePlayerType, "Inventory");
                if (_bag.PropertyType != typeof(ItemsContainer))
                {
                    throw Missing("RemotePlayer.Inventory");
                }
                SessionEnded += () => _items = null;
                _ok = true;
            }
            return _ok;
        }

        /// <summary>
        /// Puts a thing from your bag into a friend's bag. False when nothing was sent, and then nothing has changed.
        ///
        /// It is the message Nitrox sends when somebody picks something up, with the friend as the one who has it now. The
        /// server writes that down in one go and gives the thing to everyone else's game, so there is no moment in which it
        /// lies around, or in which two of you have it. A battery, its charge and the label come along, as with a pickup.
        /// </summary>
        /// <param name="id">What the thing is called in every game.</param>
        public static bool Give(object remote, Pickupable item, out Guid id)
        {
            id = default;
            object friend = Resolve() ? NitroxBridge.SharedId(BodyOf(remote)) : null;
            object items = friend == null ? null : Locate(_itemsType, ref _items);
            if (items == null || !(_bag.GetValue(remote) is ItemsContainer bag))
            {
                return false;
            }
            object described = _describe.Invoke(items, new[] { item.gameObject, friend });
            if (!TryGetId(item.gameObject, out id) || !Send(_pickup.Invoke(new[] { described })))
            {
                return false;
            }
            try
            {
                bag.UnsafeAdd(new InventoryItem(item)); // A new entry takes the thing out of the bag it was in.
            }
            catch (Exception e)
            {
                // It is your friend's by now, so it must not stay here as well.
                Plugin.LogOnce("give-bag", $"Couldn't move a thing into a friend's bag here, so your game does without it: {e}");
                UnityEngine.Object.Destroy(item.gameObject);
            }
            return true;
        }

        /// <summary>Tells everyone that a thing is used up, as Nitrox does when you eat something.</summary>
        public static bool SendUsedUp(GameObject thing) =>
            Resolve() && NitroxBridge.SharedId(thing) is object id && Send(_destroyed.Invoke(new[] { id }));
    }
}
