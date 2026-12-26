namespace HundoBuddy.Tennis;

/// <summary>Where everything is on a board, in millimetres from its middle. Plain numbers, so they can be tested and drawn.</summary>
internal static class TennisBoardLayout
{
    /// <summary>One text or picture: its middle, its size, and how big its letters are at most.</summary>
    internal readonly struct Spot
    {
        public readonly float X, Y, Width, Height, Letters;

        public Spot(float x, float y, float width, float height, float letters = 0f)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Letters = letters;
        }
    }

    internal const float Width = 1300f, Height = 500f, Line = 4f;

    // The left one of a pair. The right one is its mirror image. Capitals are about 0.7 of a letter's size: 0.22 m high.
    internal static readonly Spot Name = new(-365f, 197f, 430f, 90f, 80f);
    internal static readonly Spot Points = new(-365f, 26f, 480f, 250f, 305f);
    internal static readonly Spot Serve = new(-615f, 197f, 36f, 36f);

    internal static readonly Spot Games = new(0f, 60f, 230f, 100f, 92f);
    internal static readonly Spot GamesWord = new(0f, 128f, 230f, 44f, 38f);
    internal static readonly Spot Count = new(0f, 40f, 700f, 260f, 305f);
    internal static readonly Spot Main = new(0f, -146f, 1230f, 100f, 92f);
    internal static readonly Spot Small = new(0f, -217f, 1230f, 50f, 46f);

    /// <summary>The red band of an alarm, over both lines.</summary>
    internal static readonly Spot Alarm = new(0f, -175f, 1292f, 142f, 92f);
}
