using System;
using System.Reflection;

namespace HundoBuddy;

// The packet that carries mail between two HundoBuddys, see MailCodec, and your own name.
internal static partial class NitroxBridge
{
    private static bool _mailResolved, _mailOk;
    private static ConstructorInfo _mail;
    private static PropertyInfo _mailId, _mailSeal, _mailText, _myName;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveMail()
    {
        if (!_mailResolved && Resolve())
        {
            _mailResolved = true;
            Type call = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.PlayerCinematicControllerCall");
            _mailId = Prop(call, "ControllerID");
            _mail = Ctor(call, typeof(ushort), _mailId.PropertyType, typeof(int), typeof(string), typeof(bool));
            _mailSeal = Prop(call, "ControllerNameHash");
            _mailText = Prop(call, "Key");
            _myName = Prop(_localPlayerType, "PlayerName");
            _mailOk = true;
        }
        return _mailOk;
    }

    /// <summary>Sends one piece of a mail to everyone else. False when it didn't go out.</summary>
    public static bool SendMail(ushort me, byte[] id, string text) => ResolveMail() && Send(MailPacket(me, id, text));

    // It says that a player stopped using a ladder, not that they started. Even if some game had one with this id,
    // nothing would move there.
    internal static object MailPacket(ushort me, byte[] id, string text) =>
        _mail.Invoke(new[] { me, NewId(id), MailCodec.Seal(id, text), text, false });

    /// <summary>Reads what a mail packet carries. False when its id isn't tagged as HundoBuddy's.</summary>
    public static bool ReadMail(object packet, out byte[] id, out int seal, out string text)
    {
        id = null;
        seal = 0;
        text = null;
        if (packet == null || !ResolveMail() || !HandCodec.HasMagic(id = IdBytes(_mailId.GetValue(packet))))
        {
            return false;
        }
        seal = (int)_mailSeal.GetValue(packet);
        text = _mailText.GetValue(packet) as string;
        return true;
    }

    /// <summary>The name you play under, or null when there is no session. While you join, Nitrox has none yet and throws.</summary>
    public static string MyName()
    {
        if (!ResolveMail() || Locate(_localPlayerType, ref _localPlayer) is not object local)
        {
            return null;
        }
        try
        {
            return _myName.GetValue(local) as string;
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
