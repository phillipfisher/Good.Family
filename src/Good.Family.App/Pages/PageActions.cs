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
            await page.DisplayAlertAsync("That didn't work", Message(ex), "OK");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await page.DisplayAlertAsync("That didn't work", "The file or storage could not be used. Nothing was changed.", "OK");
        }

        return false;
    }

    public static string Message(Exception ex) => ex is ArgumentException a && a.ParamName is not null
        ? a.Message.Split(" (Parameter", StringSplitOptions.None)[0]
        : ex.Message;

    public static string Describe(TimeSpan? limit) => limit is not { } t ? "Unlimited"
        : t == TimeSpan.Zero ? "No time"
        : t.TotalMinutes < 60 ? $"{t.TotalMinutes:0} min"
        : t.Minutes == 0 ? $"{(int)t.TotalHours} h"
        : $"{(int)t.TotalHours} h {t.Minutes} min";
}
