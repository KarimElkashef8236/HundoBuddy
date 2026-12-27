using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>The games of the hall. The numbers are sent and never change.</summary>
internal enum HallKind : byte { None = 0, Tennis = 1, Pool = 2 }

/// <summary>What the hub gives to a guest, once for each picture, just before it is drawn and after the rig stands.</summary>
internal struct HallFrame
{
    /// <summary>The clock of the hub, and the moment in which this picture will be seen.</summary>
    public double Now, Shown;
    public float Seconds;
    /// <summary>Pictures a second, evened out.</summary>
    public int Rate;
    /// <summary>The first picture, a gap, or you were put somewhere else: no way leads here from the last one.</summary>
    public bool IsNewPath;
    /// <summary>The controllers belong to the hall and not to the game.</summary>
    public bool IsLocked;
}

/// <summary>
/// A game that has the hall as a guest. The table tennis isn't one: it is at home there, and all of its own ways stay as
/// they are. While there is no guest, not a single line of its code runs differently.
/// </summary>
internal interface IHallGuest
{
    /// <summary>One picture: read the hands, go on with the game, draw. Whatever it throws is caught and counted.</summary>
    void Frame(in HallFrame frame);

    /// <summary>What presses the panel, in the axes of <see cref="IStandPlan.Root"/>, and whether that hand may press now.</summary>
    Vector3 PressPoint { get; }

    /// <summary>The trigger of the hand that presses is held. For "Stand here".</summary>
    bool IsTriggerHeld { get; }

    /// <summary>A hand holds the trigger so tight that it presses Y or B as well: they count for nothing then.</summary>
    bool IsGripTight { get; }

    /// <summary>It has failed too often, or the hub has. Put everything away; you have left the table already.</summary>
    void Broken();
}

/// <summary>
/// Where one may stand for a game, in the axes of the ship: x to starboard, y up, z to the bow, metres. The plan of the
/// tennis is what StandSums says; a guest brings its own.
/// </summary>
internal interface IStandPlan
{
    /// <summary>What everything of the game is measured from. A child of the ship.</summary>
    Transform Root { get; }

    /// <summary>Where the head is put at first, and which way ahead is, in degrees round the upright.</summary>
    Vector2 Spot { get; }

    float Yaw { get; }

    /// <summary>How far the setting for the height may go. The tennis has -0.2 and 0.2.</summary>
    float LowestHeight { get; }

    float HighestHeight { get; }

    /// <summary>How far a step of the stick really goes from here. Never into the table, but whoever is there already can leave.</summary>
    Vector2 Step(Vector2 head, Vector2 step);

    /// <summary>
    /// Where your walking copy stands while your head is there. The server keeps this place, so it always has to be free
    /// floor of the ship, however large the hall is.
    /// </summary>
    Vector3 OnFloor(Vector2 head);

    /// <summary>The place to send, so that the avatar's eyes are where yours are.</summary>
    /// <param name="head">In the ship, with its height.</param>
    /// <param name="facing">Which way your body looks, in degrees.</param>
    Vector3 ToSend(Vector3 head, float facing);
}
