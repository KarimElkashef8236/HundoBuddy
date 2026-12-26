using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The moons' arithmetic.</summary>
internal static class NightSkyTests
{
    public static void Run()
    {
        float game = MoonShape.Across(3500f, 10000f);
        Check("sky: the game's moon is 41 degrees wide", Mathf.Abs(game - 41f) < 0.05f, game.ToString());
        Check("sky: at the game's own size its radius stays as it is", Mathf.Abs(MoonShape.Radius(game, 10000f) - 3500f) < 0.5f);
        Check("sky: 18 degrees is less than half as wide", Mathf.Abs(MoonShape.Radius(18f, 10000f) - 1564f) < 1f, MoonShape.Radius(18f, 10000f).ToString());
        foreach (float across in new[] { MoonShape.Least, 14f, 24f, 40f })
        {
            Check($"sky: {across} degrees there and back", Mathf.Abs(MoonShape.Across(MoonShape.Radius(across, 10000f), 10000f) - across) < 0.01f);
        }

        float small = MoonShape.SmallAcross(0.2f);
        Check("sky: the small moon is 11.5 degrees wide", Mathf.Abs(small - 11.48f) < 0.02f, small.ToString());
        Check("sky: and there and back", Mathf.Abs(MoonShape.SmallSize(small) - 0.2f) < 1e-5f && MoonShape.SmallSize(5f) < 0.09f);

        Check("sky: the glow of a moon as large as the game's fades as the game's does", Mathf.Abs(MoonShape.Tighter(game, game) - 1f) < 1e-4f);
        Check("sky: around a smaller moon it fades faster", Mathf.Abs(MoonShape.Tighter(game, 18f) - 5.14f) < 0.05f, MoonShape.Tighter(game, 18f).ToString());
        // At its edge the glow is as strong as it would be at the edge of the large one.
        float edge = 1f - Mathf.Cos(9f * Mathf.Deg2Rad), wide = 1f - Mathf.Cos(game * 0.5f * Mathf.Deg2Rad);
        Check("sky: so that it is as bright at the edge", Mathf.Abs(edge * MoonShape.Tighter(game, 18f) - wide) < 1e-4f);

        Vector4 day = MoonShape.Glow(new Color(1f, 0.5f, 0.2f, 0.5f), 0f, 400f), night = MoonShape.Glow(new Color(1f, 0.5f, 0.2f, 0.5f), 0.3f, 400f);
        Check("sky: no glow by day", day.x == 0f && day.y == 0f && day.z == 0f && day.w == 800f);
        Check("sky: its own colour at night", Mathf.Abs(night.x - 0.3f) < 1e-6f && Mathf.Abs(night.y - 0.15f) < 1e-6f && Mathf.Abs(night.z - 0.06f) < 1e-6f);
        Check("sky: no division by zero", !float.IsInfinity(MoonShape.Glow(new Color(1f, 1f, 1f, 0f), 1f, 400f).w) && !float.IsInfinity(MoonShape.Tighter(game, 0f)));

        var white = new Color32(255, 255, 255, 255);
        foreach (int size in new[] { 8, 4, 2, 1 })
        {
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = white;
            }
            MoonShape.ClearEdge(pixels, size);
            int left = 0;
            foreach (Color32 pixel in pixels)
            {
                left += pixel.a > 0 ? 1 : 0;
            }
            int inside = Mathf.Max(0, size - 2);
            Check($"sky: the edge of a picture of {size} is empty", left == inside * inside, left.ToString());
        }
    }
}
