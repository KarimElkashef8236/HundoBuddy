using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What ItemMaker needs from Nitrox to make a thing that everyone gets.</summary>
    internal static class Machines
    {
        private static bool _resolved, _ok;
        private static Type _itemsType;
        private static FieldInfo _pickingUp;
        private static MethodInfo _spawn;
        private static object _items;

        /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
        internal static bool Resolve()
        {
            if (!_resolved && ResolveHome())
            {
                _resolved = true;
                _itemsType = Need(Client, "NitroxClient.GameLogic.Items");
                _pickingUp = Field(_itemsType, "PickingUpCount");
                _spawn = Need(Client, "NitroxClient.Extensions.GameObjectExtensions").GetMethod("SpawnFromPrefab",
                             new[] { typeof(GameObject), _entityId.FieldType, typeof(Transform) })
                         ?? throw Missing("GameObjectExtensions.SpawnFromPrefab");
                SessionEnded += () => _items = null;
                _ok = true;
            }
            return _ok;
        }

        /// <summary>
        /// Whether Nitrox tells the others about a thing put into a locker right now. While someone's hands are picking
        /// something up it doesn't, because it takes every new thing for the one being picked up.
        /// </summary>
        public static bool WouldShare()
        {
            object items = Resolve() ? Locate(_itemsType, ref _items) : null;
            return items != null && (int)_pickingUp.GetValue(items) == 0;
        }

        /// <summary>A copy that has its Nitrox id before anything in it starts, as Nitrox makes the things in a locker.</summary>
        public static GameObject Spawn(GameObject prefab, Guid id) =>
            Resolve() ? (GameObject)_spawn.Invoke(null, new[] { prefab, NewId(id.ToByteArray()), null }) : null;
    }
}
