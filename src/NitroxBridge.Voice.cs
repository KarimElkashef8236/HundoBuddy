using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

// Packets with a piece of somebody's voice (see VoicePacket). Fifty of them come and go every second, so this doesn't
// look things up by name each time like the rest, but makes small functions once that do it as fast as Nitrox itself.
internal static partial class NitroxBridge
{
    private static bool _voiceResolved;
    private static Func<object, float[], sbyte[], double, object> _makeVoice;
    private static Action<object, float[], int, sbyte[], int> _readVoice;
    private static Func<object, Guid> _entryId;
    private static Type _voiceEntry;

    internal static bool ResolveVoice()
    {
        if (_voiceResolved)
        {
            return _makeVoice != null;
        }
        if (!Resolve())
        {
            return false;
        }
        _voiceResolved = true;
        _voiceEntry = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.ExosuitMovementData");
        ConstructorInfo entry = Ctor(_voiceEntry, _idFromBytes.DeclaringType, _vec3.DeclaringType, _quat.DeclaringType, _vec3.DeclaringType,
            _vec3.DeclaringType, typeof(sbyte), typeof(sbyte), typeof(bool), typeof(bool));
        ReadsVoice();
        MakesVoice(entry);
        return true;
    }

    /// <summary>Sends a piece of your voice to everybody in the session.</summary>
    /// <param name="id">From VoiceId.</param>
    public static bool SendVoice(object id, float[] floats, sbyte[] small, double time) =>
        ResolveVoice() && Send(_makeVoice(id, floats, small, time));

    internal static object VoiceMessage(object id, float[] floats, sbyte[] small, double time) => _makeVoice(id, floats, small, time);

    /// <summary>The id all your pieces carry, as Nitrox keeps it.</summary>
    public static object VoiceId(ushort me) => NewId(VoicePacket.Id(me));

    /// <summary>The id of the packet's first entry, when it has as many entries as a piece of voice and nothing else.</summary>
    public static bool MayBeVoice(object packet, out Guid id)
    {
        id = default;
        if (!ResolveVoice() || packet == null || !(_vmData.GetValue(packet) is IList data) || data.Count != VoicePacket.Entries)
        {
            return false;
        }
        foreach (object entry in data)
        {
            if (entry == null || entry.GetType() != _voiceEntry)
            {
                return false;
            }
        }
        id = _entryId(data[0]);
        return true;
    }

    public static double ReadVoice(object packet, float[] floats, sbyte[] small)
    {
        var data = (IList)_vmData.GetValue(packet);
        for (int i = 0; i < VoicePacket.Entries; i++)
        {
            _readVoice(data[i], floats, i * VoicePacket.FloatsEach, small, i * VoicePacket.SmallEach);
        }
        return (double)_vmRealTime.GetValue(packet);
    }

    private static bool _podResolved;
    private static PropertyInfo _rpPod;

    /// <summary>The lifepod another player is in, or null.</summary>
    public static Component PodOf(object remote)
    {
        if (!_podResolved && remote != null)
        {
            _podResolved = true;
            _rpPod = remote.GetType().GetProperty("EscapePod");
        }
        return remote != null ? _rpPod?.GetValue(remote) as Component : null;
    }

    // The 13 numbers of an entry, in the order in which its constructor takes them.
    private static readonly string[] Places = { "Position", "Rotation", "AimTargetLeft", "AimTargetRight" };

    private static void MakesVoice(ConstructorInfo entry)
    {
        ParameterExpression id = Expression.Parameter(typeof(object)), floats = Expression.Parameter(typeof(float[]));
        ParameterExpression small = Expression.Parameter(typeof(sbyte[])), time = Expression.Parameter(typeof(double));
        UnaryExpression sameId = Expression.Convert(id, _idFromBytes.DeclaringType);
        var entries = new List<Expression>();
        for (int i = 0; i < VoicePacket.Entries; i++)
        {
            int at = i * VoicePacket.FloatsEach;
            Expression Number(int n) => Expression.ArrayIndex(floats, Expression.Constant(at + n));
            Expression Place(int n) => Expression.New(_vec3, Number(n), Number(n + 1), Number(n + 2));
            Expression Little(int n) => Expression.ArrayIndex(small, Expression.Constant(n));
            entries.Add(Expression.New(entry, sameId, Place(0), Expression.New(_quat, Number(3), Number(4), Number(5), Number(6)),
                Place(7), Place(10), Little(i * VoicePacket.SmallEach), Little(i * VoicePacket.SmallEach + 1),
                Expression.Constant(false), Expression.Constant(false)));
        }
        NewExpression packet = Expression.New(_vehicleMovements, Expression.ListInit(Expression.New(_movementList), entries), time);
        _makeVoice = Expression.Lambda<Func<object, float[], sbyte[], double, object>>(
            Expression.Convert(packet, typeof(object)), id, floats, small, time).Compile();
    }

    private static void ReadsVoice()
    {
        ParameterExpression from = Expression.Parameter(typeof(object)), floats = Expression.Parameter(typeof(float[]));
        ParameterExpression at = Expression.Parameter(typeof(int)), small = Expression.Parameter(typeof(sbyte[])), smallAt = Expression.Parameter(typeof(int));
        ParameterExpression entry = Expression.Variable(_voiceEntry);
        var steps = new List<Expression> { Expression.Assign(entry, Expression.Convert(from, _voiceEntry)) };
        int n = 0;
        foreach (string place in Places)
        {
            MemberExpression whole = Expression.Property(entry, Prop(_voiceEntry, place));
            foreach (string part in place == "Rotation" ? new[] { "X", "Y", "Z", "W" } : new[] { "X", "Y", "Z" })
            {
                steps.Add(Expression.Assign(Expression.ArrayAccess(floats, Expression.Add(at, Expression.Constant(n++))),
                    Expression.Field(whole, Field(whole.Type, part))));
            }
        }
        n = 0;
        foreach (string wheel in new[] { "SteeringWheelYaw", "SteeringWheelPitch" })
        {
            steps.Add(Expression.Assign(Expression.ArrayAccess(small, Expression.Add(smallAt, Expression.Constant(n++))),
                Expression.Property(entry, Prop(_voiceEntry, wheel))));
        }
        _readVoice = Expression.Lambda<Action<object, float[], int, sbyte[], int>>(
            Expression.Block(typeof(void), new[] { entry }, steps), from, floats, at, small, smallAt).Compile();
        _entryId = Expression.Lambda<Func<object, Guid>>(
            Expression.Property(Expression.Property(Expression.Convert(from, _voiceEntry), Prop(_voiceEntry, "Id")), _idGuid), from).Compile();
    }
}
