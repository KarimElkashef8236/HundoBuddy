using System;
using UnityEngine;

namespace HundoBuddy;

internal enum RadioWindow
{
    Dark,
    /// <summary>What plays, how far it is and the needle, without the list.</summary>
    Reads,
    /// <summary>All of it, and everything can be pressed.</summary>
    Works,
}

/// <summary>
/// The front of the ship's radio: where its keys, its knobs and its window are, and how a hand turns a knob. The model
/// (art/models/radio.py) has the same numbers. In millimetres from the middle, x to the right and y up for whoever reads
/// it. Pure code, for testing.
/// </summary>
internal static class RadioFace
{
    internal const int Rows = 4;
    internal const float Width = 372f, Height = 290f;

    /// <summary>
    /// The plane with the words, which a fingertip goes through to press: this far before the middle that the set turns
    /// around, in metres. The keys stand out of it a little, so they are pushed in by then.
    /// </summary>
    internal const float Front = 0.040f;
    internal const float KeyStandsOut = 0.004f, KeyTravel = 0.0045f; // Metres.

    private const float Unit = 0.001f / HelmPadLayout.UnitSize;      // Of a finger panel, in a millimetre.

    // The window with the words.
    internal const float WindowLeft = -116f, WindowRight = 100f, WindowBottom = -46f, WindowTop = 126f;
    private const float ScaleEnds = 9f; // The printed scale begins and ends this far from the edges of the window.

    internal static readonly float[] RowY = { 58.5f, 29f, -0.5f, -30f };
    internal const float RowKeyX = -149f, KeysY = -94f, KeysApart = 62f, KnobsX = 138f, KnobsY = -94f;

    /// <summary>
    /// The page with a question, over the window and the keys beside it, and so far before the plane with the words that
    /// nothing of the set sticks through it. Metres.
    /// </summary>
    internal static readonly HelmPadLayout.Spot Page = Spot(0f, 43f, 356f, 190f), Heading = Spot(0f, 121f, 336f, 24f), Details = Spot(0f, 66f, 336f, 82f);
    internal static readonly HelmPadLayout.Spot[] Answers = { Spot(-87f, -13f, 166f, 64f), Spot(87f, -13f, 166f, 64f) };
    internal const float PageStandsOut = 0.008f;

    /// <summary>From the plane with the words to the flat end of a knob, in metres.</summary>
    internal const float KnobStandsOut = 0.0218f;

    internal static HelmPadLayout.Spot Spot(float x, float y, float width, float height) =>
        new(x * Unit, y * Unit, width * Unit, height * Unit);

    /// <summary>What the window does for you. A radio that plays shows what, also to somebody who is too far off to press a key.</summary>
    internal static RadioWindow WindowOf(bool isNear, bool plays) => isNear ? RadioWindow.Works : plays ? RadioWindow.Reads : RadioWindow.Dark;

    /// <summary>A row of the list, from its key to the end of its line in the window. Both can be pressed.</summary>
    internal static HelmPadLayout.Spot Row(int row) => Spot((WindowRight - 172f) * 0.5f, RowY[row], WindowRight + 172f, 28f);

    /// <summary>The middle of a knob's flat end, in the axes of the set, in metres. 0 is the volume, 1 the tuning.</summary>
    internal static Vector3 Knob(int which) => new((which == 0 ? -KnobsX : KnobsX) * 0.001f, KnobsY * 0.001f, -Front - KnobStandsOut);

    // ---------- The large keys ----------

    internal const int BoardKeys = 6;
    private const float BoardHigh = 60f, BoardWide = 118f, BoardApart = 9f, BoardTop = -188f; // The last is the middle of the upper row.

    /// <summary>The lower edge of the large keys.</summary>
    internal const float BoardLow = BoardTop - BoardHigh * 1.5f - BoardApart;

    /// <summary>
    /// One of the large keys that hang below a set in the games room: three beside each other, two rows. They are in the
    /// plane with the words, so a finger that slips off one goes through nothing else.
    /// </summary>
    internal static HelmPadLayout.Spot BoardKey(int key) =>
        Spot((key % 3 - 1) * (BoardWide + BoardApart), BoardTop - key / 3 * (BoardHigh + BoardApart), BoardWide, BoardHigh);

    /// <summary>What lies behind all of them.</summary>
    internal static readonly HelmPadLayout.Spot Board =
        Spot(0f, (BoardTop + BoardHigh * 0.5f + BoardLow) * 0.5f, Width + 8f, BoardTop + BoardHigh * 0.5f - BoardLow + 8f);

    // ---------- Turning towards whoever reads it ----------

    // Degrees that the yoke lets it lean: negative when you look up at it.
    private static float _leastLean = -25f, _mostLean = 60f;

    /// <summary>How far it is turned and leans when it is looked at from there. False from right above or below.</summary>
    internal static bool Aim(Vector3 fromEyes, out float turn, out float lean)
    {
        float flat = Mathf.Sqrt(fromEyes.x * fromEyes.x + fromEyes.z * fromEyes.z);
        turn = lean = 0f;
        if (flat < 0.1f)
        {
            return false;
        }
        turn = (float)(Math.Atan2(fromEyes.x, fromEyes.z) * 180.0 / Math.PI);
        lean = Mathf.Clamp((float)(Math.Atan2(-fromEyes.y, flat) * 180.0 / Math.PI), _leastLean, _mostLean);
        return true;
    }

    // ---------- The keys ----------

    /// <summary>How far a key is in while a fingertip is this far through the plane with the words, in metres.</summary>
    internal static float KeyIn(float through) =>
        through < -KeyStandsOut || through > 0.06f ? 0f : Mathf.Min(through + KeyStandsOut, KeyTravel);

    // ---------- The scale ----------

    /// <summary>Where the needle is for one of so many pieces.</summary>
    internal static float NeedleX(int at, int count) =>
        WindowLeft + ScaleEnds + (WindowRight - WindowLeft - 2f * ScaleEnds) * (count > 1 ? at / (count - 1f) : 0f);

    /// <summary>So many pieces further, round and round. From below 0, which is none of them, to the first or the last.</summary>
    internal static int Further(int at, int by, int count) =>
        count <= 0 ? -1 : (((at < 0 && by > 0 ? -1 : at < 0 ? 0 : at) + by) % count + count) % count;

    /// <summary>
    /// What the key for the source goes on to: each source, then the game's pieces, then your own files. In the one that
    /// plays it stops at what plays there, so whoever goes all the way round changes nothing.
    /// </summary>
    /// <param name="at">Where the needle is in the whole list, or -1.</param>
    /// <param name="playing">What plays, or -1.</param>
    internal static int NextSource(int at, int playing, int sources, int pieces, int files)
    {
        int KindOf(int one) => one < 0 ? -1 : one < sources ? one : one < sources + pieces ? sources : sources + 1;
        int kinds = sources + (files > 0 ? 2 : 1), kind = (KindOf(at) + 1) % kinds;
        return KindOf(playing) == kind ? playing : kind <= sources ? kind : sources + pieces;
    }

    // ---------- A source's own list ----------

    /// <summary>What LineAt gives for the line that leads back to everything else on the dial.</summary>
    internal const int WayBack = -1;

    /// <summary>How many pages a source's own list has. Its first one ends with the way back, or only More would find it.</summary>
    internal static int Pages(int lines) => lines > 0 ? lines / Rows + 1 : 0;

    /// <summary>Which of the source's lines is in this row, or WayBack. One beyond the last is an empty row.</summary>
    internal static int LineAt(int page, int row, int lines)
    {
        int at = page * Rows + row, back = Math.Min(lines, Rows - 1);
        return at == back ? WayBack : at < back ? at : at - 1;
    }

    // ---------- Turning a knob ----------

    internal const float VolumeTurn = 270f; // Degrees from silent to full.
    internal static float VolumeNotch = VolumeTurn / 10f, TuneNotch = 24f;
    private static float _sticks = 3f, _give = 0.6f;
    private static float _jump = 60f;       // More than this in one frame isn't a hand that turns.

    // In the axes of the right hand's bone: x to the fingers, y out of the palm, z to the little finger. All three are the
    // other way round in the left one. The way it points when it reaches for something in front of it is between the
    // fingers and the palm, as some reach with the one and some with the other.
    private static readonly Vector3 Reaches = new Vector3(0.74f, 0.66f, -0.09f) / 0.9956f, InFingertips = new(0.17f, 0.04f, -0.02f);
    private static float _faces = 0.35f;    // The cosine of how far off that may point.

    /// <summary>How far a hand is from holding this knob, in metres. All of it in the axes of the set.</summary>
    /// <param name="isHeld">The hand has it already, so it doesn't matter where it points.</param>
    internal static float Miss(bool isLeft, Vector3 wrist, Quaternion turn, Vector3 knob, bool isHeld)
    {
        float side = isLeft ? -1f : 1f;
        if (!isHeld && (turn * (Reaches * side)).z < _faces)
        {
            return float.MaxValue;
        }
        Vector3 inPalm = wrist + turn * (HandBar.KnobInHand * side) - knob, inTips = wrist + turn * (InFingertips * side) - knob;
        return Mathf.Sqrt(Mathf.Min(Vector3.Dot(inPalm, inPalm), Vector3.Dot(inTips, inTips)));
    }

    /// <summary>
    /// Whether the fingers of this hand are before a key or a row. Then it is there to press that, also when it closes its
    /// grip meanwhile, as many do to stretch a finger. All of it as for Miss.
    /// </summary>
    /// <param name="size">Of the set. The hand is as large as it is.</param>
    internal static bool IsBeforeKey(bool isLeft, Vector3 wrist, Quaternion turn, float size)
    {
        Vector3 tips = (wrist + turn * (InFingertips * (isLeft ? -1f : 1f))) / size;
        float x = tips.x * 1000f * Unit, y = tips.y * 1000f * Unit;
        bool isBefore = Spot(0f, KeysY, 2f * KeysApart + 60f, 50f).Contains(x, y);
        for (int i = 0; i < Rows; i++)
        {
            isBefore |= Row(i).Contains(x, y);
        }
        return isBefore;
    }

    /// <summary>How far a hand has turned about the knob, in degrees, clockwise for whoever reads the set.</summary>
    internal static float Turned(Quaternion from, Quaternion to)
    {
        Quaternion by = to * new Quaternion(-from.x, -from.y, -from.z, from.w);
        double degrees = -Math.Atan2(by.z, by.w) * 360.0 / Math.PI;
        degrees -= Math.Round(degrees / 360.0) * 360.0;
        return Math.Abs(degrees) > _jump ? 0f : (float)degrees;
    }

    /// <summary>Which notch a knob is in. It stays where it was until it is clearly nearer to the next one.</summary>
    internal static int Notch(float angle, float apart, int now) =>
        Mathf.Abs(angle - now * apart) <= apart * 0.5f + _sticks ? now : (int)Math.Round(angle / apart);

    /// <summary>Where the knob is drawn: it gives a little between two notches, and then clicks into the next.</summary>
    internal static float Drawn(float angle, float apart, int notch) => notch * apart + (angle - notch * apart) * _give;
}
