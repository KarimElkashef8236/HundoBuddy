using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What a flight goes by, so that a moving ship takes it along.</summary>
internal enum FlightRoom
{
    World,
    /// <summary>The ship or base that the thrower is in.</summary>
    Ship,
    /// <summary>The lifepod.</summary>
    Pod,
}

internal enum FlightState
{
    Flies,
    /// <summary>It lies there, or floats in the water, until somebody takes it or its time is up.</summary>
    Lies,
    /// <summary>In the water: over, but a friend's word that they caught it may still be on its way.</summary>
    Ends,
    /// <summary>The picture is gone and the thing itself is there.</summary>
    Real,
}

/// <summary>One thrown thing, with the picture of it. What happens to it is decided in Flights.</summary>
internal sealed class Flight
{
    private const float SettleIn = 0.15f; // Seconds in which it stops tumbling.

    // Turns in a second.
    private static float _tumble = 0.9f;

    public ushort Thrower;
    public bool IsMine;
    public int Ticket;
    public TechType Type;
    public ThrowKind Kind;
    /// <summary>The thing itself, in your bag. Only when you threw it.</summary>
    public Pickupable Item;

    public FlightRoom Room;
    public Transform Frame; // Null in the world.
    public Rigidbody Hull;  // Of a ship that moves.
    /// <summary>No water here, however deep it is.</summary>
    public bool Dry;
    /// <summary>It goes to a friend.</summary>
    public bool IsAimed;

    public readonly FlightPath Path = new();
    public FlightState State;
    public float Began, StateAt;

    /// <summary>What it has become in the water, and its name in every game.</summary>
    public Pickupable Real;
    public Guid RealId;
    /// <summary>It has been there. When it is gone after that, somebody has picked it up.</summary>
    public bool WasReal;

    private GameObject _picture;
    private LooseThing _target;
    private float _half, _yaw;

    /// <summary>Whether the ship it flies in is still there.</summary>
    public bool HasRoom => Room == FlightRoom.World || Frame;

    /// <summary>Seconds since it left the hand, in this game.</summary>
    public float Age(float now) => now - Began;

    /// <summary>Where it is, in the axes of its room.</summary>
    public Vector3 Place(float now) => Path.At(Age(now));

    public Vector3 InWorld(Vector3 place) => Frame ? Frame.TransformPoint(place) : place;

    public Vector3 InRoom(Vector3 world) => Frame ? Frame.InverseTransformPoint(world) : world;

    public void Goes(FlightState state, float now)
    {
        State = state;
        StateAt = now;
    }

    /// <summary>Draws it where it is. The model may take a moment to load the first time.</summary>
    public void Draw(float now)
    {
        if (!_picture)
        {
            _picture = HandPicture.Loose(Type, out _half);
            if (!_picture)
            {
                return;
            }
            _picture.transform.SetParent(Frame, false);
            _target = LooseThing.On(_picture, this);
            _yaw = Ticket * 77f % 360f; // Not all the same way round, and the same in both games.
            _picture.transform.localPosition = Place(now);
        }
        bool lies = State == FlightState.Lies;
        float settled = lies ? Mathf.Clamp01((now - StateAt) / SettleIn) : 0f;
        Quaternion flat = Quaternion.Euler(0f, _yaw, 0f), tumbles = Quaternion.Euler(Age(now) * _tumble * 360f, _yaw, 0f);
        Transform root = _picture.transform;
        root.localRotation = lies ? Quaternion.Slerp(root.localRotation, flat, settled) : tumbles;
        // A thick thing lies on the floor and not in it. In a friend's game it may have to slide to where it really is.
        Vector3 place = Place(now) + Vector3.up * (lies ? Mathf.Max(0f, _half - Flights.Radius) : 0f);
        root.localPosition = lies ? Vector3.Lerp(root.localPosition, place, settled) : place;
        _target.Show(lies);
    }

    public void RemovePicture()
    {
        if (_picture)
        {
            UnityEngine.Object.Destroy(_picture);
        }
        _picture = null;
        _target = null;
    }
}

/// <summary>
/// Lets the game's own pointer find a thrown thing that lies there, as it finds everything else that can be picked up. That
/// is the way for a player on a monitor, and for whoever doesn't want to bend down. It isn't an item, so Nitrox sees nothing.
/// </summary>
internal sealed class LooseThing : MonoBehaviour, IHandTarget
{
    private const float Around = 0.12f; // Metres. A battery is hard to point at.

    private Flight _flight;
    private Collider _collider;

    public static LooseThing On(GameObject picture, Flight flight)
    {
        picture.layer = LayerID.Useable;
        SphereCollider ball = picture.AddComponent<SphereCollider>();
        ball.radius = Around;
        ball.isTrigger = true; // Nothing bumps into it.
        ball.enabled = false;
        LooseThing thing = picture.AddComponent<LooseThing>();
        thing._flight = flight;
        thing._collider = ball;
        return thing;
    }

    public void Show(bool lies)
    {
        if (_collider.enabled != lies)
        {
            _collider.enabled = lies;
        }
    }

    public void OnHandHover(GUIHand hand)
    {
        if (hand.IsFreeToInteract())
        {
            HandReticle.main.SetIcon(HandReticle.IconType.Hand);
            HandReticle.main.SetText(HandReticle.TextType.Hand, LanguageCache.GetPickupText(_flight.Type), false, GameInput.Button.LeftHand);
        }
    }

    public void OnHandClick(GUIHand hand)
    {
        if (hand.IsFreeToInteract())
        {
            ThrowCatch.Click(_flight);
        }
    }
}
