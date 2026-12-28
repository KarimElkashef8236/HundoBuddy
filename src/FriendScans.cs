using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// One line when a friend has scanned something new.
///
/// Nitrox shares every scan, but only writes it into your PDA without a word. So a friend could scan the last piece of the
/// Seamoth, and you never knew. Its message doesn't say who it was. With one other player that is clear.
/// </summary>
internal static class FriendScans
{
    private static readonly HookGuard Guard = new("the news about a friend's scans");
    private static readonly List<ushort> Friends = new();

    public static void Register()
    {
        ScannedAway.Register();
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.PDAScanFinishedProcessor", "Process", typeof(FriendScans),
            postfix: nameof(Process_Postfix));
    }

    // Postfix on PDAScanFinishedProcessor.Process(PDAScanFinished packet).
    public static void Process_Postfix(object __0)
    {
        if (!Guard.On || !Playtime.ScanNews.Value)
        {
            return;
        }
        try
        {
            if (!NitroxBridge.ReadScan(__0, out TechType type, out int found, out bool complete) || !Language.main)
            {
                return;
            }
            NitroxBridge.RemotePlayerIds(Friends);
            string who = Friends.Count == 1 ? NitroxBridge.NameOf(NitroxBridge.FindRemote(Friends[0]), Friends[0]) : "A friend";
            PDAScanner.EntryData data = PDAScanner.GetEntryData(type);
            int pieces = data?.totalFragments ?? 1;
            string what = PdaCardRules.Scanned(Language.main.Get(type), found, pieces, complete);
            GameMessages.Show($"{who} {what}", logged: $"A friend {what}");
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
