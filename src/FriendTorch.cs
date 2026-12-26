using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The torch in a friend's other hand, or the lamp on their shoulder.
///
/// It is in their bag, as far as the game and Nitrox know (see TorchClip). So their game says where it is and whether
/// it is lit, and this hangs the same picture on their avatar. The lamp on the shoulder shines where they look, which
/// Nitrox tells anyway.
/// </summary>
internal static class FriendTorch
{
    private sealed class Lamp
    {
        public ushort Friend;
        public TorchClip.Place Place;
        public bool Lit;
        public Vector3 InHand;
        public Quaternion Turn;
        public float KeepUntil;
        public Transform Hand, Shoulder;
        public Func<Quaternion> Look;
        public Quaternion Shines = Quaternion.identity;
        public TorchPicture Picture;
    }

    private const byte IsLit = 4;          // Next to the place, in the first two bits.
    private const float TellAfter = 2f;    // Seconds. A newcomer's game has to load first.
    private const float Pause = 0.15f;     // Between two messages.
    private const float LookEvery = 0.5f;
    private const float NotYet = 60f, NoMore = 5f; // Seconds to wait for an avatar, and after it is gone.
    private const float LampTime = 0.15f;
    private const string Arm = "export_skeleton/head_rig/neck/chest/clav_L/clav_L_aim/shoulder_L";

    private static float _above = 0.09f, _ahead = 0.08f; // Metres from the shoulder joint to the lens.

    private static readonly List<Lamp> Lamps = new();
    private static byte _told, _state;
    private static Vector3 _inHand;
    private static Quaternion _turn = Quaternion.identity;
    private static float _nextTell, _tellAt = float.PositiveInfinity, _nextLook;

    public static void Register() => PeerEvents.Listen(PeerEvents.SecondTorch, Received);

    // ---------- Your own ----------

    /// <summary>Where your torch is from now on. Only a change is sent.</summary>
    public static void Tell(TorchClip.Place place, bool lit, Vector3 inHand, Quaternion turn)
    {
        _state = Pack(place, lit);
        _inHand = inHand;
        _turn = turn;
    }

    /// <summary>Somebody joined.</summary>
    public static void TellAgain() => _tellAt = Time.unscaledTime + TellAfter;

    internal static byte Pack(TorchClip.Place place, bool lit) => (byte)((byte)place | (lit ? IsLit : 0));

    /// <summary>A place that only a newer version knows counts as none.</summary>
    internal static void Unpack(byte data, out TorchClip.Place place, out bool lit)
    {
        place = (data & 3) <= (int)TorchClip.Place.Shoulder ? (TorchClip.Place)(data & 3) : TorchClip.Place.None;
        lit = (data & IsLit) != 0 && place != TorchClip.Place.None;
    }

    private static void SendNews(float now)
    {
        bool again = now >= _tellAt;
        if (again)
        {
            _tellAt = float.PositiveInfinity;
        }
        if ((again && _state != 0) || (_state != _told && now >= _nextTell))
        {
            _told = _state;
            _nextTell = now + Pause;
            PeerEvents.Send(PeerEvents.SecondTorch, _state, _inHand, _turn);
        }
    }

    // ---------- Theirs ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Unpack(data, out TorchClip.Place place, out bool lit);
        Lamp lamp = Lamps.Find(l => l.Friend == sender);
        if (place == TorchClip.Place.None || !(position.sqrMagnitude <= 1f)) // Nobody's hand is that big.
        {
            Remove(lamp);
            return;
        }
        if (lamp == null)
        {
            Lamps.Add(lamp = new Lamp { Friend = sender });
            TorchPicture.Prepare();
        }
        lamp.Place = place;
        lamp.Lit = lit;
        lamp.InHand = position;
        lamp.Turn = Normal(rotation);
        lamp.KeepUntil = Time.unscaledTime + NotYet;
        _nextLook = 0f;
    }

    /// <summary>What came through the network is never quite of length one, and could be nothing at all.</summary>
    internal static Quaternion Normal(Quaternion q)
    {
        float size = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        return size > 0.1f ? new Quaternion(q.x / size, q.y / size, q.z / size, q.w / size) : Quaternion.identity;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        SendNews(now);
        if (Lamps.Count == 0)
        {
            return;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            for (int i = Lamps.Count - 1; i >= 0; i--)
            {
                Find(Lamps[i], now);
            }
        }
        foreach (Lamp lamp in Lamps)
        {
            Draw(lamp);
        }
    }

    /// <summary>Their avatar, which can be a new one after they got a new body.</summary>
    private static void Find(Lamp lamp, float now)
    {
        object remote = NitroxBridge.FindRemote(lamp.Friend);
        GameObject model = NitroxBridge.ModelOf(remote);
        if (!model)
        {
            lamp.Hand = lamp.Shoulder = null;
            if (now > lamp.KeepUntil)
            {
                Remove(lamp);
            }
            return;
        }
        lamp.KeepUntil = now + NoMore;
        if (!lamp.Shoulder || !lamp.Shoulder.IsChildOf(model.transform))
        {
            lamp.Shoulder = model.transform.Find(Arm);
            lamp.Hand = lamp.Shoulder ? lamp.Shoulder.Find("elbow_L/hand_L") : null;
            lamp.Look = NitroxBridge.LookOf(remote);
        }
    }

    private static void Draw(Lamp lamp)
    {
        if (!lamp.Hand)
        {
            return;
        }
        if (lamp.Picture is not { IsThere: true })
        {
            lamp.Picture = TorchPicture.Make(lamp.Shoulder);
            if (lamp.Picture == null)
            {
                return; // Still loading.
            }
        }
        lamp.Picture.Show(true, lamp.Lit, beam: true);
        if (lamp.Place == TorchClip.Place.Hand)
        {
            lamp.Picture.Hang(lamp.Hand, lamp.InHand, lamp.Turn);
            return;
        }
        Quaternion look = lamp.Look != null ? lamp.Look() : lamp.Shoulder.root.rotation;
        lamp.Shines = Quaternion.Slerp(lamp.Shines, look, 1f - Mathf.Exp(-Time.deltaTime / LampTime));
        lamp.Picture.Aim(lamp.Shoulder, lamp.Shoulder.position + lamp.Shines * new Vector3(0f, _above, _ahead), lamp.Shines);
    }

    private static void Remove(Lamp lamp)
    {
        if (lamp != null)
        {
            lamp.Picture?.Remove();
            Lamps.Remove(lamp);
        }
    }

    public static void Reset()
    {
        for (int i = Lamps.Count - 1; i >= 0; i--)
        {
            Remove(Lamps[i]);
        }
        _told = _state = 0;
        _tellAt = float.PositiveInfinity;
        TorchPicture.Reset();
    }
}
