using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What two games say to each other about the wheel. Numbers must stay as they are.</summary>
internal enum WheelWord : byte
{
    /// <summary>May I have the wheel?</summary>
    Ask = 1,
    /// <summary>The pilot has been told. Without this answer their game doesn't know the question.</summary>
    Heard = 2,
    /// <summary>The seat is free, and this is how the ship was going.</summary>
    Given = 3,
    /// <summary>Not now.</summary>
    No = 4,
}

/// <summary>How the ship was going when the wheel changed hands.</summary>
internal struct Course
{
    /// <summary>0 when it wasn't going by itself.</summary>
    public float Push;
    public float Depth;
    public Vector3 Heading;
}

/// <summary>When a hand asks for the wheel, and how that is sent. Pure code, for testing.</summary>
internal static class WheelRules
{
    public const float HeardWithin = 2.5f;  // Seconds until it is clear that the other game doesn't know the question.
    public const float PilotDecides = 8f;   // Then the pilot keeps the wheel.
    public const float AskerWaits = 10f;    // A little longer, in case that answer is lost.
    public const float SitsWithin = 9f;     // From the free seat to sitting in it. A pilot who dies keeps it for some seconds.
    public const float ClickEvery = 0.6f;   // Nitrox needs an answer from its server for each try.

    private static float _reach = 0.14f;    // Metres from the rim. Less than for the pilot: you reach past them.
    private static float _buttons = 0.28f;  // Around the middle of the finger buttons on both sides of the wheel.
    private static readonly Vector3 LeftButtons = new(0.45f, 0.825f, -24.14f), RightButtons = new(-0.55f, 0.83f, -24.15f);

    /// <summary>Whether a hand that closes here means the wheel. In the ship's axes.</summary>
    public static float FromRim(Vector3 palm)
    {
        RimPlace place = HelmWheelShape.Place(palm);
        if (!HelmWheelShape.HasAngle(place) || Math.Abs(place.Reach) > _reach)
        {
            return float.MaxValue;
        }
        float miss = HelmWheelShape.Miss(place, HelmWheelShape.Spot(HelmWheelShape.Angle(place.Across, place.Up)), 0f);
        return miss <= _reach ? miss : float.MaxValue;
    }

    /// <summary>Whether a pilot's hand is well away from the wheel and from the buttons beside it.</summary>
    public static bool IsAway(Vector3 palm) =>
        !HelmWheelShape.Near(HelmWheelShape.Place(palm), 0f)
        && Vector3.Distance(palm, LeftButtons) > _buttons && Vector3.Distance(palm, RightButtons) > _buttons;

    // ---------- Messages ----------

    /// <param name="who">The player it is for. Everybody gets it.</param>
    /// <param name="number">Of the question. An answer to an old one means nothing.</param>
    public static void Pack(ushort who, int number, Course course, out Vector3 position, out Quaternion rotation)
    {
        position = new Vector3(who, number, course.Push);
        rotation = new Quaternion(course.Depth, course.Heading.x, course.Heading.y, course.Heading.z);
    }

    public static void Unpack(Vector3 position, Quaternion rotation, out int who, out int number, out Course course)
    {
        who = Mathf.RoundToInt(position.x);
        number = Mathf.RoundToInt(position.y);
        course = new Course { Push = Mathf.Clamp(position.z, -1f, 1f), Depth = rotation.x, Heading = new Vector3(rotation.y, rotation.z, rotation.w) };
    }
}

/// <summary>
/// Whether the pilot hands over the wheel: they had hold of it, were asked, and then took both hands well away from it.
/// Pilots also let go to press a button, so that doesn't count, nor does letting go for a moment, nor letting go in the
/// very moment the question comes. Somebody who steers with the stick has to get up. Pure code, for testing.
/// </summary>
internal sealed class WheelGiving
{
    public const float Understood = 1.2f; // Seconds after the question.
    public const float AwayFor = 0.8f;

    private bool _held;
    private float _since, _away;

    /// <param name="held">Whether a hand has the wheel now. Only then are they told that letting go hands it over.</param>
    public void Ask(bool held)
    {
        _held = held;
        _since = _away = 0f;
    }

    /// <summary>Once per frame. True when they let go of it for good.</summary>
    /// <param name="holds">A hand has the wheel.</param>
    /// <param name="away">Both hands are seen, away from everything at the helm, and nothing steers.</param>
    public bool Step(float seconds, bool holds, bool away)
    {
        _since += seconds;
        _away = _held && !holds && away ? _away + seconds : 0f;
        return _since >= Understood && _away >= AwayFor;
    }
}
