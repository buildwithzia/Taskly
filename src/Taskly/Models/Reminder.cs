using System.Text.Json.Serialization;

namespace Taskly.Models;

[JsonConverter(typeof(JsonStringEnumConverter<Frequency>))]
public enum Frequency { Once, Daily, Weekly }

// A ticket identifies the last delivered occurrence. Only that toast can act on this task.
public sealed record Reminder(DateTime? NextUtc, Frequency Repeat, DateTime? SnoozeUtc = null, Guid? Ticket = null)
{
    [JsonIgnore] public DateTime? Due => SnoozeUtc ?? NextUtc;

    internal bool Valid => Enum.IsDefined(Repeat) && Ticket != Guid.Empty &&
        (NextUtc != null || Repeat == Frequency.Once && (SnoozeUtc != null || Ticket != null)) &&
        (SnoozeUtc == null || Ticket == null) &&
        Allowed(NextUtc) && Allowed(SnoozeUtc);

    private static bool Allowed(DateTime? time) => time == null ||
        time is { Kind: DateTimeKind.Utc, Year: >= 2 and <= 9998 };

    internal Reminder Delivered(DateTime now)
    {
        var next = NextUtc;
        if (next <= now)
        {
            next = null;
            if (Repeat != Frequency.Once)
            {
                // Skip missed periods in one step, preserving local wall time across DST.
                var local = NextUtc!.Value.ToLocalTime();
                var days = Repeat == Frequency.Weekly ? 7 : 1;
                int elapsed = Math.Max(0, (now.ToLocalTime().Date - local.Date).Days);
                var candidate = local.AddDays(elapsed / days * days);
                if (candidate.ToUniversalTime() <= now) candidate = candidate.AddDays(days);
                next = candidate.ToUniversalTime();
            }
        }
        return new(next, Repeat, Ticket: Guid.NewGuid());
    }
}
