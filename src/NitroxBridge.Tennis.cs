using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>
    /// What the table tennis table needs of Nitrox: bats and hands that go out sixty times a second, whether the line is
    /// still up, and your stand-in in Nitrox's motionless copy of the ship. For somebody who looks on, the bat of the other
    /// end and the ball go the same way.
    ///
    /// The bats go the way of the hands, as movements of things that don't exist. Their ids differ from those of the hands
    /// in one byte, so a game with an older HundoBuddy, or with none, finds nothing to move and forgets them. As with
    /// voices, small functions are made once that do it as fast as Nitrox itself.
    /// </summary>
    internal static class Tennis
    {
        /// <summary>The kinds of entry: the bat, the copy of the last message, the free hand. Next to HandCodec's 2 to 4.</summary>
        internal const byte Bat = Codec.BatEntry, Copy = Codec.CopyEntry, Hand = Codec.HandEntry;

        /// <summary>For who looks on: the other end's bat and the ball. The pool has the numbers in between.</summary>
        internal const byte OtherBat = Codec.OtherBatEntry, Ball = Codec.BallEntry;

        /// <summary>How many kinds there are. Their order here is that of the bits in what TakeStream has found.</summary>
        internal const int Kinds = 5;

        private const int Each = 7, NotOurs = -1, MostKnown = 512;
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly byte[] Types = { Bat, Copy, Hand, OtherBat, Ball };
        private static readonly byte[][] Ids = new byte[Kinds][];
        private static readonly object[] NitroxIds = new object[Kinds];
        private static readonly Dictionary<Guid, int> Known = new(); // The kind and the sender behind an id, or NotOurs.
        private static bool _resolved, _found;
        private static ushort _idsOf;
        private static Type _entryType;
        private static Func<IList> _newList;
        private static Func<object, float[], int, object> _newEntry;
        private static Func<object, double, object> _newPacket;
        private static Func<object, IList> _dataOf;
        private static Func<object, double> _numberOf;
        private static Func<object, Guid> _guidOf;
        private static Action<object, float[]> _read;

        /// <summary>Whether this Nitrox has what is needed to show each other's bats. Looked up once.</summary>
        public static bool Resolve()
        {
            if (_resolved || !NitroxBridge.Resolve())
            {
                return _found;
            }
            _resolved = true;
            SessionEnded += Forget;
            try
            {
                MakeFunctions();
                _found = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Table tennis with a friend can't talk to this Nitrox version, so you can only play alone: {e.Message}");
            }
            return _found;
        }

        private static void Forget()
        {
            _client = null;
            _wake = null;
            _motor = null;
            _nextLook = 0f;
        }

        // ---------- Bats ----------

        /// <summary>The id of one of your entries. The same one every time, so the server sees few different ones.</summary>
        public static byte[] Entry(byte type, ushort me)
        {
            if (Ids[0] == null || _idsOf != me)
            {
                _idsOf = me;
                for (int i = 0; i < Kinds; i++)
                {
                    Ids[i] = HandCodec.PoseId(Types[i], me);
                    NitroxIds[i] = null;
                }
            }
            return Ids[KindOf(type)];
        }

        /// <summary>Where a kind of entry stands in Types. -1: it is none of the tennis's.</summary>
        internal static int KindOf(byte type) => Array.IndexOf(Types, type);

        /// <param name="ids">From Entry.</param>
        /// <param name="floats">Seven for each entry.</param>
        /// <param name="entries">How many of them count.</param>
        public static bool SendStream(double head, byte[][] ids, float[] floats, int entries) =>
            Resolve() && Send(Packet(head, ids, floats, entries));

        internal static object Packet(double head, byte[][] ids, float[] floats, int entries)
        {
            IList data = _newList();
            for (int i = 0; i < entries; i++)
            {
                data.Add(_newEntry(NitroxIdOf(ids[i]), floats, i * Each));
            }
            return _newPacket(data, head);
        }

        private static object NitroxIdOf(byte[] id)
        {
            for (int i = 0; i < Kinds; i++)
            {
                if (ReferenceEquals(Ids[i], id))
                {
                    return NitroxIds[i] ??= NewId(id);
                }
            }
            return NewId(id);
        }

        /// <summary>
        /// Takes what one player says about the table tennis out of a packet with movements. Everything else stays.
        /// </summary>
        /// <param name="into">Seven floats for each kind. Only what was found is written.</param>
        /// <param name="found">1 for the bat, 2 for the copy, 4 for the free hand, 8 for the other bat, 16 for the ball, added up.</param>
        /// <param name="isEmpty">Nothing is left in the packet for anybody else.</param>
        /// <returns>False when there was nothing of ours in it.</returns>
        public static bool TakeStream(object packet, float[][] into, out byte found, out ushort sender, out double head, out bool isEmpty)
        {
            found = 0;
            sender = 0;
            head = 0;
            isEmpty = false;
            if (packet == null || !Resolve() || !(_dataOf(packet) is IList data))
            {
                return false;
            }
            for (int i = data.Count - 1; i >= 0; i--)
            {
                object entry = data[i];
                if (entry == null || entry.GetType() != _entryType || !IsOurs(_guidOf(entry), out int kind, out ushort from))
                {
                    continue;
                }
                if (found == 0 || from == sender)
                {
                    _read(entry, into[kind]);
                    found |= (byte)(1 << kind);
                    sender = from;
                }
                data.RemoveAt(i);
            }
            if (found == 0)
            {
                return false;
            }
            head = _numberOf(packet);
            isEmpty = data.Count == 0;
            return true;
        }

        /// <summary>Every vehicle and every hand in the session comes by here, so each id is only looked at once.</summary>
        private static bool IsOurs(Guid id, out int kind, out ushort sender)
        {
            if (!Known.TryGetValue(id, out int what))
            {
                if (Known.Count >= MostKnown)
                {
                    Known.Clear();
                }
                what = TryReadId(id.ToByteArray(), out byte type, out ushort from) ? (KindOf(type) << 16) | from : NotOurs;
                Known[id] = what;
            }
            kind = what >> 16;
            sender = (ushort)what;
            return what != NotOurs;
        }

        /// <summary>Whether an id was made by HandCodec.PoseId for one of the kinds above.</summary>
        internal static bool TryReadId(byte[] id, out byte type, out ushort sender)
        {
            type = 0;
            sender = 0;
            if (!HandCodec.HasMagic(id) || id[2] != HandCodec.Version || KindOf(id[3]) < 0)
            {
                return false;
            }
            for (int i = 6; i < id.Length; i++)
            {
                if (id[i] != 0)
                {
                    return false;
                }
            }
            type = id[3];
            sender = (ushort)(id[4] | (id[5] << 8));
            return true;
        }

        private static void MakeFunctions()
        {
            _entryType = _simpleMovement.DeclaringType;
            Type list = _movementList.DeclaringType, packetType = _vehicleMovements.DeclaringType;
            ParameterExpression id = Expression.Parameter(typeof(object)), floats = Expression.Parameter(typeof(float[])), at = Expression.Parameter(typeof(int));
            Expression Number(int n) => Expression.ArrayIndex(floats, Expression.Add(at, Expression.Constant(n)));
            _newList = Expression.Lambda<Func<IList>>(Expression.Convert(Expression.New(_movementList), typeof(IList))).Compile();
            _newEntry = Expression.Lambda<Func<object, float[], int, object>>(Expression.Convert(
                Expression.New(_simpleMovement, Expression.Convert(id, _idFromBytes.DeclaringType), Expression.New(_vec3, Number(0), Number(1), Number(2)),
                    Expression.New(_quat, Number(3), Number(4), Number(5), Number(6))), typeof(object)), id, floats, at).Compile();

            ParameterExpression data = Expression.Parameter(typeof(object)), head = Expression.Parameter(typeof(double));
            _newPacket = Expression.Lambda<Func<object, double, object>>(
                Expression.Convert(Expression.New(_vehicleMovements, Expression.Convert(data, list), head), typeof(object)), data, head).Compile();

            ParameterExpression packet = Expression.Parameter(typeof(object));
            Expression same = Expression.Convert(packet, packetType);
            _dataOf = Expression.Lambda<Func<object, IList>>(Expression.Convert(Expression.Property(same, _vmData), typeof(IList)), packet).Compile();
            _numberOf = Expression.Lambda<Func<object, double>>(Expression.Property(same, _vmRealTime), packet).Compile();

            ParameterExpression from = Expression.Parameter(typeof(object)), into = Expression.Parameter(typeof(float[]));
            Expression entry = Expression.Convert(from, _mdId.DeclaringType);
            _guidOf = Expression.Lambda<Func<object, Guid>>(Expression.Property(Expression.Property(entry, _mdId), _idGuid), from).Compile();
            MemberExpression place = Expression.Property(entry, _mdPosition), way = Expression.Property(entry, _mdRotation);
            var steps = new List<Expression>();
            foreach (MemberExpression part in new[]
            {
                Expression.Field(place, _v3X), Expression.Field(place, _v3Y), Expression.Field(place, _v3Z),
                Expression.Field(way, _qX), Expression.Field(way, _qY), Expression.Field(way, _qZ), Expression.Field(way, _qW),
            })
            {
                steps.Add(Expression.Assign(Expression.ArrayAccess(into, Expression.Constant(steps.Count)), part));
            }
            _read = Expression.Lambda<Action<object, float[]>>(Expression.Block(typeof(void), steps), from, into).Compile();
        }

        // ---------- The line ----------

        private const float LookEvery = 0.5f;

        private static bool _lineResolved;
        private static Type _clientType;
        private static Func<object, bool> _isUp;
        private static object _client;
        private static Action _wake;
        private static float _nextLook;

        /// <summary>
        /// Whether Nitrox is connected right now. After a cut Nitrox keeps its session and shows a window, so InSession goes
        /// on saying yes. False without a session, too.
        /// </summary>
        public static bool IsConnected => TheClient() is object client && _isUp(client);

        /// <summary>
        /// Makes Nitrox's network thread send what is waiting. It wakes up by itself only every 15 ms, which a ball that has
        /// just been struck can't spare. Without it everything still works, a little later.
        /// </summary>
        public static void WakeNetwork()
        {
            if (TheClient() != null)
            {
                _wake?.Invoke();
            }
        }

        private static object TheClient()
        {
            if (_client != null)
            {
                return _client;
            }
            // Asking for it without a session throws inside Nitrox, which is slow. So not in every frame, and not in the menu.
            if (Time.unscaledTime < _nextLook || !ResolveLine() || !(_multiplayerMain.GetValue(null) is UnityEngine.Object main) || !main)
            {
                return null;
            }
            _nextLook = Time.unscaledTime + LookEvery;
            object client = null;
            if (Locate(_clientType, ref client) != null)
            {
                _wake = WakerOf(client);
                _client = client;
            }
            return _client;
        }

        internal static bool ResolveLine()
        {
            if (!_lineResolved && Resolve())
            {
                _lineResolved = true;
                try
                {
                    Type client = Need(Client, "NitroxClient.Communication.Abstract.IClient");
                    ParameterExpression from = Expression.Parameter(typeof(object));
                    _isUp = Expression.Lambda<Func<object, bool>>(Expression.Property(Expression.Convert(from, client), Prop(client, "IsConnected")), from).Compile();
                    _clientType = client;
                }
                catch (Exception e)
                {
                    Plugin.LogOnce("tennis-line", $"Can't see whether Nitrox is still connected, so you can only play table tennis alone: {e.Message}");
                }
            }
            return _clientType != null;
        }

        /// <summary>The method that wakes the network thread of this client, or null.</summary>
        private static Action WakerOf(object client)
        {
            FieldInfo field = ManagerField(client.GetType());
            object manager = field?.GetValue(client);
            MethodInfo wake = manager != null ? WakeMethod(field.FieldType) : null;
            if (wake == null)
            {
                Plugin.LogOnce("tennis-wake", "Nitrox's network thread can't be woken, so at table tennis your friend sees your strokes a few milliseconds later.");
                return null;
            }
            return (Action)Delegate.CreateDelegate(typeof(Action), manager, wake);
        }

        internal static FieldInfo ManagerField(Type client) => client.GetField("client", Hidden);

        internal static MethodInfo WakeMethod(Type manager) => manager.GetMethod("TriggerUpdate", Type.EmptyTypes);

        // ---------- Your stand-in ----------

        private static bool _motorResolved;
        private static Type _motorType;
        private static Func<object, GameObject> _handleOf;
        private static FieldInfo _falling;
        private static Component _motor;

        /// <summary>What walks for you in Nitrox's motionless copy of the ship. Null outside a ship, and without Nitrox.</summary>
        public static Transform StandIn
        {
            get
            {
                GameObject handle = Motor() ? _handleOf(_motor) : null;
                return handle ? handle.transform : null;
            }
        }

        /// <summary>
        /// Somebody who is held in place goes on falling, faster and faster, as far as Nitrox's motor knows. Without this
        /// you would hit the floor at that speed in the moment you are let go.
        /// </summary>
        public static void StopFalling()
        {
            if (Motor())
            {
                _falling.SetValue(_motor, Vector3.zero);
            }
        }

        private static bool Motor()
        {
            if (!_motor)
            {
                _motor = ResolveMotor() && Player.mainObject ? Player.mainObject.GetComponent(_motorType) : null;
            }
            return _motor;
        }

        internal static bool ResolveMotor()
        {
            if (!_motorResolved && NitroxBridge.Resolve())
            {
                _motorResolved = true;
                try
                {
                    Type motor = Need(Client, "NitroxClient.MonoBehaviours.Cyclops.CyclopsMotor");
                    FieldInfo pawn = Field(motor, "Pawn"), handle = Field(pawn.FieldType, "Handle");
                    _falling = motor.GetField("verticalVelocity", Hidden) ?? throw Missing("CyclopsMotor.verticalVelocity");
                    ParameterExpression from = Expression.Parameter(typeof(object));
                    MemberExpression mine = Expression.Field(Expression.Convert(from, motor), pawn);
                    _handleOf = Expression.Lambda<Func<object, GameObject>>(Expression.Condition(
                        Expression.Equal(mine, Expression.Constant(null, pawn.FieldType)), Expression.Constant(null, typeof(GameObject)),
                        Expression.Field(mine, handle)), from).Compile();
                    _motorType = motor;
                }
                catch (Exception e)
                {
                    Plugin.LogOnce("tennis-motor", $"Nitrox's way of walking in the ship isn't as expected, so table tennis can't hold you in place: {e.Message}");
                }
            }
            return _motorType != null;
        }
    }
}
