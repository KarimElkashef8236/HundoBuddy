using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What you hear and feel at a table. Every game plays its own, and Nitrox doesn't pass these sounds on.</summary>
internal static class BoardFeel
{
    private const string ClickPath = "event:/sub/cyclops/interface_select", PopPath = "event:/sub/cyclops/interface_popup";
    private const string WonPath = "event:/env/keypad_correct", LostPath = "event:/env/keypad_wrong";
    private const float HeardWithin = 6f;

    private static FMODAsset _click, _pop, _won, _lost;

    /// <summary>Your own finger or trigger. Below 0 on a monitor.</summary>
    public static void Pressed(int hand)
    {
        if (hand >= 0)
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.05f, 120f, 0.6f);
        }
    }

    public static void Refused(int hand) => Haptics.Buzz((Haptics.Hand)hand, 0.02f, 40f, 0.15f);

    public static void Opened(int hand, Vector3 place)
    {
        if (hand >= 0)
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.2f, 90f, 0.8f);
        }
        Play(ref _pop, PopPath, place);
    }

    public static void Click(BoardTable table) => Play(ref _click, ClickPath, table.Table.transform.TransformPoint(table.Surface.Middle));

    /// <summary>A newer version of a game that is on show.</summary>
    /// <param name="mine">Your side, or -1 when you only watch.</param>
    /// <param name="byMe">Whether it was your own move.</param>
    /// <param name="lands">Whether the piece itself will be heard when it lands.</param>
    public static void Changed(Vector3 place, BoardState before, BoardState after, int mine, bool byMe, bool lands)
    {
        int winner = BoardPlay.Winner(after);
        bool plays = mine != BoardPlay.Nobody;
        if (winner != BoardPlay.Nobody && (BoardPlay.Winner(before) == BoardPlay.Nobody || after.Game == BoardGame.Signs))
        {
            bool good = winner == mine || (!plays && winner != BoardPlay.Draw);
            Play(ref good ? ref _won : ref _lost, good ? WonPath : LostPath, place);
            if (winner == mine)
            {
                Cheer();
            }
            else if (plays)
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.35f, 30f, 0.5f);
            }
            return;
        }
        bool round = after.Game == BoardGame.Signs && after.FirstSign != HandSign.None;
        if (Stones.Count(after.AllStones) > Stones.Count(before.AllStones) || round)
        {
            if (!lands)
            {
                Play(ref _click, ClickPath, place);
            }
            if (!byMe && plays)
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.06f, 70f, 0.4f); // It is your turn again.
            }
        }
    }

    /// <summary>A real piece comes down: with a click in its place, softer in its tray.</summary>
    /// <param name="table">What it moves along with.</param>
    public static void Lands(Transform table, Vector3 place, bool inGame)
    {
        if (!SoundStock.IsReady)
        {
            if (inGame)
            {
                Play(ref _click, ClickPath, place);
            }
        }
        else if (IsHeard(place))
        {
            SoundStock.Play(inGame ? SoundStock.Button : SoundStock.Knob, place, inGame ? 1.5f : 0.8f, table);
        }
    }

    /// <summary>The slide under the frame.</summary>
    public static void SlideOpens(Transform table)
    {
        if (IsHeard(table.position))
        {
            SoundStock.Play(SoundStock.SwitchOn, table.position, 1.2f, table);
        }
    }

    public static void Cheer()
    {
        for (int i = 0; i < 3; i++)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.08f, 140f, 0.7f, i * 0.14f);
        }
    }

    public static void Won(Vector3 place) => Play(ref _won, WonPath, place);

    public static void Lost(Vector3 place) => Play(ref _lost, LostPath, place);

    public static void Pop(Vector3 place) => Play(ref _pop, PopPath, place);

    private static bool IsHeard(Vector3 place) =>
        MainCamera.camera && (MainCamera.camera.transform.position - place).sqrMagnitude < HeardWithin * HeardWithin;

    private static void Play(ref FMODAsset sound, string path, Vector3 place)
    {
        if (!IsHeard(place))
        {
            return;
        }
        if (!sound)
        {
            sound = ScriptableObject.CreateInstance<FMODAsset>();
            sound.path = path;
        }
        FMODUWE.PlayOneShot(sound, place);
    }
}
