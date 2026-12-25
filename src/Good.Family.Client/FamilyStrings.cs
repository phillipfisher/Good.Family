namespace Good.Family.Client;

/// <summary>All text on the shared screens. A game localizes by registering its own instance.</summary>
public record FamilyStrings
{
    public string ChoosePlayer { get; init; } = "Who's playing?";
    public string Loading { get; init; } = "Getting ready…";
    public string Protected { get; init; } = "PIN";
    public string Blocked { get; init; } = "Not allowed in this game";
    public string OutOfTime { get; init; } = "No time left today";
    public string TimeLeftFormat { get; init; } = "{0} left today";
    public string NothingPlayable { get; init; } = "Nobody can play right now. A parent can change this in Good Family.";
    public string OpenFamily { get; init; } = "Manage in Good Family";
    public string FamilyMissing { get; init; } = "Good Family isn't installed on this device. It's a free, optional app for managing players and playtime.";
    public string AddTime { get; init; } = "Add time";
    public string EnterPinFormat { get; init; } = "{0}, enter your PIN";
    public string Pin { get; init; } = "PIN";
    public string Continue { get; init; } = "Continue";
    public string Back { get; init; } = "Back";
    public string SwitchPlayer { get; init; } = "Switch player";
    public string WrongPin { get; init; } = "That PIN isn't right.";
    public string RetryFormat { get; init; } = "Try again in {0}…";
    public string AddTimeTitleFormat { get; init; } = "More time for {0}";
    public string FamilyPin { get; init; } = "Family PIN";
    public string AddTimeExplanation { get; init; } = "Extra time lasts until 4 AM. It also raises the daily total for all games when that total is what ran out. Unlimited lifts the daily total and this game's limit for today.";
    public string NoFamilyPin { get; init; } = "There is no Family PIN. A parent can add time in Good Family.";
    public string AskParent { get; init; } = "Ask a parent";
    public string ApproveDeleteExplanation { get; init; } = "Deleting and starting over are protected for this player. A parent can enter the Family PIN to allow it this once.";
    public string AllowOnce { get; init; } = "Allow once";
    public string NoFamilyPinForDelete { get; init; } = "Deleting and starting over are protected for this player, and there is no Family PIN yet. A parent can set one in Good Family.";
    public string DeleteUnavailable { get; init; } = "Nothing was deleted. Try again in a moment.";
    public string MinutesFormat { get; init; } = "+{0} min";
    public string UnlimitedToday { get; init; } = "Unlimited today";
    public string TimeAddedFormat { get; init; } = "Added. {0} left today.";
    public string TimeAddedUnlimited { get; init; } = "Added. No limit for the rest of today.";
    public string WarningFormat { get; init; } = "{0} of playtime left";
    public string Dismiss { get; init; } = "Dismiss";
    public string TimeExpired { get; init; } = "Time's up for today. Your game was saved.";
    public string NowBlocked { get; init; } = "This game was turned off for that player. Your game was saved.";
    public string ProfileRemoved { get; init; } = "That player was removed in Good Family. The saved game is still here.";
    public string StoreInterrupted { get; init; } = "Your game was saved because the family settings became unavailable.";
    public string Unavailable { get; init; } = "That player isn't available any more.";
    public string LoadFailed { get; init; } = "This player's saved game couldn't be opened. Nothing was changed.";
    public string SaveFailedTitle { get; init; } = "Your game isn't saved yet";
    public string SaveFailed { get; init; } = "Free up some storage if it's full, then try again. Keep this app open so nothing is lost.";
    public string StoreFailedTitle { get; init; } = "Family settings aren't available";
    public string TryAgain { get; init; } = "Try again";
    public string ConflictTitle { get; init; } = "Two saved games";
    public string Conflict { get; init; } = "This device has a saved game from before Good Family, and the shared player has one too. Which should this player use? The other one is kept.";
    public string KeepShared { get; init; } = "Use the shared player's game";
    public string UseLocal { get; init; } = "Use the earlier game";
    public string HoursMinutesFormat { get; init; } = "{0} h {1} min";
    public string MinutesOnlyFormat { get; init; } = "{0} min";
    public string LessThanMinute { get; init; } = "Less than a minute";
    public string Seconds { get; init; } = "{0} s";

    public string Duration(TimeSpan time)
    {
        // Rounded up, so "5 min" is shown at the five-minute warning instead of "4 min".
        var minutes = (int)Math.Ceiling(time.TotalMinutes - 0.05);
        return time < TimeSpan.FromMinutes(1) ? LessThanMinute
            : minutes >= 60 ? Text(HoursMinutesFormat, minutes / 60, minutes % 60)
            : Text(MinutesOnlyFormat, minutes);
    }

    public static string Text(string format, params object[] args) => string.Format(System.Globalization.CultureInfo.CurrentCulture, format, args);
}
