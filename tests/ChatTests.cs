using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class ChatTests
{
    public static void Run()
    {
        Check("chat: a short line is shown whole", Same(ChatText.Pieces("Sam", "hello <3"), "Sam: hello <3"));
        Check("chat: line breaks and stray characters become spaces", ChatText.Clean(" one\ntwo\0") == "one two" && ChatText.Clean(null) == "" && ChatText.Clean(" \r\n ") == "");

        string words = string.Join(" ", Enumerable.Range(0, 40).Select(i => "word" + i)); // 269 characters
        List<string> pieces = ChatText.Pieces("Sam", words);
        Check("chat: a long line is cut between words and nothing is lost",
            pieces.Count > 2 && pieces.All(p => p.Length <= 90) && string.Join(" ", pieces) == "Sam: " + words, $"{pieces.Count} pieces");

        pieces = ChatText.Pieces("Sam", new string('x', 5000));
        Check("chat: an endless line stops", pieces.Count == 4 && pieces.All(p => p.Length <= 90) && pieces[3].EndsWith("…"));

        // One character that takes two places, at every distance from the cut.
        bool whole = true;
        for (int n = 60; n < 100; n++)
        {
            whole &= ChatText.Pieces("Sam", new string('x', n) + string.Concat(Enumerable.Repeat("\U0001F41F", 60))).All(p => !char.IsLowSurrogate(p[0]) && !char.IsHighSurrogate(p.TrimEnd('…').Last()));
        }
        Check("chat: an emoji is never cut in half", whole);

        Check("chat: formatting is shown as typed", ChatText.Literal("<size=500>hi") == "<noparse><size=500>hi</noparse>");
        string sneaky = ChatText.Literal("a</noparse></nopa</NoParse>rse><size=500>b");
        Check("chat: formatting can't be smuggled in", sneaky == "<noparse>a<size=500>b</noparse>", sneaky);

        Check("chat: a slash makes it a server command", ChatText.IsCommand("/help me", out string rest) && rest == "help me" && !ChatText.IsCommand("either/or", out rest) && rest == "either/or");

        string[] good = { "Sam", "a.b_c-1", new string('a', 25) }, bad = { null, "", "ab", new string('a', 26), "Sam Smith", "Zoë", "Sam\n" };
        Check("join screen: a usable name is recognized", good.All(VrMenuFixes.IsPlayerName) && !bad.Any(VrMenuFixes.IsPlayerName));
    }

    /// <summary>Needs SubmersedVR and SteamVR's plugin to be loaded, so it runs with the hooks.</summary>
    public static void RunWithSubmersedVr()
    {
        Check("chat: Nitrox's chat and SubmersedVR's keyboard are where they should be", VrChat.Resolve());

        // Press Done on the real SteamVR plugin's own event, the one SubmersedVR's keyboard uses too.
        Type steamEvent = Hooks.FindType("SubmersedVR", "SubmersedVR.VirtualKeyboard").GetMethod("OnKeyboardClosed", Any).GetParameters()[0].ParameterType;
        bool listening = VrChat.ListenForDone(), before = VrChat.Done;
        Press(steamEvent, "VREvent_KeyboardClosed");
        bool afterClose = VrChat.Done;
        Press(steamEvent, "VREvent_KeyboardDone");
        Check("chat: the VR keyboard's Done button is told apart from just closing it", listening && !before && !afterClose && VrChat.Done);

        Check("messages: Nitrox still says whether a message has one button",
            Hooks.FindType("NitroxClient", "NitroxClient.MonoBehaviours.Gui.Modals.LostConnectionModal")?.GetProperty("HideNoButton")?.PropertyType == typeof(bool));
    }

    private const System.Reflection.BindingFlags Any =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;

    private static void Press(Type steamEvent, string name)
    {
        System.Reflection.Assembly steam = steamEvent.Assembly;
        object kind = Enum.Parse(steam.GetType("Valve.VR.EVREventType"), name);
        object source = steam.GetType("Valve.VR.SteamVR_Events").GetMethod("System").Invoke(null, new[] { kind });
        source.GetType().GetMethod("Send").Invoke(source, new[] { Activator.CreateInstance(steamEvent) });
    }

    private static bool Same(List<string> got, params string[] wanted) => got.SequenceEqual(wanted);
}
