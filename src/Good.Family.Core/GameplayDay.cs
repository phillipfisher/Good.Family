namespace Good.Family.Core;

/// <summary>Part of an elapsed interval that belongs to one gameplay day.</summary>
public sealed record UsageSlice(DateOnly Day, TimeSpan Duration);

/// <summary>Gameplay days run from 04:00 local time to 04:00 the next morning.</summary>
public static class GameplayDay
{
    public static readonly TimeSpan Cutoff = TimeSpan.FromHours(4);

    public static DateOnly For(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime - Cutoff);

    public static DateOnly Today(TimeProvider time) => For(time.GetUtcNow(), time.LocalTimeZone);

    public static bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>The instant at which the given gameplay day ends.</summary>
    public static DateTimeOffset EndOf(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.AddDays(1).ToDateTime(TimeOnly.FromTimeSpan(Cutoff), DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(15);
        }

        // For an ambiguous 04:00 the first occurrence is the one at which For() starts returning the next day.
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    /// <summary>Splits elapsed time that ended at <paramref name="end"/> across cutoffs. Never returns negative time.</summary>
    public static IReadOnlyList<UsageSlice> Split(DateTimeOffset end, TimeSpan elapsed, TimeZoneInfo zone)
    {
        if (elapsed <= TimeSpan.Zero)
        {
            return [];
        }

        var slices = new List<UsageSlice>();
        var cursor = end - elapsed;
        while (cursor < end)
        {
            var day = For(cursor, zone);
            var boundary = EndOf(day, zone);
            var stop = boundary > cursor && boundary < end ? boundary : end;
            slices.Add(new UsageSlice(day, stop - cursor));
            cursor = stop;
        }

        return slices;
    }
}
