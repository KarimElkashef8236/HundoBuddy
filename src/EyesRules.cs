using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>Why there is a picture of what a friend sees, or why not.</summary>
internal enum FriendSignal { Good, Far, Aboard, Menu, Refused }

/// <summary>The sums behind the screen that shows what a friend sees. Pure code, for testing.</summary>
internal static class EyesRules
{
    // ---------- Messages ----------

    public const byte Ask = 0;
    /// <summary>Seconds after which an answer is too old to go by.</summary>
    public const float TrustFor = 2.5f;
    private const byte Answer = 1, Light = 2, Menu = 4, Refuses = 8;
    private const float MessageGap = 0.1f, StillThere = 1f, LeastTurn = 0.7f;

    public static byte Pack(bool mayWatch, bool light, bool menu) =>
        (byte)(Answer | (mayWatch ? 0 : Refuses) | (light && mayWatch ? Light : 0) | (menu && mayWatch ? Menu : 0));

    public static bool IsAnswer(byte says) => (says & Answer) != 0;

    public static bool HasLight(byte says) => (says & Light) != 0;

    public static bool InMenu(byte says) => (says & Menu) != 0;

    public static bool IsRefused(byte says) => (says & Refuses) != 0;

    /// <summary>At once when something changed, ten times a second while the head turns, and once a second anyway.</summary>
    public static bool IsDue(byte sent, byte state, float turned, float since) =>
        sent != state || since >= StillThere || (since >= MessageGap && turned >= LeastTurn);

    // ---------- The way the picture looks ----------

    private const float Steepest = 80f;

    /// <summary>
    /// Which way a head looks, as turning and tilting only. Heads also lean to the side, and a horizon that sways while
    /// yours doesn't is what makes people sick.
    /// </summary>
    /// <param name="yaw">In degrees. It stays as it was when the head looks straight up or down.</param>
    public static void Level(Quaternion head, ref float yaw, out float down)
    {
        Vector3 ahead = head * Vector3.forward;
        float flat = Mathf.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
        if (flat > 0.12f)
        {
            yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
        }
        down = Mathf.Clamp(-Mathf.Atan2(ahead.y, flat) * Mathf.Rad2Deg, -Steepest, Steepest);
    }

    /// <summary>How much of the way to go now, to have most of it done after some seconds.</summary>
    public static float Share(float frame, float seconds) => 1f - Mathf.Exp(-frame / seconds);

    // ---------- How far ----------

    // Within the first the game shows the sea with its plants. Beyond the second only bare ground is left.
    private const float NearAgain = 95f, TooFar = 110f;

    /// <summary>Whether a friend is too far from you to see what they see. Not back and forth at the edge.</summary>
    public static bool IsFar(bool was, float distance) => distance > (was ? NearAgain : TooFar);

    // ---------- The screen ----------

    // In the screen's own units, from the middle of the title.
    public const float Width = 480f, Title = 46f, Picture = 270f;

    public enum Part { Nothing, Title, Picture }

    /// <summary>Where a pointer meets the screen, both in the screen's own axes. False when it points away from it.</summary>
    public static bool Hits(Vector3 from, Vector3 direction, out Vector2 at)
    {
        at = Vector2.zero;
        // The screen is read from the side its z points away from.
        if (from.z >= 0f || direction.z <= 0.0001f)
        {
            return false;
        }
        Vector3 hit = from + direction * (-from.z / direction.z);
        at = new Vector2(hit.x, hit.y);
        return true;
    }

    public static Part PartAt(Vector2 at, bool open)
    {
        if (Mathf.Abs(at.x) > Width / 2f || at.y < -Title / 2f)
        {
            return Part.Nothing;
        }
        return at.y <= Title / 2f ? Part.Title : open && at.y <= Title / 2f + Picture ? Part.Picture : Part.Nothing;
    }

    /// <summary>The same place in the picture, from 0 at the lower left to 1.</summary>
    public static Vector2 InPicture(Vector2 at) => new(at.x / Width + 0.5f, (at.y - Title / 2f) / Picture);

    /// <summary>Who is on when the title is pressed: the first one, then the next, and after the last one nobody.</summary>
    public static ushort? Next(List<ushort> friends, ushort? now)
    {
        int at = now.HasValue ? friends.IndexOf(now.Value) + 1 : 0;
        return (now.HasValue && at == 0) || at >= friends.Count ? null : friends[at];
    }

    /// <summary>Whole metres, but the same as before until it is really another one.</summary>
    public static int Metres(int shown, float depth) => Mathf.Abs(depth - shown) < 0.8f ? shown : Mathf.RoundToInt(depth);

    /// <param name="air">In seconds, or 0 when it isn't known or doesn't matter.</param>
    public static string Numbers(int depth, int air) =>
        depth <= 0 ? "" : air <= 0 ? $"{depth} m" : $"{depth} m   air {air} s";

    public static string Reason(FriendSignal signal) => signal switch
    {
        FriendSignal.Far => "too far away",
        FriendSignal.Aboard => "indoors",
        FriendSignal.Menu => "in the menu",
        FriendSignal.Refused => "switched off by your friend",
        _ => "",
    };
}
