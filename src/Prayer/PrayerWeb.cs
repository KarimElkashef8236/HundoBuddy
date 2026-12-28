using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace HundoBuddy.Prayers;

/// <summary>
/// Asks one address on the internet, on another thread, so that the game never waits for it.
///
/// Not with Unity's own UnityWebRequest: when that fails, Unity writes the name of the host into the game's log, and that
/// name says that you pray. Nothing in here is ever logged.
/// </summary>
internal sealed class PrayerWeb : IPrayerAnswer
{
    private const int Seconds = 15, Redirects = 2;
    private const int Longest = 1 << 20; // The longest honest answer is a fiftieth of this.

    private readonly Task _task;
    private volatile HttpWebRequest _request;
    private volatile bool _isDropped;
    private string _text;
    private DateTimeOffset? _clock;

    public PrayerWeb(string address) => _task = Task.Run(() => Ask(address));

    public bool IsDone => _task.IsCompleted;

    public string Text => IsDone && !_isDropped ? _text : null;

    public DateTimeOffset? Clock => Text == null ? null : _clock;

    private void Ask(string address)
    {
        try
        {
            DateTime until = DateTime.UtcNow.AddSeconds(Seconds);
            for (int hop = 0; hop <= Redirects && !_isDropped; hop++)
            {
                if (!address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                var request = (HttpWebRequest)WebRequest.Create(address);
                request.Timeout = request.ReadWriteTimeout = Seconds * 1000;
                request.AllowAutoRedirect = false; // It would also go to an address without encryption.
                request.UserAgent = "HundoBuddy/" + Plugin.Version;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                _request = request;
                using var response = (HttpWebResponse)request.GetResponse();
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 307 or 308)
                {
                    address = new Uri(new Uri(address), response.Headers["Location"] ?? "").AbsoluteUri;
                    continue;
                }
                if (status == 200 && Read(response.GetResponseStream(), until) is string text)
                {
                    _clock = Read(response.Headers["Date"], response.Headers["Age"]);
                    _text = text;
                }
                return;
            }
        }
        catch (Exception)
        {
            // No internet, or no answer. That is told by Text, and by nothing else.
        }
        finally
        {
            _request = null;
        }
    }

    private string Read(Stream stream, DateTime until)
    {
        using var all = new MemoryStream();
        var part = new byte[8192];
        while (true)
        {
            int read = stream.Read(part, 0, part.Length);
            if (read <= 0)
            {
                return Encoding.UTF8.GetString(all.ToArray());
            }
            if (all.Length + read > Longest || DateTime.UtcNow > until || _isDropped)
            {
                return null;
            }
            all.Write(part, 0, read);
        }
    }

    /// <summary>What a web server says that it is o'clock. An answer from its store is as old as it says beside it.</summary>
    internal static DateTimeOffset? Read(string date, string age)
    {
        if (!DateTimeOffset.TryParseExact(date, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at))
        {
            return null;
        }
        return int.TryParse(age, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) ? at.AddSeconds(seconds) : at;
    }

    public void Drop()
    {
        _isDropped = true;
        try
        {
            _request?.Abort();
        }
        catch (Exception)
        {
            // It has just ended by itself.
        }
    }
}
