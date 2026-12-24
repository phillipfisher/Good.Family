using Good.Family.Core;

namespace Good.Family.Core.Tests;

public class PolicyTests
{
    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    private static PolicyInputs Inputs(double? combined, double? game, double combinedUsed, double gameUsed, bool blocked = false, bool archived = false) => new(
        archived, blocked, combined is { } c ? M(c) : null, game is { } g ? M(g) : null, M(combinedUsed), M(gameUsed), DailyExtra.None, DailyExtra.None);

    private static AccessEvaluation Apply(PolicyInputs p, GrantPlan plan) =>
        PolicyEvaluator.Evaluate(p with { CombinedException = plan.Combined, GameException = plan.Game });

    [Fact]
    public void Missing_limits_are_unlimited_and_zero_is_exhausted()
    {
        var unlimited = PolicyEvaluator.Evaluate(Inputs(null, null, 9999, 9999));
        Assert.Equal(ProfileAccess.Allowed, unlimited.Access);
        Assert.Null(unlimited.CombinedRemaining);
        Assert.Equal(ProfileAccess.TimeExhausted, PolicyEvaluator.Evaluate(Inputs(0, null, 0, 0)).Access);
    }

    [Theory]
    [InlineData(60, 30, 40, 30, ProfileAccess.TimeExhausted)] // game limit first
    [InlineData(60, 90, 60, 10, ProfileAccess.TimeExhausted)] // combined limit first
    [InlineData(60, 90, 59, 10, ProfileAccess.Allowed)]
    public void Earliest_limit_wins(double combined, double game, double usedAll, double usedGame, ProfileAccess expected) =>
        Assert.Equal(expected, PolicyEvaluator.Evaluate(Inputs(combined, game, usedAll, usedGame)).Access);

    [Fact]
    public void Block_and_archive_win_over_unlimited_extra_time()
    {
        var unlimited = new DailyExtra(TimeSpan.Zero, true);
        var p = Inputs(10, 10, 20, 20, blocked: true) with { CombinedException = unlimited, GameException = unlimited };
        Assert.Equal(ProfileAccess.Blocked, PolicyEvaluator.Evaluate(p).Access);
        Assert.Equal(ProfileAccess.Archived, PolicyEvaluator.Evaluate(p with { Archived = true }).Access);
    }

    [Fact]
    public void Grant_gives_requested_time_even_after_an_overrun_and_accumulates()
    {
        var p = Inputs(60, 30, 75, 33);
        var plan = PolicyEvaluator.Grant(p, new TimeGrant(15));
        var after = Apply(p, plan);
        Assert.Equal((M(15), M(15)), (after.CombinedRemaining, after.GameRemaining));

        var second = Apply(p, PolicyEvaluator.Grant(p with { CombinedException = plan.Combined, GameException = plan.Game }, new TimeGrant(15)));
        Assert.Equal((M(30), M(30)), (second.CombinedRemaining, second.GameRemaining));
    }

    [Fact]
    public void Grant_leaves_sufficient_and_unlimited_allowances_unchanged()
    {
        var sufficient = Inputs(120, 30, 30, 30);
        var plan = PolicyEvaluator.Grant(sufficient, new TimeGrant(60));
        Assert.Equal(DailyExtra.None, plan.Combined);
        Assert.Equal(M(60), plan.Game.Extra);

        var unlimitedCombined = PolicyEvaluator.Grant(Inputs(null, 30, 30, 30), new TimeGrant(5));
        Assert.Equal(DailyExtra.None, unlimitedCombined.Combined);
    }

    [Fact]
    public void Unlimited_today_suspends_both_allowances()
    {
        var p = Inputs(10, 10, 20, 20);
        var after = Apply(p, PolicyEvaluator.Grant(p, TimeGrant.UnlimitedToday));
        Assert.Equal(new AccessEvaluation(ProfileAccess.Allowed, null, null), after);
    }

    [Fact]
    public void Lowering_a_limit_after_a_grant_applies_promptly()
    {
        var p = Inputs(60, null, 60, 0);
        var plan = PolicyEvaluator.Grant(p, new TimeGrant(30));
        Assert.Equal(ProfileAccess.TimeExhausted, Apply(p with { CombinedLimit = M(30) }, plan).Access);
    }

    [Theory]
    [InlineData("0042", true)]
    [InlineData("", true)]
    [InlineData("12a4", false)]
    [InlineData("١٢", false)] // only ASCII digits
    public void Pins_are_digit_strings(string pin, bool valid) => Assert.Equal(valid, PinRules.IsValid(pin));

    [Fact]
    public void Pin_keeps_leading_zeros_and_empty_disables()
    {
        Assert.Equal("0007", PinRules.Normalize("0007"));
        Assert.Null(PinRules.Normalize(""));
    }

    [Fact]
    public void Avatar_catalog_is_stable_and_falls_back()
    {
        Assert.Equal(32, AvatarCatalog.All.Count);
        Assert.Equal(32, AvatarCatalog.All.Select(a => a.Id).Distinct().Count());
        Assert.All(AvatarCatalog.All, a => Assert.True(AvatarCatalog.IsWellFormed(a.Id)));
        Assert.Equal(AvatarCatalog.DefaultId, AvatarCatalog.Resolve("from-the-future"));
    }
}
