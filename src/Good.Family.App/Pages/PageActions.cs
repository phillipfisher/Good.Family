using Good.Family.Core;

namespace Good.Family.App.Pages;

internal static class PageActions
{
    /// <summary>Runs a page action and explains expected failures. True when it completed.</summary>
    public static async Task<bool> TryAsync(this Page page, Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is FamilyStoreException or BackupFormatException or ArgumentException)
        {
            await page.DisplayAlertAsync(AppResources.ErrorTitle, Message(ex), AppResources.Ok);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await page.DisplayAlertAsync(AppResources.ErrorTitle, AppResources.ErrorFile, AppResources.Ok);
        }

        return false;
    }

    public static string Message(Exception ex) => ex is ArgumentException a && a.ParamName is not null
        ? a.Message.Split(" (Parameter", StringSplitOptions.None)[0]
        : ex.Message;

    public static string Describe(TimeSpan? limit) => limit is not { } t ? AppResources.Unlimited
        : t == TimeSpan.Zero ? AppResources.NoTime
        : t.TotalMinutes < 60 ? Labels.Format(AppResources.Minutes, Math.Round(t.TotalMinutes))
        : t.Minutes == 0 ? Labels.Format(AppResources.Hours, (int)t.TotalHours)
        : Labels.Format(AppResources.HoursAndMinutes, (int)t.TotalHours, t.Minutes);
}
