namespace Good.Family.Core;

public sealed record PolicyInputs(
    bool Archived,
    bool Blocked,
    TimeSpan? CombinedLimit,
    TimeSpan? GameLimit,
    TimeSpan CombinedUsed,
    TimeSpan GameUsed,
    DailyExtra CombinedException,
    DailyExtra GameException);

public sealed record AccessEvaluation(ProfileAccess Access, TimeSpan? CombinedRemaining, TimeSpan? GameRemaining);

public sealed record GrantPlan(DailyExtra Combined, DailyExtra Game);

/// <summary>The only implementation of access and allowance rules. Hosts never re-create this logic.</summary>
public static class PolicyEvaluator
{
    public static TimeSpan? Min(TimeSpan? a, TimeSpan? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => a < b ? a : b,
    };

    /// <summary>Remaining time, which is negative after an overrun; null means unlimited.</summary>
    public static TimeSpan? Remaining(TimeSpan? limit, TimeSpan used, DailyExtra exception) =>
        limit is null || exception.Unlimited ? null : limit.Value + exception.Extra - used;

    public static AccessEvaluation Evaluate(PolicyInputs p)
    {
        var combined = Remaining(p.CombinedLimit, p.CombinedUsed, p.CombinedException);
        var game = Remaining(p.GameLimit, p.GameUsed, p.GameException);
        var effective = Min(combined, game);
        var access = p.Archived ? ProfileAccess.Archived
            : p.Blocked ? ProfileAccess.Blocked
            : effective <= TimeSpan.Zero ? ProfileAccess.TimeExhausted
            : ProfileAccess.Allowed;
        return new AccessEvaluation(access, Clamp(combined), Clamp(game));
    }

    /// <summary>
    /// In-game grant: raises each finite allowance that is below (current effective remaining + granted time)
    /// up to that target. Sufficient and unlimited allowances are left alone.
    /// </summary>
    public static GrantPlan Grant(PolicyInputs p, TimeGrant grant)
    {
        if (grant.Minutes is not { } minutes)
        {
            return new GrantPlan(
                p.CombinedException with { Unlimited = true },
                p.GameException with { Unlimited = true });
        }

        var combined = Remaining(p.CombinedLimit, p.CombinedUsed, p.CombinedException);
        var game = Remaining(p.GameLimit, p.GameUsed, p.GameException);
        if (Min(combined, game) is not { } effective)
        {
            return new GrantPlan(p.CombinedException, p.GameException);
        }

        var target = (effective > TimeSpan.Zero ? effective : TimeSpan.Zero) + TimeSpan.FromMinutes(minutes);
        return new GrantPlan(Raise(p.CombinedException, combined, target), Raise(p.GameException, game, target));
    }

    /// <summary>Good Family grant for exactly one allowance; the other allowance still applies.</summary>
    public static DailyExtra GrantSingle(TimeSpan? limit, TimeSpan used, DailyExtra current, TimeGrant grant)
    {
        if (grant.Minutes is not { } minutes)
        {
            return current with { Unlimited = true };
        }

        var remaining = Remaining(limit, used, current);
        var start = remaining is { } r && r > TimeSpan.Zero ? r : TimeSpan.Zero;
        return Raise(current, remaining, start + TimeSpan.FromMinutes(minutes));
    }

    private static DailyExtra Raise(DailyExtra current, TimeSpan? remaining, TimeSpan target) =>
        remaining is { } r && r < target ? current with { Extra = current.Extra + (target - r) } : current;

    private static TimeSpan? Clamp(TimeSpan? value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;
}
