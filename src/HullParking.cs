using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>A vehicle on the hull, in this game.</summary>
internal sealed class HullBerth
{
    public HullNews News;
    public Vehicle Body;
    public SubRoot Ship;
    public HullRide Ride;
    public HullPeace Peace;
    public HullClamps Clamps;

    /// <summary>You parked it.</summary>
    public bool Mine;

    /// <summary>Only your own file says so, and nobody else has been told yet.</summary>
    public bool Unsure;

    /// <summary>Seconds without the vehicle or the ship, and with a friend in it who didn't say that he got in.</summary>
    public float Missing, Taken;

    public readonly HullDepth Depth = new();

    public bool Suit => Body is Exosuit;

    /// <summary>It has its place, or is on the way there.</summary>
    public bool Stays => Ride == null || Ride.Phase == HullPhase.Arriving || Ride.Phase == HullPhase.Held;
}

/// <summary>
/// Vehicles that ride along on the outside of the ship: which ones, where, and what ends it.
///
/// Every game with HundoBuddy moves them along with the ship as it shows the ship itself; see HullRide. The game that
/// looks after the vehicle for Nitrox also sends its place all the time, as for one that is driven. So the server always
/// knows it next to the ship, and a player without HundoBuddy sees it there, only a moment behind. When such a player
/// takes the helm, everything on the hull is let go; see HullHelm.
///
/// What is parked where is told once, and again to anyone who joins. It is also kept in HundoBuddy's own file on every
/// PC, for the next evening. The setting only switches off your own parking. What a friend parks still rides along here,
/// because in two games a vehicle can't be in two places.
/// </summary>
internal static class HullParking
{
    private const float LookEvery = 1f;
    private const float TellAfter = 2f;       // Seconds. A new friend's game needs a moment to be ready.
    private const float PeaceAfter = 3f;      // Seconds until the vehicle and the ship can hurt each other again.
    private const float GoneAfter = 5f;       // Seconds without the vehicle or the ship until it counts as gone.
    private const float NeverSeen = 60f;      // The same, when it was never here at all: still loading.
    private const float Unannounced = 1.5f;   // Seconds a friend sits in it before it counts as released.
    private const float Aboard = 60f;         // Metres. Close enough to care about what happens to it.
    private const float Wide = 1.4f;          // Metres. Half a vehicle, for the way out.

    private static readonly List<HullBerth> Berths = new();
    private static readonly List<HullPeace> Ending = new();
    private static readonly Dictionary<long, long> LeftAt = new(); // Vehicle and time, so that old news changes nothing.
    private static readonly HashSet<ushort> Able = new();          // Friends whose game can do this.
    private static readonly List<ushort> Friends = new();
    private static readonly HullHelm Helm = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[32];
    private static readonly HookGuard Guard = new("the vehicles on the hull");
    private static HullMemoryCheck _check = new();
    private static HullRider _rider;
    private static Action<Vehicle> _offTheGround;
    private static FMODAsset _clunk;
    private static bool _clunkKnown, _settled, _told;
    private static float _nextLook, _tellAt = float.PositiveInfinity;
    private static int _followed = -1;

    public static List<HullBerth> All => Berths;

    /// <summary>False once it has turned itself off after repeated errors.</summary>
    public static bool Works => Guard.On;

    /// <summary>False while somebody plays whose game can't hold anything on the hull; see HullHelm.</summary>
    public static bool EverybodyCan { get; private set; } = true;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Vehicle", "ShouldSetKinematic", typeof(HullParking), postfix: nameof(Kinematic_Postfix));
        Hooks.Add(Hooks.Game, "Vehicle", "EnterVehicle", typeof(HullParking), postfix: nameof(Enter_Postfix));
        Hooks.Add(Hooks.Game, "Vehicle", "SetPhysicsGrabbed", typeof(HullParking), postfix: nameof(Grabbed_Postfix));
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Submersed, "SubmersedVR.VRCameraRig", "LateUpdate", typeof(HullParking), prefix: nameof(View_Prefix));
        }
        PeerEvents.Listen(PeerEvents.HullDock, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
    }

    // ---------- What the game does with a vehicle ----------

    // Postfix on Vehicle.ShouldSetKinematic(). The Seamoth and the Prawn Suit ask it in every step of the physics.
    public static void Kinematic_Postfix(Vehicle __instance, ref bool __result)
    {
        if (Berths.Count > 0 && Find(__instance) != null)
        {
            __result = true;
        }
    }

    // Postfix on Vehicle.EnterVehicle(Player, bool, bool), which both kinds call. Never called for a friend.
    public static void Enter_Postfix(Vehicle __instance, Player __0)
    {
        HullBerth berth = __0 ? Find(__instance) : null;
        if (berth == null || !Guard.On)
        {
            return;
        }
        try
        {
            if (berth.Stays)
            {
                Leave(berth, tell: true);
            }
            else if (berth.Ride.Phase == HullPhase.Joining)
            {
                End(berth, HullEnd.Free); // From now on nobody else says where it is.
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Postfix on Vehicle.SetPhysicsGrabbed(bool): a Reaper or a Sea Dragon has it, and puts it where it wants from now on.
    // Nitrox calls it as well, when that happens in a friend's game.
    public static void Grabbed_Postfix(Vehicle __instance, bool __0)
    {
        HullBerth berth = __0 ? Find(__instance) : null;
        if (berth == null || !Guard.On)
        {
            return;
        }
        try
        {
            if (berth.Stays)
            {
                Torn(berth);
                Tell(HullNews.Kind.Lost, berth);
            }
            End(berth, HullEnd.Taken);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on SubmersedVR's VRCameraRig.LateUpdate, which puts your view where your seat is. In a vehicle that is on its
    // way out, that has to come after the vehicle has moved, or the cockpit would shake around you.
    public static void View_Prefix() => Follow();

    // ---------- Every frame ----------

    /// <summary>
    /// Puts every vehicle at its place. In LateUpdate, because by then both the physics of your own ship and Nitrox's
    /// steering of a friend's have put the ship where it is drawn in this frame.
    /// </summary>
    public static void Follow()
    {
        if (_followed == Time.frameCount)
        {
            return;
        }
        _followed = Time.frameCount;
        try
        {
            if (!Guard.On)
            {
                if (_rider)
                {
                    Reset(); // Or what is parked would stay behind in the water, and nobody could move it.
                    HullApproach.Reset();
                }
                return;
            }
            for (int i = Berths.Count - 1; i >= 0; i--)
            {
                HullBerth berth = Berths[i];
                if (berth.Ride != null && berth.Body && berth.Ship)
                {
                    Follow(berth);
                }
            }
            HullApproach.Follow();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Follow(HullBerth berth)
    {
        if (berth.Body.docked)
        {
            End(berth, HullEnd.Taken); // Some hatch has caught it.
            return;
        }
        Transform body = berth.Body.transform;
        HullPhase before = berth.Ride.Phase;
        Pose ship = PoseOf(berth.Ship.transform);
        Pose now = berth.Ride.Step(ship, PoseOf(body), Time.deltaTime);
        body.SetPositionAndRotation(now.position, now.rotation);
        if (berth.Body.useRigidbody && !berth.Body.useRigidbody.isKinematic)
        {
            UWE.Utils.SetIsKinematicAndUpdateInterpolation(berth.Body.useRigidbody, isKinematic: true, setCollisionDetectionMode: berth.Suit);
        }
        berth.Clamps?.Follow(ship, berth.Ride.Closed);
        if (berth.Ride.Phase == before)
        {
            return;
        }
        switch (berth.Ride.Phase)
        {
            case HullPhase.Held:
                Clunk(berth);
                break;
            case HullPhase.Joining:
                Part(berth);
                break;
            case HullPhase.Free:
                End(berth, HullEnd.Free);
                break;
        }
    }

    internal static Pose PoseOf(Transform thing) => new(thing.position, thing.rotation);

    // ---------- Once a second ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        float since = Mathf.Min(now - _nextLook + LookEvery, 2f * LookEvery);
        _nextLook = now + LookEvery;
        if (!ShipHome.InSession || !Guard.On)
        {
            return;
        }
        if (!_rider)
        {
            var holder = new GameObject("HundoBuddyHull") { hideFlags = HideFlags.HideAndDontSave };
            _rider = holder.AddComponent<HullRider>();
        }
        ShipKeeper.Tick();
        NitroxBridge.RemotePlayerIds(Friends);
        Able.RemoveWhere(id => !Friends.Contains(id));
        LookAtTheHelm(since);
        for (int i = Berths.Count - 1; i >= 0; i--)
        {
            Look(Berths[i], since);
        }
        for (int i = Ending.Count - 1; i >= 0; i--)
        {
            if (now >= Ending[i].EndsAt)
            {
                Ending[i].End();
                Ending.RemoveAt(i);
            }
        }
        if (!_settled)
        {
            _settled = _check.Tick(since, HandSync.AnyPeer, _told);
            if (_settled)
            {
                Confirm();
            }
        }
        TakeFromFile();
        if (_settled && now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            TellEverything();
        }
    }

    private static void Look(HullBerth berth, float since)
    {
        if (!berth.Body || !berth.Ship)
        {
            Resolve(berth);
        }
        if (!berth.Body || !berth.Ship)
        {
            // Also when both are gone at once. That is the world being unloaded, and the file must keep what is parked.
            berth.Missing += since;
            if (berth.Missing > (berth.Ride == null ? NeverSeen : GoneAfter))
            {
                Gone(berth);
            }
            return;
        }
        berth.Missing = 0f;
        if (!ShipHome.IsLivingShip(berth.Ship) || (berth.Body.liveMixin && !berth.Body.liveMixin.IsAlive()))
        {
            Gone(berth);
            return;
        }
        berth.Peace?.Renew();
        berth.Peace?.Look();
        if (!berth.Stays)
        {
            return;
        }
        // A friend with HundoBuddy says so when he gets in. One without it is just in there after a moment.
        berth.Taken = FriendIn(berth.Body) ? berth.Taken + since : 0f;
        if (berth.Taken >= Unannounced)
        {
            Tell(HullNews.Kind.Lost, berth);
            LetGo(berth);
            return;
        }
        berth.Depth.Look(berth, since);
    }

    /// <summary>Lets everything on the hull go when somebody steers the ship whose game can't hold it; see HullHelm.</summary>
    private static void LookAtTheHelm(float since)
    {
        EverybodyCan = true;
        foreach (ushort id in Friends)
        {
            bool lacks = PeerCheck.Lacks(id, HullHelm.First);
            PilotingChair chair = NitroxBridge.HelmOf(NitroxBridge.FindRemote(id));
            bool danger = Helm.IsDanger(id, chair, PeerCheck.Knows(id, HullHelm.First), lacks, since);
            EverybodyCan &= !lacks && !danger;
            if (!danger)
            {
                continue;
            }
            string what = null;
            for (int i = Berths.Count - 1; i >= 0; i--)
            {
                HullBerth berth = Berths[i];
                if (berth.Stays && berth.Ship && berth.Ship == chair.subRoot)
                {
                    what = what == null ? $"the {NameOf(berth)}" : "the vehicles";
                    Leave(berth, tell: true);
                }
            }
            if (what != null)
            {
                GameMessages.Show(HullHelm.Text(NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id), what), HullHelm.Text("Another player", what));
            }
        }
    }

    /// <summary>The ship or the vehicle isn't any more. If it was only the ship, the vehicle floats free from now on.</summary>
    private static void Gone(HullBerth berth)
    {
        if (berth.Stays && berth.Ride != null && ShipHome.IsLivingShip(berth.Ship))
        {
            Say(berth, $"The {NameOf(berth)} on the hull was destroyed.");
        }
        End(berth, HullEnd.Free);
    }

    private static void Torn(HullBerth berth) => Say(berth, $"Something tore the {NameOf(berth)} off the hull!");

    private static bool FriendIn(Vehicle vehicle)
    {
        foreach (ushort id in Friends)
        {
            if (NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(id)) == vehicle)
            {
                return true;
            }
        }
        return false;
    }

    // ---------- Parking and leaving ----------

    public static HullBerth Find(Vehicle vehicle)
    {
        for (int i = 0; i < Berths.Count; i++)
        {
            if (ReferenceEquals(Berths[i].Body, vehicle))
            {
                return Berths[i];
            }
        }
        return null;
    }

    private static HullBerth Find(long vehicle)
    {
        for (int i = 0; i < Berths.Count; i++)
        {
            if (Berths[i].News.Vehicle == vehicle)
            {
                return Berths[i];
            }
        }
        return null;
    }

    /// <summary>Whether no other vehicle has this place or is just leaving it.</summary>
    public static bool IsFree(long ship, int place)
    {
        foreach (HullBerth berth in Berths)
        {
            if (berth.News.Ship == ship && berth.News.Place == place)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>You have just got out of it at a free place.</summary>
    public static void Park(Vehicle vehicle, SubRoot ship, int place)
    {
        long id = IdOf(vehicle), shipId = ShipId.Of(ship);
        if (id == 0 || shipId == 0 || !Guard.On || !NitroxBridge.SharedTime(out double time))
        {
            return;
        }
        if (!IsFree(shipId, place))
        {
            // A friend parked there since HullApproach last looked, a fraction of a second ago. The rule in Settle is only
            // for news that is still on its way, so his game would let go of this one, and yours would hold both.
            GameMessages.Show($"Somebody else has this place already, so the {NameOf(vehicle)} isn't parked.");
            return;
        }
        var berth = new HullBerth { News = new HullNews(id, shipId, place, HullNews.Thousandths(time)), Body = vehicle, Ship = ship, Mine = true };
        Berths.Add(berth);
        Begin(berth, glides: true);
        berth.Peace.SpareMe();
        Tell(HullNews.Kind.Arrives, berth);
    }

    /// <summary>The vehicle and the ship are there.</summary>
    private static void Begin(HullBerth berth, bool glides)
    {
        Pose ship = PoseOf(berth.Ship.transform), vehicle = PoseOf(berth.Body.transform);
        int place = berth.News.Place;
        // Far off its place it has only just been loaded, or was brought here in one go.
        glides &= HullPlaces.Miss(HullRide.Inside(ship, vehicle.position), place, berth.Suit) < HullPlaces.Reach * 2f;
        berth.Ride = glides ? HullRide.Arrive(place, berth.Suit, ship, vehicle) : HullRide.Hold(place, berth.Suit);
        berth.Peace = new HullPeace(berth.Body, berth.Ship);
        berth.Clamps = new HullClamps(place, berth.Suit);
        Remember(berth);
        if (berth.Suit)
        {
            LiftOff(berth.Body);
        }
    }

    /// <summary>
    /// Tells a Prawn Suit that it doesn't stand on the sea floor any more. The game may only notice when it jumps off by
    /// itself. Parked from there, it would stomp along in a friend's game, and not sink any more once it is let go.
    /// </summary>
    private static void LiftOff(Vehicle suit)
    {
        _offTheGround ??= AccessTools.MethodDelegate<Action<Vehicle>>(AccessTools.Method(typeof(Vehicle), "HandleOnGroundExit"));
        _offTheGround(suit);
    }

    /// <summary>Opens the clamps and moves it out to the side.</summary>
    private static void Leave(HullBerth berth, bool tell)
    {
        Forget(berth);
        LeftSince(berth.News.Vehicle, berth.News.Time);
        if (tell)
        {
            Tell(HullNews.Kind.Leaves, berth);
        }
        if (berth.Ride == null || !berth.Body || !berth.Ship)
        {
            End(berth, HullEnd.Free);
            return;
        }
        berth.Ride.Leave(PoseOf(berth.Ship.transform), PoseOf(berth.Body.transform), RoomBeside(berth));
        Clunk(berth);
    }

    /// <summary>How many metres it can go out to the side before there is a rock.</summary>
    private static float RoomBeside(HullBerth berth)
    {
        Transform ship = berth.Ship.transform;
        int place = berth.News.Place, solid = LayerID.GetAllCollisionsMask(LayerID.Vehicle);
        int hits = Physics.SphereCastNonAlloc(ship.TransformPoint(HullPlaces.At(place, berth.Suit)), Wide, ship.right * HullPlaces.Side(place),
            Hits, HullPlaces.Out, solid, QueryTriggerInteraction.Ignore);
        float room = HullPlaces.Out;
        for (int i = 0; i < hits; i++)
        {
            // What floats has a body and gives way. Rocks and bases don't.
            if (!Hits[i].rigidbody && !Hits[i].transform.IsChildOf(ship))
            {
                room = Mathf.Min(room, Hits[i].distance);
            }
        }
        return room;
    }

    /// <summary>Lets go without moving it out: another player's game does that, or nobody.</summary>
    private static void LetGo(HullBerth berth)
    {
        Forget(berth);
        berth.Ride?.LetGo();
        if (berth.Ride == null || berth.Ride.Phase == HullPhase.Free || !berth.Body || !berth.Ship)
        {
            End(berth, HullEnd.Free);
        }
        else
        {
            Part(berth);
        }
    }

    /// <summary>It is out in the open: solid again, but for a moment the two still can't hurt each other.</summary>
    private static void Part(HullBerth berth)
    {
        berth.Clamps?.Remove();
        berth.Clamps = null;
        if (berth.Peace != null)
        {
            berth.Peace.TouchAgain();
            berth.Peace.EndsAt = Time.unscaledTime + PeaceAfter;
            Ending.Add(berth.Peace);
            berth.Peace = null;
        }
    }

    private enum HullEnd
    {
        /// <summary>Goes on as fast as the ship did there.</summary>
        Free,
        /// <summary>Something else moves it from now on.</summary>
        Taken,
    }

    private static void End(HullBerth berth, HullEnd how)
    {
        Berths.Remove(berth); // First, so that the game sees it as free.
        Forget(berth);
        Part(berth);
        if (how != HullEnd.Free || berth.Ride == null || !Loosen(berth) || berth.Ride.MovedByOthers)
        {
            return; // What has it now, or Nitrox, says where it goes.
        }
        Rigidbody body = berth.Body.useRigidbody;
        body.position = berth.Body.transform.position;
        body.rotation = berth.Body.transform.rotation;
        body.velocity = berth.Ride.Speed;
        body.angularVelocity = Vector3.zero;
    }

    /// <summary>
    /// Gives it back to the physics. In the game that looks after the vehicle, the next step of the physics would do that
    /// anyway. But Nitrox leaves that step out in all the others. There it would stay as hard to move as a rock, and stop
    /// the whole ship when a friend's Seamoth touches it.
    /// </summary>
    private static bool Loosen(HullBerth berth)
    {
        Rigidbody body = berth.Body ? berth.Body.useRigidbody : null;
        if (body)
        {
            UWE.Utils.SetIsKinematicAndUpdateInterpolation(body, isKinematic: false, setCollisionDetectionMode: berth.Suit);
        }
        return body;
    }

    // ---------- What it is ----------

    private static long IdOf(Vehicle vehicle) => NitroxBridge.Systems.TryGetGuid(vehicle.gameObject, out Guid id) ? ShipId.From(id) : 0;

    /// <summary>Looks for the vehicle and the ship of news that came before they were loaded.</summary>
    private static void Resolve(HullBerth berth)
    {
        SubRoot ship = berth.Ship ? berth.Ship : ShipOf(berth.News.Ship);
        Vehicle body = berth.Body ? berth.Body : VehicleOf(berth.News.Vehicle);
        if (!ship || !body)
        {
            return; // The old one stays noted, because it still says what kind of vehicle it was.
        }
        berth.Ship = ship;
        berth.Body = body;
        berth.Peace?.End(); // Made for the ones that are gone.
        berth.Clamps?.Remove();
        Begin(berth, glides: false);
    }

    private static SubRoot ShipOf(long id)
    {
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            if (ship.Id == id && ship.Root)
            {
                return ship.Root;
            }
        }
        return null;
    }

    /// <summary>Every vehicle hangs under the world's global root, near or far.</summary>
    private static Vehicle VehicleOf(long id)
    {
        GameObject root = LargeWorldStreamer.main ? LargeWorldStreamer.main.globalRoot : null;
        for (int i = 0; root && i < root.transform.childCount; i++)
        {
            if (root.transform.GetChild(i).TryGetComponent(out Vehicle vehicle) && IdOf(vehicle) == id)
            {
                return vehicle;
            }
        }
        return null;
    }

    internal static string NameOf(HullBerth berth) => NameOf(berth.Body);

    internal static string NameOf(Vehicle vehicle) => vehicle is Exosuit ? "Prawn Suit" : "Seamoth";

    /// <summary>To those who are aboard that ship or near it.</summary>
    internal static void Say(HullBerth berth, string text, string logged = null)
    {
        if (berth.Ship && Player.main && (Player.main.currentSub == berth.Ship
            || (Player.main.transform.position - berth.Ship.transform.position).sqrMagnitude < Aboard * Aboard))
        {
            GameMessages.Show(text, logged);
        }
    }

    // ---------- Telling the others ----------

    private static void Tell(HullNews.Kind kind, HullBerth berth)
    {
        HullNews news = berth.News;
        if (kind == HullNews.Kind.Leaves || kind == HullNews.Kind.Lost)
        {
            long now = NitroxBridge.SharedTime(out double time) ? HullNews.Thousandths(time) : news.Time;
            news = new HullNews(news.Vehicle, news.Ship, news.Place, Math.Max(now, news.Time + 1));
            LeftSince(news.Vehicle, news.Time);
        }
        Send(kind, news);
    }

    private static void LeftSince(long vehicle, long time)
    {
        if (!LeftAt.TryGetValue(vehicle, out long known) || known < time)
        {
            LeftAt[vehicle] = time;
        }
    }

    private static void Send(HullNews.Kind kind, HullNews news)
    {
        news.Pack(kind, out byte data, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.HullDock, data, position, rotation);
    }

    /// <summary>For somebody who has just come. The greeting comes last: after it, nothing is missing.</summary>
    private static void TellEverything()
    {
        foreach (HullBerth berth in Berths)
        {
            if (berth.Stays)
            {
                Tell(HullNews.Kind.Holds, berth);
            }
        }
        Send(HullNews.Kind.Hello, default);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Guard.On || !HullNews.Unpack(data, position, rotation, out HullNews.Kind kind, out HullNews news))
        {
            return;
        }
        Able.Add(sender);
        if (kind == HullNews.Kind.Hello)
        {
            _told = true;
            return;
        }
        HullBerth berth = Find(news.Vehicle);
        if (kind == HullNews.Kind.Leaves || kind == HullNews.Kind.Lost)
        {
            LeftSince(news.Vehicle, news.Time);
            if (berth == null || !berth.Stays || berth.News.Time >= news.Time)
            {
                return;
            }
            if (kind == HullNews.Kind.Leaves)
            {
                Leave(berth, tell: false);
            }
            else
            {
                if (berth.Body && !FriendIn(berth.Body))
                {
                    Torn(berth);
                }
                LetGo(berth);
            }
            return;
        }
        Vehicle body = VehicleOf(news.Vehicle);
        bool mine = body && Player.main && Player.main.currentMountedVehicle == body;
        long since = news.LeftSince(LeftAt.TryGetValue(news.Vehicle, out long gone) ? gone : 0, mine);
        if (since != 0)
        {
            // It has left again since then, but his game still holds it. He may have been away, and only has his file.
            LeftSince(news.Vehicle, since);
            Send(HullNews.Kind.Leaves, new HullNews(news.Vehicle, news.Ship, news.Place, since));
            return;
        }
        if (berth != null)
        {
            if (berth.News.Time >= news.Time)
            {
                berth.Unsure &= berth.News.Time != news.Time;
                return;
            }
            Berths.Remove(berth); // It is parked anew, somewhere else.
            Part(berth);
        }
        berth = new HullBerth { News = news, Ship = ShipOf(news.Ship), Body = body };
        Berths.Add(berth);
        if (berth.Ship && berth.Body)
        {
            Begin(berth, glides: kind == HullNews.Kind.Arrives);
        }
        if (kind == HullNews.Kind.Arrives)
        {
            string where = HullPlaces.Name(news.Place), what = berth.Body ? NameOf(berth) : "vehicle";
            Say(berth, $"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} parks the {what} on the hull, {where}.",
                $"Another player parks the {what} on the hull, {where}.");
        }
        Settle(berth);
    }

    /// <summary>Two of you parked at one place at the same moment. Both games let go of the same one, so nobody has to ask.</summary>
    private static void Settle(HullBerth fresh)
    {
        HullBerth other = Berths.Find(b => b != fresh && b.Stays && b.News.SamePlace(fresh.News));
        if (other == null)
        {
            return;
        }
        HullBerth late = !other.Unsure && other.News.Outranks(fresh.News) ? fresh : other;
        if (late.Mine)
        {
            GameMessages.Show($"Another player was a moment faster, so the {NameOf(late)} is let go again.");
        }
        Leave(late, tell: false);
    }

    // ---------- The file ----------

    private static void Remember(HullBerth berth)
    {
        if (NitroxBridge.Systems.TryGetGuid(berth.Body.gameObject, out Guid id) && HomeMemory.Mine.Parked.Put(id, berth.News.Write()))
        {
            HomeMemory.Changed();
        }
    }

    private static void Forget(HullBerth berth)
    {
        HomeMemory.Shelf file = HomeMemory.Mine.Parked;
        for (int i = file.Count - 1; i >= 0; i--)
        {
            if (ShipId.From(file.IdAt(i)) == berth.News.Vehicle && file.Remove(file.IdAt(i)))
            {
                HomeMemory.Changed();
            }
        }
    }

    /// <summary>
    /// Now the others have to hold it as well, also a friend who said nothing about it: he may never have heard of it,
    /// because he was away when you parked it. If he saw it leave since then, his game answers with that.
    /// </summary>
    private static void Confirm()
    {
        foreach (HullBerth berth in Berths)
        {
            if (berth.Unsure)
            {
                berth.Unsure = false;
                Tell(HullNews.Kind.Holds, berth);
            }
        }
    }

    /// <summary>
    /// Holds what your own file says, for every vehicle that is still next to its place. From the first moment on, while
    /// a friend may still say otherwise, because a Prawn Suit would sink meanwhile. It goes on once a second, because a
    /// ship can take a while to load. A vehicle of another server is never found here, and stays in the file.
    /// </summary>
    private static void TakeFromFile()
    {
        HomeMemory.Shelf file = HomeMemory.Mine.Parked;
        for (int i = file.Count - 1; i >= 0; i--)
        {
            Guid guid = file.IdAt(i);
            long id = ShipId.From(guid);
            GameObject thing = Find(id) == null ? NitroxBridge.Systems.Find(guid) : null;
            if (!thing || !thing.TryGetComponent(out Vehicle vehicle))
            {
                continue;
            }
            bool known = HullNews.Read(id, file.Get(guid), out HullNews news);
            SubRoot ship = known ? ShipOf(news.Ship) : null;
            if (known && !ship)
            {
                continue;
            }
            bool suit = vehicle is Exosuit;
            Vector3 place = known ? ship.transform.TransformPoint(HullPlaces.At(news.Place, suit)) : default;
            if (!known || vehicle.docked || Player.main.currentMountedVehicle == vehicle || FriendIn(vehicle)
                || !IsFree(news.Ship, news.Place) || LeftAt.ContainsKey(id)
                || !HullMemoryCheck.IsThere(thing.transform.position - place, suit))
            {
                if (_settled)
                {
                    file.Remove(guid);
                    HomeMemory.Changed();
                }
                continue;
            }
            if (Able.Count == 0 && !NitroxBridge.Systems.IsOurs(thing))
            {
                continue; // A game without HundoBuddy looks after it now, and would leave it behind when the ship sails.
            }
            var berth = new HullBerth { News = news, Ship = ship, Body = vehicle, Unsure = !_settled };
            Berths.Add(berth);
            Begin(berth, glides: false);
            if (_settled)
            {
                Tell(HullNews.Kind.Holds, berth);
            }
        }
    }

    // ---------- Sound ----------

    // Of the sounds of the game's own docking, the first there is. Nitrox doesn't pass these on, so every game plays it.
    private static readonly string[] Clunks =
    {
        "event:/sub/cyclops/docking_hatch_close", "event:/sub/seamoth/dock", "event:/sub/base/seamoth_dock",
    };

    private static void Clunk(HullBerth berth)
    {
        if (!_clunkKnown)
        {
            _clunkKnown = true;
            string path = Array.Find(Clunks, p => GameSounds.Exists(p) && !NitroxBridge.Vehicles.SharesSound(p));
            _clunk = path == null ? null : GameSounds.Asset(path);
        }
        if (_clunk && berth.Body)
        {
            FMODUWE.PlayOneShot(_clunk, berth.Body.transform.position, 1f);
        }
    }

    /// <summary>The session ended. The file keeps what is parked.</summary>
    public static void Reset()
    {
        if (_rider)
        {
            UnityEngine.Object.Destroy(_rider.gameObject);
            _rider = null;
        }
        foreach (HullBerth berth in Berths)
        {
            berth.Clamps?.Remove();
            berth.Peace?.End();
            if (berth.Ride != null)
            {
                Loosen(berth);
            }
        }
        foreach (HullPeace peace in Ending)
        {
            peace.End();
        }
        Berths.Clear();
        Ending.Clear();
        LeftAt.Clear();
        Able.Clear();
        Helm.Clear();
        EverybodyCan = true;
        _check = new HullMemoryCheck();
        _settled = _told = false;
        _tellAt = float.PositiveInfinity;
    }
}

/// <summary>Calls HullParking.Follow at the end of every frame. In VR the view may ask for it a little earlier.</summary>
internal sealed class HullRider : MonoBehaviour
{
    private void LateUpdate() => HullParking.Follow();
}
