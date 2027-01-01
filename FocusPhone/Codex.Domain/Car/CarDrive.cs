using System.Globalization;
using Storyworthtelling.Time;

namespace Codex.Domain.Car;

/// <summary>
/// The last drive, counted: when something last happened in it, the texts that came up and the spoken replies that went.
/// A cable that drops, or a stop for gas, is the same drive.
/// </summary>
public sealed record CarDrive(DateTimeOffset LastAt, int Texts, int Replies)
{
    /// <summary>A connection this soon after the last of a drive goes on with it. Reasoned, not measured.</summary>
    public static readonly TimeSpan SameDrive = TimeSpan.FromMinutes(20);

    public static CarDrive Connected(CarDrive? last, DateTimeOffset now) =>
        last is not null && now - last.LastAt <= SameDrive ? last with { LastAt = now } : new CarDrive(now, 0, 0);

    /// <summary>The car went: the drive ends here, and its counts stand.</summary>
    public static CarDrive Left(CarDrive? last, DateTimeOffset now) => Going(last, now);

    /// <summary>A text came up. With the connection never heard of, a text long after the last drive begins another.</summary>
    public static CarDrive TextCameUp(CarDrive? last, DateTimeOffset now) => Going(last, now).With(texts: 1);

    public static CarDrive ReplyWent(CarDrive? last, DateTimeOffset now) => Going(last, now).With(replies: 1);

    /// <summary>The line in Settings: "Last in the car yesterday: 4 texts announced, 2 spoken replies sent."</summary>
    public static string Line(CarDrive? last, DateTimeOffset now)
    {
        if (last is null)
        {
            return "Post hasn’t been in the car yet.";
        }
        var day = (now.LocalDateTime.Date - last.LastAt.LocalDateTime.Date).Days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => "on " + last.LastAt.LocalDateTime.ToString("dddd", CultureInfo.InvariantCulture),
            _ => "on " + TimeFormats.DayShort(last.LastAt.LocalDateTime, now.LocalDateTime),
        };
        return last.Texts == 0
            ? $"Last in the car {day}: no texts came up."
            : $"Last in the car {day}: {Quantities.Count(last.Texts, "text")} announced, {Quantities.Count(last.Replies, "spoken reply", "spoken replies")} sent.";
    }

    public string Write() => string.Create(CultureInfo.InvariantCulture, $"{LastAt.ToUnixTimeSeconds()} {Texts} {Replies}");

    public static CarDrive? Read(string? stored)
    {
        var parts = (stored ?? string.Empty).Split(' ');
        return parts.Length == 3
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var at)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var texts)
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var replies)
            ? new CarDrive(DateTimeOffset.FromUnixTimeSeconds(at), texts, replies)
            : null;
    }

    // Long drives have long quiet stretches, so a text or a reply within half a day is the drive that is on.
    private static readonly TimeSpan StillGoing = TimeSpan.FromHours(12);

    private CarDrive With(int texts = 0, int replies = 0) => this with { Texts = Texts + texts, Replies = Replies + replies };

    private static CarDrive Going(CarDrive? last, DateTimeOffset now) =>
        last is not null && now - last.LastAt <= StillGoing ? last with { LastAt = now } : new CarDrive(now, 0, 0);
}
