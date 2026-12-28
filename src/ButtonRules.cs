using UnityEngine;

namespace HundoBuddy;

/// <summary>What a press of A is for. Settled when it goes down, and it stays that until it is let go.</summary>
internal enum PressOfA
{
    /// <summary>Whatever the game makes of it: in a menu, at a helm, or with no tool in your hand.</summary>
    Anything,
    /// <summary>To take, open or press what you point at. The tool in your hand hears nothing of it.</summary>
    Use,
    /// <summary>For the second function of the tool in your hand. What you point at hears nothing of it.</summary>
    Tool,
}

/// <summary>What gets a press when the laser is on a screen that isn't a menu.</summary>
internal enum PressOnScreen
{
    /// <summary>There is no such screen.</summary>
    None,
    /// <summary>What is there belongs to the screen, so both hear of it.</summary>
    Both,
    /// <summary>The screen is in front.</summary>
    Screen,
    /// <summary>Something else is in front of the screen.</summary>
    Thing,
}

/// <summary>The sums of ButtonReferee, without the game.</summary>
internal static class ButtonRules
{
    // The right stick. Pushed up or down it swims you up or down, pushed to the side it turns you, and in between both.
    private const float Rest = 0.3f, Full = 0.9f; // Less than this is a thumb that lies on it, and from there on it is all the way.
    private const float Lean = 0.7f; // A thumb never moves straight. This much of the other direction doesn't count: 35 degrees.

    /// <summary>What the right stick asks for while you swim: 1 is up, -1 is down.</summary>
    public static float Rise(Vector2 stick)
    {
        float push = Mathf.Abs(stick.y);
        if (push <= Rest || push < Lean * Mathf.Abs(stick.x))
        {
            return 0f;
        }
        return Mathf.Clamp01((push - Rest) / (Full - Rest)) * Mathf.Sign(stick.y);
    }

    /// <summary>Whether the right stick may turn you as well. Not when you push it up or down.</summary>
    public static bool Turns(Vector2 stick) => Mathf.Abs(stick.x) >= Lean * Mathf.Abs(stick.y);

    /// <summary>
    /// The laser is on a screen with buttons of its own, such as the one for the storage of a docked vehicle, and maybe on
    /// something else of the game as well. The game finds the two separately, and a screen also through a wall. So one
    /// press opened both a locker and what the screen behind it shows.
    /// </summary>
    /// <param name="screen">Metres to the screen. 0: there is none, or it is a menu that has to be opened.</param>
    /// <param name="thing">Metres to whatever is there of the ship. 0: nothing.</param>
    public static PressOnScreen OnScreen(float screen, float thing) =>
        screen <= 0f ? PressOnScreen.None
        : thing <= 0f || thing > screen + SamePlace ? PressOnScreen.Screen
        : thing < screen - SamePlace ? PressOnScreen.Thing : PressOnScreen.Both;

    private const float SamePlace = 0.5f; // Metres. A screen's own case is a little before it or behind it.

    /// <param name="free">You walk or swim, with no menu and no PDA.</param>
    /// <param name="tool">There is a tool in your hand.</param>
    /// <param name="points">You point at something that A can take, open or press.</param>
    /// <param name="cannonHolds">The tool is a propulsion cannon that has caught something. A lets go of it.</param>
    public static PressOfA ForA(bool free, bool tool, bool points, bool cannonHolds) =>
        !free || !tool ? PressOfA.Anything : points && !cannonHolds ? PressOfA.Use : PressOfA.Tool;
}
