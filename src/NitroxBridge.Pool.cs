using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using HundoBuddy.Pool;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>
    /// The friend's cue and hands go with Nitrox's own movements, as the bat does in <see cref="Tennis"/>, with ids and
    /// numbers of their own. Whoever has no pool table throws them away, because he knows no thing with such an id.
    /// </summary>
    internal static class Pool
    {
        private const byte First = PoolCodec.CueEntry;
        private const int Kinds = 3, Each = 7, NotOurs = -1, MostKnown = 512;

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

        /// <summary>This Nitrox has what is needed to show each other's cues. Looked up once.</summary>
        public static bool Resolve()
        {
            if (_resolved || !NitroxBridge.Resolve())
            {
                return _found;
            }
            _resolved = true;
            try
            {
                MakeFunctions();
                _found = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Pool with a friend can't talk to this Nitrox version, so you can only play alone: {e.Message}");
            }
            return _found;
        }

        /// <summary>The id of one of your entries. The same one every time, so the server sees few different ones.</summary>
        public static byte[] Entry(byte type, ushort me)
        {
            if (Ids[0] == null || _idsOf != me)
            {
                _idsOf = me;
                for (int i = 0; i < Kinds; i++)
                {
                    Ids[i] = HandCodec.PoseId((byte)(First + i), me);
                    NitroxIds[i] = null;
                }
            }
            return Ids[type - First];
        }

        /// <param name="ids">From <see cref="Entry"/>.</param>
        /// <param name="floats">Seven for each entry.</param>
        public static bool SendStream(double head, byte[][] ids, float[] floats, int entries) =>
            Resolve() && Send(Packet(head, ids, floats, entries));

        internal static object Packet(double head, byte[][] ids, float[] floats, int entries)
        {
            IList data = _newList();
            for (int i = 0; i < entries; i++)
            {
                int kind = Array.IndexOf(Ids, ids[i]);
                object id = kind >= 0 ? NitroxIds[kind] ??= NewId(ids[i]) : NewId(ids[i]);
                data.Add(_newEntry(id, floats, i * Each));
            }
            return _newPacket(data, head);
        }

        /// <summary>Takes the cue and the hands of one player out of a packet with movements. Everything else stays.</summary>
        /// <param name="other">The other cue at his table, which he only sends when somebody looks on.</param>
        /// <param name="found">1 for the cue, 2 for the hands, 4 for the other cue, added up.</param>
        /// <param name="isEmpty">Nothing is left in the packet for anybody else.</param>
        /// <returns>False when there was nothing of ours in it.</returns>
        public static bool TakeStream(object packet, float[] cue, float[] hands, float[] other, out byte found, out ushort sender, out double head,
            out bool isEmpty)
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
                    _read(entry, kind == 0 ? cue : kind == 1 ? hands : other);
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
                what = TryReadId(id.ToByteArray(), out byte type, out ushort from) ? ((type - First) << 16) | from : NotOurs;
                Known[id] = what;
            }
            kind = what >> 16;
            sender = (ushort)what;
            return what != NotOurs;
        }

        /// <summary>Whether an id was made by HandCodec.PoseId for a cue or the hands.</summary>
        internal static bool TryReadId(byte[] id, out byte type, out ushort sender)
        {
            type = 0;
            sender = 0;
            if (!HandCodec.HasMagic(id) || id[2] != HandCodec.Version || id[3] < First || id[3] >= First + Kinds)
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

        /// <summary>
        /// Small functions that do it as fast as Nitrox itself. Sixty packets a second are too many for reflection. They are
        /// the same as in <see cref="Tennis"/>, which keeps its own: neither game shall stop working because of the other.
        /// </summary>
        private static void MakeFunctions()
        {
            _entryType = _simpleMovement.DeclaringType;
            Type list = _movementList.DeclaringType, packetType = _vehicleMovements.DeclaringType;
            ParameterExpression id = Expression.Parameter(typeof(object)), floats = Expression.Parameter(typeof(float[]));
            ParameterExpression at = Expression.Parameter(typeof(int));
            Expression Number(int n) => Expression.ArrayIndex(floats, Expression.Add(at, Expression.Constant(n)));
            _newList = Expression.Lambda<Func<IList>>(Expression.Convert(Expression.New(_movementList), typeof(IList))).Compile();
            _newEntry = Expression.Lambda<Func<object, float[], int, object>>(Expression.Convert(
                Expression.New(_simpleMovement, Expression.Convert(id, _idFromBytes.DeclaringType),
                    Expression.New(_vec3, Number(0), Number(1), Number(2)),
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
    }
}
