using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What ShipSystems, ShipPlaces and ShipBites need from Nitrox.</summary>
    internal static class Systems
    {
        // ---------- Whose game looks after what ----------

        private static readonly List<ushort> Ids = new();

        /// <summary>The id Nitrox gave this object, or null when it doesn't share it.</summary>
        private static object EntityId(GameObject thing)
        {
            Component entity = ResolveCreatures() && thing ? thing.GetComponent(_entityType) : null;
            return entity ? _entityId.GetValue(entity) : null;
        }

        /// <summary>The same id as plain numbers. False when Nitrox doesn't share the object.</summary>
        public static bool TryGetGuid(GameObject thing, out Guid guid)
        {
            object id = EntityId(thing);
            guid = id == null ? default : (Guid)_idGuid.GetValue(id);
            return id != null;
        }

        public static GameObject Find(Guid guid) => ResolveCreatures() ? CreatureBody(NewId(guid.ToByteArray())) : null;

        /// <summary>Whether this game decides what happens to a ship or a creature. Only one player's game does.</summary>
        public static bool IsOurs(GameObject thing) => EntityId(thing) is object id && IsCreatureOurs(id);

        /// <summary>How many other players are in the session, and how many of them are aboard this ship.</summary>
        public static void CountOthers(SubRoot ship, out int others, out int aboard)
        {
            RemotePlayerIds(Ids);
            others = Ids.Count;
            aboard = 0;
            foreach (ushort id in Ids)
            {
                if (SubRootOf(FindRemote(id)) == ship)
                {
                    aboard++;
                }
            }
        }

        // ---------- Walking aboard ----------

        private static bool _pawnsResolved, _pawnsOk;
        private static Type _motorType, _shipType;
        private static FieldInfo _motorPawn, _pawnHandle, _pawnBody, _shipPawns;
        private static MethodInfo _removePawn;

        internal static bool ResolvePawns()
        {
            if (!_pawnsResolved && Resolve())
            {
                _pawnsResolved = true;
                _motorType = Need(Client, "NitroxClient.MonoBehaviours.Cyclops.CyclopsMotor");
                _shipType = Need(Client, "NitroxClient.MonoBehaviours.Cyclops.NitroxCyclops");
                Type pawn = Need(Client, "NitroxClient.GameLogic.CyclopsPawn");
                _motorPawn = Field(_motorType, "Pawn");
                _pawnHandle = Field(pawn, "Handle");
                _pawnBody = Field(pawn, "RealObject");
                _shipPawns = Field(_shipType, "Pawns");
                _removePawn = _shipType.GetMethod("RemovePawnForPlayer") ?? throw Missing("NitroxCyclops.RemovePawnForPlayer");
                _pawnsOk = true;
            }
            return _pawnsOk;
        }

        /// <summary>Whether Nitrox lets players walk in this ship. Not so in its hidden, motionless copy of the ship.</summary>
        public static bool IsShared(SubRoot ship) => ResolvePawns() && ship.GetComponent(_shipType);

        /// <summary>
        /// Moves the stand-in that walks for you in Nitrox's motionless copy of the ship. Nitrox puts you where it is,
        /// every frame. False when you have none.
        /// </summary>
        public static bool MoveMyPawn(Vector3 place)
        {
            Component motor = ResolvePawns() && Player.mainObject ? Player.mainObject.GetComponent(_motorType) : null;
            object pawn = motor ? _motorPawn.GetValue(motor) : null;
            if (pawn == null || !(_pawnHandle.GetValue(pawn) is GameObject handle) || !handle)
            {
                return false;
            }
            handle.transform.localPosition = place;
            return true;
        }

        /// <summary>Takes players whose body is gone off this ship's list. The argument is Nitrox's NitroxCyclops.</summary>
        public static int RemoveGonePlayers(Component ship)
        {
            if (!ResolvePawns() || !ship || !(_shipPawns.GetValue(ship) is IDictionary pawns))
            {
                return 0;
            }
            var gone = new List<object>();
            foreach (DictionaryEntry entry in pawns)
            {
                if (!(_pawnBody.GetValue(entry.Value) is GameObject body) || !body)
                {
                    gone.Add(entry.Key);
                }
            }
            foreach (object player in gone)
            {
                _removePawn.Invoke(ship, new[] { player });
            }
            return gone.Count;
        }

        // ---------- Joining ----------

        private static bool _joiningResolved, _joiningOk;
        private static PropertyInfo _syncPlayer, _syncShip, _syncEntities, _optionalValue, _entityOwnId, _entityChildren, _entityTransform;
        private static FieldInfo _syncPlace, _localPosition;
        private static Type _worldEntity;

        internal static bool ResolveJoining()
        {
            if (!_joiningResolved && Resolve())
            {
                _joiningResolved = true;
                Type sync = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.InitialPlayerSync");
                Type entity = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entity");
                _worldEntity = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.WorldEntity");
                _syncPlayer = Prop(sync, "PlayerGameObjectId");
                _syncShip = Prop(sync, "PlayerSubRootId");
                _syncEntities = Prop(sync, "GlobalRootEntities");
                _syncPlace = AccessTools.Field(sync, "<PlayerSpawnData>k__BackingField")
                             ?? throw Missing("InitialPlayerSync.PlayerSpawnData");
                _optionalValue = Prop(_syncShip.PropertyType, "Value");
                _entityOwnId = Prop(entity, "Id");
                _entityChildren = Prop(entity, "ChildEntities");
                _entityTransform = Prop(_worldEntity, "Transform");
                _localPosition = Field(_entityTransform.PropertyType, "LocalPosition");
                _joiningOk = true;
            }
            return _joiningOk;
        }

        /// <summary>
        /// Where in the ship's axes the server last saw you, from the packet with everything you get when you join. False
        /// when the server has you aboard nothing, or doesn't know where aboard you were.
        /// </summary>
        public static bool ReadPlaceAboard(object packet, out Vector3 place)
        {
            place = default;
            if (!ResolveJoining() || packet == null || !(_optionalValue.GetValue(_syncShip.GetValue(packet)) is object ship)
                || !(ById(_syncEntities.GetValue(packet), ship) is object shipEntity)
                || !(ById(_entityChildren.GetValue(shipEntity), _syncPlayer.GetValue(packet)) is object me)
                || !_worldEntity.IsInstanceOfType(me) || !(_entityTransform.GetValue(me) is object transform))
            {
                return false;
            }
            object p = _localPosition.GetValue(transform);
            place = new Vector3((float)_v3X.GetValue(p), (float)_v3Y.GetValue(p), (float)_v3Z.GetValue(p));
            return true;
        }

        private static object ById(object entities, object id)
        {
            if (entities is IEnumerable all && id != null)
            {
                foreach (object entity in all)
                {
                    if (entity != null && id.Equals(_entityOwnId.GetValue(entity)))
                    {
                        return entity;
                    }
                }
            }
            return null;
        }

        /// <summary>The ship or base the server has you aboard, or null.</summary>
        public static GameObject JoiningAboard(object packet) =>
            ResolveJoining() && packet != null ? CreatureBody(_optionalValue.GetValue(_syncShip.GetValue(packet))) : null;

        /// <summary>Changes where in the world Nitrox puts you when you join.</summary>
        public static void SetJoiningPlace(object packet, Vector3 world) => _syncPlace.SetValue(packet, Vec3(world.x, world.y, world.z));

        // ---------- Creatures ----------

        private static bool _bitesResolved, _bitesOk;
        private static Type _aiType;
        private static MethodInfo _actsEverywhere;
        private static object _ai;

        internal static bool ResolveBites()
        {
            if (!_bitesResolved && ResolveCreatures())
            {
                _bitesResolved = true;
                _aiType = Need(Client, "NitroxClient.GameLogic.AI");
                _actsEverywhere = _aiType.GetMethod("IsCreatureWhitelisted", new[] { typeof(Creature) })
                                  ?? throw Missing("AI.IsCreatureWhitelisted");
                SessionEnded += () => _ai = null;
                _bitesOk = true;
            }
            return _bitesOk;
        }

        /// <summary>Whether Nitrox makes this creature attack in every player's game: the big leviathans.</summary>
        public static bool ActsEverywhere(Creature creature)
        {
            object ai = (ResolveBites() ? Locate(_aiType, ref _ai) : null)
                        ?? throw new InvalidOperationException("Nitrox's list of shared creatures isn't available.");
            return (bool)_actsEverywhere.Invoke(ai, new object[] { creature });
        }

        // ---------- Batteries ----------

        private static FieldInfo _messageCharge;

        /// <summary>Changes the charge in a message about a battery (BatteryMetadata) that is about to be sent.</summary>
        public static void SetCharge(object message, float charge)
        {
            _messageCharge ??= AccessTools.Field(message.GetType(), "<Charge>k__BackingField") ?? throw Missing("BatteryMetadata.Charge");
            _messageCharge.SetValue(message, charge);
        }
    }
}
