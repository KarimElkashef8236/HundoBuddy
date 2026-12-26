using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where a friend looks, for the screen at the helm (see FriendScreen).
///
/// The avatar only turns left and right with the friend's head. In a headset nobody else knows whether they look up or
/// down. So as long as somebody watches, their game asks for it now and then, and the friend's game answers with the
/// way the head is turned, a few times a second. When nobody asks any more, it stops by itself.
/// </summary>
internal static class FriendEyes
{
    private const float AskEvery = 1.5f, AskedFor = 4f; // Seconds.

    private sealed class Head
    {
        public readonly LampTurn Turn = new();
        public byte Says;
        public float At;
    }

    private static readonly Dictionary<ushort, Head> Heads = new();
    private static readonly List<ushort> Greeted = new();
    private static float _nextAsk, _askedUntil, _sentAt;
    private static ushort _asked;
    private static byte _sent;
    private static Quaternion _sentTurn;
    // What is in your hand, and its lamp. Looked up once per thing.
    private static Pickupable _held;
    private static ToggleLights _light;

    public static void Register() => PeerEvents.Listen(PeerEvents.FriendView, Received);

    public static void Reset()
    {
        Heads.Clear();
        Greeted.Clear();
        _nextAsk = _askedUntil = 0f;
        _sent = 0;
    }

    /// <summary>Called every frame while you watch this friend.</summary>
    public static void Watch(ushort friend, float now)
    {
        if (now >= _nextAsk || friend != _asked)
        {
            _nextAsk = now + AskEvery;
            _asked = friend;
            // Everybody gets this, so it says who is meant.
            PeerEvents.Send(PeerEvents.FriendView, EyesRules.Ask, new Vector3(friend, 0f, 0f), Quaternion.identity);
        }
    }

    /// <summary>Which way the friend looks. False when their game said nothing lately.</summary>
    /// <param name="says">The last it said, also when that is old.</param>
    public static bool TryRead(ushort friend, float now, out Quaternion turn, out byte says)
    {
        bool known = Heads.TryGetValue(friend, out Head head), fresh = known && now - head.At < EyesRules.TrustFor;
        turn = fresh ? head.Turn.At(now) : Quaternion.identity;
        says = known ? head.Says : (byte)0;
        return fresh;
    }

    /// <summary>Called every frame: answers whoever watches you.</summary>
    public static void Tick(bool mayWatch, float now)
    {
        Camera eyes = MainCamera.camera;
        if (now >= _askedUntil || !eyes)
        {
            return;
        }
        byte state = EyesRules.Pack(mayWatch, LightIsOn(), IngameMenu.main && IngameMenu.main.gameObject.activeInHierarchy);
        // Whoever doesn't want to be watched doesn't say where they look either.
        Quaternion turn = mayWatch ? eyes.transform.rotation : Quaternion.identity;
        if (EyesRules.IsDue(_sent, state, LampRules.Degrees(_sentTurn, turn), now - _sentAt)
            && PeerEvents.Send(PeerEvents.FriendView, state, Vector3.zero, turn))
        {
            _sent = state;
            _sentTurn = turn;
            _sentAt = now;
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        float now = Time.unscaledTime;
        if (data == EyesRules.Ask)
        {
            if (NitroxBridge.InSession(out ushort me) && Mathf.RoundToInt(position.x) == me)
            {
                Asked(sender, now);
            }
            return;
        }
        if (!EyesRules.IsAnswer(data) || !LampRules.TryUnit(rotation, out Quaternion turn))
        {
            return;
        }
        if (!Heads.TryGetValue(sender, out Head head))
        {
            Heads[sender] = head = new Head();
        }
        if (now - head.At > EyesRules.TrustFor)
        {
            head.Turn.Jump(turn);
        }
        head.Turn.Aim(turn, now);
        head.Says = data;
        head.At = now;
    }

    private static void Asked(ushort sender, float now)
    {
        if (now >= _askedUntil)
        {
            _sent = 0; // Somebody new: they get an answer at once.
        }
        _askedUntil = now + AskedFor;
        if (FriendScreen.On && !Greeted.Contains(sender))
        {
            Greeted.Add(sender);
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} sees through your eyes, on the screen at the helm.",
                "Another player looks through this player's eyes.");
        }
    }

    private static bool LightIsOn()
    {
        Player player = Player.main;
        Vehicle vehicle = player ? player.GetVehicle() : null;
        if (vehicle)
        {
            return vehicle is SeaMoth moth ? moth.toggleLights && moth.toggleLights.GetLightsActive() : vehicle is Exosuit;
        }
        Pickupable held = player && Inventory.main ? Inventory.main.GetHeld() : null;
        if (!ReferenceEquals(held, _held))
        {
            _held = held;
            _light = held ? held.GetComponentInChildren<ToggleLights>(true) : null;
        }
        return _light && _light.GetLightsActive();
    }
}
