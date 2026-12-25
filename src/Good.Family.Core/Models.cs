namespace Good.Family.Core;

public enum AvatarKind
{
    Illustration,
    Photo,
}

/// <summary>Background time after which a PIN-protected profile locks inside a running game.</summary>
public enum AutoLockDelay
{
    Never = -1,
    Immediately = 0,
    OneMinute = 60,
    FiveMinutes = 300,
    FifteenMinutes = 900,
}

public enum StartupBehavior
{
    RememberLastPlayer,
    AlwaysShowPicker,
}

public enum ProfileAccess
{
    Allowed,
    Blocked,
    TimeExhausted,
    Archived,
    Deleted,
}

public enum ProfileStatus
{
    Unknown,
    Active,
    Archived,
    Deleted,
}

/// <summary>Daily allowances. Null always means unlimited, never exhausted.</summary>
public sealed record WeeklyAllowance(TimeSpan? Weekday = null, TimeSpan? Weekend = null)
{
    public static WeeklyAllowance Unlimited { get; } = new();

    public TimeSpan? For(DateOnly day) => GameplayDay.IsWeekend(day) ? Weekend : Weekday;
}

public sealed record GamePolicy(bool Blocked, WeeklyAllowance Allowance)
{
    public static GamePolicy Default { get; } = new(false, WeeklyAllowance.Unlimited);
}

/// <summary>A photo revision of zero means there is no photo.</summary>
public sealed record AvatarRef(AvatarKind Kind, string AssetId, long PhotoRevision = 0);

/// <summary>What a game may know about a profile. It deliberately carries no PIN text.</summary>
public sealed record ProfileSummary(
    Guid Id,
    string Name,
    AvatarRef Avatar,
    bool HasPin,
    AutoLockDelay AutoLock,
    ProfileAccess Access,
    TimeSpan? CombinedRemaining,
    TimeSpan? GameRemaining,
    long Revision)
{
    /// <summary>True when this player needs the Family PIN before a game deletes or resets progress. Off by default.</summary>
    public bool PreventInGameDeletes { get; init; }

    /// <summary>The smaller finite allowance, or null when nothing limits play.</summary>
    public TimeSpan? Remaining => PolicyEvaluator.Min(CombinedRemaining, GameRemaining);
}

/// <summary>Everything one game needs, read in a single transaction.</summary>
public sealed record FamilySnapshot(
    long Revision,
    DateOnly Day,
    StartupBehavior Startup,
    bool HasFamilyPin,
    Guid? DefaultProfileId,
    IReadOnlyList<ProfileSummary> Profiles);

/// <summary>Idempotent report of foreground time. The same session and sequence is only ever counted once.</summary>
public sealed record UsageCheckpoint(
    Guid SessionId,
    long Sequence,
    Guid ProfileId,
    string GameId,
    IReadOnlyList<UsageSlice> Slices);

/// <summary>Temporary extra time. Null minutes means unlimited for the current gameplay day.</summary>
public sealed record TimeGrant(int? Minutes)
{
    public static TimeGrant UnlimitedToday { get; } = new((int?)null);

    public static IReadOnlyList<TimeGrant> Choices { get; } = [new(5), new(15), new(30), new(60), UnlimitedToday];

    public bool IsValid => Minutes is null or 5 or 15 or 30 or 60;
}

public enum GrantOutcome
{
    Granted,
    WrongPin,
    NoFamilyPin,
    GameBlocked,
    ProfileUnavailable,
}

public sealed record GrantResult(GrantOutcome Outcome, ProfileSummary? Profile);

/// <summary>Extra time that applies to one allowance until the next 04:00 cutoff.</summary>
public sealed record DailyExtra(TimeSpan Extra, bool Unlimited)
{
    public static DailyExtra None { get; } = new(TimeSpan.Zero, false);
}

// ---- Administration models. Used by the Good Family app only. ----

public sealed record ProfileEdit(
    string Name,
    AvatarKind AvatarKind,
    string AvatarAssetId,
    string? Pin,
    AutoLockDelay AutoLock,
    WeeklyAllowance Combined,
    IReadOnlyDictionary<string, GamePolicy> Games)
{
    /// <summary>New photo bytes, or null to keep the stored photo.</summary>
    public byte[]? NewPhoto { get; init; }

    /// <summary>Games ask for the Family PIN before they delete or reset this player's progress.</summary>
    public bool PreventInGameDeletes { get; init; }

    public static ProfileEdit CreateNew(string name = "") => new(
        name,
        AvatarKind.Illustration,
        AvatarCatalog.DefaultId,
        null,
        AutoLockDelay.FiveMinutes,
        WeeklyAllowance.Unlimited,
        new Dictionary<string, GamePolicy>());
}

public sealed record ProfileDetails(
    Guid Id,
    string Name,
    AvatarRef Avatar,
    string? Pin,
    AutoLockDelay AutoLock,
    bool Archived,
    WeeklyAllowance Combined,
    IReadOnlyDictionary<string, GamePolicy> Games,
    long Revision)
{
    public bool PreventInGameDeletes { get; init; }
}

public sealed record FamilySettings(string? FamilyPin, StartupBehavior Startup, Guid? DefaultProfileId);

public sealed record FamilyOverview(long Revision, FamilySettings Settings, IReadOnlyList<ProfileDetails> Profiles);

/// <summary>Current-day state of one allowance, for the "extra time today" screen. Not a usage history.</summary>
public sealed record AllowanceToday(TimeSpan? Limit, TimeSpan Used, DailyExtra Exception)
{
    public TimeSpan? Remaining => PolicyEvaluator.Remaining(Limit, Used, Exception) is { } r
        ? (r < TimeSpan.Zero ? TimeSpan.Zero : r)
        : null;
}

public sealed record CatalogState(
    string? Json,
    string? ETag,
    DateTimeOffset? LastAttempt,
    DateTimeOffset? LastSuccess,
    string? LastError);

public enum RestoreMode
{
    Merge,
    Replace,
}

public enum RestoreConflict
{
    KeepExisting,
    UseBackup,
}

public sealed record RestoreSummary(int Added, int Replaced, int Kept, int Removed, bool SettingsReplaced);
