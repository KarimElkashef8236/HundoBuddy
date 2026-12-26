using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>One friend whose voice arrives: their line, their loudspeaker, and what is between you and them.</summary>
internal sealed class VoiceFriend
{
    private const float SameDoor = 2f;    // Metres from the middle of a door to the line between two heads.
    private const float LookEvery = 0.2f; // Where a friend is comes out of Nitrox, which is slow to ask.
    private static readonly int Swims = Animator.StringToHash("is_underwater");

    private readonly short[] _sound = new short[VoiceCodec.Samples];
    private readonly byte[] _bytes = new byte[VoiceCodec.Bytes];
    private VoiceSpeaker _speaker;
    private bool _failed, _asked, _wasTalking;
    private uint _noise = 99;
    private VoiceHeard _heard;

    private GameObject _body;
    private Animator _view;
    private SubRoot _ship;
    private Component _room;
    private bool _inVehicle;
    private float _nextLook;

    public VoiceFriend(ushort id) => Id = id;

    public ushort Id { get; }

    public VoiceLine Line { get; } = new();

    /// <summary>How it should sound now. The loudspeaker follows within a moment.</summary>
    public VoiceHeard Heard => _heard;

    public VoiceSpeaker Speaker => _speaker;

    /// <summary>A piece has arrived. False when it wasn't a whole one.</summary>
    public bool Take(double time, float[] floats, sbyte[] small)
    {
        if (!VoicePacket.Unpack(Id, time, floats, small, _bytes, out ushort number, out byte flags) || !VoiceCodec.Decode(_bytes, _sound))
        {
            return false;
        }
        _asked = (flags & VoicePacket.Radio) != 0;
        if (!Line.Talking)
        {
            _heard = Listen(); // It may be the radio from the first word on.
        }
        if (_heard.Radio)
        {
            VoiceSound.Radio(_sound, ref _noise);
        }
        Line.Take(number, flags, _sound);
        _wasTalking = true;
        return true;
    }

    /// <summary>Called every frame.</summary>
    public void Tick(float loud, float seconds)
    {
        if (_wasTalking && !Line.Talking)
        {
            _wasTalking = false;
            if (_heard.Radio)
            {
                Line.Click();
            }
        }
        if (Line.Busy)
        {
            // Not in the middle of the click: that belongs to the radio it came from.
            _heard = Line.Talking || !_heard.Radio ? Listen() : _heard;
        }
        if (_speaker == null && !_failed && Line.Busy)
        {
            _speaker = VoiceSpeaker.Make(FMODUnity.RuntimeManager.CoreSystem);
            _failed = _speaker == null;
            if (_failed)
            {
                Plugin.LogOnce("voice-speaker", "The game's sound engine can't play a friend's voice.");
            }
        }
        _speaker?.Tick(Line, _heard, loud, seconds);
    }

    public void Remove()
    {
        _speaker?.Remove();
        _speaker = null;
    }

    // ---------- What is between you ----------

    private VoiceHeard Listen()
    {
        if (VoiceChat.Pretend != null)
        {
            return VoiceRules.Hear(VoiceChat.Pretend(Id), VoiceChat.Reach, _heard.Radio);
        }
        LookForThem(Time.unscaledTime);
        Camera ears = MainCamera.camera;
        if (!_body || !ears || !Player.main)
        {
            return new VoiceHeard { Loud = VoiceRules.RadioLoud, Highest = VoiceRules.RadioHighest, Radio = true };
        }
        return VoiceRules.Hear(Between(_body.transform, ears.transform), VoiceChat.Reach, _heard.Radio);
    }

    private void LookForThem(float now)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        object remote = NitroxBridge.FindRemote(Id);
        GameObject body = NitroxBridge.BodyOf(remote);
        if (!ReferenceEquals(body, _body))
        {
            _body = body;
            GameObject model = NitroxBridge.ModelOf(remote);
            _view = model ? model.GetComponent<Animator>() : null;
        }
        _ship = NitroxBridge.SubRootOf(remote);
        _room = _ship ? _ship : NitroxBridge.PodOf(remote);
        _inVehicle = NitroxBridge.Vehicles.Of(remote);
    }

    private VoiceBetween Between(Transform body, Transform ears)
    {
        Player you = Player.main;
        // The avatar turns with the friend's head, so its mouth is in front of it.
        Vector3 mouth = body.TransformPoint(HandSync.AvatarEyes + new Vector3(0f, -0.08f, 0.06f));
        Vector3 way = mouth - ears.position;
        Component yourRoom = you.currentSub ? you.currentSub : you.currentEscapePod;
        // The alien buildings are dry, though they are far below the surface. There a friend walks instead of swimming.
        bool dry = _room || _inVehicle || mouth.y >= Ocean.GetOceanLevel() || (_view && _view.isActiveAndEnabled && !_view.GetBool(Swims));
        return new VoiceBetween
        {
            Distance = way.magnitude,
            Direction = ears.InverseTransformDirection(way.normalized),
            YouUnderWater = you.IsUnderwater(),
            FriendUnderWater = !dry,
            Hull = yourRoom != _room,
            Vehicle = _inVehicle || you.GetVehicle(),
            Doors = _ship && _ship == you.currentSub && _ship.isCyclops ? ClosedDoors(_ship, ears.position, mouth) : 0,
            AskedForRadio = _asked,
        };
    }

    // The doors of the ship you are in, and a box around each. Looked up again only for another ship.
    private static SubRoot _doorsOf;
    private static readonly List<Openable> Doors = new();
    private static readonly List<BoxCollider> Boxes = new();

    private static int ClosedDoors(SubRoot ship, Vector3 from, Vector3 to)
    {
        if (!ReferenceEquals(ship, _doorsOf))
        {
            FindDoors(ship);
        }
        int closed = 0;
        for (int i = 0; i < Doors.Count; i++)
        {
            Openable door = Doors[i];
            BoxCollider box = Boxes[i];
            if (door && !door.isOpen && box && VoiceRules.IsBetween(box.transform.TransformPoint(box.center),
                    box.transform.TransformDirection(VoiceRules.Thinnest(box.size)), from, to, SameDoor))
            {
                closed++;
            }
        }
        return closed;
    }

    private static void FindDoors(SubRoot ship)
    {
        _doorsOf = ship;
        ship.GetComponentsInChildren(true, Doors);
        Boxes.Clear();
        foreach (Openable door in Doors)
        {
            // The others are only there to feel whether somebody is in the way. The hatch in the floor has no more than those.
            BoxCollider[] all = door.GetComponents<BoxCollider>();
            Boxes.Add(Array.Find(all, box => !box.isTrigger) ?? (all.Length > 0 ? all[0] : null));
        }
    }
}
