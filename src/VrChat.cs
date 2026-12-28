using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR;
using UWE;

namespace HundoBuddy;

/// <summary>
/// Reading and writing Nitrox's chat with a headset on.
///
/// Reading: Nitrox's chat window sits at the left edge of a monitor. In VR that is far outside the view, and it is
/// attached to the head, so turning towards it moves it away. Each line is also shown in the game's message corner,
/// where Nitrox already shows who joined. Your own lines come back from the server, so you see that they were sent.
///
/// Writing: Nitrox's text field needs a real keyboard. A Chat button on the PDA offers a few ready-made lines and
/// SteamVR's keyboard, and sends the way Nitrox's own window does, without ever selecting that window.
///
/// SubmersedVR reports that the keyboard closed, but not whether it was with Done or with Cancel. SteamVR sends a
/// separate event for Done just before it closes. Without that event the text isn't sent, but the player is asked
/// first, so chat still works if a SteamVR version leaves the event out.
///
/// Chat text and names never go in the log.
/// </summary>
internal static class VrChat
{
    private const string ButtonName = "HundoBuddyChatButton";
    private const int MaxFailures = 5;

    // In case SteamVR's Done event comes in just after its closed event.
    internal const float LateDone = 0.3f;

    // The game's dialog puts the first one on the right.
    private static readonly string[] Choices = { "Back", "Need help!", "Wait for me", "On my way!", "Write" };
    private static readonly string[] SendChoices = { "Don't send", "Send" };

    private static bool _resolved, _ok, _listening;
    private static FieldInfo _manager, _onChat, _onCommand, _silenceChat;
    private static PropertyInfo _silenced;
    private static MethodInfo _openKeyboard;
    private static FieldInfo _keyboardAnswer;
    private static readonly Action<string> TypedAnswer = Typed;
    private static int _failures;

    private static bool _typing, _done;
    private static Action<string> _askedBy; // Whoever else needs a line of text. Null: it is for the chat.

    /// <summary>Finds the parts of Nitrox and SubmersedVR this needs. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _ok;
        }
        _resolved = true;
        Type manager = Hooks.FindType(Hooks.Client, "NitroxClient.GameLogic.ChatUI.PlayerChatManager");
        _manager = manager?.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
        _onChat = manager?.GetField("OnPlayerChat");
        _onCommand = manager?.GetField("OnPlayerCommand");
        _silenceChat = Hooks.FindType(Hooks.Client, "NitroxClient.GameLogic.Settings.NitroxPrefs")?.GetField("SilenceChat", BindingFlags.Public | BindingFlags.Static);
        _silenced = _silenceChat?.FieldType.GetProperty("Value");
        _openKeyboard = Hooks.FindType(Hooks.Submersed, "SubmersedVR.VirtualKeyboard")?.GetMethod("OpenKeyboardWithText",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(string), typeof(Action<string>) }, null);
        _keyboardAnswer = _openKeyboard?.DeclaringType?.GetField("callback", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        _ok = _manager != null && _onChat != null && _onCommand != null && _silenced?.PropertyType == typeof(bool) && _openKeyboard != null;
        if (!_ok)
        {
            Plugin.Log.LogWarning("This Nitrox or SubmersedVR version has a different chat, so chat isn't available in VR.");
        }
        return _ok;
    }

    // ---------- Reading ----------

    // Postfix on Nitrox's PlayerChatManager.AddMessage, which every player and server line goes through.
    public static void AddMessage_Postfix(string playerName, string message)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (!XRSettings.enabled || !Resolve() || (bool)_silenced.GetValue(_silenceChat.GetValue(null)))
            {
                return;
            }
            foreach (string piece in ChatText.Pieces(playerName, message))
            {
                GameMessages.ShowChat(ChatText.Literal(piece));
            }
        }
        catch (Exception e)
        {
            _failures++;
            Report("chat-show", "Couldn't show a chat message in VR; this turns itself off if it keeps happening.", e);
        }
    }

    // ---------- Writing ----------

    // Postfix on SubmersedVR's VRCameraRig.SetupPDA, which adds its Pause Menu button the same way.
    public static void SetupPda_Postfix()
    {
        try
        {
            uGUI_PDA pda = uGUI_PDA.main;
            Transform tab = pda ? pda.tabInventory.transform : null;
            if (!XRSettings.enabled || !tab || tab.Find(ButtonName) || !Resolve())
            {
                return;
            }
            uGUI_DialogButton button = UnityEngine.Object.Instantiate(pda.dialog.buttonPrefab, tab);
            button.gameObject.name = ButtonName;
            button.text.text = "Chat";
            button.button.onClick.AddListener(Open);

            // In the same row as SubmersedVR's additions: the quick slots end at x 600, Pause Menu starts at x 800.
            RectTransform rect = button.rectTransform;
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(780f, 50f);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 140f);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 100f);
        }
        catch (Exception e)
        {
            Report("chat-button", "Couldn't add the Chat button to the PDA.", e);
        }
    }

    private static void Open()
    {
        try
        {
            if (PdaOpen && NitroxBridge.InSession(out _))
            {
                Ask("Chat", Chosen, Choices);
            }
        }
        catch (Exception e)
        {
            Report("chat-open", "Couldn't open the chat choices.", e);
        }
    }

    private static void Chosen(int choice)
    {
        if (choice == Choices.Length - 1)
        {
            StartTyping();
        }
        else if (choice > 0) // 0 is Back, and -1 means the dialog was closed.
        {
            Send(Choices[choice]);
        }
    }

    // The game's own dialog, closed together with the PDA. Otherwise it would still be there the next time.
    private static void Ask(string question, Action<int> answer, string[] choices)
    {
        uGUI_Dialog dialog = uGUI_PDA.main.dialog;
        dialog.Show(question, answer, CloseWithPda(dialog), -1, choices);
    }

    /// <summary>For a dialog that has to go away together with the PDA.</summary>
    internal static IEnumerator CloseWithPda(uGUI_Dialog dialog)
    {
        do
        {
            yield return null; // At least once: the dialog starts this before it is ready to be closed.
        }
        while (PdaOpen);
        if (dialog)
        {
            dialog.Close();
        }
    }

    private static bool PdaOpen
    {
        get
        {
            PDA pda = Player.main ? Player.main.GetPDA() : null;
            return pda && pda.isOpen && uGUI_PDA.main;
        }
    }

    /// <summary>Lets you type a line on SteamVR's keyboard, for something else than the chat. False when there is no such keyboard.</summary>
    /// <param name="answer">Gets what you have typed, or an empty text.</param>
    internal static bool Type(string prompt, Action<string> answer)
    {
        if (!XRSettings.enabled || !Resolve())
        {
            return false;
        }
        try
        {
            ListenForDone();
            _done = false;
            _askedBy = answer;
            _typing = true;
            _openKeyboard.Invoke(null, new object[] { "", prompt, TypedAnswer });
            return true;
        }
        catch (Exception e)
        {
            _typing = false;
            _askedBy = null;
            Report("vr-keyboard", "Couldn't open the VR keyboard.", e);
            return false;
        }
    }

    /// <summary>Whether SteamVR's keyboard is open for it still. Another text field may have taken it over.</summary>
    internal static bool IsTypingFor(Action<string> answer) => _typing && _askedBy == answer;

    /// <summary>
    /// Whether the keyboard was left with Done. It is known LateDone seconds after it has closed. False may also mean that
    /// this SteamVR doesn't tell, so better ask before you throw away what was typed.
    /// </summary>
    internal static bool WasDone => _done;

    private static void StartTyping()
    {
        try
        {
            ListenForDone();
            _done = false;
            _askedBy = null;
            _typing = true;
            _openKeyboard.Invoke(null, new object[] { "", "Chat", TypedAnswer });
        }
        catch (Exception e)
        {
            _typing = false;
            Report("chat-keyboard", "Couldn't open the VR keyboard for chat.", e);
        }
    }

    // Prefix on SubmersedVR's VirtualKeyboard.OpenKeyboardWithText. Any other text field takes the keyboard over from chat.
    public static void KeyboardOpens_Prefix(Action<string> __2) => _typing = ReferenceEquals(__2, TypedAnswer);

    // Prefix on SubmersedVR's VirtualKeyboard.OnKeyboardClosed. SubmersedVR forgets who the text is for as soon as any
    // text field in the world is switched off, such as a sign that a friend takes down. Your typed line would be gone.
    public static void KeyboardCloses_Prefix(object __instance)
    {
        try
        {
            if (_typing && _keyboardAnswer?.FieldType == typeof(Action<string>) && _keyboardAnswer.GetValue(__instance) == null)
            {
                _keyboardAnswer.SetValue(__instance, TypedAnswer);
            }
        }
        catch (Exception e)
        {
            Report("chat-answer", "Couldn't check that the VR keyboard still belongs to chat.", e);
        }
    }

    // SubmersedVR keeps calling this for every keyboard that closes until another one sets its own, so only the
    // first call after the keyboard was opened for chat counts.
    private static void Typed(string text)
    {
        if (!_typing)
        {
            return;
        }
        _typing = false;
        try
        {
            if (_askedBy != null)
            {
                Action<string> answer = _askedBy;
                _askedBy = null;
                answer(text ?? "");
                return;
            }
            string message = ChatText.Clean(text);
            if (message.Length > 0)
            {
                CoroutineHost.StartCoroutine(Finish(message));
            }
        }
        catch (Exception e)
        {
            Report("chat-typed", "Couldn't use the typed chat message.", e);
        }
    }

    private static IEnumerator Finish(string message)
    {
        if (!_done)
        {
            yield return new WaitForSecondsRealtime(LateDone);
        }
        if (_done)
        {
            Send(message);
        }
        else
        {
            AskToSend(message);
        }
    }

    private static void AskToSend(string message)
    {
        try
        {
            if (!NitroxBridge.InSession(out _))
            {
                return;
            }
            if (!PdaOpen)
            {
                GameMessages.ShowChat("Chat message not sent.");
                return;
            }
            Ask($"Send this message?\n{ChatText.Literal(message)}", choice =>
            {
                if (choice == 1)
                {
                    Send(message);
                }
            }, SendChoices);
        }
        catch (Exception e)
        {
            Report("chat-ask", "Couldn't ask whether to send a chat message, so it wasn't sent.", e);
        }
    }

    private static void Send(string message)
    {
        try
        {
            if (!NitroxBridge.InSession(out _))
            {
                return;
            }
            bool command = ChatText.IsCommand(message, out string rest);
            if (rest.Length > 0)
            {
                // Nitrox sends whatever arrives here. It is null outside a session.
                ((command ? _onCommand : _onChat).GetValue(_manager.GetValue(null)) as Delegate)?.DynamicInvoke(rest);
            }
        }
        catch (Exception e)
        {
            Report("chat-send", "Couldn't send a chat message.", e);
        }
    }

    // ---------- SteamVR's Done event ----------

    internal static bool Done => _done;

    internal static bool ListenForDone()
    {
        if (_listening)
        {
            return true;
        }
        try
        {
            Type data = Hooks.FindType("SteamVR", "Valve.VR.VREvent_t");
            object pressed = Enum.Parse(Hooks.FindType("SteamVR", "Valve.VR.EVREventType"), "VREvent_KeyboardDone");
            object source = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Events").GetMethod("System").Invoke(null, new[] { pressed });
            MethodInfo handler = typeof(VrChat).GetMethod(nameof(KeyboardDone), BindingFlags.NonPublic | BindingFlags.Static).MakeGenericMethod(data);
            var listener = Delegate.CreateDelegate(typeof(UnityAction<>).MakeGenericType(data), handler);
            source.GetType().GetMethod("Listen").Invoke(source, new object[] { listener });
            _listening = true;
        }
        catch (Exception e)
        {
            Report("chat-done", "Couldn't listen for the VR keyboard's Done button, so chat asks before sending.", e);
        }
        return _listening;
    }

    // Generic because SteamVR's event type isn't known when HundoBuddy is built.
    private static void KeyboardDone<T>(T _) => _done = true;

    // Without the error's own message, because Nitrox puts the packet in some of them, and that has the chat text.
    private static void Report(string key, string what, Exception e)
    {
        Exception cause = e.GetBaseException();
        Plugin.LogOnce(key, $"{what} {cause.GetType().Name}\n{cause.StackTrace}");
    }
}
