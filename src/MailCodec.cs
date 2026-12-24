using System;
using System.Text;

namespace HundoBuddy;

/// <summary>What is written on one piece of a mail, or on the note that says how far somebody has read.</summary>
internal struct MailTag
{
    /// <summary>Who sent it.</summary>
    public ushort Sender;

    /// <summary>What the mail is about, see PeerMail. MailCodec.Read is the note that says how far somebody has read.</summary>
    public byte Kind;

    /// <summary>Which mail of this sender it belongs to, which piece of it this is, and how many there are.</summary>
    public int Mail, Piece, Pieces;

    /// <summary>The sender's running count of pieces. In a Read note, the count that was read.</summary>
    public ushort Turn;

    /// <summary>Only in a Read note: whose pieces were read.</summary>
    public ushort To;
}

/// <summary>
/// How a mail travels. Pure code with no Unity or Nitrox dependencies, so it can be tested on its own.
///
/// The hands and events of HundoBuddy travel in packets with room for a few numbers only. One small packet of Nitrox
/// has a free text: PlayerCinematicControllerCall, which says that a player climbs a ladder or sits down. The unmodified
/// server passes it on to the other players, stores nothing of it and doesn't write it to its log. A game without
/// HundoBuddy looks for the ladder with the id in it, finds none and forgets the packet, without a word in its log.
///
/// So the id carries the tag, tagged as all of HundoBuddy's ids are (see HandCodec), and the text carries a piece of
/// the mail. A piece stays below the size of one network packet, so it is never cut up again on its way.
/// </summary>
internal static class MailCodec
{
    public const byte Read = 0;

    public const int PieceLength = 900;

    /// <summary>Enough for a picture of 300 KB. The tag has room for 1023.</summary>
    public const int MostPieces = 500;

    private const int TenBits = 1023, TwelveBits = 4095;

    public static byte[] Encode(MailTag tag)
    {
        var id = new byte[16];
        id[0] = HandCodec.Magic0;
        id[1] = HandCodec.Magic1;
        id[2] = HandCodec.Version;
        id[3] = HandCodec.TypeMail;
        Put(id, 4, tag.Sender);
        id[6] = tag.Kind; // Byte 7 stays zero; see HandCodec.HasMagic.
        uint what = tag.Kind == Read ? tag.To : (uint)(tag.Piece | (tag.Pieces << 10) | (tag.Mail << 20));
        Put(id, 8, (ushort)what);
        Put(id, 10, (ushort)(what >> 16));
        Put(id, 12, tag.Turn);
        Put(id, 14, (ushort)HandCodec.IdChecksum(id, 14));
        return id;
    }

    /// <summary>False for anything that isn't a whole, undamaged piece of a mail.</summary>
    public static bool TryDecode(byte[] id, int seal, string text, out MailTag tag)
    {
        tag = default;
        if (!HandCodec.HasMagic(id) || id[2] != HandCodec.Version || id[3] != HandCodec.TypeMail || text == null
            || Get(id, 14) != (ushort)HandCodec.IdChecksum(id, 14) || seal != Seal(id, text))
        {
            return false;
        }
        uint what = (uint)(Get(id, 8) | (Get(id, 10) << 16));
        tag.Sender = Get(id, 4);
        tag.Kind = id[6];
        tag.Turn = Get(id, 12);
        if (tag.Kind == Read)
        {
            tag.To = (ushort)what;
            return true;
        }
        tag.Piece = (int)(what & TenBits);
        tag.Pieces = (int)((what >> 10) & TenBits);
        tag.Mail = (int)(what >> 20);
        return tag.Piece < tag.Pieces && tag.Pieces <= MostPieces && text.Length <= PieceLength;
    }

    /// <summary>A number made from the tag and the piece together, so neither can arrive damaged or with the other one's.</summary>
    public static int Seal(byte[] id, string text)
    {
        uint h = 2166136261;
        foreach (byte value in id)
        {
            h = (h ^ value) * 16777619;
        }
        foreach (char c in text)
        {
            h = (h ^ c) * 16777619;
        }
        return unchecked((int)h);
    }

    public static int PiecesOf(string text) => Math.Max(1, (text.Length + PieceLength - 1) / PieceLength);

    public static string Piece(string text, int index)
    {
        int from = index * PieceLength;
        return text.Substring(from, Math.Min(PieceLength, text.Length - from));
    }

    public static int NextMail(int mail) => (mail + 1) & TwelveBits;

    /// <summary>Only plain letters count as one byte each on the wire, which the size of a piece is reckoned with.</summary>
    public static bool IsPlain(string text)
    {
        foreach (char c in text)
        {
            if (c > 126 || (c < 32 && c != '\n'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Any text, such as a player's name, in letters that may go into a mail. Has no | and no line break.</summary>
    public static string Pack(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    /// <summary>Null when it isn't something Pack made.</summary>
    public static string Unpack(string packed)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(packed));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Put(byte[] id, int at, ushort value)
    {
        id[at] = (byte)(value & 0xFF);
        id[at + 1] = (byte)(value >> 8);
    }

    private static ushort Get(byte[] id, int at) => (ushort)(id[at] | (id[at + 1] << 8));
}
