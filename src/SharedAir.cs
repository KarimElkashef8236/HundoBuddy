using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What the game of a friend answers to an offer of air. These numbers travel.</summary>
internal enum AirAnswer
{
    Took = 0,
    Enough = 1,   // Their tank is more than half full, or you have less than they do.
    Breathes = 2, // There is air where they are.
    No = 3,       // Their setting is off, or somebody else gives them air already.
}

/// <summary>
/// Share your air: hold on to a friend whose tank is less than half full, or hold an empty hand to their face, and you
/// both breathe from your tank.
///
/// Your game can't know exactly how much air a friend has: Nitrox tells it every 3 seconds. So as long as you hold them
/// it only offers a little air, twice a second. The friend's game decides, adds the air, and answers how much it took.
/// Only that is taken from your tank. So no air is lost or made up, and holding out a hand to someone who is fine, or
/// who doesn't have HundoBuddy, costs nothing.
///
/// It used to be silent when nothing came of it, and to begin only when somebody was nearly dead. So a hand at a friend's
/// face did nothing, and nobody knew why. Now the friend's game always answers, and you read what it said.
///
/// Air flows until both have the same, and never takes your last 10 seconds. It is also what wakes a friend who has passed
/// out in your hand. A friend without VR can only give to somebody they have pulled out, but can always be given air.
/// </summary>
internal static class SharedAir
{
    private const string BreathSound = "event:/player/single_breath";

    private const float Near = 2f;        // Metres. Only then your hands are measured.
    private const float OfferEvery = 0.5f, LookEvery = 1f;
    private const float Forget = 5f;      // Without air for longer than a breath takes, sharing has ended.
    private const float SayAgain = 30f;   // Side by side with little left, it starts and stops with every breath.
    private const float TanksEvery = 12f; // How often both tanks are said while it goes on.
    private const float WhyAfter = 1f, WhyEvery = 10f, AnswerWithin = 1.5f, RefuseEvery = 1f;
    private const float BreathEvery = 4f; // The sound of one breath takes 3.5 seconds.

    internal const float AtOnce = 2.5f, Reserve = 10f, Crumb = 0.25f; // In seconds of air.
    internal const float HalfFull = 0.5f; // It starts below this share of a tank.

    // Not constants, so they can be tried out while the game runs. Metres from the friend's eyes to your palm. It lets go
    // later than it takes hold, as nobody floats quite still.
    private static float _reach = 0.6f, _letGo = 1f;
    // Seconds before the first breath. Whoever has passed out is held a moment longer: a hand at their face is quicker.
    private static float _faceFirst = 0.4f, _holdFirst = 0.4f, _outFirst = 1.5f;

    private static readonly List<ushort> Ids = new();
    private static readonly List<KeyValuePair<ushort, Transform>> Faces = new();

    private static ConfigEntry<bool> _on;
    private static FMODAsset _breath;
    private static bool _soundless;
    private static float _nextBreath, _nextTanks;

    // Giving. _offered is what the friend may still say yes to.
    private static float _nextLook, _since, _nextOffer, _offered, _offeredAt, _nextWhy, _gaveAt = float.NegativeInfinity;
    private static int _to = -1;
    private static bool _left, _atFace, _saidWhy;
    private static AirAnswer _answer;
    private static float _answeredAt, _theirAir;

    // Taking.
    private static float _nextRefusal, _tookAt = float.NegativeInfinity;
    private static ushort _from;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "ShareYourAir", true,
        "Under water, hold on to a friend whose tank is less than half full, or hold an empty hand to their face: you both breathe "
        + "from your tank. You always keep about 10 seconds.");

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
        if (!_on.Value || !HandSync.AnyPeer || !HangOn.Swims(player) || Blackout.IsOut || !MainCamera.camera)
        {
            _to = -1;
            return;
        }
        if (now >= _nextLook && Hooks.SubmersedVr)
        {
            _nextLook = now + LookEvery;
            FindFaces();
        }
        bool atFace = FindFriend(out int friend, out bool left);
        if (!atFace && FriendHold.Friend is { } held)
        {
            friend = held.Id;
            left = FriendHold.HandOn == 0;
        }
        if (friend < 0)
        {
            _to = -1;
            return;
        }
        if (friend != _to || (atFace && !_atFace))
        {
            _to = friend;
            _since = now;
            _offered = 0f;
            _answeredAt = float.NegativeInfinity;
            _saidWhy = false;
        }
        _left = left;
        _atFace = atFace;
        bool isOut = BlackoutHelp.IsOut((ushort)friend);
        if (now - _since >= (atFace ? _faceFirst : isOut ? _outFirst : _holdFirst))
        {
            float mine = player.GetOxygenAvailable();
            if (now >= _nextOffer)
            {
                _nextOffer = now + OfferEvery;
                Offer(mine, now);
            }
            Explain((ushort)friend, mine, isOut, now);
        }
    }

    public static void Reset()
    {
        _to = -1;
        _offered = 0f;
        _gaveAt = _tookAt = float.NegativeInfinity;
        _nextLook = _nextWhy = _nextRefusal = 0f;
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

    /// <summary>The friend whose face one of your empty hands is at. -1 for nobody.</summary>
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
            float reach = face.Key == _to && _atFace ? _letGo : _reach;
            float toLeft = leftFree ? Vector3.Distance(PalmOf(leftHand, 0), face.Value.position) : float.MaxValue;
            float toRight = rightFree ? Vector3.Distance(PalmOf(rightHand, 1), face.Value.position) : float.MaxValue;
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

    private static Vector3 PalmOf(Transform wrist, int hand) => wrist.position + wrist.rotation * HelmWheelHands.Palm(hand);

    private static void Offer(float mine, float now)
    {
        float amount = ToOffer(mine);
        if (amount > 0f)
        {
            _offered = Mathf.Min(_offered + amount, 2f * AtOnce); // One answer may still be on its way.
            _offeredAt = now;
            WorldNews.Send(WorldNews.AirOffer, Guid.Empty, Pack((ushort)_to, amount, mine));
        }
    }

    /// <summary>
    /// Why no air flows. A hand at somebody's face always gets an answer. Whoever only holds on to a friend didn't ask for
    /// anything, so they hear of it only when the friend needs air and can't have any.
    /// </summary>
    private static void Explain(ushort friend, float mine, bool isOut, float now)
    {
        if (_saidWhy || now < _nextWhy || now - _since < WhyAfter || !Player.main.IsUnderwater())
        {
            return;
        }
        bool answered = now - _answeredAt < AnswerWithin;
        bool known = FriendWatch.TryAir(friend, out float theirs);
        theirs = answered ? _theirAir : theirs;
        string why = null, logged = null;
        if (ToOffer(mine) <= 0f)
        {
            if (_atFace || isOut || (known && theirs < mine))
            {
                why = logged = "You have too little air yourself.";
            }
        }
        else if (_atFace && now - _gaveAt > AnswerWithin)
        {
            AirAnswer answer = answered ? _answer : known ? AirAnswer.Enough : AirAnswer.No; // An older version doesn't answer.
            bool waits = !answered && now - _since < 2f * AnswerWithin;
            string name = FriendBodies.NameOf(friend);
            string text = answer switch
            {
                AirAnswer.Enough when Mathf.Abs(theirs - mine) < 3f => $"{{0}} has as much air as you ({Mathf.RoundToInt(theirs)} s).",
                AirAnswer.Enough => $"{{0}} has enough air ({Mathf.RoundToInt(theirs)} s).",
                AirAnswer.Breathes => "{0} can breathe here.",
                _ => "{0} doesn't take your air.",
            };
            why = waits ? null : string.Format(text, name);
            logged = string.Format(text, "A friend");
        }
        if (why == null)
        {
            return;
        }
        _saidWhy = true;
        _nextWhy = now + WhyEvery;
        HandLog.Say("air", $"none given: {(ToOffer(mine) <= 0f ? "too little yourself" : answered ? _answer.ToString() : "no answer")}, "
            + $"you have {mine:0} s, they {(answered || known ? $"{theirs:0} s" : "didn't say")}, {(_atFace ? "hand at the face" : "holding them")}.");
        GameMessages.Show(why, logged);
    }

    // In the game of whoever is offered air.
    private static void Offered(ushort sender, int flags, Guid id, long extra)
    {
        Unpack(extra, out ushort to, out float amount, out float theirs);
        Player player = Player.main;
        if (!NitroxBridge.InSession(out ushort me) || to != me || !player || WaitScreen.IsWaiting || !player.liveMixin.IsAlive())
        {
            return;
        }
        float now = Time.unscaledTime, mine = player.GetOxygenAvailable();
        bool goesOn = now - _tookAt < Forget;
        AirAnswer answer = !_on.Value || (goesOn && sender != _from) ? AirAnswer.No // From one friend at a time.
            : player.CanBreathe() ? AirAnswer.Breathes : AirAnswer.Took;
        float take = answer == AirAnswer.Took ? ToTake(mine, player.GetOxygenCapacity(), theirs, amount, goesOn) : 0f;
        if (take <= 0f)
        {
            if (now >= _nextRefusal)
            {
                _nextRefusal = now + RefuseEvery;
                answer = answer == AirAnswer.Took ? AirAnswer.Enough : answer;
                WorldNews.Send(WorldNews.AirTaken, Guid.Empty, Pack(sender, 0f, mine), (int)answer);
            }
            return;
        }
        float took = player.oxygenMgr.AddOxygen(take);
        mine += took;
        WorldNews.Send(WorldNews.AirTaken, Guid.Empty, Pack(sender, took, mine));
        SayTanks(ref _tookAt, sender, "{0} shares air with you", mine, theirs - took, now, 0f);
        _from = sender;
        Breathe(Haptics.Hand.Both, now);
    }

    // Back in the game of whoever offered it.
    private static void Taken(ushort sender, int flags, Guid id, long extra)
    {
        Unpack(extra, out ushort to, out float amount, out float theirs);
        float now = Time.unscaledTime;
        if (!NitroxBridge.InSession(out ushort me) || to != me || !Player.main)
        {
            return;
        }
        if (sender == _to)
        {
            _answer = (AirAnswer)flags;
            _answeredAt = now;
            _theirAir = theirs;
        }
        amount = Mathf.Min(amount, _offered);
        if (amount <= 0f || now - _offeredAt > Forget)
        {
            return;
        }
        _offered -= amount;
        _saidWhy = false;
        Player.main.oxygenMgr.RemoveOxygen(amount);
        // You take turns with the sound. A 0.9.0 doesn't say how much it has now.
        SayTanks(ref _gaveAt, sender, "You share your air with {0}", Player.main.GetOxygenAvailable(), theirs, now, BreathEvery / 2f);
        Breathe(_left ? Haptics.Hand.Left : Haptics.Hand.Right, now);
    }

    /// <summary>Says that air flows when it begins, and what is in both tanks now and then while it goes on.</summary>
    /// <param name="last">When some flowed the last time. Now is noted there.</param>
    private static void SayTanks(ref float last, ushort friend, string begins, float mine, float theirs, float now, float breathAfter)
    {
        bool isNew = now - last > SayAgain;
        last = now;
        if (isNew)
        {
            _nextBreath = now + breathAfter;
        }
        if (!isNew && now < _nextTanks)
        {
            return;
        }
        _nextTanks = now + TanksEvery;
        string name = FriendBodies.NameOf(friend), text = isNew ? begins + ". Stay close.{1}" : "Air:{1}";
        GameMessages.Show(string.Format(text, name, Tanks(mine, theirs, name)),
            logged: string.Format(text, "a friend", Tanks(mine, theirs, "they")));
    }

    /// <summary>What is in both tanks, in whole seconds.</summary>
    internal static string Tanks(float mine, float theirs, string name) =>
        $" You {Mathf.RoundToInt(mine)} s" + (theirs > 0f ? $", {name} {Mathf.RoundToInt(theirs)} s." : ".");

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
    /// How much of an offer to take. It starts when your tank is less than half full, and goes on until both have the same.
    /// </summary>
    internal static float ToTake(float mine, float capacity, float theirs, float offered, bool goesOn)
    {
        if (!goesOn && !(mine < HalfFull * capacity))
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
