using Good.Family.Core;

namespace Good.Family.Core.Tests;

public class GameplayDayTests
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static DateTimeOffset Local(string text)
    {
        var local = DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        return new DateTimeOffset(local, Eastern.GetUtcOffset(local));
    }

    [Theory]
    [InlineData("2026-12-21T03:59:59", "2026-12-20", true)] // Monday before 04:00 is still Sunday
    [InlineData("2026-12-21T04:00:00", "2026-12-21", false)]
    [InlineData("2026-12-19T03:59:59", "2026-12-18", false)] // Saturday before 04:00 is still Friday
    [InlineData("2026-12-19T04:00:00", "2026-12-19", true)]
    public void Day_changes_at_four_and_selects_weekend(string instant, string day, bool weekend)
    {
        var actual = GameplayDay.For(Local(instant), Eastern);
        Assert.Equal(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), actual);
        Assert.Equal(weekend, GameplayDay.IsWeekend(actual));
    }

    [Theory]
    [InlineData("2026-03-07", 23)] // spring forward inside this gameplay day
    [InlineData("2026-10-31", 25)] // fall back
    [InlineData("2026-12-21", 24)]
    public void Day_length_follows_daylight_saving(string day, int hours)
    {
        var d = DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(TimeSpan.FromHours(hours), GameplayDay.EndOf(d, Eastern) - GameplayDay.EndOf(d.AddDays(-1), Eastern));
    }

    [Fact]
    public void Elapsed_time_is_split_at_the_cutoff()
    {
        var slices = GameplayDay.Split(Local("2026-12-21T04:10:00"), TimeSpan.FromMinutes(30), Eastern);
        Assert.Equal(
            [new UsageSlice(new DateOnly(2026, 12, 20), TimeSpan.FromMinutes(20)), new UsageSlice(new DateOnly(2026, 12, 21), TimeSpan.FromMinutes(10))],
            slices);
    }

    [Fact]
    public void Split_across_daylight_saving_conserves_elapsed_time()
    {
        var elapsed = TimeSpan.FromHours(30);
        Assert.Equal(elapsed, GameplayDay.Split(Local("2026-11-01T09:00:00"), elapsed, Eastern).Aggregate(TimeSpan.Zero, (a, s) => a + s.Duration));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_time_is_never_charged(int seconds) =>
        Assert.Empty(GameplayDay.Split(Local("2026-12-21T04:10:00"), TimeSpan.FromSeconds(seconds), Eastern));
}
