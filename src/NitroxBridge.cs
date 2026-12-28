using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Everything HundoBuddy needs from Nitrox, by reflection. HundoBuddy never references Nitrox at compile
/// time: touching a Nitrox type before Nitrox has loaded its own dependencies is what broke 0.1.0. Every
/// member here is only used after NitroxClient has loaded, and fails soft (null or false) if anything is
/// missing.
///
/// Independent parts, so a problem in one can't turn off the others:
///   - RemotePlayer members, used by movement smoothing and hand display.
///   - Session, service and packet members, used by hand sharing.
///   - Entity members, used to show held tools and send typed names. These need the session part.
/// </summary>
internal static partial class NitroxBridge
{
    private const string Model = "Nitrox.Model";
    private const string ModelSn = "Nitrox.Model.Subnautica";
    private const string Client = "NitroxClient";

    // ---------- RemotePlayer members ----------

    private static bool _remoteResolved, _remoteOk;
    private static PropertyInfo _rpBody, _rpModel, _rpVehicle, _rpChair, _rpSubRoot, _rpAnim, _rpId, _animVelocity;
    private static Func<object, ushort> _idOf;          // Compiled, because these are asked in every picture.
    private static Action<object, Vector3> _setVelocity;

    public static bool RemoteReady => ResolveRemote();

    private static bool ResolveRemote()
    {
        if (_remoteResolved)
        {
            return _remoteOk;
        }
        Type remote = Hooks.FindType(Client, "NitroxClient.GameLogic.RemotePlayer");
        if (remote == null)
        {
            return false; // Not loaded yet; try again later.
        }
        _remoteResolved = true;
        try
        {
            _rpBody = Prop(remote, "Body");
            _rpModel = Prop(remote, "PlayerModel");
            _rpVehicle = Prop(remote, "Vehicle");
            _rpChair = Prop(remote, "PilotingChair");
            _rpSubRoot = Prop(remote, "SubRoot");
            _rpAnim = Prop(remote, "AnimationController");
            _rpId = Prop(remote, "PlayerId");
            _animVelocity = Prop(_rpAnim.PropertyType, "Velocity");
            _idOf = Compiled.Getter<ushort>(_rpId);
            _setVelocity = Compiled.Setter<Vector3>(_animVelocity);
            _remoteOk = true;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Movement smoothing and hand display can't read this Nitrox version's players, so they're off: {e.Message}");
            _remoteOk = false;
        }
        return _remoteOk;
    }

    public static GameObject BodyOf(object remote) => ResolveRemote() && remote != null ? _rpBody.GetValue(remote) as GameObject : null;

    public static GameObject ModelOf(object remote) => ResolveRemote() && remote != null ? _rpModel.GetValue(remote) as GameObject : null;

    public static SubRoot SubRootOf(object remote) => ResolveRemote() && remote != null ? _rpSubRoot.GetValue(remote) as SubRoot : null;

    public static bool InVehicleOrChair(object remote)
    {
        return ResolveRemote() && remote != null
               && ((_rpVehicle.GetValue(remote) as UnityEngine.Object) || (_rpChair.GetValue(remote) as UnityEngine.Object));
    }

    public static void SetAnimationVelocity(object remote, Vector3 velocity)
    {
        if (!ResolveRemote() || remote == null)
        {
            return;
        }
        object anim = _rpAnim.GetValue(remote);
        if (anim is UnityEngine.Object unityAnim && unityAnim)
        {
            _setVelocity(anim, velocity);
        }
    }

    private static ushort IdOf(object remote) => _idOf(remote);

    /// <summary>The player's name, or "Player 3" if it can't be read.</summary>
    public static string NameOf(object remote, ushort id)
    {
        try
        {
            // Only used in messages, so it isn't one of the members that must exist.
            if (remote?.GetType().GetProperty("PlayerName")?.GetValue(remote) is string name && name.Length > 0)
            {
                return name;
            }
        }
        catch (Exception e)
        {
            Plugin.Verbose($"Couldn't read a player's name: {e.Message}");
        }
        return $"Player {id}";
    }

    // ---------- Session, services and packets ----------

    private static bool _resolved, _ok;
    private static ConstructorInfo _idFromBytes, _vec3, _quat, _vehicleMovements, _simpleMovement, _itemPosition, _movementList;
    private static PropertyInfo _idGuid, _vmData, _vmRealTime, _mdId, _mdPosition, _mdRotation, _ipId, _ipPosition, _ipRotation;
    private static FieldInfo _v3X, _v3Y, _v3Z, _qX, _qY, _qZ, _qW;
    private static MethodInfo _locateService, _sendOpen, _tryFind, _getAll;
    private static Func<object, ushort, object> _find;
    private static Action<object, List<ushort>> _listIds;
    private static Func<object, bool> _isSynced;
    private static Func<object, ushort?> _myId;
    private static Type _senderType, _playerManagerType, _localPlayerType, _multiplayerType, _remotePlayerType;
    private static FieldInfo _multiplayerMain;
    private static PropertyInfo _initialSyncCompleted, _localPlayerId, _localBody;
    private static readonly Dictionary<Type, MethodInfo> SendByType = new();

    // Services live per Nitrox session (an Autofac lifetime scope); dropped when it ends.
    private static object _sender, _playerManager, _localPlayer;
    private static bool _lifecycleHooked;

    public static event Action SessionEnded;

    public static bool Ready => Resolve();

    private static bool Resolve()
    {
        if (_resolved)
        {
            return _ok;
        }
        if (Hooks.FindAssembly(Client) == null || Hooks.FindAssembly(ModelSn) == null)
        {
            return false;
        }
        _resolved = true;
        try
        {
            Type id = Need(Model, "Nitrox.Model.DataStructures.NitroxId");
            Type vec3 = Need(Model, "Nitrox.Model.DataStructures.Unity.NitroxVector3");
            Type quat = Need(Model, "Nitrox.Model.DataStructures.Unity.NitroxQuaternion");
            Type vehicleMovements = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.VehicleMovements");
            Type movementData = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.MovementData");
            Type simpleMovement = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.SimpleMovementData");
            Type itemPos = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.ItemPosition");
            Type list = typeof(List<>).MakeGenericType(movementData);

            _idFromBytes = Ctor(id, typeof(byte[]));
            _idGuid = AccessTools.Property(id, "guid") ?? throw Missing("NitroxId.guid");
            _vec3 = Ctor(vec3, typeof(float), typeof(float), typeof(float));
            _quat = Ctor(quat, typeof(float), typeof(float), typeof(float), typeof(float));
            _v3X = Field(vec3, "X"); _v3Y = Field(vec3, "Y"); _v3Z = Field(vec3, "Z");
            _qX = Field(quat, "X"); _qY = Field(quat, "Y"); _qZ = Field(quat, "Z"); _qW = Field(quat, "W");

            _movementList = Ctor(list);
            _vehicleMovements = Ctor(vehicleMovements, list, typeof(double));
            _vmData = Prop(vehicleMovements, "Data");
            _vmRealTime = Prop(vehicleMovements, "RealTime");
            _simpleMovement = Ctor(simpleMovement, id, vec3, quat);
            _mdId = Prop(movementData, "Id");
            _mdPosition = Prop(movementData, "Position");
            _mdRotation = Prop(movementData, "Rotation");
            _itemPosition = Ctor(itemPos, id, vec3, quat);
            _ipId = Prop(itemPos, "Id");
            _ipPosition = Prop(itemPos, "Position");
            _ipRotation = Prop(itemPos, "Rotation");

            Type locator = Need(Model, "Nitrox.Model.Core.NitroxServiceLocator");
            _locateService = locator.GetMethod("LocateService", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)
                             ?? throw Missing("NitroxServiceLocator.LocateService<T>()");
            _senderType = Need(Client, "NitroxClient.Communication.Abstract.IPacketSender");
            _sendOpen = _senderType.GetMethod("Send") ?? throw Missing("IPacketSender.Send<T>");
            _playerManagerType = Need(Client, "NitroxClient.GameLogic.PlayerManager");
            _localPlayerType = Need(Client, "NitroxClient.GameLogic.LocalPlayer");
            _multiplayerType = Need(Client, "NitroxClient.MonoBehaviours.Multiplayer");
            _remotePlayerType = Need(Client, "NitroxClient.GameLogic.RemotePlayer");

            _multiplayerMain = _multiplayerType.GetField("Main", BindingFlags.Public | BindingFlags.Static) ?? throw Missing("Multiplayer.Main");
            _initialSyncCompleted = Prop(_multiplayerType, "InitialSyncCompleted");
            _localPlayerId = Prop(_localPlayerType, "PlayerId");
            _localBody = Prop(_localPlayerType, "Body");
            _tryFind = _playerManagerType.GetMethod("TryFind", new[] { typeof(ushort), _remotePlayerType.MakeByRefType() }) ?? throw Missing("PlayerManager.TryFind");
            _getAll = _playerManagerType.GetMethod("GetAll", Type.EmptyTypes) ?? throw Missing("PlayerManager.GetAll");

            if (!ResolveRemote())
            {
                throw Missing("RemotePlayer members");
            }
            _find = Compiled.Finder<ushort>(_tryFind);
            _listIds = Compiled.Lister<ushort>(_getAll, _rpId);
            _isSynced = Compiled.Getter<bool>(_initialSyncCompleted);
            _myId = Compiled.Getter<ushort?>(_localPlayerId);
            HookLifecycle(locator);
            _ok = true;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Hand sharing can't talk to this Nitrox version, so it's off: {e.Message}");
            _ok = false;
        }
        return _ok;
    }

    private static Type Need(string assembly, string name) => Hooks.FindType(assembly, name) ?? throw Missing(name);

    private static PropertyInfo Prop(Type type, string name) => type.GetProperty(name) ?? throw Missing($"{type.Name}.{name}");

    private static FieldInfo Field(Type type, string name) => type.GetField(name) ?? throw Missing($"{type.Name}.{name}");

    private static ConstructorInfo Ctor(Type type, params Type[] args) => type.GetConstructor(args) ?? throw Missing($"{type.Name} constructor");

    private static Exception Missing(string what) => new MissingMemberException(what);

    private static void HookLifecycle(Type locator)
    {
        if (_lifecycleHooked)
        {
            return;
        }
        _lifecycleHooked = true;
        locator.GetEvent("LifetimeScopeEnded")?.AddEventHandler(null, new EventHandler((_, _) => EndSession()));
        _multiplayerType.GetEvent("OnAfterMultiplayerEnd")?.AddEventHandler(null, new Action(EndSession));
    }

    private static void EndSession()
    {
        _sender = null;
        _playerManager = null;
        _localPlayer = null;
        _entities = null;
        SessionEnded?.Invoke();
    }

    private static object Locate(Type type, ref object cache)
    {
        if (cache != null)
        {
            return cache;
        }
        try
        {
            cache = _locateService.MakeGenericMethod(type).Invoke(null, null);
        }
        catch
        {
            cache = null; // No session yet.
        }
        return cache;
    }

    /// <summary>True once this client has joined and finished Nitrox's initial sync.</summary>
    public static bool InSession(out ushort localId)
    {
        localId = 0;
        if (!Resolve())
        {
            return false;
        }
        if (!(_multiplayerMain.GetValue(null) is UnityEngine.Object main) || !main)
        {
            return false;
        }
        if (!_isSynced(main))
        {
            return false;
        }
        object local = Locate(_localPlayerType, ref _localPlayer);
        if (local == null || !(_myId(local) is ushort id))
        {
            return false;
        }
        localId = id;
        return true;
    }

    /// <summary>The local player's 'body' GameObject: the object Nitrox copies to make everyone's avatar.</summary>
    public static GameObject LocalBody()
    {
        object local = Resolve() ? Locate(_localPlayerType, ref _localPlayer) : null;
        try
        {
            return local != null ? _localBody.GetValue(local) as GameObject : null;
        }
        catch
        {
            return null;
        }
    }

    public static void RemotePlayerIds(List<ushort> into)
    {
        into.Clear();
        object manager = Locate(_playerManagerType, ref _playerManager);
        if (manager != null)
        {
            _listIds(manager, into);
        }
    }

    public static object FindRemote(ushort id)
    {
        object manager = Locate(_playerManagerType, ref _playerManager);
        return manager == null ? null : _find(manager, id);
    }

    // ---------- Packets ----------

    private static object NewId(byte[] bytes) => _idFromBytes.Invoke(new object[] { bytes });

    private static byte[] IdBytes(object nitroxId) => nitroxId == null ? null : ((Guid)_idGuid.GetValue(nitroxId)).ToByteArray();

    private static object Vec3(float x, float y, float z) => _vec3.Invoke(new object[] { x, y, z });

    private static object Quat(float x, float y, float z, float w) => _quat.Invoke(new object[] { x, y, z, w });

    private static bool Send(object packet)
    {
        object sender = Locate(_senderType, ref _sender);
        if (sender == null)
        {
            return false;
        }
        Type type = packet.GetType();
        if (!SendByType.TryGetValue(type, out MethodInfo send))
        {
            send = _sendOpen.MakeGenericMethod(type);
            SendByType[type] = send;
        }
        return (bool)send.Invoke(sender, new[] { packet });
    }

    /// <summary>
    /// Sends both hands as one VehicleMovements packet. f: left pos, left rot, right pos, right rot.
    /// fingers (see FingerCodec) go along as a third entry, or are null.
    /// </summary>
    public static bool SendPose(byte[] idLeft, byte[] idRight, float[] f, double realTime, byte[] idFingers, float[] fingers)
    {
        return Send(PosePacket(idLeft, idRight, f, realTime, idFingers, fingers));
    }

    internal static object PosePacket(byte[] idLeft, byte[] idRight, float[] f, double realTime, byte[] idFingers, float[] fingers)
    {
        var data = (IList)_movementList.Invoke(null);
        data.Add(MovementEntry(idLeft, f, 0));
        data.Add(MovementEntry(idRight, f, 7));
        if (fingers != null)
        {
            data.Add(MovementEntry(idFingers, fingers, 0));
        }
        return _vehicleMovements.Invoke(new object[] { data, realTime });
    }

    private static object MovementEntry(byte[] id, float[] f, int o) =>
        _simpleMovement.Invoke(new[] { NewId(id), Vec3(f[o], f[o + 1], f[o + 2]), Quat(f[o + 3], f[o + 4], f[o + 5], f[o + 6]) });

    public static bool SendControl(byte[] id) => Send(ControlPacket(id));

    internal static object ControlPacket(byte[] id) =>
        _itemPosition.Invoke(new[] { NewId(id), Vec3(HandCodec.Version, 0, 0), Quat(0, 0, 0, 1) });

    public static bool SendEvent(byte[] id, Vector3 position, Quaternion rotation) => Send(EventPacket(id, position, rotation));

    internal static object EventPacket(byte[] id, Vector3 p, Quaternion r) =>
        _itemPosition.Invoke(new[] { NewId(id), Vec3(p.x, p.y, p.z), Quat(r.x, r.y, r.z, r.w) });

    internal static void ReadEvent(object packet, out Vector3 position, out Quaternion rotation)
    {
        object p = _ipPosition.GetValue(packet), r = _ipRotation.GetValue(packet);
        position = new Vector3((float)_v3X.GetValue(p), (float)_v3Y.GetValue(p), (float)_v3Z.GetValue(p));
        rotation = new Quaternion((float)_qX.GetValue(r), (float)_qY.GetValue(r), (float)_qZ.GetValue(r), (float)_qW.GetValue(r));
    }

    /// <summary>
    /// Takes HundoBuddy's hand entries out of a VehicleMovements packet. Real vehicle entries stay in it.
    /// True when both hands of one sender were found, with their 14 floats in f. gotFingers says whether that
    /// sender's finger entry was there too, with its floats in fingers.
    /// </summary>
    public static bool TakePose(object packet, float[] f, float[] fingers, out ushort sender, out double realTime, out bool gotFingers, out bool onlyOurs)
    {
        sender = 0;
        realTime = 0;
        gotFingers = false;
        onlyOurs = false;
        if (!Resolve() || packet == null || !(_vmData.GetValue(packet) is IList data) || data.Count == 0)
        {
            return false;
        }

        bool gotLeft = false, gotRight = false;
        ushort leftSender = 0, rightSender = 0, fingerSender = 0;
        for (int i = data.Count - 1; i >= 0; i--)
        {
            object entry = data[i];
            if (entry == null || !HandCodec.IsPoseId(IdBytes(_mdId.GetValue(entry)), out byte type, out ushort from))
            {
                continue;
            }
            object p = _mdPosition.GetValue(entry), r = _mdRotation.GetValue(entry);
            float[] into = type == HandCodec.TypeFingers ? fingers : f;
            int o = type == HandCodec.TypePoseRight ? 7 : 0;
            into[o] = (float)_v3X.GetValue(p); into[o + 1] = (float)_v3Y.GetValue(p); into[o + 2] = (float)_v3Z.GetValue(p);
            into[o + 3] = (float)_qX.GetValue(r); into[o + 4] = (float)_qY.GetValue(r); into[o + 5] = (float)_qZ.GetValue(r); into[o + 6] = (float)_qW.GetValue(r);
            if (type == HandCodec.TypePoseLeft) { gotLeft = true; leftSender = from; }
            else if (type == HandCodec.TypePoseRight) { gotRight = true; rightSender = from; }
            else { gotFingers = true; fingerSender = from; }
            data.RemoveAt(i);
        }
        if (!gotLeft && !gotRight && !gotFingers)
        {
            return false;
        }
        onlyOurs = data.Count == 0;
        realTime = (double)_vmRealTime.GetValue(packet);
        sender = leftSender;
        gotFingers &= fingerSender == leftSender;
        return gotLeft && gotRight && leftSender == rightSender;
    }

    /// <summary>Reads an ItemPosition's id. Returns false if it isn't tagged as HundoBuddy's.</summary>
    public static bool ReadControl(object packet, out byte[] id)
    {
        id = null;
        if (!Resolve() || packet == null)
        {
            return false;
        }
        id = IdBytes(_ipId.GetValue(packet));
        return HandCodec.HasMagic(id);
    }
    // ---------- Entities: held tools and typed names ----------

    private static bool _entitiesResolved, _entitiesOk, _heldResolved, _heldOk, _labelsResolved, _labelsOk;
    private static MethodInfo _tryGetObject, _metadataChanged, _signDeselected;
    private static FieldInfo _entityId, _inventoryItem;
    private static PropertyInfo _heldPlayer, _heldItem, _heldType, _entitiesToSpawn, _spawnId;
    private static Type _entityType, _entitiesServiceType;
    private static readonly HashSet<string> DrawTypes = new() { "DRAW_AS_TOOL", "DRAW_AS_ITEM" };
    private static object _entities;

    private static bool ResolveEntities()
    {
        if (!_entitiesResolved && Resolve())
        {
            _entitiesResolved = true;
            _entityType = Need(Client, "NitroxClient.MonoBehaviours.NitroxEntity");
            _entityId = Field(_entityType, "Id");
            _entitiesServiceType = Need(Client, "NitroxClient.GameLogic.Entities");
            _tryGetObject = _entityType.GetMethod("TryGetObjectFrom", new[] { _entityId.FieldType, typeof(GameObject).MakeByRefType() })
                            ?? throw Missing("NitroxEntity.TryGetObjectFrom");
            _entitiesOk = true;
        }
        return _entitiesOk;
    }

    private static bool ResolveHeld()
    {
        if (!_heldResolved && ResolveEntities())
        {
            _heldResolved = true;
            Type held = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.PlayerHeldItemChanged");
            _heldPlayer = Prop(held, "PlayerId");
            _heldItem = Prop(held, "ItemId");
            _heldType = Prop(held, "Type");
            _entitiesToSpawn = Prop(_entitiesServiceType, "EntitiesToSpawn");
            _spawnId = Prop(Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entity"), "Id");
            _inventoryItem = AccessTools.Field(typeof(Pickupable), "inventoryItem") ?? throw Missing("Pickupable.inventoryItem");
            _heldOk = true;
        }
        return _heldOk;
    }

    private static bool ResolveLabels()
    {
        if (!_labelsResolved && ResolveEntities())
        {
            _labelsResolved = true;
            _metadataChanged = _entitiesServiceType.GetMethod("EntityMetadataChanged", new[] { typeof(object), _entityId.FieldType })
                               ?? throw Missing("Entities.EntityMetadataChanged");
            _signDeselected = Need("NitroxPatcher", "NitroxPatcher.Patches.Dynamic.uGUI_SignInput_OnDeselect_Patch")
                                  .GetMethod("Postfix", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(uGUI_SignInput) }, null)
                              ?? throw Missing("uGUI_SignInput_OnDeselect_Patch.Postfix");
            _labelsOk = true;
        }
        return _labelsOk;
    }

    /// <summary>For the tests: resolves everything the entity features need, or throws with what is missing.</summary>
    internal static bool ResolveEntityFeatures() => ResolveHeld() & ResolveLabels();

    /// <summary>Reads a PlayerHeldItemChanged packet. False when it can't be read, so Nitrox should handle it alone.</summary>
    public static bool ReadHeldItem(object packet, out ushort player, out Guid item, out bool isDraw)
    {
        player = 0;
        item = default;
        isDraw = false;
        if (!ResolveHeld() || packet == null || !(_heldItem.GetValue(packet) is object id))
        {
            return false;
        }
        player = (ushort)_heldPlayer.GetValue(packet);
        item = (Guid)_idGuid.GetValue(id);
        isDraw = DrawTypes.Contains(_heldType.GetValue(packet).ToString());
        return true;
    }

    /// <summary>
    /// Whether Nitrox can put this packet's item in the player's hand now: it exists here, is linked to an
    /// inventory, and isn't about to be replaced. An old copy loses its link when the pickup arrives. If the item
    /// was dropped and picked up again while Nitrox was busy, several copies can be lined up to spawn, and only the
    /// last one stays: an earlier one, once drawn, could never be put away again.
    /// </summary>
    public static bool HeldItemReady(object packet)
    {
        object[] args = { _heldItem.GetValue(packet), null };
        if (!(bool)_tryGetObject.Invoke(null, args) || !(args[1] is GameObject item) || !item)
        {
            return false;
        }
        var pickupable = item.GetComponent<Pickupable>();
        return pickupable && _inventoryItem.GetValue(pickupable) != null && !IsAboutToSpawn((Guid)_idGuid.GetValue(args[0]));
    }

    private static bool IsAboutToSpawn(Guid id) =>
        Locate(_entitiesServiceType, ref _entities) is object entities && HasEntity(_entitiesToSpawn.GetValue(entities) as IEnumerable, id);

    /// <summary>Whether a list of Nitrox entities has one with this id.</summary>
    internal static bool HasEntity(IEnumerable entities, Guid id)
    {
        if (entities != null)
        {
            foreach (object entity in entities)
            {
                if (entity != null && _spawnId.GetValue(entity) is object entityId && (Guid)_idGuid.GetValue(entityId) == id)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Sends a beacon's current name to the other players, the way Nitrox does.</summary>
    public static bool SendBeaconLabel(BeaconLabel label)
    {
        if (!InSession(out _) || !ResolveLabels() || !label || !label.transform.parent)
        {
            return false;
        }
        GameObject parent = label.transform.parent.gameObject;
        var beacon = parent.GetComponent<Beacon>();
        Component entity = parent.GetComponent(_entityType);
        object id = entity ? _entityId.GetValue(entity) : null;
        object entities = Locate(_entitiesServiceType, ref _entities);
        if (!beacon || id == null || entities == null)
        {
            return false;
        }
        _metadataChanged.Invoke(entities, new[] { beacon, id });
        return true;
    }

    /// <summary>Sends a sign's or locker label's current text and look to the other players, by running Nitrox's own code for it.</summary>
    public static bool SendSignLabel(uGUI_SignInput sign)
    {
        if (!InSession(out _) || !ResolveLabels() || !sign)
        {
            return false;
        }
        _signDeselected.Invoke(null, new object[] { sign });
        return true;
    }
}
