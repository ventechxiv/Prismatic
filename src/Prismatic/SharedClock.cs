using FFXIVClientStructs.FFXIV.Client.System.Framework;

namespace Prismatic;

/// <summary>
/// Time every client agrees on without any network traffic of ours: the local UTC clock, corrected by whole seconds
/// toward the game server's clock if this PC's clock is off. Two clients animating the same profile therefore compute
/// (almost) the same colours at the same moment. Accuracy is about a second at worst, well below what anyone can see
/// in a 16-second colour cycle.
/// </summary>
public sealed class SharedClock
{
    private long offsetSeconds;
    private DateTime nextCheck = DateTime.MinValue;

    /// <summary>Seconds since the Unix epoch, server-aligned.</summary>
    public unsafe double Now
    {
        get
        {
            var utc = DateTimeOffset.UtcNow;
            if (DateTime.UtcNow >= nextCheck)
            {
                nextCheck = DateTime.UtcNow.AddSeconds(30);
                long server = Framework.GetServerTime();
                if (server > 1_600_000_000) // only when logged in and the value is sane
                {
                    long diff = server - utc.ToUnixTimeSeconds();
                    offsetSeconds = Math.Abs(diff) >= 2 ? diff : 0;
                }
            }
            return utc.ToUnixTimeMilliseconds() / 1000.0 + offsetSeconds;
        }
    }

    public long OffsetSeconds => offsetSeconds;
}
