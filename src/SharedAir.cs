using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Share your air: hold an empty hand to the face of a friend who is nearly out of air, and you both breathe from your
/// tank. No button, because the grips swim up and down under water.
///
/// Your game can't know exactly how much air a friend has: Nitrox tells it every 3 seconds. So while your hand is there
/// it only offers a little air, twice a second. The friend's game decides, adds the air, and answers how much it took.
/// Only that is taken from your tank. So no air is lost or made up, and holding out a hand to someone who is fine, or
/// who doesn't have HundoBuddy, costs nothing.
///
/// Air flows until both have the same, and never takes your last 10 seconds. A friend without VR can't give, but can
/// be given air.
/// </summary>
internal static class SharedAir
{
    private const string BreathSound = "event:/player/single_breath";

    // From the avatar's face to your wrist. It lets go later than it takes hold, as nobody floats quite still.
    private const float Reach = 0.45f, LetGo = 0.75f, Near = 2f;
    private const float HoldFirst = 0.4f, OfferEvery = 0.5f, LookEvery = 1f;
    private const float Forget = 5f;      // Without air for longer than a breath takes, sharing has ended.
    private const float SayAgain = 30f;   // Side by side with little left, it starts and stops with every breath.
    private const float BreathEvery = 4f; // The sound of one breath takes 3.5 seconds.

    internal const float AtOnce = 2.5f, Reserve = 10f, Crumb = 0.25f; // In seconds of air.

    private static readonly List<ushort> Ids = new();
    private static readonly List<KeyValuePair<ushort, Transform>> Faces = new();

    private static ConfigEntry<bool> _on;
    private static FMODAsset _breath;
    private static bool _soundless;
    private static float _nextBreath;

    // Giving. _offered is what the friend may still say yes to.
    private static float _nextLook, _heldSince, _nextOffer, _offered, _offeredAt, _gaveAt = float.NegativeInfinity;
    private static int _to = -1;
    private static bool _left, _saidEnough;

    // Taking.
    private static float _tookAt = float.NegativeInfinity;
    private static ushort _from;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "ShareYourAir", true,
        "Under water in VR, hold an empty hand to the face of a friend who is nearly out of air: you both breathe from your tank. "
        + "You always keep about 10 seconds.");

    public static void Register()
    {
        WorldNews.Listen(WorldNews.AirOffer, Offered);
        WorldNews.Listen(WorldNews.AirTaken, Taken);
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        Player player = Player.main;
        if (!Hooks.SubmersedVr || !_on.Value || !HandSync.AnyPeer || !player || !player.IsSwimming() || !MainCamera.camera)
        {
            _to = -1;
            return;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            FindFaces();
        }
        if (!FindFriend(out int friend, out bool left))
        {
            _to = -1;
            return;
        }
        if (friend != _to)
        {
            _to = friend;
            _heldSince = now;
            _offered = 0f;
        }
        _left = left;
        if (now - _heldSince >= HoldFirst && now >= _nextOffer)
        {
            _nextOffer = now + OfferEvery;
            Offer(player.GetOxygenAvailable(), now);
        }
    }

    public static void Reset()
    {
        _to = -1;
        _offered = 0f;
        _gaveAt = _tookAt = float.NegativeInfinity;
        _nextLook = 0f;
        Faces.Clear();
    }

    // Asking Nitrox for its players is too slow for every frame.
    private static void FindFaces()
    {
        Faces.Clear();
        Ids.Clear();
        NitroxBridge.RemotePlayerIds(Ids);
        foreach (ushort id in Ids)
        {
            object remote = NitroxBridge.FindRemote(id);
            GameObject body = NitroxBridge.BodyOf(remote);
            if (body && !NitroxBridge.InVehicleOrChair(remote))
            {
                Faces.Add(new KeyValuePair<ushort, Transform>(id, body.transform)); // A player's place is where the eyes are.
            }
        }
    }

    /// <summary>The friend whose face one of your empty hands is at.</summary>
    private static bool FindFriend(out int friend, out bool left)
    {
        friend = -1;
        left = false;
        Vector3 me = MainCamera.camera.transform.position;
        float nearest = float.MaxValue;
        Transform leftHand = null, rightHand = null;
        bool leftFree = false, rightFree = false;
        foreach (KeyValuePair<ushort, Transform> face in Faces)
        {
            if (!face.Value || (face.Value.position - me).sqrMagnitude > Near * Near)
            {
                continue;
            }
            if (!leftHand && (!PetTouch.HandsFree(out leftFree, out rightFree) || !HandSync.LocalHands(out leftHand, out rightHand)))
            {
                return false;
            }
            float reach = face.Key == _to ? LetGo : Reach;
            float toLeft = leftFree ? Vector3.Distance(leftHand.position, face.Value.position) : float.MaxValue;
            float toRight = rightFree ? Vector3.Distance(rightHand.position, face.Value.position) : float.MaxValue;
            float distance = Mathf.Min(toLeft, toRight);
            if (distance < reach && distance < nearest)
            {
                nearest = distance;
                friend = face.Key;
                left = toLeft <= toRight;
            }
        }
        return friend >= 0;
    }

    private static void Offer(float mine, float now)
    {
        float amount = ToOffer(mine);
        if (amount > 0f)
        {
            _offered = Mathf.Min(_offered + amount, 2f * AtOnce); // One answer may still be on its way.
            _offeredAt = now;
            WorldNews.Send(WorldNews.AirOffer, Guid.Empty, Pack((ushort)_to, amount, mine));
        }
        else if (now - _gaveAt < Forget && !_saidEnough)
        {
            _saidEnough = true;
            GameMessages.Show("You need the rest of your air yourself.");
        }
    }

    // In the game of whoever is offered air.
    private static void Offered(ushort sender, int flags, Guid id, long extra)
    {
        Unpack(extra, out ushort to, out float amount, out float theirs);
        Player player = Player.main;
        if (!_on.Value || !NitroxBridge.InSession(out ushort me) || to != me || !player || WaitScreen.IsWaiting
            || !player.liveMixin.IsAlive() || player.CanBreathe())
        {
            return;
        }
        float now = Time.unscaledTime;
        bool goesOn = now - _tookAt < Forget;
        if (goesOn && sender != _from)
        {
            return; // From one friend at a time.
        }
        float take = ToTake(player.GetOxygenAvailable(), player.GetOxygenCapacity(), theirs, amount, goesOn);
        if (take <= 0f)
        {
            return;
        }
        float took = player.oxygenMgr.AddOxygen(take);
        WorldNews.Send(WorldNews.AirTaken, Guid.Empty, Pack(sender, took, 0f));
        if (now - _tookAt > SayAgain)
        {
            string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
            GameMessages.Show($"{name} shares air with you. Stay close.", "A friend shares air with you.");
            _nextBreath = now;
        }
        _from = sender;
        _tookAt = now;
        Breathe(Haptics.Hand.Both, now);
    }

    // Back in the game of whoever offered it.
    private static void Taken(ushort sender, int flags, Guid id, long extra)
    {
        Unpack(extra, out ushort to, out float amount, out _);
        float now = Time.unscaledTime;
        amount = Mathf.Min(amount, _offered);
        if (!NitroxBridge.InSession(out ushort me) || to != me || amount <= 0f || now - _offeredAt > Forget || !Player.main)
        {
            return;
        }
        _offered -= amount;
        Player.main.oxygenMgr.RemoveOxygen(amount);
        if (now - _gaveAt > SayAgain)
        {
            _saidEnough = false;
            string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
            GameMessages.Show($"You share your air with {name}. Stay close.", "You share your air with a friend.");
            _nextBreath = now + BreathEvery / 2f; // You take turns.
        }
        _gaveAt = now;
        Breathe(_left ? Haptics.Hand.Left : Haptics.Hand.Right, now);
    }

    private static void Breathe(Haptics.Hand hand, float now)
    {
        if (now < _nextBreath)
        {
            return;
        }
        _nextBreath = now + BreathEvery;
        Haptics.Buzz(hand, 1f, 25f, 0.25f);
        if (!_breath && !_soundless)
        {
            _soundless = !GameSounds.Exists(BreathSound);
            _breath = _soundless ? null : GameSounds.Asset(BreathSound);
        }
        if (_breath)
        {
            Utils.PlayFMODAsset(_breath, Player.main.transform);
        }
    }

    /// <summary>How much to offer when you have this much air yourself.</summary>
    internal static float ToOffer(float mine)
    {
        float amount = Mathf.Min(AtOnce, mine - Reserve);
        return amount < Crumb ? 0f : amount;
    }

    /// <summary>
    /// How much of an offer to take. It starts when you are nearly out of air, and then goes on until both have the same.
    /// </summary>
    internal static float ToTake(float mine, float capacity, float theirs, float offered, bool goesOn)
    {
        if (!goesOn && !(mine < TroubleWatch.LowAirBelow(capacity)))
        {
            return 0f;
        }
        float amount = Mathf.Min(offered, Mathf.Min((theirs - mine) / 2f, capacity - mine));
        return amount < Crumb ? 0f : amount;
    }

    /// <summary>Who it is for, how much air, and how much the sender has: 16 and twice 12 bits.</summary>
    internal static long Pack(ushort to, float amount, float mine) =>
        to | (long)Mathf.Clamp(Mathf.FloorToInt(amount * 100f), 0, 4095) << 16 | (long)Mathf.Clamp(Mathf.FloorToInt(mine * 10f), 0, 4095) << 28;

    internal static void Unpack(long extra, out ushort to, out float amount, out float theirs)
    {
        to = (ushort)extra;
        amount = ((extra >> 16) & 4095) / 100f;
        theirs = ((extra >> 28) & 4095) / 10f;
    }
}
