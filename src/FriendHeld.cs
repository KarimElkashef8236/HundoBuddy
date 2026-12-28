using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The other side of FriendHold: a friend has taken hold of you, and you go where their hand goes.
///
/// Your own game moves you, because in Nitrox nobody else can. It knows where their hand is drawn, and they have said
/// where you hang on it. It only changes the speed of your swimming, so rocks and hulls stop you as always, and it never
/// turns your view. What it follows is smoothed first: a hand is never still, and your whole view would tremble with it.
///
/// Whoever is awake gets free by pushing the stick. Whoever has passed out can't, and is pulled inside a ship as well
/// (see BlackoutTow).
/// </summary>
internal static class FriendHeld
{
    private const float Silence = 2.5f;       // Seconds without a word: their game is gone.
    private const float AnswerEvery = 0.5f;
    private const float MotorRests = 1f;      // Seconds after your motor has stopped, until you go along with them.
    private const float SayEvery = 20f;
    private const float LongestBody = 1.7f;   // Metres from their palm to your eyes at most.
    private const float TooFar = 8f;          // Metres. Nothing pulls you across that.
    private const float UnderWhenOut = 0.4f;  // Metres below the surface. There is air from one metre on.
    private const float HeadOut = 0.05f;      // Awake, your eyes come out of the water: you breathe there, and still swim.
    private const float StuckGap = 1.2f, StuckFor = 1f;

    // Not constants, so they can be tried out while the game runs. Seconds.
    private static float _steady = 0.15f, _slide = 0.2f;

    private static ConfigEntry<bool> _on;
    private static bool _held, _left, _theyLead, _clear;
    private static ushort _by;
    private static object _remote;
    private static GameObject _body;
    private static float _heardAt, _since, _nextAnswer, _motorAt = -100f, _stuckFor, _nextSay, _gap;
    private static int _checkedIn = -100;             // The frame in which Tick last found everything in order.
    private static ushort _freedFrom;
    private static float _freedAt = float.NegativeInfinity;
    private static Vector3 _saidArm, _saidToEyes;     // As their last message had it.
    private static Vector3 _arm, _toEyes;             // From their eyes to the palm, and on to yours. Smoothed.
    private static HangMotion _motion = new();
    private static readonly FriendStruggle Struggle = new();
    private static FriendAnswer _answer;

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "FriendsCanPullMe", true,
        "A friend who holds on to you in the water pulls you along with their hand. Push your left stick to swim free. "
        + "When you have passed out, they always can.");

    /// <summary>Whether this friend holds you.</summary>
    internal static bool IsHeldBy(ushort id) => _held && _by == id;

    internal static bool TheyLead => _theyLead;

    /// <summary>Seconds since they took hold of you.</summary>
    internal static float Age(float now) => now - _since;

    /// <summary>Whether the next step of the physics follows their hand. Never without being watched.</summary>
    internal static bool Pulls => _held && _clear && Time.frameCount - _checkedIn <= 2;

    /// <summary>How high your eyes may be while somebody holds you.</summary>
    internal static float Highest(Player player, bool isOut) => player.GetWaterLevel() + (isOut ? -UnderWhenOut : HeadOut);

    // ---------- News ----------

    internal static void HeldBy(ushort sender, bool left, bool theyLead, Vector3 toEyes, Vector3 arm, float age, float now)
    {
        if (Blackout.IsOut)
        {
            BlackoutTow.HeldBy(sender, now); // For the way through hatches and through rooms.
        }
        if (_held && _by != sender)
        {
            Reply(sender, FriendAnswer.Stays); // The first one keeps you. Two would only tear at you.
            return;
        }
        if (!_held)
        {
            if (sender == _freedFrom && now - age <= _freedAt + 0.2f)
            {
                Reply(sender, FriendAnswer.Freed); // Still the same hold. They haven't heard yet that you are free.
                return;
            }
            _remote = NitroxBridge.FindRemote(sender);
            _body = NitroxBridge.BodyOf(_remote);
            if (!_body || !Player.main || !Player.main.IsAlive() || WaitScreen.IsWaiting)
            {
                return;
            }
            Begin(sender, FriendHoldRules.Sane(toEyes, LongestBody), FriendHoldRules.Sane(arm, FriendHoldRules.LongestArm), now - age, now);
        }
        _left = left;
        _theyLead = theyLead;
        _saidToEyes = FriendHoldRules.Sane(toEyes, LongestBody);
        _saidArm = FriendHoldRules.Sane(arm, FriendHoldRules.LongestArm);
        _heardAt = now;
    }

    private static void Begin(ushort sender, Vector3 toEyes, Vector3 arm, float since, float now)
    {
        _held = true;
        _by = sender;
        _since = since;
        _toEyes = toEyes;
        _arm = arm;
        _motion = new HangMotion();
        _answer = FriendAnswer.None;
        _nextAnswer = _stuckFor = 0f;
        Struggle.Begin();
        Haptics.Buzz(Haptics.Hand.Both, 0.12f, 50f, 0.9f);
        HandLog.Say("held by a friend", $"began{(Blackout.IsOut ? ", you have passed out" : "")}.");
        if (!Blackout.IsOut && now >= _nextSay)
        {
            _nextSay = now + SayEvery;
            string what = GlideTogether.Held() is { } mine && mine && mine.HasEnergy() ? " Your Seaglide pulls them along."
                : !_on.Value ? " They can't pull you: that is off in your settings."
                : HandHint.Count("friend-free", 3) ? " Push your left stick to swim free." : "";
            GameMessages.Show($"{FriendBodies.NameOf(sender)} holds on to you.{what}", logged: "A friend holds on to you.");
        }
    }

    internal static void LetGoBy(ushort sender)
    {
        if (Blackout.IsOut)
        {
            BlackoutTow.LetGoBy(sender);
        }
        if (IsHeldBy(sender))
        {
            End("they let go", coasts: true);
            Haptics.Buzz(Haptics.Hand.Both, 0.06f, 40f, 0.4f);
        }
    }

    private static void Reply(ushort to, FriendAnswer answer) => PeerEvents.Send(PeerEvents.FriendHold, FriendHoldRules.PackAnswer(answer),
        Vector3.zero, new Quaternion(0f, 0f, 0f, FriendHoldRules.PackWho(to, 0f)));

    // ---------- Every frame ----------

    internal static void Tick(Player player, float now)
    {
        // At the surface the motor hasn't started yet when you pull its trigger. You mean to go all the same, and take them along.
        bool drives = GlideTogether.Held() is { } mine && mine && mine.HasEnergy();
        if (GlideTogether.MotorRuns || (_held && drives && player && Push(player) >= FriendHoldRules.HalfWay))
        {
            _motorAt = now;
        }
        if (!_held)
        {
            return;
        }
        if (now - _heardAt > Silence || !_body || !player || !player.IsAlive())
        {
            End("nothing more was heard", coasts: true);
            return;
        }
        _checkedIn = Time.frameCount;
        FriendAnswer answer = Decide(player, now);
        _clear = answer == FriendAnswer.Follows;
        if (_clear && Blackout.IsOut && _gap > StuckGap && (_stuckFor > StuckFor || _gap > TooFar))
        {
            answer = FriendAnswer.Stays; // So they see that you got caught, and don't swim up alone. You are still pulled when they come back.
        }
        if (_clear && !Blackout.IsOut)
        {
            // With a Seaglide in your hand, the stick starts its motor instead.
            if (!drives && Struggle.Step(Push(player), Time.unscaledDeltaTime))
            {
                Free(FriendAnswer.Freed, "you pushed your stick", now);
                return;
            }
            if (_stuckFor > StuckFor || _gap > TooFar)
            {
                Free(FriendAnswer.Stuck, $"something was in between, {_gap:0.0} m", now);
                return;
            }
        }
        if (answer != _answer || now >= _nextAnswer)
        {
            _answer = answer;
            _nextAnswer = now + AnswerEvery;
            Reply(_by, answer);
        }
    }

    /// <summary>Whether you go where their hand goes.</summary>
    private static FriendAnswer Decide(Player player, float now)
    {
        if (!FriendHoldMotor.Works || !HangOn.Swims(player) || HangOn.Pulls || _body.transform.parent || NitroxBridge.SubRootOf(_remote)
            || NitroxBridge.InVehicleOrChair(_remote))
        {
            return FriendAnswer.Stays; // Not in the same water, or your hand has a ship already.
        }
        if (Blackout.IsOut)
        {
            return FriendAnswer.Follows;
        }
        bool lead = FriendHold.Holds(_by) && FriendHold.Leads;
        return lead || GlideTow.IsOn || now - _motorAt < MotorRests ? FriendAnswer.Stays
            : _on.Value ? FriendAnswer.Follows : FriendAnswer.Off;
    }

    /// <summary>How far your left stick is pushed.</summary>
    internal static float Push(Player player)
    {
        if (!AvatarInputHandler.main || !AvatarInputHandler.main.IsEnabled() || (player.GetPDA() && player.GetPDA().isInUse))
        {
            return 0f; // A menu has the stick.
        }
        Vector3 stick = GameInput.GetMoveDirection();
        stick.y = 0f;
        return stick.magnitude;
    }

    private static void Free(FriendAnswer answer, string why, float now)
    {
        _freedFrom = _by;
        _freedAt = now;
        Reply(_by, answer);
        Haptics.Buzz(Haptics.Hand.Both, 0.06f, 40f, 0.4f);
        End(why, coasts: true);
    }

    private static void End(string why, bool coasts)
    {
        HandLog.Say("held by a friend no more", $"after {Time.unscaledTime - _since:0.0} s, {why}.");
        if (coasts && _clear)
        {
            FriendHoldMotor.Coast();
        }
        Reset();
    }

    internal static void Reset()
    {
        _held = _clear = false;
        _remote = null;
        _body = null;
        _gap = _stuckFor = 0f;
    }

    // ---------- Where you belong ----------

    /// <summary>Once per frame, when their avatar is where it will be drawn, and before its arms are posed.</summary>
    internal static void Look()
    {
        if (!_held || !_body)
        {
            return;
        }
        float time = Time.deltaTime;
        bool drawn = HandSync.DrawnHands.TryGetValue(_by, out RemoteVrHands hands) && hands;
        Transform body = _body.transform;
        Vector3 eyes = body.position + Quaternion.Euler(0f, body.eulerAngles.y, 0f) * HandSync.AvatarEyes;
        _motion.See(eyes, Quaternion.identity, Time.time);
        // Their hand as it is drawn comes sixty times a second. What their message says is up to half a second old.
        Vector3 arm = drawn && hands.TryRealPalm(_left, out Vector3 palm) ? palm - eyes : _saidArm;
        _arm = Vector3.Lerp(_arm, FriendHoldRules.Sane(arm, FriendHoldRules.LongestArm), 1f - Mathf.Exp(-time / _steady));
        _toEyes = Vector3.Lerp(_toEyes, _saidToEyes, 1f - Mathf.Exp(-time / _slide));
        if (drawn && Pulls)
        {
            hands.HangPalmAt(_left, Player.main.transform.position - _toEyes); // Their hand lies on you, and doesn't float beside you.
        }
    }

    /// <summary>Your speed after one step of the physics.</summary>
    /// <param name="touched">You ran into something since the last one.</param>
    internal static Vector3 Step(Vector3 me, Vector3 mine, bool touched, float time)
    {
        float highest = Highest(Player.main, Blackout.IsOut);
        Vector3 place = FriendHoldRules.Place(_motion.At(Vector3.zero, Time.fixedTime), _arm, _toEyes, highest);
        _gap = Vector3.Distance(place, me);
        _stuckFor = Mathf.Max(0f, _stuckFor + (touched && _gap > StuckGap ? time : -0.5f * time));
        return _gap > TooFar ? mine : FriendHoldRules.Follow(me, mine, place, _motion.Speed, highest, time);
    }
}
