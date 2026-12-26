using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The cuddlefish swims along outside the bow window of the Cyclops while its owner is aboard.
///
/// The game lets it keep four metres in front of you. When you are inside a ship that place is inside too, so it
/// pushed against the hull, was in the way of the propeller, and stayed behind when the ship drove off. The jump that
/// brings it back is off near a ship.
///
/// Now, while you are aboard, it doesn't swim by itself but is put next to the ship, on a way that leads around the
/// bow (see PetCourse). It can't bump into the ship or be hit by it. Where it is on that way follows from the game's
/// clock, so every game puts it in the same place without a message, and it is there again after joining. The game
/// that moves the fish for Nitrox also reports the place, for the server and for friends without HundoBuddy.
///
/// When there is rock where it is about to swim, it goes above the deck or along a side until there is room again.
/// When its owner leaves the ship it is let go, and follows them as the game has it. While the owner isn't playing, it
/// stays with a ship nearby that somebody else is in.
///
/// Meanwhile nobody outside can start one of the game's little scenes with it: they hold a player where the fish is, and
/// it doesn't stay there. Whoever calls it can play with it.
/// </summary>
internal static class PetEscort
{
    internal sealed class Escort
    {
        public CuteFish Fish;
        public SubRoot Ship;
        public Rigidbody Body;
        public AnimateByVelocity Moves;
        public PetEscortMover Mover;
        public float Offset;

        // In the ship's axes.
        public Vector3 At, Speed;

        // In the world.
        public Vector3 Last, Swims, ShipWas, ShipSpeed;
        public Quaternion Turn;
        public bool Placed;

        public int Place;
        public readonly float[] FreeSince = new float[PetCourse.Places];
        public float NextRocks, NextReport, LostSince = -1f;
        public double CalledAt = double.NegativeInfinity;
    }

    private const float LookEvery = 0.5f, RocksEvery = 0.2f, ReportEvery = 0.5f, LetGoAfter = 1.5f, NearShip = 60f;
    private const float Patience = 2.5f, Room = 0.7f, Surface = -1.3f, SceneWithin = 4f;
    private const double WaitsAtWindow = 15.0;

    // How it moves. All in seconds, but the last is metres a second at full stroke.
    private static float _smooth = 0.45f, _turns = 2.5f, _fullStroke = 6f;

    private static readonly ShipSystems.Faults Trouble = new("pet-escort", "Couldn't keep a cuddlefish next to the Cyclops, so it swims by itself again");
    private static readonly List<Escort> Escorts = new();

    private static ConfigEntry<bool> _on;
    private static CuteFish _lastCalled;
    private static double _lastCalledAt;
    private static float _nextLook;

    public static void Bind(ConfigFile config) => _on = config.Bind("Cyclops", "CuddlefishSwimsAlong", true,
        "While you are in the Cyclops, a cuddlefish that follows you swims along in front of the bow window instead of staying behind. "
        + "Set it the same in both games.");

    /// <summary>Whether this fish is next to a ship now, so nothing else may move it.</summary>
    public static bool Has(CuteFish fish) => Find(fish) != null;

    private static Escort Find(CuteFish fish)
    {
        foreach (Escort escort in Escorts)
        {
            if (ReferenceEquals(escort.Fish, fish))
            {
                return escort;
            }
        }
        return null;
    }

    /// <summary>Somebody called it. For a while it waits right at the window.</summary>
    public static void Called(CuteFish fish)
    {
        if (!DayNightCycle.main)
        {
            return;
        }
        _lastCalled = fish; // It may only come to the ship because of this.
        _lastCalledAt = DayNightCycle.main.timePassed;
        if (Find(fish) is Escort escort)
        {
            escort.CalledAt = _lastCalledAt;
        }
    }

    // ---------- Whom it goes with ----------

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        try
        {
            bool able = _on.Value && !Trouble.Off && ShipHome.InSession && DayNightCycle.main && !WaitScreen.IsWaiting;
            NitroxBridge.InSession(out ushort me);
            for (int i = Escorts.Count - 1; i >= 0; i--)
            {
                if (!able || !StaysWith(Escorts[i], me, now))
                {
                    LetGo(Escorts[i]);
                    Escorts.RemoveAt(i);
                }
            }
            if (!able)
            {
                return;
            }
            foreach (PetSync.Pet pet in PetSync.All)
            {
                if (pet.Fish && !Has(pet.Fish) && !IsInScene(pet.Fish) && ShipFor(pet, me) is SubRoot ship)
                {
                    Escorts.Add(Begin(pet, ship));
                }
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    public static void Reset()
    {
        foreach (Escort escort in Escorts)
        {
            LetGo(escort);
        }
        Escorts.Clear();
        _lastCalled = null;
    }

    /// <summary>A short gap doesn't count: Nitrox takes a player out of a ship and puts them back in some moments.</summary>
    private static bool StaysWith(Escort escort, ushort me, float now)
    {
        if (!escort.Fish || !escort.Mover || !ShipHome.IsLivingShip(escort.Ship) || !PetCall.IsLoose(escort.Fish)
            || !(PetSync.All.Find(p => ReferenceEquals(p.Fish, escort.Fish)) is PetSync.Pet pet) || !pet.Fish.followingPlayer)
        {
            return false;
        }
        SubRoot ship = ShipFor(pet, me);
        if (ship == escort.Ship)
        {
            escort.LostSince = -1f;
            return true;
        }
        escort.LostSince = escort.LostSince < 0f ? now : escort.LostSince;
        return !ship && now - escort.LostSince < LetGoAfter;
    }

    /// <summary>The ship this fish should be at, or null when it should swim by itself.</summary>
    private static SubRoot ShipFor(PetSync.Pet pet, ushort me)
    {
        if (!pet.Known || !pet.Word.Follows || !pet.Fish.followingPlayer || !PetCall.IsLoose(pet.Fish) || !Player.main)
        {
            return null;
        }
        SubRoot ship;
        if (pet.Word.Owner == me)
        {
            ship = Player.main.IsAlive() ? Player.main.currentSub : null;
        }
        else if (NitroxBridge.FindRemote(pet.Word.Owner) is object friend)
        {
            ship = NitroxBridge.SubRootOf(friend);
        }
        else
        {
            Vector3 at = pet.Fish.transform.position;
            ship = ShipSystems.FindShip(s => (s.transform.position - at).sqrMagnitude < NearShip * NearShip && IsSomeoneIn(s));
        }
        return ShipHome.IsLivingShip(ship) ? ship : null;
    }

    /// <summary>Whether you may be playing with it right now, on a monitor. It goes to the ship after that.</summary>
    private static bool IsInScene(CuteFish fish) => Player.main && Player.main.cinematicModeActive && !HelmControls.Steering()
        && (fish.transform.position - Player.main.transform.position).sqrMagnitude < SceneWithin * SceneWithin;

    private static bool IsSomeoneIn(SubRoot ship)
    {
        if (Player.main.currentSub == ship)
        {
            return true;
        }
        NitroxBridge.Systems.CountOthers(ship, out _, out int aboard);
        return aboard > 0;
    }

    private static Escort Begin(PetSync.Pet pet, SubRoot ship)
    {
        CuteFish fish = pet.Fish;
        PetSteer.LeaveIf(fish);
        Vector3 at = ship.transform.InverseTransformPoint(fish.transform.position);
        if (at.sqrMagnitude > NearShip * NearShip)
        {
            at = new Vector3(at.x < 0f ? -25f : 25f, 0f, -15f); // It comes in from the side.
        }
        var escort = new Escort
        {
            Fish = fish,
            Ship = ship,
            Body = fish.GetComponent<Rigidbody>(),
            Moves = fish.GetComponentInChildren<AnimateByVelocity>(),
            Offset = OffsetOf(pet.Named ? pet.Id : default),
            At = at,
            Turn = fish.transform.rotation,
            ShipWas = ship.transform.position,
            CalledAt = ReferenceEquals(fish, _lastCalled) ? _lastCalledAt : double.NegativeInfinity,
        };
        for (int i = 0; i < escort.FreeSince.Length; i++)
        {
            escort.FreeSince[i] = float.NegativeInfinity;
        }
        fish.enabled = false; // It has no ideas of its own now, and you can't play with it, as inside a tank.
        fish.cinematicTarget.SetActive(false);
        if (fish.TryGetComponent(out SwimBehaviour swim))
        {
            swim.Idle();
        }
        if (escort.Moves)
        {
            escort.Moves.enabled = false; // It goes by the body's speed, and this one is moved by hand.
        }
        KeepStill(escort.Body);
        escort.Mover = fish.gameObject.AddComponent<PetEscortMover>();
        escort.Mover.Escort = escort;
        return escort;
    }

    /// <summary>Physics neither moves the fish nor lets it push the ship around.</summary>
    private static void KeepStill(Rigidbody body)
    {
        if (body && (!body.isKinematic || body.detectCollisions))
        {
            UWE.Utils.SetIsKinematicAndUpdateInterpolation(body, true);
            body.detectCollisions = false;
        }
    }

    /// <summary>The same in every game, and different for each fish.</summary>
    internal static float OffsetOf(Guid id) => (id.ToByteArray()[0] % 8) / 8f;

    private static void LetGo(Escort escort)
    {
        if (escort.Mover)
        {
            UnityEngine.Object.Destroy(escort.Mover);
        }
        if (!escort.Fish)
        {
            return;
        }
        if (escort.Moves)
        {
            escort.Moves.enabled = true;
        }
        if (escort.Body)
        {
            escort.Body.detectCollisions = true;
            UWE.Utils.SetIsKinematicAndUpdateInterpolation(escort.Body, false);
            escort.Body.velocity = Vector3.ClampMagnitude(escort.ShipSpeed, 10f);
        }
        if (PetCall.IsLoose(escort.Fish))
        {
            escort.Fish.enabled = true;
            escort.Fish.cinematicTarget.SetActive(true);
        }
    }

    // ---------- Where it is ----------

    /// <summary>Called at the end of every frame, when the ship is where it will be drawn.</summary>
    internal static void Move(Escort escort)
    {
        if (Trouble.Off || !escort.Ship || !escort.Fish || !DayNightCycle.main)
        {
            return;
        }
        try
        {
            Move(escort, DayNightCycle.main.timePassed, Time.deltaTime);
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    private static void Move(Escort escort, double now, float passed)
    {
        Transform ship = escort.Ship.transform, fish = escort.Fish.transform;
        if (passed > 0f)
        {
            escort.ShipSpeed = Vector3.Lerp(escort.ShipSpeed, (ship.position - escort.ShipWas) / passed, 1f - Mathf.Exp(-4f * passed));
            escort.ShipWas = ship.position;
            if (Time.unscaledTime >= escort.NextRocks)
            {
                escort.NextRocks = Time.unscaledTime + RocksEvery;
                LookForRocks(escort, ship, now);
            }
            bool waits = escort.Place == 0 && now - escort.CalledAt < WaitsAtWindow && now >= escort.CalledAt;
            Vector3 goal = waits ? PetCourse.AtWindow(now, escort.Offset) : PetCourse.Goal(escort.Place, now, escort.Offset);
            float speed = PetCourse.Speed((goal - escort.At).magnitude);
            Vector3 ahead = PetCourse.Toward(escort.At, goal, Mathf.Max(2.5f, speed * _smooth));
            escort.At = Vector3.SmoothDamp(escort.At, ahead, ref escort.Speed, _smooth, speed, passed);
        }
        Vector3 place = ship.TransformPoint(escort.At);
        place.y = Mathf.Min(place.y, Surface);
        if (escort.Placed && passed > 0f)
        {
            escort.Swims = Vector3.Lerp(escort.Swims, (place - escort.Last) / passed, 1f - Mathf.Exp(-6f * passed));
        }
        escort.Last = place;
        escort.Placed = true;
        Vector3 window = ship.TransformPoint(PetCourse.Window);
        escort.Turn = Quaternion.Slerp(escort.Turn, Quaternion.LookRotation(Facing(escort.Swims, window - place, fish.forward)),
            1f - Mathf.Exp(-_turns * passed));
        fish.SetPositionAndRotation(place, escort.Turn);
        if (escort.Fish.GetAnimator() is Animator moves && moves)
        {
            moves.SetFloat(AnimatorHashID.speed, Mathf.Clamp01(escort.Swims.magnitude / _fullStroke), 0.4f, passed);
            moves.SetFloat(AnimatorHashID.pitch, 0f, 0.4f, passed);
            moves.SetFloat(AnimatorHashID.tilt, 0f, 0.4f, passed);
        }
        if (Time.unscaledTime >= escort.NextReport)
        {
            escort.NextReport = Time.unscaledTime + ReportEvery;
            NitroxBridge.ReportSwim(escort.Fish.gameObject, place + escort.Swims * ReportEvery, escort.Turn * Vector3.forward,
                Mathf.Max(escort.Swims.magnitude, 0.5f));
        }
    }

    /// <summary>Which way it looks: where it swims, or in through the window when it hardly moves in front of it.</summary>
    internal static Vector3 Facing(Vector3 swims, Vector3 window, Vector3 before)
    {
        Vector3 way = swims.sqrMagnitude < 0.8f * 0.8f && window.sqrMagnitude < 8f * 8f ? window : swims;
        float level = Mathf.Sqrt(way.x * way.x + way.z * way.z);
        if (level < 0.2f)
        {
            return before; // Straight up or down, or not at all.
        }
        way.y = Mathf.Clamp(way.y, -0.6f * level, 0.6f * level);
        return way;
    }

    /// <summary>Looks at every place it could be: where it would be now, and where the ship takes it within a second.</summary>
    private static void LookForRocks(Escort escort, Transform ship, double now)
    {
        KeepStill(escort.Body); // On low settings the game switches part of it on again when you are near.
        float time = Time.unscaledTime;
        int free = 0;
        for (int place = 0; place < PetCourse.Places; place++)
        {
            Vector3 here = ship.TransformPoint(PetCourse.Goal(place, now, escort.Offset));
            Vector3 soon = ship.TransformPoint(PetCourse.Goal(place, now + 1.5, escort.Offset)) + escort.ShipSpeed * 1.5f;
            bool isFree = !(place == PetCourse.AboveDeck && here.y > Surface);
            here.y = Mathf.Min(here.y, Surface);
            soon.y = Mathf.Min(soon.y, Surface);
            isFree = isFree && PetCall.IsFree(here, Room) && PetCall.IsFree((here + soon) * 0.5f, Room) && PetCall.IsFree(soon, Room);
            free |= isFree ? 1 << place : 0;
            escort.FreeSince[place] = isFree ? Mathf.Min(escort.FreeSince[place], time) : float.PositiveInfinity;
        }
        escort.Place = PetCourse.Choose(escort.Place, free, escort.FreeSince, time, Patience);
    }
}

/// <summary>Sits on a cuddlefish while it swims next to a ship, because only a part of the game's own world is called this late.</summary>
internal sealed class PetEscortMover : MonoBehaviour
{
    public PetEscort.Escort Escort;

    private void LateUpdate()
    {
        if (Escort != null)
        {
            PetEscort.Move(Escort);
        }
    }
}
