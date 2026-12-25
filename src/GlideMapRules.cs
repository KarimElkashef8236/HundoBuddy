using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The decisions and sums behind the Seaglide's map and its buttons.</summary>
internal static class GlideMapRules
{
    /// <summary>The game has its ground in cubes of 128 metres, each 32 units wide.</summary>
    public const float ChunkSize = 128f, MetresPerUnit = 4f;
    private const float GuessFor = 40f; // Metres.

    /// <summary>How far up and down there is something to see, as a part of the way to the rim.</summary>
    public const float UpDown = 0.8f;

    /// <summary>Where on the disc something ends up.</summary>
    public enum Spot { Inside, Rim }

    // ---------- Buttons ----------

    /// <summary>What the right trigger does while you hold a Seaglide.</summary>
    /// <param name="canTake">Whether you point at something you can take.</param>
    /// <param name="otherButton">The normal "take" button went down in the same moment, and has already done it.</param>
    /// <param name="answers">What you point at reacts to the trigger by itself: a button on a screen, or a cuddlefish.</param>
    public static TriggerDoes Trigger(bool canTake, bool otherButton, bool answers) =>
        answers ? TriggerDoes.Nothing : !canTake ? TriggerDoes.Torch : otherButton ? TriggerDoes.Nothing : TriggerDoes.Take;

    public enum TriggerDoes { Nothing, Torch, Take }

    /// <summary>Whether A was meant for the item you point at, and not for the map.</summary>
    /// <param name="justTaken">It can't be picked up any more, because this very press has put it in your bag.</param>
    public static bool IsForA(bool pickupable, bool justTaken) => pickupable || justTaken;

    /// <summary>Whether your map is open, as friends should see it.</summary>
    /// <param name="works">Whether this mod decides about the map. If not, the game does.</param>
    public static bool IsOpen(bool works, bool shown, bool gameMap) => works ? shown : gameMap;

    /// <summary>
    /// Whether the torch goes on when a Seaglide has power again. The game always lights it, also when it was off before.
    /// </summary>
    public static bool Relights(bool inYourHand, bool wasLit) => inYourHand && wasLit;

    /// <summary>
    /// Whether the map can be seen here. A wave over your head doesn't count as being out of the water.
    /// </summary>
    public static bool CanShow(bool energy, bool aboard, float secondsOutOfWater) =>
        energy && !aboard && secondsOutOfWater < 0.8f;

    // ---------- The ground ----------

    public static int ChunkAt(float metres) => Mathf.FloorToInt(metres / ChunkSize);

    /// <summary>Whether any of this piece of ground can be seen on the disc.</summary>
    /// <param name="middle">The middle of the map, in metres from where the ground's own measure starts.</param>
    /// <param name="sight">Metres to the rim. Up and down you see half as far, because the hologram fades out there, and a
    /// little further on the sides that are raised and lowered by the tilt of the disc.</param>
    public static bool InSight(Vector3 middle, Int3 chunk, float sight, float margin)
    {
        float x = Gap(middle.x, chunk.x), y = Gap(middle.y, chunk.y), z = Gap(middle.z, chunk.z);
        float reach = sight + margin;
        return x * x + z * z <= reach * reach && y <= sight * UpDown + margin;
    }

    /// <summary>How far a point is from a row of pieces along one direction. 0 inside it.</summary>
    public static float Gap(float at, int chunk)
    {
        float start = chunk * ChunkSize;
        return Mathf.Max(0f, start - at, at - start - ChunkSize);
    }

    /// <summary>Whether you are too far from where the sea floor was last found to go on saying how deep it is.</summary>
    /// <param name="since">The way from there to you. How far up or down doesn't count.</param>
    public static bool IsPastGuessing(Vector3 since) => since.x * since.x + since.z * since.z > GuessFor * GuessFor;

    /// <summary>How far the map's middle slides down, so that you still see the sea floor when you are high above it.</summary>
    /// <param name="below">Metres from you down to the ground.</param>
    public static float Slide(float below, float comfortable) => Mathf.Max(0f, below - comfortable);

    /// <summary>Finds the ground straight under a point in one piece of ground.</summary>
    /// <param name="corners">The piece's corners, in its own units.</param>
    /// <param name="at">The point, in the same units.</param>
    /// <param name="ground">The highest ground found below so far. Goes up when this piece has some that is higher.</param>
    /// <param name="roof">Becomes true when there is ground above the point, as in a cave.</param>
    public static void Under(List<Vector3> corners, List<ushort> triangles, Vector3 at, ref float ground, ref bool roof)
    {
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            Vector3 a = corners[triangles[i]], b = corners[triangles[i + 1]], c = corners[triangles[i + 2]];
            if ((a.x < at.x && b.x < at.x && c.x < at.x) || (a.x > at.x && b.x > at.x && c.x > at.x)
                || (a.z < at.z && b.z < at.z && c.z < at.z) || (a.z > at.z && b.z > at.z && c.z > at.z))
            {
                continue;
            }
            float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(area) < 1e-6f)
            {
                continue; // It stands upright.
            }
            float u = ((b.z - c.z) * (at.x - c.x) + (c.x - b.x) * (at.z - c.z)) / area;
            float v = ((c.z - a.z) * (at.x - c.x) + (a.x - c.x) * (at.z - c.z)) / area;
            if (u < 0f || v < 0f || u + v > 1f)
            {
                continue;
            }
            float height = u * a.y + v * b.y + (1f - u - v) * c.y;
            if (height > at.y)
            {
                roof = true;
            }
            else if (height > ground)
            {
                ground = height;
            }
        }
    }

    /// <summary>
    /// Picks the triangles that can be clearly seen. Only those may hide what is behind them: ground past the rim is
    /// invisible, and would otherwise cut holes into the rest.
    /// </summary>
    /// <param name="offset">From the middle of the map to where the piece starts, in metres.</param>
    /// <param name="up">Straight up in the world, as seen on the tilted disc.</param>
    /// <param name="sight">Metres from the middle up to which ground is clearly visible.</param>
    /// <param name="ceiling">Metres above the middle. Ground that reaches higher doesn't hide anything.</param>
    /// <param name="seen">Used while working. At least as long as there are corners.</param>
    /// <param name="kept">Where the result goes. At least as long as there are triangles.</param>
    /// <returns>How much of kept is filled.</returns>
    public static int KeepVisible(List<Vector3> corners, List<ushort> triangles, Vector3 offset, Vector3 up, float sight,
        float ceiling, bool[] seen, ushort[] kept)
    {
        float farthest = sight * sight, highest = sight * 0.5f;
        for (int i = 0; i < corners.Count; i++)
        {
            Vector3 corner = corners[i];
            float x = corner.x * MetresPerUnit + offset.x, y = corner.y * MetresPerUnit + offset.y;
            float z = corner.z * MetresPerUnit + offset.z;
            float height = x * up.x + y * up.y + z * up.z;
            seen[i] = y < ceiling && height < highest && height > -highest && x * x + y * y + z * z < farthest;
        }
        int count = 0;
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            ushort a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (seen[a] && seen[b] && seen[c])
            {
                kept[count++] = a;
                kept[count++] = b;
                kept[count++] = c;
            }
        }
        return count;
    }

    // ---------- What is on it ----------

    /// <summary>Where something goes on the disc. What is too far off goes to the rim, in its direction.</summary>
    /// <param name="away">From the middle of the map, in metres.</param>
    /// <param name="at">Where to draw it, also in metres of sea.</param>
    public static Spot Place(Vector3 away, float sight, out Vector3 at)
    {
        float flat = Mathf.Sqrt(away.x * away.x + away.z * away.z), clear = sight * 0.92f, highest = sight * 0.46f;
        if (flat <= clear)
        {
            // Nothing sticks out further than the ground does, however deep the water is.
            at = new Vector3(away.x, Mathf.Clamp(away.y, -highest, highest), away.z);
            return Spot.Inside;
        }
        float rim = sight * 1.05f / flat;
        at = new Vector3(away.x * rim, Mathf.Clamp(away.y * rim, -sight * 0.15f, sight * 0.15f), away.z * rim);
        return Spot.Rim;
    }

    /// <summary>A distance as you would say it, so that the text doesn't change all the time.</summary>
    public static int Rounded(float metres)
    {
        int step = metres < 100f ? 5 : metres < 1000f ? 10 : 100;
        return Mathf.RoundToInt(metres / step) * step;
    }

    /// <summary>A name that isn't too long for a small label.</summary>
    public static string Shortened(string name, int longest) =>
        name.Length <= longest ? name : name.Substring(0, longest - 2).TrimEnd() + "..";

    /// <summary>Who comes first when there isn't room for all. Lower is more important.</summary>
    public static float Order(GlideMapMarks.Kind kind, float metres) => (int)kind * 100000f + Mathf.Min(metres, 99999f);

    /// <summary>Whether two labels leave each other free.</summary>
    /// <param name="across">How far apart they are sideways, and up.</param>
    public static bool AreClear(float across, float up, float width, float height) =>
        Mathf.Abs(across) >= width || Mathf.Abs(up) >= height;

    // ---------- Motion ----------

    /// <summary>
    /// How much of the way to its place the stand goes now. Slowly for a tremble of the hand, quickly for a real movement.
    /// </summary>
    /// <param name="off">How far it is from its place, in metres.</param>
    /// <param name="fastFrom">From this far off it goes at full speed.</param>
    public static float Follow(float off, float slow, float fast, float fastFrom, float seconds) =>
        1f - Mathf.Exp(-Mathf.Lerp(slow, fast, off / fastFrom) * Mathf.Max(0f, seconds));

    // ---------- The gauge ----------

    /// <summary>How many of the lamps are lit. The last one stays on until the battery is really empty.</summary>
    public static int Lamps(float charge, int all) => charge <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(charge * all - 0.001f), 1, all);
}

/// <summary>Tells a short press of the map button from holding it. A press that meant something else is left alone.</summary>
internal sealed class GlideButton
{
    public enum Step { None, Short, Long }

    public const float HoldFor = 0.45f, NextAfter = 0.8f;

    private bool _down, _counts, _wasLong;
    private float _nextLong;

    /// <param name="mayStart">Whether a press that starts now is meant for the map, and not for something you point at.</param>
    /// <param name="mayGoOn">False when something else has come in between, such as the PDA.</param>
    public Step Update(float now, bool held, bool mayStart, bool mayGoOn)
    {
        if (!held)
        {
            bool isShort = _down && _counts && !_wasLong && mayGoOn;
            _down = false;
            return isShort ? Step.Short : Step.None;
        }
        if (!_down)
        {
            _down = true;
            _counts = mayStart;
            _wasLong = false;
            _nextLong = now + HoldFor;
            return Step.None;
        }
        _counts &= mayGoOn;
        if (!_counts || now < _nextLong)
        {
            return Step.None;
        }
        _wasLong = true;
        _nextLong = now + NextAfter;
        return Step.Long;
    }

    /// <summary>
    /// Something else is in your hand now. A press that is still going on doesn't count, until the button is let go.
    /// </summary>
    public void Forget()
    {
        _down = true;
        _counts = false;
    }
}

/// <summary>Whether the Seaglide is held up in front of your face. Takes a moment, so a passing hand doesn't count.</summary>
internal sealed class GlideRaise
{
    // Up when nearer than this and this close to the middle of your view, down again when further or more to the side.
    private static float _near = 0.46f, _far = 0.52f, _middle = 41f, _side = 48f;
    private static float _settle = 0.2f;

    private float _changing = -1f;

    public bool Raised { get; private set; }

    /// <param name="away">Metres between the Seaglide and your eyes.</param>
    /// <param name="angle">Degrees between it and the middle of your view.</param>
    public bool Update(float now, float away, float angle)
    {
        bool wants = Raised ? away < _far && angle < _side : away < _near && angle < _middle;
        if (wants == Raised)
        {
            _changing = -1f;
            return Raised;
        }
        if (_changing < 0f)
        {
            _changing = now;
        }
        if (now - _changing >= _settle)
        {
            Raised = wants;
            _changing = -1f;
        }
        return Raised;
    }

    public void Lower()
    {
        Raised = false;
        _changing = -1f;
    }
}
