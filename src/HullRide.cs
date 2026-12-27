using UnityEngine;

namespace HundoBuddy;

internal enum HullPhase
{
    /// <summary>The clamps are pulling it in.</summary>
    Arriving,
    Held,
    /// <summary>Somebody got in, and it is moved out to the side.</summary>
    Leaving,
    /// <summary>Another player's game says where it is again, and it glides over to there.</summary>
    Joining,
    Free,
}

/// <summary>
/// Where a vehicle on the hull is, frame by frame. The game calls Step once a frame, after the ship has its final place
/// for that frame, and puts the vehicle where Step says.
///
/// So the vehicle isn't hung under the ship. The game and Nitrox would then take it for part of the ship: Nitrox would
/// send its place only now and then and in the ship's axes, the server would store it as docked, and it would go down
/// with the ship. Physics doesn't move it either. A push from the ship to a body of its own weight always comes one step
/// late, so it would tremble, and the ship would feel its weight.
///
/// The place in the ship's axes is worked out anew in every frame from the ship as this game shows it. So there is never
/// a gap, also when the ship is a friend's and shown a moment late, and also when the frames are uneven.
///
/// On the way out the vehicle keeps looking where it looked when you got in, even if the ship turns. You sit in it then,
/// and nothing but you should turn your view.
///
/// Plain sums without calls into Unity, so they can be tested without the game.
/// </summary>
internal sealed class HullRide
{
    /// <summary>Seconds from the clamps opening until it is free.</summary>
    internal static float SlideTime = 2.6f;

    /// <summary>Seconds to glide from the ship's side to where another player's game has it.</summary>
    internal static float JoinTime = 1.5f;

    private const float SameSpot = 0.001f;  // Metres. A place read back is never quite the one that was set.
    private const float StillMoved = 0.5f;  // Seconds. Nitrox moves a vehicle several times in that, or not at all.
    private const float Rests = 0.875f;     // Share of the way in. Only then do the jaws close; see HullClampFit.Steps.

    private readonly int _place;
    private readonly bool _suit;
    private Vector3 _from;        // Where this phase began, in the ship's axes.
    private Quaternion _fromTurn; // Arriving: in the ship's axes. Leaving: in the world.
    private float _clock, _lasts, _out;
    private float _shut;          // How far the clamps were closed when it began to leave.
    private Pose _shown, _theirs, _off;
    private bool _known;
    private float _untouched = float.PositiveInfinity;
    private LaunchRide _speed;

    private HullRide(int place, bool suit)
    {
        _place = place;
        _suit = suit;
    }

    public HullPhase Phase { get; private set; }

    /// <summary>How far the clamps are closed, from 0 to 1.</summary>
    public float Closed { get; private set; }

    /// <summary>How fast it goes when it is let go, in metres a second: as fast as the ship does there.</summary>
    public Vector3 Speed => _speed?.Speed ?? Vector3.zero;

    /// <summary>Whether Nitrox is showing it where another player's game has it, or this game has it to itself.</summary>
    public bool MovedByOthers => _untouched < StillMoved;

    public static HullRide Arrive(int place, bool suit, Pose ship, Pose vehicle)
    {
        Vector3 from = Inside(ship, vehicle.position);
        return new HullRide(place, suit)
        {
            Phase = HullPhase.Arriving,
            _from = from,
            _fromTurn = Back(ship.rotation) * vehicle.rotation,
            _lasts = HullPlaces.GlideTime(from, place, suit) / Rests,
        };
    }

    public static HullRide Hold(int place, bool suit) => new(place, suit) { Phase = HullPhase.Held, Closed = 1f };

    /// <summary>Opens the clamps. It then moves out to the side, wherever it is right now.</summary>
    /// <param name="room">Metres of open water next to its place. With a rock there it doesn't go all the way.</param>
    public void Leave(Pose ship, Pose vehicle, float room = HullPlaces.Out)
    {
        _out = Mathf.Clamp01(room / HullPlaces.Out);
        Phase = HullPhase.Leaving;
        _from = Inside(ship, vehicle.position);
        _fromTurn = vehicle.rotation;
        _clock = 0f;
        _shut = Closed; // Got into on the way in, it may not be held yet.
        _speed = new LaunchRide(Outside(ship, Exit));
    }

    private Vector3 Exit => Vector3.Lerp(HullPlaces.At(_place, _suit), HullPlaces.Exit(_place, _suit), _out);

    /// <summary>Lets go without moving it out.</summary>
    public void LetGo()
    {
        if (MovedByOthers)
        {
            Join();
        }
        else
        {
            Phase = HullPhase.Free;
        }
    }

    private void Join()
    {
        Phase = HullPhase.Joining;
        _off = new Pose(_shown.position - _theirs.position, Back(_theirs.rotation) * _shown.rotation);
        _clock = 0f;
    }

    /// <summary>Where the vehicle is in this frame.</summary>
    /// <param name="found">Where it was before. When that isn't where it was put last, Nitrox has moved it.</param>
    public Pose Step(Pose ship, Pose found, float seconds)
    {
        if (_known && (found.position - _shown.position).sqrMagnitude > SameSpot * SameSpot)
        {
            _theirs = found;
            _untouched = 0f;
        }
        else
        {
            _untouched += seconds;
        }
        _clock += seconds;
        if (Phase == HullPhase.Arriving && _clock >= _lasts)
        {
            Phase = HullPhase.Held;
        }
        switch (Phase)
        {
            case HullPhase.Arriving:
                // It has to hang still before the jaws close. One that you get out of right at its place first makes a bow
                // outwards, and would still be on the way back from there, with the jaws going through it.
                float share = _clock / _lasts, way = share / Rests;
                Closed = HullPlaces.Smooth((share - 0.75f) / 0.25f);
                _shown = new Pose(Outside(ship, HullPlaces.GlideIn(_from, _place, _suit, way)),
                    ship.rotation * Between(_fromTurn, HullPlaces.Facing, HullPlaces.TurnShare(way)));
                break;
            case HullPhase.Held:
                Closed = 1f;
                _shown = new Pose(Outside(ship, HullPlaces.At(_place, _suit)), ship.rotation * HullPlaces.Facing);
                break;
            case HullPhase.Leaving:
                float gone = _clock / SlideTime;
                Closed = _shut * (1f - HullPlaces.Smooth(gone / 0.25f));
                Vector3 exit = Exit;
                _speed.Tick(Outside(ship, exit), seconds);
                _shown = new Pose(Outside(ship, _from + (exit - _from) * HullPlaces.Smooth(gone)), _fromTurn);
                if (gone >= 1f)
                {
                    LetGo();
                }
                break;
            case HullPhase.Joining:
                Closed = 0f;
                float left = 1f - HullPlaces.Smooth(_clock / JoinTime);
                _shown = new Pose(_theirs.position + _off.position * left, _theirs.rotation * Between(Quaternion.identity, _off.rotation, left));
                if (left <= 0f)
                {
                    Phase = HullPhase.Free;
                }
                break;
        }
        _known = true;
        return _shown;
    }

    // ---------- Sums ----------

    internal static Vector3 Outside(Pose ship, Vector3 inside) => ship.position + ship.rotation * inside;

    internal static Vector3 Inside(Pose ship, Vector3 outside) => Back(ship.rotation) * (outside - ship.position);

    private static Quaternion Back(Quaternion turn) => new(-turn.x, -turn.y, -turn.z, turn.w);

    /// <summary>A turn between two others, the short way round.</summary>
    internal static Quaternion Between(Quaternion a, Quaternion b, float share)
    {
        float s = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f ? -share : share, r = 1f - share;
        float x = a.x * r + b.x * s, y = a.y * r + b.y * s, z = a.z * r + b.z * s, w = a.w * r + b.w * s;
        float length = Mathf.Sqrt(x * x + y * y + z * z + w * w);
        return length < 0.0001f ? b : new Quaternion(x / length, y / length, z / length, w / length);
    }
}
