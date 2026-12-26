using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// A friend has passed out: you are told how far away they are and how long they have, and can take hold of them.
///
/// In VR you close your empty hand on their chest, a hand or the tank. Both hands can have them, and then you lose them
/// when the second one opens. On a monitor you look at them and click, and click again to let go. Then you swim, and
/// their own game brings them along (see BlackoutTow). Going through a hatch takes your hands away for a moment. That
/// doesn't count as letting go.
/// </summary>
internal static class BlackoutHelp
{
    private const string Chest = "export_skeleton/head_rig/neck/chest";
    private const float Silence = 3.5f;    // Seconds without news, which come every second.
    private const float LookEvery = 0.5f, HoldEvery = 1f, AnswerEvery = 0.8f;
    private const float Near = 6f;         // Metres. Only then it says how to take hold of them.
    private const float Through = 2f;      // Seconds after a hatch or ladder in which you still have them.
    private const float ApartFor = 2f;     // Seconds too far apart, until you have lost them.

    // Not constants, so they can be tried out while the game runs.
    private static float _reach = 0.55f;       // From your palm to the middle of their chest: arms, tank and straps.
    private static float _reachHand = 0.25f;   // From your palm to one of their hands.
    private static float _reachSeat = 1.7f;    // Through the hull, when they sit in a vehicle.
    private static float _lookReach = 3f, _lookWidth = 0.7f; // On a monitor.

    private sealed class Victim
    {
        public ushort Id;
        public string Name;
        public object Remote;
        public GameObject Body;
        public Transform Chest;
        public bool Seated;
        public float HeardAt, EndsAt, Distance;
        public bool Held;  // By anybody.
        public ushort By;
    }

    private static readonly RescueText Text = new(240f, 34f);
    private static readonly List<Victim> Victims = new();
    private static ushort _mine;       // Whom you have hold of.
    private static bool _have, _clicked;
    private static int _hands;         // The hands that have them, see BlackoutRules.WithHand. None after a click.
    private static float _through;     // Until when a hatch may have taken your hand away. 0 for not at all.
    private static float _apartSince, _nextLook, _nextHold, _nextText, _nextPulse;
    private static readonly Dictionary<ushort, float> Answered = new();
    private static string _words = "";
    private static bool _closing;

    /// <summary>Whether you are being told about somebody now.</summary>
    internal static bool IsShown => Text.IsShown;

    public static void Register() => HandDesk.Add("Pulling a friend out", new Arm());

    // ---------- News ----------

    public static void Heard(ushort sender, BlackoutNews news, Vector3 position)
    {
        switch (news)
        {
            case BlackoutNews.Call:
                Answer(sender);
                break;
            case BlackoutNews.Out:
                Answer(sender);
                Update(sender, position);
                break;
            case BlackoutNews.Awake:
            case BlackoutNews.Gone:
                Over(sender, news == BlackoutNews.Awake);
                break;
        }
    }

    private static void Update(ushort sender, Vector3 position)
    {
        if (!Blackout.IsOn || !Player.main || WaitScreen.IsWaiting)
        {
            return;
        }
        float now = Time.unscaledTime;
        BlackoutRules.UnpackOut(position, out float left, out bool held, out ushort by);
        Victim victim = Find(sender);
        bool isNew = victim == null;
        if (isNew)
        {
            object remote = NitroxBridge.FindRemote(sender);
            if (!NitroxBridge.BodyOf(remote))
            {
                return;
            }
            victim = new Victim { Id = sender, Remote = remote, Name = NitroxBridge.NameOf(remote, sender) };
            Victims.Add(victim);
        }
        victim.HeardAt = now;
        victim.EndsAt = now + left;
        victim.Held = held;
        victim.By = by;
        if (isNew)
        {
            Look(victim, now);
            GameMessages.ShowUrgent($"{victim.Name} passed out, {Math.Round(victim.Distance)} m away. Pull them to air!");
            for (int beat = 0; beat < 3; beat++)
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.22f, 50f, 0.9f, 0.4f * beat);
            }
        }
    }

    /// <summary>Tells a friend who is out of air, or nearly dead, whether you could come, and how fast.</summary>
    private static void Answer(ushort to)
    {
        float now = Time.unscaledTime;
        Player me = Player.main;
        if (!Blackout.IsOn || !me || WaitScreen.IsWaiting || (Answered.TryGetValue(to, out float at) && now - at < AnswerEvery))
        {
            return;
        }
        Answered[to] = now;
        bool up = me.IsAlive() && !Blackout.IsOut && !HeadsetOff.IsAway, gasps = me.IsSuffocating();
        HowFast(me, out float speed, out float delay, out int with);
        BlackoutRules.PackHere(to, speed, delay, up && !gasps, up && gasps, with, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Here, position, rotation);
    }

    /// <summary>How fast you would be in open water, and how long it takes you to get there.</summary>
    private static void HowFast(Player me, out float speed, out float delay, out int with)
    {
        const float GetOut = 10f, LeaveHelm = 13f, LeavePod = 5f;
        PlayerController body = me.playerController;
        bool glides = HasSeaglide();
        speed = glides ? BlackoutRules.Speed(body.seaglideForwardMaxSpeed, body.seaglideWaterAcceleration, body.seaglideSwimDrag)
            : BlackoutRules.Speed(body.swimForwardMaxSpeed, body.swimWaterAcceleration, body.defaultSwimDrag);
        delay = 0f;
        with = glides ? BlackoutRules.WithSeaglide : BlackoutRules.Swimming;
        if (me.currentMountedVehicle)
        {
            with = BlackoutRules.InVehicle;
            speed = me.currentMountedVehicle is SeaMoth ? 11f : 6f; // What they do in open water without upgrades.
            delay = me.currentMountedVehicle.docked ? GetOut : 0f;
        }
        else if (me.currentSub)
        {
            with = BlackoutRules.Aboard;
            delay = me.isPiloting ? LeaveHelm : GetOut;
        }
        else if (me.currentEscapePod)
        {
            delay = LeavePod;
        }
    }

    private static bool HasSeaglide()
    {
        IList<InventoryItem> all = Inventory.main ? Inventory.main.container.GetItems(TechType.Seaglide) : null;
        if (all != null)
        {
            foreach (InventoryItem one in all)
            {
                EnergyMixin battery = one.item ? one.item.GetComponent<EnergyMixin>() : null;
                if (battery && battery.charge > 1f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static void Over(ushort sender, bool awake)
    {
        Victim victim = Find(sender);
        if (victim == null)
        {
            return;
        }
        Remove(victim);
        if (awake)
        {
            GameMessages.ShowUrgent($"{victim.Name} is breathing again.");
            Haptics.Buzz(Haptics.Hand.Both, 0.2f, 60f, 0.6f);
            if (victim.Body)
            {
                Blackout.PlayCough(victim.Body.transform);
            }
        }
    }

    private static Victim Find(ushort id)
    {
        foreach (Victim victim in Victims)
        {
            if (victim.Id == id)
            {
                return victim;
            }
        }
        return null;
    }

    private static void Remove(Victim victim)
    {
        Victims.Remove(victim);
        FriendWatch.Alarm(victim.Id, null);
        if (_have && _mine == victim.Id)
        {
            _have = false; // Over by itself. There is nothing left to let go of.
            _hands = 0;
        }
    }

    // ---------- Every frame ----------

    public static void Tick(float now)
    {
        if (Victims.Count == 0)
        {
            Text.Hide();
            return;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            for (int i = Victims.Count - 1; i >= 0; i--)
            {
                Victim victim = Victims[i];
                Look(victim, now);
                if (now - victim.HeardAt > Silence || !victim.Body)
                {
                    Remove(victim);
                }
            }
        }
        Player me = Player.main;
        if (!me || !me.IsAlive() || Blackout.IsOut)
        {
            LetGo(tell: true);
            Text.Hide();
            return;
        }
        Victim nearest = Nearest();
        if (nearest == null)
        {
            Text.Hide();
            return;
        }
        if (!XRSettings.enabled)
        {
            Click(me, nearest);
        }
        Keep(me, now);
        Show(nearest, now);
    }

    private static void Look(Victim victim, float now)
    {
        victim.Remote = NitroxBridge.FindRemote(victim.Id);
        GameObject body = NitroxBridge.BodyOf(victim.Remote);
        if (body != victim.Body || !victim.Chest)
        {
            victim.Body = body;
            GameObject model = NitroxBridge.ModelOf(victim.Remote);
            victim.Chest = model ? model.transform.Find(Chest) : null;
        }
        if (!body || !Player.main)
        {
            return;
        }
        victim.Distance = Vector3.Distance(body.transform.position, Player.main.transform.position);
        victim.Seated = NitroxBridge.InVehicleOrChair(victim.Remote);
        FriendWatch.Alarm(victim.Id, $"passed out, {Mathf.Max(0, Mathf.CeilToInt(victim.EndsAt - now))} s left");
    }

    private static Victim Nearest()
    {
        Victim nearest = null;
        foreach (Victim victim in Victims)
        {
            if (_have && victim.Id == _mine)
            {
                return victim;
            }
            if (nearest == null || victim.Distance < nearest.Distance)
            {
                nearest = victim;
            }
        }
        return nearest;
    }

    private static void Show(Victim victim, float now)
    {
        float left = victim.EndsAt - now;
        if (left < 10f && now >= _nextPulse)
        {
            _nextPulse = now + 1f;
            Haptics.Buzz(Haptics.Hand.Both, 0.08f, 50f, 0.5f);
        }
        if (now >= _nextText)
        {
            _nextText = now + 0.25f;
            bool mine = _have && _mine == victim.Id;
            _words = BlackoutRules.ForFriend(ChatText.Literal(victim.Name), Mathf.Max(0, Mathf.CeilToInt(left)), victim.Distance, mine, Hint(victim, mine));
        }
        Text.Show(_words, new Color(1f, 0.62f, 0.5f, 0.95f));
    }

    private static string Hint(Victim victim, bool mine)
    {
        if (mine)
        {
            return "Swim to the surface, into a ship or to an air pipe.";
        }
        if (victim.Held)
        {
            return $"{ChatText.Literal(NitroxBridge.NameOf(NitroxBridge.FindRemote(victim.By), victim.By))} has them.";
        }
        return victim.Distance > Near ? "" : XRSettings.enabled ? "Close your empty hand on their arm or tank, and swim to air."
            : "Look at them, click to take hold, and swim to air.";
    }

    // ---------- Having hold of them ----------

    /// <summary>
    /// On a monitor, one click takes hold and the next one lets go. The game uses the same button for hatches, ladders and
    /// everything else, so while you have them, a click on one of those is left to the game. Otherwise you would let go of
    /// them at the very hatch you want to pull them through.
    /// </summary>
    private static void Click(Player me, Victim victim)
    {
        Camera eyes = MainCamera.camera;
        if (!eyes || !me.IsFreeToInteract() || !HelmControls.HandsFree() || !victim.Body)
        {
            return;
        }
        bool mine = _have && _mine == victim.Id;
        Vector3 chest = victim.Chest ? victim.Chest.position : victim.Body.transform.position;
        if (!mine && !IsLookingAt(eyes.transform.position, eyes.transform.forward, chest, victim.Seated ? _lookReach + 1f : _lookReach, _lookWidth))
        {
            return;
        }
        if (mine && GlideMap.PointedAt(me.guiHand) != null)
        {
            return;
        }
        HandReticle.main.SetText(HandReticle.TextType.Hand, mine ? $"Let go of {ChatText.Literal(victim.Name)}"
            : $"Take hold of {ChatText.Literal(victim.Name)}", false, GameInput.Button.LeftHand);
        HandReticle.main.SetIcon(HandReticle.IconType.Hand);
        if (!GameInput.GetButtonDown(GameInput.Button.LeftHand))
        {
            return;
        }
        if (mine)
        {
            LetGo(tell: true);
        }
        else if (TakeHold(victim))
        {
            _clicked = true;
        }
    }

    /// <summary>Whether something is close and near the middle of the view.</summary>
    internal static bool IsLookingAt(Vector3 eyes, Vector3 forward, Vector3 what, float reach, float width)
    {
        Vector3 way = what - eyes;
        float ahead = Vector3.Dot(way, forward);
        return ahead > 0f && way.sqrMagnitude < reach * reach && (way - forward * ahead).sqrMagnitude < width * width;
    }

    private static bool TakeHold(Victim victim)
    {
        if (_have && _mine != victim.Id)
        {
            return false;
        }
        _have = true;
        _clicked = false;
        _mine = victim.Id;
        _through = 0f;
        _apartSince = Time.unscaledTime;
        _nextHold = _nextText = 0f;
        return true;
    }

    /// <summary>While you have them: says so again every second, and notices when you have lost them.</summary>
    private static void Keep(Player me, float now)
    {
        if (!_have)
        {
            return;
        }
        Victim victim = Find(_mine);
        if (victim == null || !victim.Body)
        {
            _have = false;
            _hands = 0;
            return;
        }
        if (me.currentMountedVehicle)
        {
            LetGo(tell: true); // Nobody holds on to an arm and a seat.
            return;
        }
        if (me.cinematicModeActive)
        {
            _through = now + Through; // A hatch or a ladder has your hands.
        }
        else if (_closing)
        {
            _closing = _through > now;
            if (!_closing)
            {
                LetGo(tell: true); // Through the hatch, and your hand hasn't taken them again.
                return;
            }
        }
        if (now < _through || (victim.Body.transform.position - me.transform.position).sqrMagnitude < BlackoutTow.TooFar * BlackoutTow.TooFar)
        {
            _apartSince = now;
        }
        else if (now - _apartSince > ApartFor)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.06f, 80f, 0.7f);
            LetGo(tell: true);
            return;
        }
        if (now >= _nextHold)
        {
            _nextHold = now + HoldEvery;
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Hold, new Vector3(_mine, 0f, 0f), Quaternion.identity);
        }
    }

    private static void LetGo(bool tell)
    {
        if (!_have)
        {
            return;
        }
        _have = _clicked = _closing = false;
        _hands = 0;
        _nextText = 0f;
        if (tell)
        {
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.LetGo, new Vector3(_mine, 0f, 0f), Quaternion.identity);
        }
    }

    public static void Reset()
    {
        for (int i = Victims.Count - 1; i >= 0; i--)
        {
            Remove(Victims[i]);
        }
        LetGo(tell: false);
        Answered.Clear();
        Text.Remove();
    }

    /// <summary>The arm, the chest, the tank or the straps of somebody who has passed out, for a closing hand.</summary>
    private sealed class Arm : Grab
    {
        private Victim _near;

        public override int Rank => HandDesk.Urgent;

        public override bool OnlyNeedsTheGrip => true;

        public override bool Ready(Player player)
        {
            if (Victims.Count == 0 || Blackout.IsOut || _clicked || player.currentMountedVehicle)
            {
                return false;
            }
            Victim victim = Nearest();
            return victim != null && victim.Body && (victim.Distance < Near || (_have && _mine == victim.Id));
        }

        public override float Distance(int hand, HandPlace at)
        {
            Victim victim = _near = Nearest();
            if (victim == null || !victim.Body)
            {
                return float.MaxValue;
            }
            Vector3 chest = victim.Chest ? victim.Chest.position : victim.Body.transform.position;
            float distance = Vector3.Distance(at.Palm, chest);
            if (distance < (victim.Seated ? _reachSeat : _reach))
            {
                return distance;
            }
            if (HandSync.DrawnHands.TryGetValue(victim.Id, out RemoteVrHands theirs) && theirs)
            {
                float left = theirs.TryPalm(true, out Vector3 one) ? Vector3.Distance(at.Palm, one) : float.MaxValue;
                float right = theirs.TryPalm(false, out Vector3 other) ? Vector3.Distance(at.Palm, other) : float.MaxValue;
                distance = Mathf.Min(left, right);
                return distance < _reachHand ? distance : float.MaxValue;
            }
            return float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at)
        {
            if (_near == null || !TakeHold(_near))
            {
                return false;
            }
            _closing = false;
            _hands = BlackoutRules.WithHand(_hands, hand);
            Haptics.Buzz((Haptics.Hand)hand, 0.12f, 50f, 0.9f);
            return true;
        }

        public override bool Hold(int hand, HandPlace at) => _have && BlackoutRules.HasHand(_hands, hand);

        public override void LetGo(int hand, bool opened)
        {
            _hands = BlackoutRules.WithoutHand(_hands, hand);
            if (!_have || _hands != 0)
            {
                return; // The other hand still has them.
            }
            Player me = Player.main;
            if (!opened && me && me.cinematicModeActive)
            {
                _closing = true; // Keep them until you are through, and a moment longer.
                _through = Time.unscaledTime + Through;
                return;
            }
            BlackoutHelp.LetGo(tell: true);
        }
    }
}
