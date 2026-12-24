using System;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Stops the game from crashing after Nitrox loses its connection to Discord.
///
/// Nitrox shows your session in Discord. When Discord closes, restarts or refuses the connection, Nitrox 1.8.1
/// frees the connection and tries again every 60 seconds, but keeps the activity manager that belonged to it. The
/// next status update (reaching the menu, joining, a friend joining or leaving) then calls into freed native
/// memory, which takes the whole game down.
///
/// This skips those calls while there is no connection. Nitrox keeps the status it wanted to show, and sends it
/// itself once it has reconnected.
/// </summary>
internal static class DiscordFix
{
    private static bool _resolved;
    private static FieldInfo _discord, _askingToJoin;

    // Prefix on NitroxClient...DiscordClient.UpdateActivity() and RespondJoinRequest(...).
    public static bool Connected_Prefix(MethodBase __originalMethod)
    {
        if (!_resolved)
        {
            _resolved = true;
            _discord = __originalMethod.DeclaringType?.GetField("discord", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            _askingToJoin = __originalMethod.DeclaringType?.GetField("showingWindow", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (_discord == null)
            {
                Plugin.Log.LogWarning("This Nitrox version's Discord code isn't what HundoBuddy expects, so its Discord crash fix is off.");
            }
        }
        if (_discord == null || _discord.GetValue(null) != null)
        {
            return true;
        }
        // The answer to a join request can't be sent any more. Nitrox must still hear that its window is gone, or it
        // never shows another one.
        if (__originalMethod.Name == "RespondJoinRequest" && _askingToJoin?.FieldType == typeof(bool))
        {
            _askingToJoin.SetValue(null, false);
        }
        Plugin.Verbose("Skipped a Discord status update, because Nitrox isn't connected to Discord right now.");
        return false;
    }
}
