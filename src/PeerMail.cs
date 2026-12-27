using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Longer texts and pictures between two HundoBuddys, through the unmodified Nitrox server. MailCodec says how they
/// travel, MailOutbox why they never get in the way of the game.
///
/// To use it: Listen once at startup, and Send when there is something to say. Tell a newcomer what you hold after
/// HandSync.PeerFound, and try again until Send says yes, because who can read mail is only looked up once a second.
/// A mail goes to everybody who can read it. Whoever it isn't meant for has to be told so in its text. It arrives whole
/// or not at all, and mails can overtake each other, a short one a long one.
///
/// Like all of HundoBuddy's messages, this trusts that the sender is who it says. What is in the text is checked by
/// whoever listens.
/// </summary>
internal static class PeerMail
{
    // What a mail is about. The number is part of what is sent, so it never changes. 0 is taken, see MailCodec.Read.
    public const byte Wall = 1;    // Which picture hangs in which frame. See WallBook.
    public const byte Want = 2;    // Somebody is asked for a picture.
    public const byte Picture = 3; // The picture itself.
    public const byte Log = 4;     // The ship's log, or what is new in it. See LogBook.
    public const byte Smile = 6;   // Somebody is about to take a picture.
    public const byte Tennis = 7;  // How a table tennis match stands, for somebody who comes back to it.
    public const byte Pool = 8;    // The result of a shot, or how a pool match stands. See PoolSheet.
    public const byte PoolSeen = 9; // How a pool match stands, for somebody who only looks on. See PoolOnlooker.
    public const byte Radio = 10;  // What a source plays on a ship's radio for everybody. See RadioTune.

    /// <summary>The longest text of plain letters that can be sent.</summary>
    public const int LongestText = MailCodec.MostPieces * MailCodec.PieceLength;

    /// <param name="sender">The player it came from.</param>
    /// <param name="text">Comes from outside, so it can be anything.</param>
    public delegate void Handler(ushort sender, string text);

    private const string ProcessorType = "NitroxClient.Communication.Packets.Processors.PlayerCinematicControllerCallProcessor";
    private const int MaxFailures = 5, NoteEvery = 4;
    private const float LookEvery = 1f, RetryAfter = 0.5f;

    private static readonly Dictionary<byte, Handler> Handlers = new();
    private static readonly Dictionary<byte, int> Failures = new();
    private static readonly MailOutbox Outbox = new(Environment.TickCount);
    private static readonly MailInbox Inbox = new();
    private static readonly List<ushort> Readable = new();
    private static bool _resolved, _found;
    private static int _readFailures;
    private static float _nextLook, _nextPiece;

    public static void Bind(ConfigFile config)
    {
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Client, ProcessorType, "Process", typeof(PeerMail), prefix: nameof(Process_Prefix), priority: Priority.First);
    }

    // ---------- For whoever has something to say ----------

    /// <summary>Whether this game can read mail. The others are told, and send nothing to anyone who can't.</summary>
    public static bool CanRead
    {
        get
        {
            if (!_resolved && NitroxBridge.Ready)
            {
                _resolved = true;
                try
                {
                    _found = NitroxBridge.ResolveMail();
                }
                catch (Exception e)
                {
                    Plugin.LogOnce("mail-resolve",
                        $"Pictures and other longer messages can't be shared with this Nitrox version: {e.Message}");
                }
            }
            return _found && _readFailures <= MaxFailures && Hooks.IsInstalled(ProcessorType + ".Process");
        }
    }

    /// <summary>The players who can read mail, looked up once a second. Don't change it.</summary>
    public static List<ushort> Readers => Readable;

    /// <summary>Whether somebody can read what you send. Looked up once a second.</summary>
    public static bool CanSend => Readable.Count > 0;

    /// <summary>Whether a picture or another long mail is still going out. Wait until it is done before the next.</summary>
    public static bool IsBusy => Outbox.HasLong;

    /// <summary>Sets who handles a kind of mail. Called once per kind, at startup.</summary>
    public static void Listen(byte kind, Handler handler) => Handlers[kind] = handler;

    /// <summary>
    /// Puts a mail to every other player in line. False when it won't be sent: nobody can read it, too many are waiting,
    /// or the text is too long or has other than plain letters. MailCodec.Pack makes plain ones of any text.
    /// </summary>
    public static bool Send(byte kind, string text) => CanSend && Outbox.Post(kind, text);

    /// <summary>Stops sending the mails of a kind, also one that is on its way.</summary>
    public static void Drop(byte kind) => Outbox.Drop(kind);

    // ---------- Sending ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            HandSync.MailReaders(Readable);
            if (Readable.Count > 0)
            {
                Outbox.SetReaders(Readable, now);
            }
            else
            {
                Outbox.Clear();
            }
        }
        if (Outbox.IsEmpty || now < _nextPiece || WaitScreen.IsWaiting || !NitroxBridge.InSession(out ushort me)
            || !Outbox.Next(me, now, out MailTag tag, out string piece))
        {
            return;
        }
        if (NitroxBridge.SendMail(me, MailCodec.Encode(tag), piece))
        {
            Outbox.Sent(now);
            _nextPiece = now + Gap(Plugin.HandSendRate.Value);
        }
        else
        {
            _nextPiece = now + RetryAfter;
        }
    }

    /// <summary>
    /// Seconds between two pieces: half as many a second as your hands send, and never more than 15. At that pace a
    /// picture of 100 KB takes about ten seconds and needs about 130 kbit a second.
    /// </summary>
    internal static float Gap(int handRate) => 1f / Mathf.Clamp(handRate / 2, 2, 15);

    public static void Reset()
    {
        Readable.Clear();
        Outbox.Clear();
        Inbox.Clear();
        _nextLook = 0f;
    }

    // ---------- Reading ----------

    // Prefix on NitroxClient...PlayerCinematicControllerCallProcessor.Process. Skips Nitrox only for pieces of a mail.
    // Everything else, such as a friend on a ladder, is Nitrox's own.
    public static bool Process_Prefix(object __0)
    {
        if (_readFailures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.ReadMail(__0, out byte[] id, out int seal, out string text)
                || !MailCodec.TryDecode(id, seal, text, out MailTag tag))
            {
                return true;
            }
            if (NitroxBridge.InSession(out ushort me) && tag.Sender != me)
            {
                Received(me, tag, text);
            }
            return false;
        }
        catch (Exception e)
        {
            if (++_readFailures > MaxFailures)
            {
                Plugin.Log.LogWarning("Stopped reading longer messages from other players' HundoBuddy after repeated errors.");
            }
            Plugin.LogOnce("mail-read", $"Couldn't read a longer message from another player's HundoBuddy: {Safe(e)}");
            return true;
        }
    }

    private static void Received(ushort me, MailTag tag, string piece)
    {
        float now = Time.unscaledTime;
        if (tag.Kind == MailCodec.Read)
        {
            if (tag.To == me)
            {
                Outbox.Heard(tag.Sender, tag.Turn, now);
            }
            return;
        }
        // The sender doesn't go on for long without this note, see MailOutbox.
        if (tag.Turn % NoteEvery == 0 || tag.Piece == tag.Pieces - 1)
        {
            var note = new MailTag { Sender = me, Kind = MailCodec.Read, To = tag.Sender, Turn = tag.Turn };
            NitroxBridge.SendMail(me, MailCodec.Encode(note), "");
        }
        Failures.TryGetValue(tag.Kind, out int failed);
        if (failed > MaxFailures || !Handlers.TryGetValue(tag.Kind, out Handler handler)
            || !(Inbox.Take(tag, piece, now) is string whole))
        {
            return;
        }
        try
        {
            handler(tag.Sender, whole);
        }
        catch (Exception e)
        {
            Failures[tag.Kind] = failed + 1;
            Plugin.LogOnce("mail-" + tag.Kind, $"Handling a longer message from another player's HundoBuddy failed: {Safe(e)}");
        }
    }

    /// <summary>What went wrong, without the error's own words: those can have a name or a path in them.</summary>
    internal static string Safe(Exception e)
    {
        Exception cause = e.GetBaseException();
        return $"{cause.GetType().Name}\n{cause.StackTrace}";
    }
}
