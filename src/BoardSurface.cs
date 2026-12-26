using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The top of a table you can build aboard, in the table's own axes. Measured on the game's models.
///
/// Of everything that may stand in a Cyclops, these three have a flat top at a good height with room for hands around
/// it. The consoles that belong to the ship are sloped, narrow, or stand against a wall with buttons on them.
/// </summary>
internal sealed class BoardSurface
{
    private static readonly BoardSurface Bar = new(new Vector3(0f, 0.988f, 0f), 0.66f, 0.66f, true, 0.47f);
    private static readonly BoardSurface Desk = new(new Vector3(0.165f, 0.89f, 0f), 1.2f, 0.4f, false, 0.285f);
    private static readonly BoardSurface Counter = new(new Vector3(0f, 1.06f, 0.41f), 1.1f, 0.39f, false, 0.28f);

    private readonly float _halfWidth, _halfDepth;
    private readonly bool _round;

    /// <summary>The middle of the top.</summary>
    public readonly Vector3 Middle;
    /// <summary>From the middle to the panel in front of you.</summary>
    public readonly float PanelAt;
    /// <summary>Degrees between two places where somebody can sit.</summary>
    public float Step => _round ? 45f : 180f;

    private BoardSurface(Vector3 middle, float halfWidth, float halfDepth, bool round, float panelAt)
    {
        Middle = middle;
        _halfWidth = halfWidth;
        _halfDepth = halfDepth;
        _round = round;
        PanelAt = panelAt;
    }

    /// <summary>Null when it isn't a table.</summary>
    public static BoardSurface Of(TechType type) => type switch
    {
        TechType.BarTable => Bar,
        TechType.StarshipDesk => Desk,
        TechType.LabCounter => Counter,
        _ => null,
    };

    /// <summary>Whether something is on the top or just above it.</summary>
    /// <param name="at">In the table's axes.</param>
    public bool IsOn(Vector3 at, float below, float above)
    {
        Vector3 off = at - Middle;
        bool over = _round ? off.x * off.x + off.z * off.z <= _halfWidth * _halfWidth : Mathf.Abs(off.x) <= _halfWidth && Mathf.Abs(off.z) <= _halfDepth;
        return over && off.y >= -below && off.y <= above;
    }

    /// <summary>Whether somebody who looks along this line, in the table's axes, looks down at the top.</summary>
    public bool IsUnder(Vector3 eyes, Vector3 way) =>
        way.y < -0.05f && eyes.y > Middle.y && IsOn(eyes + way * ((Middle.y - eyes.y) / way.y), 0.01f, 0.01f);

    /// <summary>Which way a board is put down so that it looks at whoever opens it, in eighths of a full turn.</summary>
    public byte Turned(Vector3 eyes)
    {
        Vector3 off = eyes - Middle;
        return (byte)BoardLayout.Facing(Mathf.Atan2(-off.x, -off.z) * Mathf.Rad2Deg, -1, Step);
    }
}
