using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Leaving together: the Neptune only takes off when everyone in its cockpit has said yes.
///
/// The end of the game can be seen once per world, and until now one press decided it for both of you. Now a press
/// asks. Friends answer with the launch button or a thumbs up, then three seconds count down for everyone, and then
/// the button of whoever asked is really pressed. Nitrox passes that on as always. Until that moment nothing of the
/// game or of Nitrox is touched. RocketCrew catches the press and knows who is in the cockpit.
/// </summary>
internal static class LaunchVote
{
    // Event data.
    private const byte Ask = 1, Yes = 2, Counts = 3, Stop = 4;

    private const float LookEvery = 0.25f;
    private const float WalkedOff = 7f; // Metres from the middle of the cockpit. A jump isn't leaving.

    private const string FriendGone = "The launch was stopped, because a friend has left the game.";
    private const string YouLeft = "The launch was stopped, because you left the cockpit.";

    private static readonly LaunchTalk Talk = new();
    private static readonly ThumbsUp[] Thumbs = { new(), new() };
    private static readonly int[] Ticks = new int[2];
    private static readonly List<ushort> Friends = new();
    private static readonly List<string> Missing = new(), Places = new();

    private static ConfigEntry<bool> _on;
    private static LaunchRocket _rocket;    // The button you pressed.
    private static Vector3 _cockpit;        // Where you were asked from.
    private static string _silent;          // Who sits there and hasn't answered.
    private static int _missingCount, _silentCount, _crew, _said;
    private static float _nextLook, _countsFrom = float.PositiveInfinity, _askedAt = -100f;
    private static bool _launching;

    public static bool IsOn => _on != null && _on.Value;

    public static void Bind(ConfigFile config) => _on = config.Bind("Vehicles", "LeaveTogether", true,
        "The Neptune takes off when everyone in the cockpit agrees. Pressing the launch button asks the others, who have twenty seconds "
        + "to press it as well, or to give a thumbs up in VR. Both of you need this on: whoever has it off is never asked, and starts the "
        + "rocket for everyone in the cockpit with a single press.");

    public static void Register() => PeerEvents.Listen(PeerEvents.LaunchVote, Received);

    /// <summary>Whether this press is the one at the end of the countdown.</summary>
    public static bool IsLaunching => _launching;

    /// <summary>The launch button was pressed, and everything else is ready. False when it shall not take off now.</summary>
    public static bool Press(LaunchRocket rocket, Vector3 cockpit)
    {
        float now = Time.unscaledTime;
        _rocket = rocket;
        Look(cockpit);
        LaunchTalk.Answer answer = Talk.Press(now, _missingCount, _silentCount);
        switch (answer)
        {
            case LaunchTalk.Answer.Launch:
                return true;
            case LaunchTalk.Answer.Ask:
                _cockpit = cockpit;
                Look(cockpit); // Nobody has agreed to this one yet.
                _crew = Friends.Count;
                SayWhatIsMissing();
                PeerEvents.Send(PeerEvents.LaunchVote, Ask, cockpit, Quaternion.identity);
                if (_missingCount > 0)
                {
                    PeerEvents.Send(PeerEvents.VehicleWork, VehiclesTogether.Rocket, cockpit, Quaternion.identity); // For an older HundoBuddy.
                }
                break;
            case LaunchTalk.Answer.Agree:
                Agree();
                break;
            case LaunchTalk.Answer.Wait:
                string waitsFor = Talk.Counts ? "Taking off in a moment." : Talk.Asks ? $"Waiting for {_silent} to press the button as well."
                    : "You said yes already. The rocket takes off when everyone has.";
                GameMessages.Show(waitsFor, "Waiting for an answer about the launch.");
                break;
        }
        return false;
    }

    private static void SayWhatIsMissing()
    {
        string text = "";
        if (_missingCount > 0)
        {
            text = $"Not in the cockpit: {LaunchTalk.List(Missing, Places)}. They would be left behind. ";
        }
        text += _silentCount > 0 ? $"Asked {_silent} whether you leave now." : "Press again to start anyway.";
        GameMessages.Show(text, $"Asked before the launch. Missing: {_missingCount}, asked: {_silentCount}.");
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (Talk.AskedBy == 0 && !Talk.Asks)
        {
            return;
        }
        if (LaunchRocket.isLaunching || !NitroxBridge.InSession(out _))
        {
            Reset();
            return;
        }
        if (Talk.AskedBy != 0 && !Talk.SaidYes && RocketCrew.IsTakenAlong(_cockpit))
        {
            if (IsOn)
            {
                LookAtThumbs(now);
            }
            else
            {
                Talk.SayYes(); // You don't want to be asked. But you have to be there, or they would leave without you.
                PeerEvents.Send(PeerEvents.LaunchVote, Yes, _cockpit, Quaternion.identity);
            }
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            if (Talk.Asks)
            {
                Look(_cockpit);
                if (Friends.Count < _crew) // A lost connection isn't a yes. They would miss the end for good.
                {
                    Cancel(FriendGone);
                    return;
                }
            }
            else if (NitroxBridge.FindRemote(Talk.AskedBy) == null)
            {
                if (_countsFrom <= now)
                {
                    GameMessages.ShowUrgent(FriendGone); // The numbers would just end.
                }
                Reset();
                return;
            }
        }
        if (Talk.Asks && (Player.main.currentSub || !RocketCrew.IsInside(Player.main.transform.position, _cockpit, WalkedOff)))
        {
            Cancel(Talk.Counts ? YouLeft : null);
            return;
        }
        CountDown(now);
        switch (Talk.Step(now, _missingCount, _silentCount))
        {
            case LaunchTalk.News.Counts:
                PeerEvents.Send(PeerEvents.LaunchVote, Counts, _cockpit, Quaternion.identity);
                BeginCount(now);
                break;
            case LaunchTalk.News.Stops:
                _countsFrom = float.PositiveInfinity;
                PeerEvents.Send(PeerEvents.LaunchVote, Stop, _cockpit, Quaternion.identity);
                GameMessages.ShowUrgent("The launch was stopped. Somebody left the cockpit.");
                break;
            case LaunchTalk.News.NoAnswer:
                GameMessages.Show($"No answer from {_silent}. Press again within ten seconds to start anyway.", "No answer about the launch.");
                break;
            case LaunchTalk.News.Goes:
                Go();
                break;
        }
    }

    /// <summary>Presses the button for real: the game's own function, with everything Nitrox does in it.</summary>
    private static void Go()
    {
        _countsFrom = float.PositiveInfinity;
        // Nobody can press that button with the PDA or a menu open, so the ending never begins that way. And from outside
        // the cockpit Nitrox would start it for your friends only.
        string obstacle = !_rocket || !RocketCrew.WouldLaunch(_rocket) ? "The launch was stopped. Press the button again."
            : !HelmControls.HandsFree() ? "The launch was stopped. Close the PDA or the menu and press the button again."
            : !RocketCrew.IsTakenAlong(_cockpit) ? YouLeft : null;
        if (obstacle != null)
        {
            Cancel(obstacle);
            return;
        }
        _launching = true;
        try
        {
            _rocket.OnHandClick(Player.main.guiHand);
        }
        finally
        {
            _launching = false;
        }
    }

    /// <param name="why">What to tell you, or null.</param>
    private static void Cancel(string why)
    {
        Reset();
        PeerEvents.Send(PeerEvents.LaunchVote, Stop, _cockpit, Quaternion.identity);
        if (why != null)
        {
            GameMessages.ShowUrgent(why);
        }
    }

    /// <summary>Counts who is missing and who hasn't answered.</summary>
    private static void Look(Vector3 cockpit)
    {
        _missingCount = _silentCount = 0;
        _silent = "";
        Missing.Clear();
        Places.Clear();
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            string name = NitroxBridge.NameOf(friend, id);
            if (!RocketCrew.IsAboard(friend, cockpit))
            {
                _missingCount++;
                Missing.Add(name);
                Places.Add(Where(friend, cockpit));
            }
            else if (!Talk.HasAgreed(id) && PeerCheck.Knows(id, BoardGames.Since))
            {
                _silentCount++;
                _silent += (_silent.Length == 0 ? "" : " and ") + name;
            }
        }
    }

    private static string Where(object friend, Vector3 cockpit)
    {
        GameObject body = NitroxBridge.BodyOf(friend);
        if (!body)
        {
            return "";
        }
        Vehicle vehicle = NitroxBridge.Vehicles.Of(friend);
        SubRoot ship = NitroxBridge.SubRootOf(friend);
        Vector3 off = body.transform.position - cockpit;
        return LaunchTalk.Where(ship && ship.isCyclops, ship && !ship.isCyclops, vehicle ? vehicle is Exosuit ? "Prawn Suit" : "Seamoth" : null,
            Mathf.Sqrt(off.x * off.x + off.z * off.z), -off.y);
    }

    // ---------- Saying yes ----------

    private static void LookAtThumbs(float now)
    {
        if (!Hooks.SubmersedVr || !GameHands.MayPlay())
        {
            return;
        }
        for (int i = 0; i < Thumbs.Length; i++)
        {
            float[] fingers = GameHands.IsFree(i, now) ? GameHands.Fingers(i, now) : null;
            float share = Thumbs[i].Step(now, fingers != null && ThumbsUp.Is(fingers, GameHands.ToThumb(i).y));
            int tick = (int)(share * 3f);
            if (tick > Ticks[i])
            {
                Haptics.Buzz((Haptics.Hand)i, 0.04f, 80f, 0.2f + 0.2f * tick);
            }
            Ticks[i] = tick;
            if (share >= 1f)
            {
                Agree();
                return;
            }
        }
    }

    private static void Agree()
    {
        Talk.SayYes();
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 120f, 0.7f);
        PeerEvents.Send(PeerEvents.LaunchVote, Yes, _cockpit, Quaternion.identity);
        GameMessages.Show("You said yes. The rocket takes off when everyone has.");
    }

    // ---------- Three, two, one ----------

    private static void BeginCount(float now)
    {
        _countsFrom = now;
        _said = 0;
    }

    private static void CountDown(float now)
    {
        if (now - _countsFrom < _said || _said >= (int)LaunchTalk.CountFor)
        {
            return;
        }
        GameMessages.ShowUrgent($"Taking off in {(int)LaunchTalk.CountFor - _said}");
        Haptics.Buzz(Haptics.Hand.Both, 0.1f, 50f, 0.5f);
        BoardFeel.Pop(MainCamera.camera ? MainCamera.camera.transform.position : _cockpit);
        _said++;
    }

    // ---------- What friends say ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        float now = Time.unscaledTime;
        if (!Player.main || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        switch (data)
        {
            case Ask:
                if (IsOn)
                {
                    _askedAt = now;
                }
                if (!Talk.Asks)
                {
                    _cockpit = position;
                }
                if (Talk.TheyAsk(now, sender, me))
                {
                    PeerEvents.Send(PeerEvents.LaunchVote, Yes, position, Quaternion.identity);
                }
                else if (IsOn && Talk.AskedBy == sender)
                {
                    AskYou(sender);
                }
                break;
            case Yes:
                Talk.TheyAgree(sender);
                _nextLook = 0f;
                break;
            case Counts when Talk.AskedBy == sender:
                Talk.TheyCount(now);
                BeginCount(now);
                break;
            case Stop when Talk.AskedBy == sender:
                Talk.TheyStop();
                _countsFrom = float.PositiveInfinity;
                GameMessages.ShowUrgent("The launch was stopped.");
                break;
        }
    }

    private static void AskYou(ushort sender)
    {
        string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
        GameMessages.ShowUrgent(RocketCrew.IsTakenAlong(_cockpit)
            ? $"{name} wants to leave the planet. Press the launch button{(Hooks.SubmersedVr ? " or give a thumbs up" : "")} to say yes."
            : $"{name} wants to leave the planet. Come up to the cockpit and say yes there, or you may be left behind.");
        Haptics.Buzz(Haptics.Hand.Both, 0.3f, 60f, 0.6f);
        Haptics.Buzz(Haptics.Hand.Both, 0.3f, 60f, 0.6f, delay: 0.5f);
    }

    /// <summary>Whether a friend's game asked in this way a moment ago. It also sends the message for older versions.</summary>
    public static bool WasJustAsked => Time.unscaledTime - _askedAt < 2f;

    public static void Reset()
    {
        Talk.Clear();
        _rocket = null;
        _countsFrom = float.PositiveInfinity;
        _said = 0;
        _askedAt = -100f;
        Ticks[0] = Ticks[1] = 0;
    }
}
