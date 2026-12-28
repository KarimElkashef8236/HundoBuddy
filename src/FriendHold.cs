using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>Why you no longer hold a friend.</summary>
internal enum FriendHoldEnd
{
    None,
    Opened,  // Your own hand.
    Taken,   // A menu, a vehicle, a creature, or you left the water.
    Gone,    // They left the water or the game.
    Lost,    // Too far apart.
    HeldUp,  // Something solid is in between.
    Freed,   // They pushed their stick.
    Older,   // Their HundoBuddy can't be held, now that they are awake.
}

/// <summary>
/// Taking hold of a friend in the water, with a closing hand: to pull them up, to be pulled along, to share your air.
///
/// There used to be two holds, one for a friend with a Seaglide and one for a friend who has passed out. Each had its own
/// short reach around the chest, and a grip that missed swam you away. Now it is one, for every friend who swims, and the
/// whole body counts (see FriendHoldRules).
///
/// In Nitrox each game moves only its own player. So whoever is held is moved by their own game (see FriendHeld), and here
/// they are drawn at your hand meanwhile (see FriendHoldView). When their Seaglide runs, it is the other way round: they
/// pull you (see GlideTow). A friend with an older HundoBuddy still gets the messages it knows. It can pull you with a
/// Seaglide, and be pulled when it has passed out, but not be held awake.
/// </summary>
internal static class FriendHold
{
    private const float NearAwake = 3f, NearOut = 6f;   // Metres. Only then your hands are measured.
    private const float TellEvery = 0.5f, TellAtMostEvery = 0.1f, TellOlderEvery = 1f;
    private const float Moved = 0.03f;                  // Metres. Less isn't worth a message of its own.
    private const float AnswerCounts = 1.6f;            // Seconds. An answer comes twice a second.
    private const float ThroughFor = 2f;                // Seconds after a hatch or ladder in which you still have them.
    private const float Doubt = 0.6f;                   // Seconds that a reason to let go has to last.
    private const float FarAwake = 3.5f, ApartFor = 2f; // Metres and seconds, until you have lost them.
    private const float SayEvery = 20f;

    // Not constants, so they can be tried out while the game runs.
    private static float _reachSeat = 1.7f;             // Through the hull, when somebody passed out in a vehicle.
    private static float _slide = 0.25f;                // Seconds in which their body slides into your hand.
    private static Vector3 _noHand = new(0.15f, -0.25f, 0.75f); // On a monitor: where your hand would be, seen from your eyes.

    /// <summary>The first version whose player can be held while awake.</summary>
    internal static readonly ModVersion First = new(1, 0, 0);

    private sealed class Hand
    {
        public bool On;
        public FriendAnchor Anchor;
        public Vector3 Arm;                // From your eyes to the palm, in the axes of the room you play in.
        public GlideFriends.Friend Near;   // What this hand would take now.
        public FriendPart Part;
        public bool Left;                  // Which of their hands, for a hand that takes a hand.
        public float Distance;
    }

    private static readonly HookGuard Guard = new("holding on to a friend");
    private static readonly Hand[] Hands = { new(), new() };
    private static GlideFriends.Friend _friend;         // Whom you hold.
    private static int _hand;                           // The hand that counts. It stays the last one while a hatch has it.
    private static bool _clicked, _leads, _wasOut, _wasClosed;
    private static float _since, _through, _apartSince, _doubtSince, _nextTell, _lastTell, _nextOlder, _nextSay;
    private static FriendHoldEnd _doubted;
    private static ushort _saidTo;
    private static FriendAnswer _answer;
    private static float _answerAt;
    private static Vector3 _toEyes, _toldArm, _toldEyes;

    public static void Bind(ConfigFile config) => FriendHeld.Bind(config);

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.FriendHold, Received);
        FriendHoldMotor.Register();
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("Holding a friend", new Grip());
        }
    }

    /// <summary>Whom you hold, or null.</summary>
    internal static GlideFriends.Friend Friend => _friend;

    internal static bool Holds(ushort id) => _friend != null && _friend.Id == id;

    /// <summary>Seconds since you took hold of them.</summary>
    internal static float Age(float now) => now - _since;

    /// <summary>Whether you lead, in case they hold you as well.</summary>
    internal static bool Leads => _leads;

    /// <summary>The hand that has them. 0 left, 1 right.</summary>
    internal static int HandOn => _hand;

    /// <summary>Whether they go where your hand goes, as their game has said a moment ago.</summary>
    internal static bool Follows(float now) => _friend != null && _answer == FriendAnswer.Follows && now - _answerAt < AnswerCounts;

    /// <summary>Whether this hand would take hold of this friend if it closed now, or has them.</summary>
    internal static bool Reaches(int hand, ushort id) =>
        Holds(id) || (Hands[hand].Near != null && Hands[hand].Near.Id == id && Hands[hand].Part != FriendPart.None);

    /// <summary>Called every frame, after the desk has looked at your hands.</summary>
    public static void Tick()
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            float now = Time.unscaledTime;
            Player player = Player.main;
            FriendHeld.Tick(player, now);
            if (_friend != null)
            {
                Watch(player, now);
            }
            else
            {
                SayFull(player);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>The session ended. There is nobody left to tell.</summary>
    public static void Reset()
    {
        Forget(coasts: false);
        Hands[0].Near = Hands[1].Near = null;
        _nextSay = 0f;
        FriendHeld.Reset();
        FriendHoldView.Reset();
        FriendHoldMotor.Reset();
    }

    internal static void Failed(Exception e)
    {
        Guard.Failed(e);
        Forget(coasts: false);
    }

    // ---------- What is in reach ----------

    /// <summary>Whether this friend can be taken hold of at all.</summary>
    private static bool MayTake(GlideFriends.Friend friend, Player player, bool isOut)
    {
        if (!friend.Body || !friend.Chest)
        {
            return false;
        }
        if (isOut)
        {
            return true; // Also in a seat or aboard.
        }
        return friend.Swims && HangOn.Swims(player) && (PeerCheck.Knows(friend.Id, First) || (friend.Holds && GlideTogether.HoldOn.Value));
    }

    /// <summary>Whether anybody who can be taken is near you.</summary>
    /// <param name="onlyOut">Only somebody who has passed out.</param>
    internal static bool IsAnyNear(Player player, bool onlyOut)
    {
        Vector3 me = player.transform.position;
        foreach (GlideFriends.Friend friend in GlideFriends.All)
        {
            bool isOut = BlackoutHelp.IsOut(friend.Id);
            float near = isOut ? NearOut : NearAwake;
            if ((isOut || !onlyOut) && MayTake(friend, player, isOut) && (friend.Body.transform.position - me).sqrMagnitude < near * near)
            {
                return true;
            }
        }
        return false;
    }

    internal static FriendShape ShapeOf(GlideFriends.Friend friend)
    {
        Vector3 chest = friend.Chest.position;
        Vector3 hips = friend.Hips ? friend.Hips.position : chest;
        return new FriendShape(friend.Body.transform.position, chest, hips,
            friend.LeftAnkle ? friend.LeftAnkle.position : hips, friend.RightAnkle ? friend.RightAnkle.position : hips);
    }

    /// <summary>How far a palm is from the nearest friend, and what of them it is at. Remembers it for this hand.</summary>
    private static float Look(int index, Vector3 palm, Player player)
    {
        Hand hand = Hands[index];
        hand.Near = null;
        hand.Part = FriendPart.None;
        hand.Distance = float.MaxValue;
        bool carries = InHand.Carries(index);
        if (HandDesk.Occupant(index) != null && !carries)
        {
            return float.MaxValue; // The torch is clipped into it.
        }
        bool onlyOut = carries || (index == 1 && Inventory.main && Inventory.main.GetHeld() != null);
        foreach (GlideFriends.Friend friend in GlideFriends.All)
        {
            bool isOut = BlackoutHelp.IsOut(friend.Id);
            if ((_friend != null && !Holds(friend.Id)) || (onlyOut && !isOut) || !MayTake(friend, player, isOut)
                || (friend.Body.transform.position - palm).sqrMagnitude > NearOut * NearOut)
            {
                continue;
            }
            float distance = Touch(friend, palm, isOut, out FriendPart part, out bool left);
            bool better = part != FriendPart.None == (hand.Part != FriendPart.None) ? distance < hand.Distance : part != FriendPart.None;
            if (better)
            {
                hand.Near = friend;
                hand.Part = part;
                hand.Left = left;
                hand.Distance = distance;
            }
        }
        return hand.Part == FriendPart.None ? float.MaxValue : hand.Distance;
    }

    /// <summary>
    /// The tool in your right hand stays there for a friend who is awake, so that hand takes nobody. Without a word, that
    /// looks as if holding on to a friend didn't work at all.
    /// </summary>
    private static void SayFull(Player player)
    {
        if (!Hooks.SubmersedVr || !HandDesk.CanRead)
        {
            return; // Without a headset, or before SteamVR has the buttons.
        }
        bool closed = HelmWheelInput.Closed(1), closes = closed && !_wasClosed;
        _wasClosed = closed;
        if (!player || !Inventory.main || Inventory.main.GetHeld() == null || Blackout.IsOut
            || player.currentMountedVehicle || !HelmControls.HandsFree() || !HangOn.Swims(player) || !HelmWheelHands.IsTracked(1, Time.unscaledTime)
            || !IsAnyNear(player, onlyOut: false) || !HelmWheelHands.TryWrist(1, out Vector3 wrist, out Quaternion turn))
        {
            return;
        }
        Vector3 palm = wrist + turn * HelmWheelHands.Palm(1);
        foreach (GlideFriends.Friend friend in GlideFriends.All)
        {
            if (BlackoutHelp.IsOut(friend.Id) || !MayTake(friend, player, isOut: false))
            {
                continue;
            }
            float distance = Touch(friend, palm, isOut: false, out FriendPart part, out _);
            if (part == FriendPart.None)
            {
                continue;
            }
            HandHint.Near(1, "friend-full", "Hold on with your empty hand");
            if (closes)
            {
                HandLog.Say("a friend, but the hand is full", $"{Inventory.main.GetHeld().GetTechType()} in it, {distance:0.00} m from the {part.ToString().ToLowerInvariant()}.");
            }
            return;
        }
    }

    private static float Touch(GlideFriends.Friend friend, Vector3 palm, bool isOut, out FriendPart part, out bool left)
    {
        left = false;
        if (isOut && NitroxBridge.InVehicleOrChair(friend.Remote))
        {
            float through = Vector3.Distance(palm, friend.Chest.position);
            part = through < _reachSeat ? FriendPart.Body : FriendPart.None;
            return through;
        }
        float toHand = float.MaxValue;
        if (HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands theirs) && theirs)
        {
            float one = theirs.ToForearm(true, palm), other = theirs.ToForearm(false, palm);
            left = one <= other;
            toHand = Mathf.Min(one, other);
        }
        return FriendHoldRules.Touch(palm, ShapeOf(friend), toHand, isOut, out part);
    }

    // ---------- Taking hold ----------

    private static bool Take(int index, HandPlace at)
    {
        Hand hand = Hands[index];
        GlideFriends.Friend friend = hand.Near;
        Player player = Player.main;
        if (friend == null || hand.Part == FriendPart.None || !friend.Body || !player || (_friend != null && !Holds(friend.Id)))
        {
            return false;
        }
        if (index == 1 && Inventory.main.GetHeld() != null)
        {
            Inventory.main.quickSlots.Deselect(); // Somebody's life comes before the tool.
        }
        InHand.PutAway(index); // And before a bottle or a fish. That stays in your bag.
        Vector3 eyes = EyesFrom(index);
        hand.On = true;
        hand.Anchor = FriendHoldRules.Anchor(at.Palm, ShapeOf(friend), hand.Part == FriendPart.Hand);
        hand.Arm = InRoom(at.Palm - eyes);
        Haptics.Buzz((Haptics.Hand)index, 0.12f, 50f, 0.9f);
        _through = 0f;
        if (_friend == null)
        {
            _hand = index;
            _toEyes = friend.Body.transform.position - at.Palm;
            string part = hand.Part.ToString().ToLowerInvariant();
            Begin(friend, $"{(index == 0 ? "left" : "right")} hand, {hand.Distance:0.00} m from the {part}");
        }
        return true;
    }

    /// <summary>On a monitor, somebody who has passed out is taken with a click.</summary>
    internal static bool TakeByClick(ushort id)
    {
        GlideFriends.Friend friend = GlideFriends.Find(id);
        if (_friend != null || friend == null || !friend.Body || !friend.Chest)
        {
            return false;
        }
        _clicked = true;
        Hands[0].Anchor = new FriendAnchor(0.1f, Vector3.zero);
        _hand = 0;
        Vector3 eyes = MainCamera.camera.transform.position;
        _toEyes = friend.Body.transform.position - eyes - ArmWithoutHand();
        Begin(friend, "with a click");
        return true;
    }

    internal static void LetGoByClick()
    {
        if (_clicked)
        {
            End(FriendHoldEnd.Opened);
        }
    }

    private static void Begin(GlideFriends.Friend friend, string how)
    {
        float now = Time.unscaledTime;
        _friend = friend;
        _since = _apartSince = now;
        _leads = true;
        _wasOut = BlackoutHelp.IsOut(friend.Id);
        _answer = FriendAnswer.None;
        _doubted = FriendHoldEnd.None;
        _nextTell = _nextOlder = 0f;
        string they = _wasOut ? "passed out" : GlideFriends.Runs(friend) ? "on a running Seaglide"
            : friend.Holds ? "holding a Seaglide" : "swimming";
        HandLog.Say("a friend", $"hold began, {how}, they are {they}.");
        if (!_wasOut)
        {
            SayHold(friend, now); // Somebody who has passed out has a text of their own, see BlackoutHelp.
        }
    }

    private static void SayHold(GlideFriends.Friend friend, float now)
    {
        if (now < _nextSay && _saidTo == friend.Id)
        {
            return; // Again and again within seconds: you know by now.
        }
        _nextSay = now + SayEvery;
        _saidTo = friend.Id;
        string air = FriendWatch.TryAir(friend.Id, out float seconds) ? $" ({Mathf.RoundToInt(seconds)} s of air)" : "";
        GameMessages.Show($"You hold on to {FriendBodies.NameOf(friend.Id)}{air}. Open your hand to let go.",
            logged: "You hold on to a friend.");
    }

    // ---------- While you hold them ----------

    /// <summary>Every frame while the desk says that this hand has them.</summary>
    private static bool Hold(int index, HandPlace at)
    {
        Hand hand = Hands[index];
        if (_friend == null || !hand.On)
        {
            return false;
        }
        if (HelmWheelHands.IsTracked(index, Time.unscaledTime))
        {
            hand.Arm = InRoom(at.Palm - EyesFrom(index)); // Otherwise the last place that was sure.
        }
        return true;
    }

    private static void HandLetGo(int index, bool opened)
    {
        Hands[index].On = false;
        if (_friend == null)
        {
            return;
        }
        if (Hands[1 - index].On)
        {
            _hand = 1 - index; // The other one still has them.
            return;
        }
        Player me = Player.main;
        if (!opened && me && me.cinematicModeActive && BlackoutHelp.IsOut(_friend.Id))
        {
            _through = Time.unscaledTime + ThroughFor; // A hatch has your hands. Keep them until you are through.
            return;
        }
        End(opened ? FriendHoldEnd.Opened : FriendHoldEnd.Taken);
    }

    private static void Watch(Player player, float now)
    {
        bool isOut = BlackoutHelp.IsOut(_friend.Id);
        if (_wasOut && !isOut)
        {
            HandLog.Say("a friend woke up", "they are still held.");
            if (_clicked)
            {
                End(FriendHoldEnd.Opened); // Without a hand there is nothing that could open later.
                return;
            }
        }
        _wasOut = isOut;
        FriendHoldEnd why = Why(player, isOut, now);
        if (why != FriendHoldEnd.None)
        {
            End(why);
            return;
        }
        bool mutual = FriendHeld.IsHeldBy(_friend.Id);
        _leads = !mutual || !NitroxBridge.InSession(out ushort me)
            || FriendHoldRules.Leads(me, _friend.Id, now - _since, FriendHeld.Age(now), FriendHeld.TheyLead);
        bool mayPull = !isOut && GlideTogether.HoldOn.Value && HangOn.Swims(player) && !HangOn.Pulls
            && !(mutual && _leads && (GlideTogether.MotorRuns || GlideThrottle.Wants));
        bool theyPull = GlideFriends.Runs(_friend) || (_friend.Holds && !PeerCheck.Knows(_friend.Id, First));
        switch (FriendHoldRules.RopeOf(mayPull, theyPull, _answer, Follows(now), mutual, _leads, WantsToDrive(player)))
        {
            case FriendRope.Pulls:
                GlideTow.Pull(_friend);
                break;
            case FriendRope.Off:
                bool wasPulled = GlideTow.IsOn;
                GlideTow.Pull(null);
                if (wasPulled && mutual)
                {
                    FriendHoldMotor.Coast();
                }
                break;
        }
        if (_friend.Chest)
        {
            Vector3 toEyes = FriendHoldRules.ToEyes(Hands[_hand].Anchor, ShapeOf(_friend));
            _toEyes = Vector3.Lerp(_toEyes, toEyes, 1f - Mathf.Exp(-Time.deltaTime / _slide));
        }
        Tell(now);
    }

    /// <summary>Your own Seaglide would go now, with the trigger or with the stick.</summary>
    private static bool WantsToDrive(Player player) => GlideThrottle.Wants
        || (GlideTogether.Held() is { } mine && mine && mine.HasEnergy() && FriendHeld.Push(player) >= FriendHoldRules.HalfWay);

    private static FriendHoldEnd Why(Player player, bool isOut, float now)
    {
        if (!_friend.Body || !_friend.Model)
        {
            return FriendHoldEnd.Gone;
        }
        if (!player || !player.IsAlive() || Blackout.IsOut || WaitScreen.IsWaiting || player.currentMountedVehicle)
        {
            return FriendHoldEnd.Taken;
        }
        if (!_clicked && !Hands[0].On && !Hands[1].On)
        {
            // Through a hatch or up a ladder. Whoever keeps their hand closed meanwhile still has them afterwards.
            if (player.cinematicModeActive)
            {
                _through = now + ThroughFor;
            }
            else if (HelmWheelInput.Closed(_hand))
            {
                _through = Mathf.Max(_through, now + 0.2f);
            }
            if (now > _through)
            {
                return FriendHoldEnd.Opened;
            }
        }
        if (GlideTow.End != FriendHoldEnd.None)
        {
            return GlideTow.End;
        }
        float far = isOut ? BlackoutTow.TooFar : GlideTow.IsOn ? GlideTow.TooFar : FarAwake;
        if (now < _through || (_friend.Body.transform.position - player.transform.position).sqrMagnitude < far * far)
        {
            _apartSince = now;
        }
        else if (now - _apartSince > (isOut ? ApartFor : Doubt))
        {
            return FriendHoldEnd.Lost;
        }
        if (isOut)
        {
            return FriendHoldEnd.None;
        }
        FriendHoldEnd why = !HangOn.Swims(player) ? FriendHoldEnd.Taken : !_friend.Swims ? FriendHoldEnd.Gone
            : !PeerCheck.Knows(_friend.Id, First) && !_friend.Holds ? FriendHoldEnd.Older : FriendHoldEnd.None;
        if (why != _doubted)
        {
            _doubted = why;
            _doubtSince = now;
        }
        return now - _doubtSince > Doubt ? why : FriendHoldEnd.None; // A head out of the water for a moment doesn't count.
    }

    /// <summary>Your game says it again and again, so it is over by itself should your game be gone.</summary>
    private static void Tell(float now)
    {
        if (!PeerCheck.Knows(_friend.Id, First))
        {
            TellOlder(now);
            return;
        }
        Vector3 arm = Arm(_hand);
        bool moved = (arm - _toldArm).sqrMagnitude > Moved * Moved || (_toEyes - _toldEyes).sqrMagnitude > Moved * Moved;
        if (now >= _nextTell || (moved && now >= _lastTell + TellAtMostEvery))
        {
            _nextTell = now + TellEvery;
            _lastTell = now;
            _toldArm = arm;
            _toldEyes = _toEyes;
            float who = FriendHoldRules.PackWho(_friend.Id, now - _since);
            byte how = FriendHoldRules.PackHold(_hand == 0, _leads);
            PeerEvents.Send(PeerEvents.FriendHold, how, _toEyes, new Quaternion(arm.x, arm.y, arm.z, who));
        }
    }

    /// <summary>What a 0.9.0 understands: that you pull somebody who has passed out, or that its Seaglide pulls you.</summary>
    private static void TellOlder(float now)
    {
        if (now < _nextOlder)
        {
            return;
        }
        bool isFirst = _nextOlder == 0f;
        _nextOlder = now + TellOlderEvery;
        var to = new Vector3(_friend.Id, 0f, 0f);
        if (_wasOut)
        {
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Hold, to, Quaternion.identity);
        }
        else if (isFirst)
        {
            PeerEvents.Send(PeerEvents.Tow, GlideTow.HoldsOn, to, Quaternion.identity);
        }
    }

    // ---------- The end of it ----------

    private static void End(FriendHoldEnd why)
    {
        GlideFriends.Friend friend = _friend;
        float now = Time.unscaledTime;
        HandLog.Say("a friend let go", $"hold ended after {now - _since:0.0} s: {why}, {Apart():0.0} m apart.");
        if (PeerCheck.Knows(friend.Id, First))
        {
            float who = FriendHoldRules.PackWho(friend.Id, now - _since);
            PeerEvents.Send(PeerEvents.FriendHold, FriendHoldRules.LetGo, Vector3.zero, new Quaternion(0f, 0f, 0f, who));
        }
        else
        {
            var to = new Vector3(friend.Id, 0f, 0f);
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.LetGo, to, Quaternion.identity);
            PeerEvents.Send(PeerEvents.Tow, GlideTow.LetsGo, to, Quaternion.identity);
        }
        if (why != FriendHoldEnd.Opened) // You didn't do it yourself, so your hand should know.
        {
            var hand = _clicked ? Haptics.Hand.Both : (Haptics.Hand)_hand;
            Haptics.Buzz(hand, 0.05f, 80f, 0.7f);
            Haptics.Buzz(hand, 0.05f, 80f, 0.7f, 0.12f);
        }
        Forget(coasts: true);
        string text = Words(why);
        if (text != null && HandHint.Count("friend-end-" + why, 5))
        {
            GameMessages.Show(string.Format(text, FriendBodies.NameOf(friend.Id)), logged: string.Format(text, "A friend"));
        }
    }

    private static float Apart() =>
        _friend.Body && Player.main ? Vector3.Distance(_friend.Body.transform.position, Player.main.transform.position) : -1f;

    /// <summary>Null when there is nothing to explain.</summary>
    private static string Words(FriendHoldEnd why) => why switch
    {
        FriendHoldEnd.Freed => "{0} swims on alone.",
        FriendHoldEnd.HeldUp => "Something is between you and {0}, so you let go.",
        FriendHoldEnd.Lost => "{0} was too far away, so you let go.",
        _ => null,
    };

    private static void Forget(bool coasts)
    {
        bool wasPulled = GlideTow.IsOn;
        _friend = null;
        _clicked = false;
        Hands[0].On = Hands[1].On = false;
        _answer = FriendAnswer.None;
        GlideTow.Pull(null);
        if (coasts && wasPulled)
        {
            FriendHoldMotor.Coast();
        }
    }

    // ---------- News ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Guard.On || !NitroxBridge.InSession(out ushort me)
            || !FriendHoldRules.UnpackWho(rotation.w, out ushort to, out float age) || to != me)
        {
            return;
        }
        float now = Time.unscaledTime;
        switch (FriendHoldRules.KindOf(data))
        {
            case FriendHoldRules.Hold:
                var arm = new Vector3(rotation.x, rotation.y, rotation.z);
                FriendHeld.HeldBy(sender, FriendHoldRules.IsLeft(data), FriendHoldRules.SaysLeads(data), position, arm, age, now);
                break;
            case FriendHoldRules.LetGo:
                FriendHeld.LetGoBy(sender);
                break;
            case FriendHoldRules.Answer when Holds(sender):
                Answered(FriendHoldRules.AnswerOf(data), now);
                break;
        }
    }

    private static void Answered(FriendAnswer answer, float now)
    {
        if (answer == FriendAnswer.Off && _answer != answer && HandHint.Count("friend-off", 3))
        {
            GameMessages.Show($"{FriendBodies.NameOf(_friend.Id)} can't be pulled: that is off in their settings.",
                logged: "A friend can't be pulled: that is off in their settings.");
        }
        _answer = answer;
        _answerAt = now;
        if (answer is FriendAnswer.Freed or FriendAnswer.Stuck)
        {
            End(answer == FriendAnswer.Freed ? FriendHoldEnd.Freed : FriendHoldEnd.HeldUp);
        }
    }

    // ---------- Where your hand is ----------

    /// <summary>
    /// Your eyes at the moment the palm is meant for. The room you play in is moved late in the frame, and the palm is
    /// already ahead of that, so the eyes have to be as well.
    /// </summary>
    private static Vector3 EyesFrom(int index)
    {
        HelmWheelHands.TryEyes(index, MainCamera.camera.transform, out Vector3 eyes);
        return eyes;
    }

    private static Vector3 InRoom(Vector3 way) => HelmWheelHands.Room ? Quaternion.Inverse(HelmWheelHands.Room.rotation) * way : way;

    /// <summary>From your eyes to the palm that has them, in the axes of the world.</summary>
    private static Vector3 Arm(int index) =>
        _clicked ? ArmWithoutHand() : HelmWheelHands.Room ? HelmWheelHands.Room.rotation * Hands[index].Arm : Hands[index].Arm;

    private static Vector3 ArmWithoutHand()
    {
        Transform eyes = MainCamera.camera.transform;
        return Quaternion.Euler(0f, eyes.eulerAngles.y, 0f) * _noHand;
    }

    /// <summary>Where the friend you hold is to be drawn now. Asked late in the frame, when everything has been moved.</summary>
    internal static bool TryPlace(out Vector3 place, out Vector3 palm)
    {
        place = palm = default;
        Player player = Player.main;
        if (_friend == null || !player || !MainCamera.camera)
        {
            return false;
        }
        Vector3 eyes = MainCamera.camera.transform.position, arm = Arm(_hand);
        if (!_clicked && HelmWheelHands.TryWrist(_hand, out Vector3 wrist, out Quaternion turn))
        {
            eyes = EyesFrom(_hand);
            if (HelmWheelHands.IsTracked(_hand, Time.unscaledTime))
            {
                arm = wrist + turn * HelmWheelHands.Palm(_hand) - eyes; // Newer than the one of this frame's beginning.
            }
        }
        palm = eyes + arm;
        place = FriendHoldRules.Place(eyes, arm, _toEyes, FriendHeld.Highest(player, _wasOut));
        return true;
    }

    /// <summary>Which of their hands yours has, if it is one.</summary>
    internal static bool HasTheirHand(out bool left)
    {
        left = Hands[_hand].Left;
        return !_clicked && Hands[_hand].Anchor.Along < 0f;
    }

    // ---------- For the desk ----------

    /// <summary>A friend in the water, for a closing hand: the back, the arms, the hips or the legs.</summary>
    private sealed class Grip : Grab
    {
        private bool _isOut;

        // Asked right after Distance. Somebody who has passed out comes before everything else in reach.
        public override int Rank => _isOut ? HandDesk.Urgent : HandDesk.Friend;

        public override bool OnlyNeedsTheGrip => true;

        public override bool Ticks => _friend == null;

        /// <summary>A tool in the right hand is put away for somebody who has passed out, and only for them.</summary>
        public override bool WithFullHand(int hand) => hand == 1 && _friend == null && IsAnyNear(Player.main, onlyOut: true);

        /// <summary>The same for a thing from your bag, in either hand.</summary>
        public override bool WithThingInHand => _friend == null && IsAnyNear(Player.main, onlyOut: true);

        public override bool Ready(Player player) =>
            _friend != null
            || (Guard.On && !_clicked && !Blackout.IsOut && !player.currentMountedVehicle && IsAnyNear(player, onlyOut: false));

        public override float Distance(int hand, HandPlace at)
        {
            float distance = Look(hand, at.Palm, Player.main);
            _isOut = distance < float.MaxValue && BlackoutHelp.IsOut(Hands[hand].Near.Id);
            return distance;
        }

        public override bool Take(int hand, HandPlace at) => FriendHold.Take(hand, at);

        public override bool Hold(int hand, HandPlace at) => FriendHold.Hold(hand, at);

        public override void LetGo(int hand, bool opened) => HandLetGo(hand, opened);

        public override string Hint(int hand, out string key)
        {
            key = null;
            GlideFriends.Friend near = Hands[hand].Near;
            if (_friend != null || near == null)
            {
                return null;
            }
            if (BlackoutHelp.IsOut(near.Id))
            {
                key = "friend-out";
                return "Close your grip and pull them to air";
            }
            if (near.Holds && GlideTogether.HoldOn.Value)
            {
                key = "friend-glide";
                return "Close your grip: their Seaglide pulls you along";
            }
            key = "friend-hold";
            return "Close your grip to hold on to your friend";
        }

        public override string Missed(int hand, HandPlace at)
        {
            if (_friend != null)
            {
                return null;
            }
            Look(hand, at.Palm, Player.main);
            Hand mine = Hands[hand];
            if (mine.Near == null || mine.Distance > 1.5f)
            {
                return null;
            }
            bool isOut = BlackoutHelp.IsOut(mine.Near.Id);
            return $"{mine.Distance:0.00} m from the nearest part of a friend{(isOut ? " who has passed out" : "")}, reach "
                + $"{(isOut ? FriendHoldRules.ReachOut : FriendHoldRules.ReachBody):0.00} m{(XRSettings.enabled ? "" : ", no headset")}";
        }
    }
}
